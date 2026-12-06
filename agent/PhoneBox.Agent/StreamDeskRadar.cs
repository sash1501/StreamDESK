using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>
/// StreamDESK: the DESK-Radar. Where is there something to do across the user's own projects and web apps?
/// <list type="bullet">
/// <item>Every Git repository directly under ~/Programmierung (not <c>_archiv</c>, <c>_worktrees</c> or hidden folders):
/// changed files (<c>git status</c>), commits not pushed (ahead of the upstream, from the local refs only: never a
/// <c>git fetch</c>), no upstream or no remote at all, and the time of the last commit.</item>
/// <item>The HTTPS sites of the user's server (the "sites" option of the desk-radar widget, one per line, defaults from
/// IngressDESK's README): reachable or not, the status code and the response time.</item>
/// </list>
/// The checks run in the background only while a connected phone has the widget on an enabled page (or the panel asked in the last ten
/// minutes): the repositories every three minutes, at most four Git processes at a time with a timeout each, the sites
/// every five minutes with a short timeout. The panel reads the cached result at /api/work/radar, which sits under
/// /api/work and so is gated like it (Lan.AllowedOverLan, RequestGate). Only repository names, numbers and site host
/// names reach the phone: no local path, no branch name, no URL path.
/// </summary>
public sealed class StreamDeskRadar
{
    public const string WidgetType = "desk-radar";

    /// <summary>The sites of IngressDESK's README (table "Sites") with their health paths and the repository behind them.</summary>
    internal static readonly string[] DefaultSites =
    [
        "tactic.pritschervorne.de/healthz TacticBoardDESK",
        "team.pritschervorne.de/api/health TeamMasterDESK",
        "family.sash1501.de/api/health FamilyDESK",
        "planets.sash1501.de HDMI Planets",
        "wordle.sash1501.de",
        "einstein.sash1501.de",
        "wow.sash1501.de WoW-Clone",
        "tasks.sash1501.de TaskDESK",
    ];

    internal const long RepoEveryMs = 3 * 60_000;
    internal const long SiteEveryMs = 5 * 60_000;
    private const long AskedKeepsAliveMs = 10 * 60_000;
    private const int MaxParallelGit = 4;
    private const int MaxSites = 24;
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(90);
    internal static readonly TimeSpan SiteTimeout = TimeSpan.FromSeconds(6);
    private static readonly string[] Skipped = ["_archiv", "_worktrees"];

    /// <summary>One repository. Upstream: null (tracked), "none" (a remote but no upstream), "gone" (upstream deleted),
    /// "detached" (no branch) or "noremote". Ahead: commits on no remote (or ahead of the upstream); null without a remote.</summary>
    internal sealed record RepoState(string Name, int Dirty, int? Ahead, string? Upstream, long? Last, bool Failed = false);

    /// <summary>One site. Error: "timeout", "dns", "tls", "connect" or "error" when there was no HTTP answer.</summary>
    internal sealed record SiteState(string Host, bool Up, int? Status, int? Ms, string? Repo, string? Error = null);

    /// <summary>A site to check: https://Host + Path, and the repository it belongs to (shown with it when it is down).</summary>
    internal sealed record Site(string Host, string Path, string? Repo);

    /// <summary>What <c>git status --porcelain=v2 --branch</c> says.</summary>
    internal sealed record StatusInfo(int Dirty, bool Initial, bool Detached, bool HasUpstream, int? Ahead);

    internal static StreamDeskRadar? Instance { get; private set; }

    private readonly ConfigStore? _config;
    private readonly ILogger? _log;
    private readonly string _root;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private readonly HttpClient _http;
    private IReadOnlyList<RepoState> _repos = [];
    private IReadOnlyList<SiteState> _sites = [];
    private long _repoAt, _siteAt, _askedAt;
    private string _siteSig = "";
    private volatile bool _scanning;
    private bool _gitMissing;

    internal StreamDeskRadar(ConfigStore? config, string? root = null, ILogger? log = null)
    {
        _config = config;
        _log = log;
        _root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Programmierung");
        _http = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, // a redirect is an answer: the site is up (einstein.… sends 302 to its login)
            ConnectTimeout = TimeSpan.FromSeconds(5),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            UseCookies = false,
        }) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("StreamDESK-Radar/1.0");
    }

    public static void Map(WebApplication app)
    {
        var radar = Instance = new StreamDeskRadar(app.Services.GetRequiredService<ConfigStore>(),
            log: app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("StreamDeskRadar"));
        app.Lifetime.ApplicationStarted.Register(() => radar.Start(app.Lifetime.ApplicationStopping));
        // under /api/work on purpose: the phone may reach /api/work/* over USB and Wi-Fi (Lan.AllowedOverLan), and the
        // local port lets only the settings page in (RequestGate), the same rules as the work feed
        app.MapGet("/api/work/radar", () => Results.Json(radar.Snapshot()));
    }

    internal void Start(CancellationToken stop) => _ = Task.Run(() => LoopAsync(stop), CancellationToken.None);

    /// <summary>The cached result for the panel. The first ask (or one after a long pause) starts a check at once.</summary>
    internal object Snapshot()
    {
        var now = NowMs();
        var idle = now - Interlocked.Read(ref _askedAt) > AskedKeepsAliveMs;
        Interlocked.Exchange(ref _askedAt, now);
        if (!_scanning && (_repoAt == 0 || idle || now - _repoAt >= RepoEveryMs)) Wake();
        return Build(_repos, _sites, _repoAt, _siteAt, _scanning, now, gitMissing: _gitMissing);
    }

    private void Wake() { try { if (_wake.CurrentCount == 0) _wake.Release(); } catch (SemaphoreFullException) { } }

    // asked lately, or a phone is connected and an enabled page has the widget (so a page swipe finds fresh data);
    // with the phone unplugged for ten minutes nothing runs
    private bool Wanted(long now) =>
        now - Interlocked.Read(ref _askedAt) < AskedKeepsAliveMs
        || (now - Interlocked.Read(ref ApprovalStore.PhoneLastSeen) < AskedKeepsAliveMs
            && (_config?.Get().Widgets(enabledPagesOnly: true).Any(w => w.Type == WidgetType) ?? false));

    private async Task LoopAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var now = NowMs();
                if (Wanted(now))
                {
                    var sites = _config is null ? ParseSites(DefaultSites) : SitesFrom(_config.Get());
                    var sig = string.Join('\n', sites.Select(s => s.Host + s.Path + ' ' + s.Repo));
                    var work = new List<Task>();
                    if (now - _repoAt >= RepoEveryMs) work.Add(ScanReposAsync(stop));
                    if (sig != _siteSig || now - _siteAt >= SiteEveryMs) work.Add(ProbeSitesAsync(sites, sig, stop));
                    if (work.Count > 0) await Task.WhenAll(work);
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) { _log?.LogWarning(ex, "DESK-Radar check failed"); }
            try { await _wake.WaitAsync(TimeSpan.FromSeconds(20), stop); }
            catch (OperationCanceledException) { break; }
        }
    }

    internal async Task ScanReposAsync(CancellationToken ct)
    {
        _scanning = true;
        try
        {
            var git = ToolProcess.Find("git");
            _gitMissing = git is null;
            if (git is null) { _repos = []; return; }
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(ScanTimeout);
            _repos = await ScanAsync(git, _root, deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* the whole scan ran too long: keep the last result */ }
        finally
        {
            Interlocked.Exchange(ref _repoAt, NowMs());
            _scanning = false;
        }
    }

    private async Task ProbeSitesAsync(IReadOnlyList<Site> sites, string sig, CancellationToken ct)
    {
        var results = await Task.WhenAll(sites.Select(s => ProbeAsync(_http, s, new Uri("https://" + s.Host + s.Path), SiteTimeout, ct)));
        _sites = results;
        _siteSig = sig;
        Interlocked.Exchange(ref _siteAt, NowMs());
    }

    // ------------------------------------------------------------------ repositories

    /// <summary>The Git repositories directly under <paramref name="root"/> (a folder with a .git folder or file), by name.</summary>
    internal static List<string> RepoDirs(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return [];
            return Directory.EnumerateDirectories(root)
                .Where(d =>
                {
                    var name = Path.GetFileName(d);
                    if (name.Length == 0 || name[0] == '.' || Skipped.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
                    var dotGit = Path.Combine(d, ".git");
                    return Directory.Exists(dotGit) || File.Exists(dotGit);
                })
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>All repositories under <paramref name="root"/>, at most <see cref="MaxParallelGit"/> at a time.</summary>
    internal static async Task<IReadOnlyList<RepoState>> ScanAsync(string git, string root, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(MaxParallelGit);
        var tasks = RepoDirs(root).Select(async dir =>
        {
            await gate.WaitAsync(ct);
            try { return await InspectAsync(git, dir, ct); }
            finally { gate.Release(); }
        });
        return await Task.WhenAll(tasks);
    }

    /// <summary>One repository: two or three local Git calls, none of which touches the network or takes a lock.</summary>
    internal static async Task<RepoState> InspectAsync(string git, string dir, CancellationToken ct)
    {
        var name = Path.GetFileName(dir.TrimEnd('/', '\\'));
        try
        {
            var status = await GitAsync(git, dir, ct, "status", "--porcelain=v2", "--branch");
            if (status is null) return new RepoState(name, 0, null, null, null, Failed: true);
            var s = ParseStatus(status);
            long? last = null;
            if (!s.Initial && await GitAsync(git, dir, ct, "log", "-1", "--format=%ct") is { } log
                && long.TryParse(log.Trim(), out var secs)) last = secs * 1000;
            if (s.HasUpstream && s.Ahead is not null) return new RepoState(name, s.Dirty, s.Ahead, null, last);
            // no (or a gone) upstream: is there a remote at all, and how many commits are on none of its branches?
            var remotes = await GitAsync(git, dir, ct, "remote");
            if (remotes is null) return new RepoState(name, s.Dirty, null, null, last, Failed: true);
            if (string.IsNullOrWhiteSpace(remotes)) return new RepoState(name, s.Dirty, null, "noremote", last);
            int? ahead = 0;
            if (!s.Initial)
                ahead = await GitAsync(git, dir, ct, "rev-list", "--count", "HEAD", "--not", "--remotes") is { } n
                    && int.TryParse(n.Trim(), out var c) ? c : null;
            return new RepoState(name, s.Dirty, ahead, s.Detached ? "detached" : s.HasUpstream ? "gone" : "none", last);
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or System.ComponentModel.Win32Exception)
        {
            return new RepoState(name, 0, null, null, null, Failed: true);
        }
    }

    /// <summary>Standard output of a Git call in <paramref name="dir"/>, or null when it failed.</summary>
    private static async Task<string?> GitAsync(string git, string dir, CancellationToken ct, params string[] args)
    {
        var start = new ProcessStartInfo(git);
        start.ArgumentList.Add("-C");
        start.ArgumentList.Add(dir);
        start.ArgumentList.Add("--no-optional-locks"); // a background status must never block the user's own git
        foreach (var a in args) start.ArgumentList.Add(a);
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["LC_ALL"] = "C";
        var r = await ToolProcess.RunAsync(start, GitTimeout, ct);
        return r.ExitCode == 0 ? r.Output : null;
    }

    /// <summary>Reads <c>git status --porcelain=v2 --branch</c>: the changed files, and branch, upstream and ahead.</summary>
    internal static StatusInfo ParseStatus(string text)
    {
        int dirty = 0;
        bool initial = false, detached = false, upstream = false;
        int? ahead = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            if (!line.StartsWith('#')) { dirty++; continue; }
            if (line == "# branch.oid (initial)") initial = true;
            else if (line == "# branch.head (detached)") detached = true;
            else if (line.StartsWith("# branch.upstream ", StringComparison.Ordinal)) upstream = true;
            else if (line.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                var plus = line["# branch.ab ".Length..].Split(' ')[0];
                if (plus.StartsWith('+') && int.TryParse(plus[1..], out var a)) ahead = a;
            }
        }
        // an upstream without "branch.ab" is gone (deleted on the remote): there is nothing to count against
        return new StatusInfo(dirty, initial, detached, upstream, upstream ? ahead : null);
    }

    // ------------------------------------------------------------------ sites

    private static readonly Regex HostRx = new(@"^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}(:\d{1,5})?$", RegexOptions.CultureInvariant);
    private static readonly Regex PathRx = new(@"^/[A-Za-z0-9._~!$&'()*+,;=:@%/?-]{0,200}$", RegexOptions.CultureInvariant);

    /// <summary>
    /// The sites of the option, one per line: <c>host[/path] [repository name]</c>, e.g.
    /// "team.pritschervorne.de/api/health TeamMasterDESK". A leading https:// is dropped (the check is always HTTPS);
    /// empty lines, lines starting with # and anything that is not a host name are left out. At most 24, no repeats.
    /// </summary>
    internal static List<Site> ParseSites(IEnumerable<string?> lines)
    {
        var list = new List<Site>();
        foreach (var raw in lines)
        {
            var line = (raw ?? "").Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var sp = line.IndexOfAny([' ', '\t']);
            var target = sp < 0 ? line : line[..sp];
            var repo = sp < 0 ? null : line[(sp + 1)..].Trim();
            foreach (var scheme in new[] { "https://", "http://" })
                if (target.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) { target = target[scheme.Length..]; break; }
            var slash = target.IndexOf('/');
            var host = (slash < 0 ? target : target[..slash]).ToLowerInvariant();
            var path = slash < 0 ? "/" : target[slash..];
            if (host.Length > 253 || !HostRx.IsMatch(host) || !PathRx.IsMatch(path)) continue;
            if (!string.IsNullOrEmpty(repo))
            {
                var cut = repo.LastIndexOfAny(['/', '\\']); // a name, not a path
                repo = repo[(cut + 1)..].Trim();
                if (repo.Length > 80) repo = repo[..80];
            }
            if (list.Any(s => s.Host == host && s.Path == path)) continue;
            list.Add(new Site(host, path, string.IsNullOrEmpty(repo) ? null : repo));
            if (list.Count >= MaxSites) break;
        }
        return list;
    }

    /// <summary>
    /// The sites of every desk-radar widget on an enabled page, together. A widget whose "sites" option is not set
    /// checks the defaults; one with an empty list checks none. Without any such widget: the defaults.
    /// </summary>
    internal static List<Site> SitesFrom(AgentConfig c)
    {
        var widgets = c.Widgets(enabledPagesOnly: true).Where(w => w.Type == WidgetType).ToList();
        if (widgets.Count == 0) return ParseSites(DefaultSites);
        var lines = new List<string?>();
        foreach (var w in widgets)
        {
            if (w.Opt("sites") is { ValueKind: JsonValueKind.Array } arr)
                lines.AddRange(arr.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()));
            else if (w.Opt("sites") is { ValueKind: JsonValueKind.String } str)
                lines.AddRange(str.GetString()!.Split('\n'));
            else lines.AddRange(DefaultSites);
        }
        return ParseSites(lines);
    }

    /// <summary>One HTTPS check: up when the server answers below 500 (a redirect, 401 or 404 still means it runs).</summary>
    internal static async Task<SiteState> ProbeAsync(HttpClient http, Site site, Uri uri, TimeSpan timeout, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            var code = (int)resp.StatusCode;
            return new SiteState(site.Host, code < 500, code, (int)sw.ElapsedMilliseconds, site.Repo);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new SiteState(site.Host, false, null, null, site.Repo, "timeout");
        }
        catch (HttpRequestException ex)
        {
            var kind = ex.HttpRequestError switch
            {
                HttpRequestError.NameResolutionError => "dns",
                HttpRequestError.SecureConnectionError => "tls",
                HttpRequestError.ConnectionError => "connect",
                _ => "error",
            };
            return new SiteState(site.Host, false, null, null, site.Repo, kind);
        }
    }

    // ------------------------------------------------------------------ the panel's view

    private static readonly Dictionary<string, int> Rank = new() { ["site"] = 0, ["unpushed"] = 1, ["dirty"] = 2, ["error"] = 3, ["noremote"] = 4 };

    /// <summary>Why a repository needs attention, or null when it is clean.</summary>
    internal static string? Why(RepoState r, bool siteDown) =>
        siteDown ? "site"
        : r.Ahead > 0 ? "unpushed"
        : r.Dirty > 0 ? "dirty"
        : r.Failed ? "error"
        : r.Upstream == "noremote" && r.Last is not null ? "noremote"
        : null;

    /// <summary>
    /// What the panel gets: the counts, every site (host, up, status, ms), and only the repositories that need
    /// attention, most urgent first (site down, not pushed, changed files, check failed, no remote), each group newest
    /// first. A site that is down and belongs to no repository here is an item of its own (named by its host).
    /// </summary>
    internal static object Build(IReadOnlyList<RepoState> repos, IReadOnlyList<SiteState> sites, long repoAt, long siteAt,
        bool scanning, long nowMs, TimeZoneInfo? tz = null, bool gitMissing = false)
    {
        tz ??= TimeZoneInfo.Local;
        var today = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(nowMs), tz).Date;
        bool IsToday(long? ms) => ms is { } v && TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(v), tz).Date == today;
        var down = sites.Where(s => !s.Up).ToList();
        object DownOf(IEnumerable<SiteState> list) => list.Select(s => new { host = s.Host, status = s.Status, error = s.Error }).ToList();

        var items = new List<(int Rank, long Last, string Name, object Item)>();
        foreach (var r in repos)
        {
            var mine = down.Where(s => string.Equals(s.Repo, r.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (Why(r, mine.Count > 0) is not { } why) continue;
            items.Add((Rank[why], r.Last ?? 0, r.Name, new
            {
                name = r.Name,
                why,
                dirty = r.Dirty,
                ahead = r.Ahead,
                upstream = r.Upstream,
                last = r.Last,
                today = IsToday(r.Last),
                down = mine.Count > 0 ? DownOf(mine) : null,
            }));
        }
        // down sites without a repository here: one item per named repository, otherwise per host
        foreach (var g in down.Where(s => !repos.Any(r => string.Equals(s.Repo, r.Name, StringComparison.OrdinalIgnoreCase)))
                     .GroupBy(s => s.Repo ?? s.Host, StringComparer.OrdinalIgnoreCase))
            items.Add((Rank["site"], 0, g.Key, new { name = g.Key, why = "site", site = true, down = DownOf(g) }));

        return new
        {
            at = repoAt == 0 ? (long?)null : repoAt,
            sitesAt = siteAt == 0 ? (long?)null : siteAt,
            scanning,
            git = !gitMissing,
            repos = repos.Count,
            dirty = repos.Count(r => r.Dirty > 0),
            unpushed = repos.Count(r => r.Ahead > 0),
            noRemote = repos.Count(r => r.Upstream == "noremote"),
            sites = sites.Select(s => new { host = s.Host, up = s.Up, status = s.Status, ms = s.Ms, repo = s.Repo, error = s.Error }).ToList(),
            items = items.OrderBy(x => x.Rank).ThenByDescending(x => x.Last).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Item).ToList(),
            today = repos.Where(r => IsToday(r.Last)).OrderByDescending(r => r.Last).Select(r => r.Name).ToList(),
        };
    }

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
