using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

/// <summary>StreamDESK DESK-Radar: Git status parsing, the site list, the order of the items and what reaches the phone.</summary>
public sealed class StreamDeskRadarTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static JsonElement Json(object o) => JsonDocument.Parse(JsonSerializer.Serialize(o, Web)).RootElement.Clone();

    [Fact]
    public void StatusCountsFilesAndReadsTheUpstream()
    {
        var s = StreamDeskRadar.ParseStatus("""
            # branch.oid 1234abcd
            # branch.head main
            # branch.upstream origin/main
            # branch.ab +3 -1
            1 .M N... 100644 100644 100644 aaa bbb src/a.cs
            2 R. N... 100644 100644 100644 aaa bbb R100 new.cs	old.cs
            ? notes.txt
            """);
        Assert.Equal(3, s.Dirty);
        Assert.True(s.HasUpstream);
        Assert.Equal(3, s.Ahead);
        Assert.False(s.Initial);
        Assert.False(s.Detached);
    }

    [Fact]
    public void StatusWithoutUpstreamOrWithAGoneOne()
    {
        var none = StreamDeskRadar.ParseStatus("# branch.oid abc\n# branch.head feature\n");
        Assert.False(none.HasUpstream);
        Assert.Null(none.Ahead);
        Assert.Equal(0, none.Dirty);

        var gone = StreamDeskRadar.ParseStatus("# branch.oid abc\n# branch.head main\n# branch.upstream origin/old\n");
        Assert.True(gone.HasUpstream);
        Assert.Null(gone.Ahead);

        var fresh = StreamDeskRadar.ParseStatus("# branch.oid (initial)\r\n# branch.head main\r\n? a\r\n");
        Assert.True(fresh.Initial);
        Assert.Equal(1, fresh.Dirty);

        Assert.True(StreamDeskRadar.ParseStatus("# branch.oid abc\n# branch.head (detached)\n").Detached);
    }

    [Fact]
    public void SitesAreParsedFromTheOptionLines()
    {
        var sites = StreamDeskRadar.ParseSites([
            "team.pritschervorne.de/api/health TeamMasterDESK",
            "  https://Planets.Sash1501.de   HDMI Planets ",
            "# a comment",
            "",
            "wordle.sash1501.de",
            "wordle.sash1501.de", // repeated
            "not a host",
            "localhost",
            "evil.example.com/<script>",
            "x.example.org /Users/me/Programmierung/Thing",
            null,
        ]);
        Assert.Equal(4, sites.Count);
        Assert.Equal(new StreamDeskRadar.Site("team.pritschervorne.de", "/api/health", "TeamMasterDESK"), sites[0]);
        Assert.Equal(new StreamDeskRadar.Site("planets.sash1501.de", "/", "HDMI Planets"), sites[1]);
        Assert.Equal(new StreamDeskRadar.Site("wordle.sash1501.de", "/", null), sites[2]);
        Assert.Equal("Thing", sites[3].Repo); // a name, never a path
    }

    [Fact]
    public void TheDefaultsAreIngressDesksSitesAndMatchTheCatalog()
    {
        var sites = StreamDeskRadar.ParseSites(StreamDeskRadar.DefaultSites);
        Assert.Equal(StreamDeskRadar.DefaultSites.Length, sites.Count);
        Assert.Contains(sites, s => s.Host == "tactic.pritschervorne.de" && s.Path == "/healthz" && s.Repo == "TacticBoardDESK");

        // the widget catalog shows the same defaults in the editor
        using var doc = JsonDocument.Parse(Catalog.WidgetsJson);
        var radar = doc.RootElement.EnumerateArray().Single(w => w.GetProperty("type").GetString() == StreamDeskRadar.WidgetType);
        var opt = radar.GetProperty("options").EnumerateArray().Single(o => o.GetProperty("key").GetString() == "sites");
        Assert.Equal(StreamDeskRadar.DefaultSites, opt.GetProperty("default").EnumerateArray().Select(x => x.GetString()).ToArray());
    }

    [Fact]
    public void SitesComeFromTheWidgetsOnEnabledPages()
    {
        var c = new AgentConfig();
        Assert.Equal(StreamDeskRadar.DefaultSites.Length, StreamDeskRadar.SitesFrom(c).Count); // no widget: the defaults

        var w = new WidgetConfig { Id = "r", Type = StreamDeskRadar.WidgetType };
        c.Pages.Add(new PageConfig { Id = "p", Enabled = true, Widgets = [w] });
        Assert.Equal(StreamDeskRadar.DefaultSites.Length, StreamDeskRadar.SitesFrom(c).Count); // option not set

        w.Set("sites", new[] { "a.example.com", "b.example.com/up Repo" });
        Assert.Equal(["a.example.com", "b.example.com"], StreamDeskRadar.SitesFrom(c).Select(s => s.Host));

        w.Set("sites", Array.Empty<string>());
        Assert.Empty(StreamDeskRadar.SitesFrom(c)); // emptied on purpose: no sites
    }

    private const long Day = 86_400_000;
    // 2026-12-06 12:00 UTC
    private static readonly long Now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    [Fact]
    public void ItemsAreOrderedByUrgencyThenNewestFirst()
    {
        var repos = new[]
        {
            new StreamDeskRadar.RepoState("Clean", 0, 0, null, Now - Day),
            new StreamDeskRadar.RepoState("DirtyOld", 2, 0, null, Now - 5 * Day),
            new StreamDeskRadar.RepoState("DirtyNew", 7, 0, null, Now - 3600_000),
            new StreamDeskRadar.RepoState("Ahead", 1, 2, null, Now - 2 * Day),
            new StreamDeskRadar.RepoState("AheadNoUpstream", 0, 4, "none", Now - 3 * Day),
            new StreamDeskRadar.RepoState("Local", 0, null, "noremote", Now - 10 * Day),
            new StreamDeskRadar.RepoState("EmptyLocal", 0, null, "noremote", null),
            new StreamDeskRadar.RepoState("TacticBoardDESK", 0, 0, null, Now - 20 * Day),
            new StreamDeskRadar.RepoState("Broken", 0, null, null, null, Failed: true),
        };
        var sites = new[]
        {
            new StreamDeskRadar.SiteState("tactic.example.de", false, 502, 120, "TacticBoardDESK"),
            new StreamDeskRadar.SiteState("wordle.example.de", false, null, null, null, "timeout"),
            new StreamDeskRadar.SiteState("team.example.de", true, 200, 80, "TeamMasterDESK"),
        };
        var j = Json(StreamDeskRadar.Build(repos, sites, Now - 1000, Now - 2000, false, Now, TimeZoneInfo.Utc));
        var names = j.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString()!).ToArray();
        Assert.Equal(["TacticBoardDESK", "wordle.example.de", "Ahead", "AheadNoUpstream", "DirtyNew", "DirtyOld", "Broken", "Local"], names);

        var first = j.GetProperty("items")[0];
        Assert.Equal("site", first.GetProperty("why").GetString());
        Assert.Equal(502, first.GetProperty("down")[0].GetProperty("status").GetInt32());
        Assert.True(j.GetProperty("items")[1].GetProperty("site").GetBoolean());
        Assert.Equal("timeout", j.GetProperty("items")[1].GetProperty("down")[0].GetProperty("error").GetString());

        Assert.Equal(9, j.GetProperty("repos").GetInt32());
        Assert.Equal(3, j.GetProperty("dirty").GetInt32());
        Assert.Equal(2, j.GetProperty("unpushed").GetInt32());
        Assert.Equal(3, j.GetProperty("sites").GetArrayLength());
        Assert.Equal(["DirtyNew"], j.GetProperty("today").EnumerateArray().Select(x => x.GetString()!));
        Assert.True(j.GetProperty("items")[4].GetProperty("today").GetBoolean());
    }

    [Fact]
    public void NothingButNamesNumbersAndHostsReachesThePhone()
    {
        var repos = new[] { new StreamDeskRadar.RepoState("SteamDESK", 3, 1, null, Now) };
        var sites = new[] { new StreamDeskRadar.SiteState("team.example.de", true, 200, 80, "TeamMasterDESK") };
        var json = JsonSerializer.Serialize(StreamDeskRadar.Build(repos, sites, Now, Now, false, Now), Web);
        Assert.DoesNotContain("/", json);
        Assert.DoesNotContain("\\", json);
    }

    [Fact]
    public void BeforeTheFirstCheckThereIsNoTime()
    {
        var j = Json(StreamDeskRadar.Build([], [], 0, 0, true, Now));
        Assert.Equal(JsonValueKind.Null, j.GetProperty("at").ValueKind);
        Assert.Equal(JsonValueKind.Null, j.GetProperty("sitesAt").ValueKind);
        Assert.True(j.GetProperty("scanning").GetBoolean());
        Assert.Empty(j.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public void OnlyGitRepositoriesDirectlyUnderTheRootCount()
    {
        var root = Directory.CreateTempSubdirectory("radar-dirs").FullName;
        try
        {
            foreach (var d in new[] { "A/.git", "_archiv/.git", "_worktrees/.git", ".hidden/.git", "NoGit/src", "B" }) Directory.CreateDirectory(Path.Combine(root, d));
            File.WriteAllText(Path.Combine(root, "B", ".git"), "gitdir: elsewhere"); // a worktree or submodule checkout
            Assert.Equal(["A", "B"], StreamDeskRadar.RepoDirs(root).Select(Path.GetFileName));
            Assert.Empty(StreamDeskRadar.RepoDirs(Path.Combine(root, "missing")));
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Git(string dir, params string[] args)
    {
        var p = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-C", dir, "-c", "user.name=Test", "-c", "user.email=test@example.com", "-c", "commit.gpgsign=false", "-c", "core.hooksPath=/dev/null", "-c", "init.defaultBranch=main" })
            p.ArgumentList.Add(a);
        foreach (var a in args) p.ArgumentList.Add(a);
        using var proc = Process.Start(p)!;
        proc.StandardOutput.ReadToEnd();
        var err = proc.StandardError.ReadToEnd();
        proc.WaitForExit();
        Assert.True(proc.ExitCode == 0, $"git {string.Join(' ', args)}: {err}");
    }

    [Fact]
    public async Task ARealScanFindsChangesCommitsNotPushedAndMissingRemotes()
    {
        var git = ToolProcess.Find("git");
        if (git is null) return; // no Git on this machine: nothing to scan
        var root = Directory.CreateTempSubdirectory("radar-scan").FullName;
        try
        {
            var remote = Path.Combine(root, "_archiv", "remote.git"); // under _archiv, so the scan skips it
            Directory.CreateDirectory(remote);
            Git(remote, "init", "--bare", "-q");

            var pushed = Path.Combine(root, "Pushed");
            Directory.CreateDirectory(pushed);
            Git(pushed, "init", "-q");
            File.WriteAllText(Path.Combine(pushed, "a.txt"), "a");
            Git(pushed, "add", ".");
            Git(pushed, "commit", "-q", "--no-verify", "-m", "one");
            Git(pushed, "remote", "add", "origin", remote);
            Git(pushed, "push", "-q", "-u", "origin", "main");
            File.WriteAllText(Path.Combine(pushed, "a.txt"), "b");
            Git(pushed, "commit", "-q", "--no-verify", "-am", "two");
            File.WriteAllText(Path.Combine(pushed, "new.txt"), "n");

            var local = Path.Combine(root, "Local");
            Directory.CreateDirectory(local);
            Git(local, "init", "-q");
            File.WriteAllText(Path.Combine(local, "x.txt"), "x");
            Git(local, "add", ".");
            Git(local, "commit", "-q", "--no-verify", "-m", "x");

            var empty = Path.Combine(root, "Empty");
            Directory.CreateDirectory(empty);
            Git(empty, "init", "-q");

            var repos = await StreamDeskRadar.ScanAsync(git, root, CancellationToken.None);
            Assert.Equal(["Empty", "Local", "Pushed"], repos.Select(r => r.Name));
            var p = repos.Single(r => r.Name == "Pushed");
            Assert.Equal(1, p.Ahead);
            Assert.Equal(1, p.Dirty);
            Assert.Null(p.Upstream);
            Assert.NotNull(p.Last);
            Assert.False(p.Failed);
            var l = repos.Single(r => r.Name == "Local");
            Assert.Equal("noremote", l.Upstream);
            Assert.Equal(0, l.Dirty);
            var e = repos.Single(r => r.Name == "Empty");
            Assert.Null(e.Last);
            Assert.False(e.Failed);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>A one-shot HTTP server on loopback that answers every request with <paramref name="status"/>.</summary>
    private static (int Port, Task Done) Serve(string status)
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        var done = Task.Run(async () =>
        {
            try
            {
                using var c = await l.AcceptTcpClientAsync();
                var s = c.GetStream();
                var buf = new byte[4096];
                await s.ReadAtLeastAsync(buf, 1, throwOnEndOfStream: false);
                await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            }
            finally { l.Stop(); }
        });
        return (port, done);
    }

    [Theory]
    [InlineData("401 Unauthorized", 401, true)]
    [InlineData("302 Found", 302, true)]
    [InlineData("502 Bad Gateway", 502, false)]
    public async Task AProbeReadsTheStatus(string status, int code, bool up)
    {
        var (port, done) = Serve(status);
        using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });
        var r = await StreamDeskRadar.ProbeAsync(http, new StreamDeskRadar.Site("x.example.de", "/", "Repo"),
            new Uri($"http://127.0.0.1:{port}/"), TimeSpan.FromSeconds(5), CancellationToken.None);
        await done;
        Assert.Equal(up, r.Up);
        Assert.Equal(code, r.Status);
        Assert.NotNull(r.Ms);
        Assert.Equal("x.example.de", r.Host);
        Assert.Equal("Repo", r.Repo);
    }

    [Fact]
    public async Task ASiteThatDoesNotAnswerIsDown()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop(); // nobody listens there now
        using var http = new HttpClient();
        var r = await StreamDeskRadar.ProbeAsync(http, new StreamDeskRadar.Site("x.example.de", "/", null),
            new Uri($"http://127.0.0.1:{port}/"), TimeSpan.FromSeconds(3), CancellationToken.None);
        Assert.False(r.Up);
        Assert.Null(r.Status);
        Assert.NotNull(r.Error);
    }
}
