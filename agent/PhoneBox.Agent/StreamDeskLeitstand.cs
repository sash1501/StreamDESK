using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// StreamDESK: the agent control tower (Agenten-Leitstand). Remembers per Claude Code session what it did last, from
/// the hooks the agent already receives (PostToolUse, UserPromptSubmit and Stop post to
/// <see cref="ClaudeHook.ContinuedEndpoint"/>), and hands the "leitstand" panel widget one small record per running
/// session: the project (worked out from the folder here, so no path leaves this computer), the last tool with a short
/// human target ("main.js", "dotnet build", the search pattern), and when the last prompt and the last stop came.
/// The data rides along every "work" frame (<see cref="WorkFeed"/>) and is also served at /api/work/leitstand, which
/// sits under /api/work and so is gated exactly like it (local: the settings page only; phone: USB key or Wi-Fi key).
/// Only sessions the session monitor shows are reported, so the panel never learns more than the sessions widget.
/// </summary>
public static class StreamDeskLeitstand
{
    /// <summary>What a session did last. Tool and Target are null after a new prompt until the next tool ran.</summary>
    internal sealed record Activity(string? Tool, string? Target, long At, long? PromptAt, long? StopAt, string? Cwd);

    private static readonly ConcurrentDictionary<string, Activity> BySession = new();
    private const int MaxTarget = 60;
    private const long ForgetAfterMs = 24 * 3600_000L;

    // sessionId -> cwd from ~/.claude/sessions/*.json, for sessions that have sent no hook yet (or since an agent restart)
    private static Dictionary<string, string> _cwdFromFiles = new();
    private static long _cwdReadAt;
    private static readonly object CwdLock = new();

    public static void Map(WebApplication app)
    {
        // under /api/work on purpose: the phone may reach /api/work/* over USB and Wi-Fi (Lan.AllowedOverLan), and the
        // local port lets only the settings page itself in (RequestGate), the same rules as /api/work
        app.MapGet("/api/work/leitstand", (SessionMonitor sessions) => Results.Json(Snapshot(sessions.Snapshot())));
    }

    /// <summary>Called by the continued hook (PostToolUse, UserPromptSubmit, Stop). Never throws.</summary>
    public static void Record(JsonElement input, long? nowMs = null)
    {
        try
        {
            if (input.ValueKind != JsonValueKind.Object) return;
            var session = Str(input, "session_id");
            if (string.IsNullOrEmpty(session) || session.Length > 200) return;
            var now = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var cwd = Str(input, "cwd");
            var ev = Str(input, "hook_event_name");
            BySession.AddOrUpdate(session,
                _ => Apply(new Activity(null, null, now, null, null, cwd), ev, input, now, cwd),
                (_, old) => Apply(old, ev, input, now, cwd));
            if (BySession.Count > 200) Prune(now);
        }
        catch (Exception) { /* a malformed hook body must never break the hook */ }
    }

    private static Activity Apply(Activity a, string? ev, JsonElement input, long now, string? cwd)
    {
        if (!string.IsNullOrEmpty(cwd)) a = a with { Cwd = cwd };
        switch (ev)
        {
            case "PostToolUse":
                var tool = Str(input, "tool_name") ?? "";
                var ti = input.TryGetProperty("tool_input", out var t) && t.ValueKind == JsonValueKind.Object ? t : default;
                return a with { Tool = Clip(tool, 80), Target = Summarize(tool, ti), At = now };
            case "UserPromptSubmit":
                return a with { Tool = null, Target = null, At = now, PromptAt = now, StopAt = null };
            case "Stop":
                return a with { StopAt = now };
            default:
                return a;
        }
    }

    private static void Prune(long now)
    {
        foreach (var (k, v) in BySession)
            if (now - Math.Max(v.At, v.StopAt ?? 0) > ForgetAfterMs) BySession.TryRemove(k, out _);
    }

    /// <summary>
    /// One entry per Claude Code session the monitor shows, keyed by its id ("claude:&lt;session id&gt;"): the project and,
    /// once a hook came, the last activity. Times are this computer's epoch ms (the panel compares them with agentClock).
    /// </summary>
    public static Dictionary<string, object> Snapshot(IReadOnlyList<AgentSession> sessions, string? homeDir = null)
    {
        var result = new Dictionary<string, object>();
        Dictionary<string, string>? files = null;
        foreach (var s in sessions)
        {
            if (s.Tool != "claude" || !s.Id.StartsWith("claude:", StringComparison.Ordinal)) continue;
            var id = s.Id["claude:".Length..];
            BySession.TryGetValue(id, out var a);
            // the folder the session was started in (its status file) first: a hook's cwd follows a "cd" in the session
            (files ??= CwdFromFiles(homeDir)).TryGetValue(id, out var cwd);
            if (string.IsNullOrEmpty(cwd)) cwd = a?.Cwd;
            var project = string.IsNullOrEmpty(cwd) ? s.Project : ProjectName(cwd, homeDir);
            result[s.Id] = new
            {
                project,
                tool = a?.Tool,
                target = a?.Target,
                at = a?.At,
                promptAt = a?.PromptAt,
                stopAt = a?.StopAt,
            };
        }
        return result;
    }

    /// <summary>
    /// The project a folder belongs to: the folder under ~/Programmierung (or ~/Projects, ~/Developer, ~/src, ~/code),
    /// with a Claude Code worktree (<c>.claude/worktrees/&lt;name&gt;</c>) counted as its main project; otherwise the
    /// folder in front of such a worktree, otherwise the folder's own name.
    /// </summary>
    internal static string ProjectName(string cwd, string? homeDir = null)
    {
        var p = cwd.Replace('\\', '/').TrimEnd('/');
        if (p.Length == 0) return "";
        // a worktree (Claude Code's own, or one under .worktrees) stands for the project it was cut from
        foreach (var marker in new[] { "/.claude/worktrees/", "/.worktrees/" })
        {
            var i = p.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (i > 0) { p = p[..i]; break; }
        }
        var home = (homeDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).Replace('\\', '/').TrimEnd('/');
        foreach (var root in new[] { "Programmierung", "Projects", "Projekte", "Developer", "src", "code", "dev" })
        {
            var prefix = home + "/" + root + "/";
            if (home.Length > 0 && p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var rest = p[prefix.Length..];
                var slash = rest.IndexOf('/');
                return slash < 0 ? rest : rest[..slash];
            }
        }
        var last = p.LastIndexOf('/');
        return last < 0 ? p : p[(last + 1)..];
    }

    /// <summary>
    /// A short, human target for what a tool did: the file name (never the path) for file tools, the first words of a
    /// command, the search pattern, the web host. Command words stop before anything that may carry a secret (options,
    /// assignments, quotes, long key-like words). At most 60 characters, one line; null when there is nothing to say.
    /// </summary>
    internal static string? Summarize(string tool, JsonElement ti)
    {
        if (ti.ValueKind != JsonValueKind.Object) return null;
        string? s = tool switch
        {
            "Edit" or "MultiEdit" or "Write" or "Read" => FileName(Str(ti, "file_path")),
            "NotebookEdit" or "NotebookRead" => FileName(Str(ti, "notebook_path")),
            "Bash" => CommandWords(Str(ti, "command")) ?? Str(ti, "description"),
            "Grep" or "Glob" => Str(ti, "pattern"),
            "WebFetch" => Host(Str(ti, "url")),
            "WebSearch" => Str(ti, "query"),
            "Task" or "Agent" => Str(ti, "description") ?? Str(ti, "subagent_type"),
            "Skill" => Str(ti, "skill") ?? Str(ti, "command"),
            "LS" => FileName(Str(ti, "path")),
            _ when tool.StartsWith("mcp__", StringComparison.Ordinal) => tool[5..].Replace("__", " › "),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(s) ? null : Clip(s, MaxTarget);
    }

    private static string? FileName(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var p = path.Replace('\\', '/').TrimEnd('/');
        var i = p.LastIndexOf('/');
        return i < 0 ? p : p[(i + 1)..];
    }

    private static string? Host(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Host.Length > 0 ? u.Host : null;

    private static readonly HashSet<string> Preludes = new(StringComparer.Ordinal) { "cd", "export", "source", ".", "set", "pushd", "popd", "true", "unset" };

    /// <summary>"cd x &amp;&amp; FOO=1 dotnet build y --nologo" → "dotnet build y". Up to three plain words of the first real command.</summary>
    internal static string? CommandWords(string? command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var firstLine = command.Replace("\r", "").Split('\n')[0];
        foreach (var segment in firstLine.Split(["&&", "||", ";", "|"], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var words = segment.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var i = 0;
            while (i < words.Length && IsAssignment(words[i])) i++; // FOO=bar cmd: the value may be a key
            if (i >= words.Length || Preludes.Contains(words[i])) continue;
            var kept = new List<string>();
            for (; i < words.Length && kept.Count < 3; i++)
            {
                var w = words[i];
                if (!PlainWord(w)) break;
                // a path is shortened to its last part: the folder layout says nothing on a tile
                if (w.Contains('/') && kept.Count > 0) w = FileName(w) ?? w;
                kept.Add(w);
            }
            if (kept.Count > 0) return string.Join(' ', kept);
        }
        return null;
    }

    private static bool IsAssignment(string w)
    {
        var eq = w.IndexOf('=');
        return eq > 0 && w[..eq].All(c => char.IsLetterOrDigit(c) || c == '_');
    }

    /// <summary>A word worth showing: no option, no assignment, no quotes or shell syntax, and nothing that looks like a key.</summary>
    private static bool PlainWord(string w)
    {
        if (w.Length == 0 || w.Length > 40 || w[0] == '-') return false;
        foreach (var c in w)
            if (!(char.IsLetterOrDigit(c) || c is '.' or '/' or '_' or '-' or ':' or '@' or '+' or '~')) return false;
        // a long run of letters and digits without dots or slashes is likely a token, a hash or a key
        if (w.Length >= 16 && !w.Contains('/') && !w.Contains('.') && w.Any(char.IsDigit) && w.Any(char.IsLetter)) return false;
        return true;
    }

    private static string Clip(string s, int max)
    {
        var sb = new StringBuilder(Math.Min(s.Length, max + 1));
        var space = false;
        foreach (var c in s)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c)) { space = sb.Length > 0; continue; }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(c);
            if (sb.Length > max) break;
        }
        return sb.Length > max ? sb.ToString(0, max - 1).TrimEnd() + "…" : sb.ToString();
    }

    private static Dictionary<string, string> CwdFromFiles(string? homeDir)
    {
        var now = Environment.TickCount64;
        lock (CwdLock)
        {
            if (homeDir is null && now - _cwdReadAt < 10_000 && _cwdReadAt != 0) return _cwdFromFiles;
            var map = new Dictionary<string, string>();
            try
            {
                var dir = Path.Combine(homeDir ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "sessions");
                if (Directory.Exists(dir))
                    foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
                    {
                        try
                        {
                            using var doc = JsonDocument.Parse(File.ReadAllText(file));
                            if (Str(doc.RootElement, "sessionId") is { Length: > 0 } id && Str(doc.RootElement, "cwd") is { Length: > 0 } cwd)
                                map[id] = cwd;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
                    }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (homeDir is null) { _cwdFromFiles = map; _cwdReadAt = now; }
            return map;
        }
    }

    /// <summary>For tests: forget everything.</summary>
    internal static void Reset() => BySession.Clear();

    private static string? Str(JsonElement e, string p) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
