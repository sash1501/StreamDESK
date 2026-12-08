using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PhoneBox.Agent;

/// <summary>
/// StreamDESK: a Minecraft server on the panel (widget "minecraft"). While such a widget is on an enabled page, the
/// agent asks the server every 20 seconds:
///  - the status ping every Java server answers without a password (online, players x/max, names, version, latency);
///  - optionally a squaremap web map ({MapUrl}/tiles/players.json: who is in which dimension, without a password);
///  - optionally RCON with the password (Settings › General › Minecraft): the full player list, TPS, MSPT, the time of day.
/// It keeps today's play time per player, the player count over the last 24 hours and the last joins and leaves, so
/// the panel can show "Ella is online" quietly. The password stays on this computer; the phone only gets the result.
/// </summary>
public sealed partial class StreamDeskMinecraft(ConfigStore config, ILogger<StreamDeskMinecraft> log) : BackgroundService
{
    public static readonly string[] WidgetTypes = ["minecraft", "minecraft-mini"];
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(20);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private readonly Lock _gate = new();
    private string _key = "";
    private Status? _status;
    private string? _error;
    private long _at;
    private Dictionary<string, Where> _where = new(StringComparer.OrdinalIgnoreCase);
    private Rcon? _rcon;
    private string? _rconError;
    private long _rconAt;
    private DateTime _mapRead = DateTime.MinValue, _rconRead = DateTime.MinValue;
    // today's play time and the moment each online player was first seen this session
    private DateOnly _day = DateOnly.FromDateTime(DateTime.Now);
    private readonly Dictionary<string, double> _minutes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _since = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string>? _seen; // null until the first answer: players already online then are no "join"
    private readonly List<long[]> _history = []; // [ms, players]
    private readonly List<Event> _events = [];
    private long _eventId;
    private long _lastPoll;

    public sealed record Status(bool Online, string Motd, string Version, int Players, int Max, List<string> Names, int LatencyMs);
    public sealed record Where(string Dim, int X, int Z, double? Health);
    public sealed record Rcon(double? Tps, double? Mspt, int? Daytime, List<string>? Names);
    public sealed record Event(long Id, string Name, string Kind, long At);

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/minecraft", (StreamDeskMinecraft m) => Results.Json(m.Read()));
        // Settings › General › Minecraft › Test (local only: not on the Wi-Fi allow-list)
        app.MapPost("/api/minecraft/test", async (MinecraftConfig body, CancellationToken ct) => Results.Json(new { result = await TestAsync(body, ct) }));
    }

    /// <summary>The phone may read it over USB and Wi-Fi (Lan.AllowedOverLan); /api/minecraft/test stays local.</summary>
    public static bool PhonePath(PathString path) => path == "/api/minecraft";

    private static bool Wanted(AgentConfig cfg) => cfg.Widgets(enabledPagesOnly: true).Any(w => WidgetTypes.Contains(w.Type));

    public object Read()
    {
        var cfg = config.Get();
        if (!Wanted(cfg)) return new { configured = false, error = "No Minecraft widget on an enabled page" };
        if (string.IsNullOrWhiteSpace(cfg.Minecraft.Host)) return new { configured = false, error = "Set up the Minecraft server in Settings › General" };
        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var s = _status;
            var names = s?.Names ?? [];
            return new
            {
                configured = true,
                error = _error,
                at = _at,
                online = s?.Online ?? false,
                motd = s?.Motd,
                version = s?.Version,
                players = s?.Players ?? 0,
                max = s?.Max ?? 0,
                latencyMs = s?.LatencyMs,
                list = names.Select(n => new
                {
                    name = n,
                    since = _since.TryGetValue(n, out var t) ? t : (long?)null,
                    today = Math.Round(_minutes.GetValueOrDefault(n)),
                    dim = _where.TryGetValue(n, out var w) ? w.Dim : null,
                    x = _where.TryGetValue(n, out var w2) ? w2.X : (int?)null,
                    z = _where.TryGetValue(n, out var w3) ? w3.Z : (int?)null,
                    health = _where.TryGetValue(n, out var w4) ? w4.Health : null,
                }).ToList(),
                // everyone who played today, also those gone again
                today = _minutes.Where(kv => kv.Value >= 0.5).OrderByDescending(kv => kv.Value).Select(kv => new { name = kv.Key, minutes = Math.Round(kv.Value) }).ToList(),
                rcon = _rcon is { } r ? new { tps = r.Tps, mspt = r.Mspt, daytime = r.Daytime, at = _rconAt } : null,
                rconError = _rconError,
                history = _history.Where(p => p[0] >= now - 24 * 3600_000L).ToList(),
                events = _events.ToList(),
            };
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try { await PollAsync(stop); }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) { log.LogDebug(ex, "minecraft poll"); }
            try { await Task.Delay(Every, stop); } catch (OperationCanceledException) { break; }
        }
    }

    private async Task PollAsync(CancellationToken ct)
    {
        var cfg = config.Get();
        var mc = cfg.Minecraft;
        if (!Wanted(cfg) || string.IsNullOrWhiteSpace(mc.Host)) { _lastPoll = 0; return; }
        var key = $"{mc.Host}:{mc.Port}";
        if (key != _key) Reset(key);

        Status? st = null;
        string? err = null;
        try { st = await PingAsync(mc.Host!, mc.Port, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { err = Describe(ex); }

        // the map: who is where (only while someone is online)
        Dictionary<string, Where>? where = null;
        if (st is { Players: > 0 } && !string.IsNullOrWhiteSpace(mc.MapUrl) && DateTime.UtcNow - _mapRead > TimeSpan.FromSeconds(19))
        {
            _mapRead = DateTime.UtcNow;
            try { where = ParseMap(await Http.GetStringAsync(mc.MapUrl!.TrimEnd('/') + "/tiles/players.json", ct)); }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { log.LogDebug("minecraft map: {Msg}", ex.Message); }
        }
        // RCON: every minute, or every poll while someone is online (the full player list)
        Rcon? rc = null;
        string? rcErr = null;
        var rconDue = st is { Online: true } && !string.IsNullOrEmpty(mc.RconPassword)
            && DateTime.UtcNow - _rconRead > (st.Players > 0 ? TimeSpan.FromSeconds(19) : TimeSpan.FromSeconds(59));
        if (rconDue)
        {
            _rconRead = DateTime.UtcNow;
            try { rc = await RconReadAsync(mc.Host!, mc.RconPort, mc.RconPassword!, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { rcErr = DescribeRcon(ex); }
        }

        lock (_gate)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (today != _day) { _day = today; _minutes.Clear(); }
            if (rconDue) { _rconError = rcErr; if (rc != null) { _rcon = rc; _rconAt = now; } }
            if (st != null && rc?.Names is { } full && st.Online) st = st with { Names = full, Players = full.Count };
            if (where != null) _where = where;
            if (st != null && st.Players > 0 && st.Names.Count == 0 && _where.Count > 0) st = st with { Names = [.. _where.Keys.Order(StringComparer.OrdinalIgnoreCase)] };
            var minutes = _lastPoll > 0 ? Math.Min(2.0, (now - _lastPoll) / 60_000.0) : 0;
            _lastPoll = now;
            if (st == null) { _error = err; if (_status != null) _status = _status with { Online = false, Players = 0, Names = [] }; }
            else { _error = null; _status = st; _at = now; }
            var names = _status?.Names ?? [];
            foreach (var n in names) _minutes[n] = _minutes.GetValueOrDefault(n) + minutes;
            Track(names, now, known: st != null || _status == null);
            Sample(now, _status?.Players ?? 0);
        }
    }

    private void Reset(string key)
    {
        lock (_gate)
        {
            _key = key; _status = null; _error = null; _at = 0; _rcon = null; _rconError = null; _where.Clear();
            _since.Clear(); _minutes.Clear(); _seen = null; _history.Clear(); _events.Clear(); _lastPoll = 0;
        }
    }

    /// <summary>Joins and leaves between two answers. The players online at the first answer are no joins.</summary>
    internal void Track(IReadOnlyCollection<string> names, long now, bool known = true)
    {
        var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        if (_seen == null)
        {
            _seen = set;
            foreach (var n in set) _since.TryAdd(n, now);
            return;
        }
        if (!known) return;
        foreach (var n in set.Where(n => !_seen.Contains(n)).Order(StringComparer.OrdinalIgnoreCase)) { _since[n] = now; Add(n, "join", now); }
        foreach (var n in _seen.Where(n => !set.Contains(n)).Order(StringComparer.OrdinalIgnoreCase)) { _since.Remove(n); Add(n, "leave", now); }
        _seen = set;
    }

    private void Add(string name, string kind, long at)
    {
        _events.Add(new Event(++_eventId, name, kind, at));
        if (_events.Count > 30) _events.RemoveRange(0, _events.Count - 30);
    }

    /// <summary>The player count over time: a point whenever it changes, and one every ten minutes.</summary>
    internal void Sample(long now, int players)
    {
        var last = _history.Count > 0 ? _history[^1] : null;
        if (last == null || last[1] != players || now - last[0] >= 600_000) _history.Add([now, players]);
        var cut = now - 24 * 3600_000L;
        var drop = _history.FindIndex(p => p[0] >= cut);
        if (drop > 1) _history.RemoveRange(0, drop - 1); // keep one point before the window for the line's start
    }

    internal IReadOnlyList<Event> Events => _events;
    internal IReadOnlyList<long[]> History => _history;

    // ---------------------------------------------------------------- status ping (Server List Ping, no password)
    public static async Task<Status> PingAsync(string host, int port, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        var sw = Stopwatch.StartNew();
        using var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(host, port, cts.Token);
        var latency = (int)sw.ElapsedMilliseconds;
        var s = tcp.GetStream();
        var hs = new List<byte>();
        hs.AddRange(VarInt(0)); // packet: handshake
        hs.AddRange(VarInt(-1)); // protocol: any (status only)
        var h = Encoding.UTF8.GetBytes(host);
        hs.AddRange(VarInt(h.Length)); hs.AddRange(h);
        hs.Add((byte)(port >> 8)); hs.Add((byte)port);
        hs.AddRange(VarInt(1)); // next: status
        var msg = new List<byte>();
        msg.AddRange(VarInt(hs.Count)); msg.AddRange(hs);
        msg.AddRange(VarInt(1)); msg.Add(0); // status request
        await s.WriteAsync(msg.ToArray(), cts.Token);
        await ReadVarIntAsync(s, cts.Token); // packet length
        if (await ReadVarIntAsync(s, cts.Token) != 0) throw new InvalidDataException("not a status answer");
        var len = await ReadVarIntAsync(s, cts.Token);
        if (len <= 0 || len > 1 << 20) throw new InvalidDataException("status too large");
        var buf = new byte[len];
        await s.ReadExactlyAsync(buf, cts.Token);
        return ParseStatus(Encoding.UTF8.GetString(buf), latency);
    }

    internal static Status ParseStatus(string json, int latency)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        int players = 0, max = 0;
        var names = new List<string>();
        if (r.TryGetProperty("players", out var p) && p.ValueKind == JsonValueKind.Object)
        {
            if (p.TryGetProperty("online", out var o) && o.TryGetInt32(out var oi)) players = oi;
            if (p.TryGetProperty("max", out var m) && m.TryGetInt32(out var mi)) max = mi;
            if (p.TryGetProperty("sample", out var sa) && sa.ValueKind == JsonValueKind.Array)
                foreach (var e in sa.EnumerateArray())
                    if (e.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } nm
                        // a server that hides its players sends one placeholder "Anonymous Player" with the zero id
                        && !(e.TryGetProperty("id", out var id) && id.GetString() == "00000000-0000-0000-0000-000000000000"))
                        names.Add(Plain(nm));
        }
        var version = r.TryGetProperty("version", out var v) && v.TryGetProperty("name", out var vn) ? Plain(vn.GetString() ?? "") : "";
        var motd = r.TryGetProperty("description", out var d) ? Plain(Text(d)).Trim() : "";
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return new Status(true, motd, version, players, max, names, latency);
    }

    /// <summary>A chat component (string, {text, extra}, or an array) as plain text.</summary>
    private static string Text(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString() ?? "",
        JsonValueKind.Array => string.Concat(e.EnumerateArray().Select(Text)),
        JsonValueKind.Object => (e.TryGetProperty("text", out var t) ? Text(t) : "") + (e.TryGetProperty("extra", out var x) ? Text(x) : ""),
        _ => "",
    };

    /// <summary>Removes Minecraft's colour codes (§a, §l…).</summary>
    internal static string Plain(string s) => ColourCode().Replace(s, "");
    [GeneratedRegex("§[0-9a-fk-orx]", RegexOptions.IgnoreCase)] private static partial Regex ColourCode();

    private static IEnumerable<byte> VarInt(int value)
    {
        var v = (uint)value;
        do
        {
            var b = (byte)(v & 0x7F);
            v >>= 7;
            if (v != 0) b |= 0x80;
            yield return b;
        } while (v != 0);
    }

    private static async Task<int> ReadVarIntAsync(Stream s, CancellationToken ct)
    {
        int value = 0;
        var one = new byte[1];
        for (var i = 0; i < 5; i++)
        {
            await s.ReadExactlyAsync(one, ct);
            value |= (one[0] & 0x7F) << (7 * i);
            if ((one[0] & 0x80) == 0) return value;
        }
        throw new InvalidDataException("bad varint");
    }

    // ---------------------------------------------------------------- squaremap (who is where)
    internal static Dictionary<string, Where> ParseMap(string json)
    {
        var res = new Dictionary<string, Where>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("players", out var ps) || ps.ValueKind != JsonValueKind.Array) return res;
        foreach (var p in ps.EnumerateArray())
        {
            if (!p.TryGetProperty("name", out var n) || n.GetString() is not { Length: > 0 } name) continue;
            var world = p.TryGetProperty("world", out var w) ? w.GetString() ?? "" : "";
            var dim = world.Contains("nether", StringComparison.OrdinalIgnoreCase) ? "nether"
                : world.Contains("end", StringComparison.OrdinalIgnoreCase) ? "end" : "overworld";
            int Num(string k) => p.TryGetProperty(k, out var x) && x.TryGetDouble(out var d) ? (int)Math.Round(d) : 0;
            double? health = p.TryGetProperty("health", out var hp) && hp.TryGetDouble(out var hv) ? hv : null;
            res[Plain(name)] = new Where(dim, Num("x"), Num("z"), health);
        }
        return res;
    }

    // ---------------------------------------------------------------- RCON (password: the full list, TPS, MSPT, time)
    public static async Task<Rcon> RconReadAsync(string host, int port, string password, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(6));
        using var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync(host, port, cts.Token);
        var s = tcp.GetStream();
        await RconSendAsync(s, 1, 3, password, cts.Token);
        // the server may send an empty answer before the auth result
        for (var i = 0; ; i++)
        {
            var (id, type, _) = await RconReceiveAsync(s, cts.Token);
            if (id == -1) throw new UnauthorizedAccessException("RCON refused the password");
            if (type == 2) break;
            if (i > 2) throw new InvalidDataException("no RCON auth answer");
        }
        async Task<string> Cmd(int id, string c)
        {
            await RconSendAsync(s, id, 2, c, cts.Token);
            var (_, _, body) = await RconReceiveAsync(s, cts.Token);
            return Plain(body);
        }
        var list = await Cmd(2, "list");
        string tps = "", mspt = "";
        try { tps = await Cmd(3, "tps"); mspt = await Cmd(4, "mspt"); } catch (Exception ex) when (ex is not OperationCanceledException) { /* not Paper */ }
        // up to 1.21: "time query daytime"; from 26.x the day is a timeline ("time query day" answers its tick)
        var time = await Cmd(5, "time query daytime");
        if (ParseDaytime(time) == null) time = await Cmd(6, "time query day");
        return new Rcon(ParseTps(tps), ParseMspt(mspt), ParseDaytime(time), ParseList(list));
    }

    private static async Task RconSendAsync(Stream s, int id, int type, string body, CancellationToken ct)
    {
        var b = Encoding.UTF8.GetBytes(body);
        var buf = new byte[4 + 4 + 4 + b.Length + 2];
        BinaryPrimitives.WriteInt32LittleEndian(buf, 4 + 4 + b.Length + 2);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(4), id);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(8), type);
        b.CopyTo(buf, 12);
        await s.WriteAsync(buf, ct);
    }

    private static async Task<(int id, int type, string body)> RconReceiveAsync(Stream s, CancellationToken ct)
    {
        var head = new byte[4];
        await s.ReadExactlyAsync(head, ct);
        var len = BinaryPrimitives.ReadInt32LittleEndian(head);
        if (len < 10 || len > 1 << 16) throw new InvalidDataException("bad RCON packet");
        var buf = new byte[len];
        await s.ReadExactlyAsync(buf, ct);
        var id = BinaryPrimitives.ReadInt32LittleEndian(buf);
        var type = BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(4));
        return (id, type, Encoding.UTF8.GetString(buf, 8, len - 10));
    }

    private static readonly Regex Number = new(@"\d+(?:[.,]\d+)?", RegexOptions.Compiled);
    private static double? Num(string s) => double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>Paper: "TPS from last 1m, 5m, 15m: 20.0, 20.0, 20.0" → the last minute's.</summary>
    internal static double? ParseTps(string text)
    {
        var i = text.IndexOf(':');
        if (i < 0) return null;
        var m = Number.Match(text, i);
        return m.Success ? Num(m.Value) : null;
    }

    /// <summary>Paper: "Server tick times (avg/min/max) from last 5s, 10s, 1m: ◴ 5.2/3.1/8.9, …" → the last minute's average.</summary>
    internal static double? ParseMspt(string text)
    {
        var i = text.IndexOf(':');
        if (i < 0) return null;
        var nums = Number.Matches(text, i).Select(m => Num(m.Value)).Where(v => v != null).ToList();
        return nums.Count >= 7 ? nums[6] : nums.Count > 0 ? nums[0] : null;
    }

    /// <summary>"The time is 6000" (up to 1.21) or "Timeline minecraft:day is at 6000 tick(s)" (26.x) → 6000
    /// (0 = sunrise, 6000 = noon, 13000 = night, 18000 = midnight). Anything else (an error, the day count) → null.</summary>
    internal static int? ParseDaytime(string text)
    {
        var m = DaytimeAnswer().Match(text);
        return m.Success && long.TryParse(m.Groups[1].Value, out var t) ? (int)(t % 24000) : null;
    }
    [GeneratedRegex(@"(?:The time is|minecraft:day is at)\s+(\d+)", RegexOptions.IgnoreCase)] private static partial Regex DaytimeAnswer();

    /// <summary>"There are 2 of a max of 12 players online: Ella, Tilda" → [Ella, Tilda].</summary>
    internal static List<string>? ParseList(string text)
    {
        var i = text.IndexOf(':');
        if (!text.Contains("max", StringComparison.OrdinalIgnoreCase) || i < 0) return null;
        return [.. text[(i + 1)..].Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(n => n.Split(' ').Last()) // "[AFK] Ella" or a rank prefix: the name is the last word
            .Where(n => n.Length > 0).Order(StringComparer.OrdinalIgnoreCase)];
    }

    // ---------------------------------------------------------------- texts
    private static string Describe(Exception ex) => ex switch
    {
        OperationCanceledException => "The server did not answer",
        SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "The server is not running",
        SocketException { SocketErrorCode: SocketError.HostNotFound } => "Unknown server address",
        SocketException => "The server cannot be reached",
        _ => "The server sent no usable answer",
    };

    private static string DescribeRcon(Exception ex) => ex switch
    {
        UnauthorizedAccessException => "RCON refused the password",
        OperationCanceledException => "RCON did not answer",
        SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "RCON is not reachable on this port",
        SocketException => "RCON cannot be reached",
        _ => "RCON sent no usable answer",
    };

    public static async Task<string> TestAsync(MinecraftConfig body, CancellationToken ct = default)
    {
        var host = body.Host?.Trim();
        if (string.IsNullOrEmpty(host)) return "Enter the address";
        var port = body.Port is > 0 and < 65536 ? body.Port : 25565;
        Status st;
        try { st = await PingAsync(host, port, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { return Describe(ex); }
        var res = $"OK ({st.Players}/{st.Max}, {st.Version})";
        if (!string.IsNullOrWhiteSpace(body.MapUrl))
        {
            try { ParseMap(await Http.GetStringAsync(body.MapUrl.Trim().TrimEnd('/') + "/tiles/players.json", ct)); res += ", map OK"; }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { res += ", map not reachable"; }
        }
        if (!string.IsNullOrEmpty(body.RconPassword))
        {
            try
            {
                var r = await RconReadAsync(host, body.RconPort is > 0 and < 65536 ? body.RconPort : 25575, body.RconPassword, ct);
                res += r.Tps is { } t ? $", RCON OK (TPS {t:0.0})" : ", RCON OK";
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { res += ", " + DescribeRcon(ex); }
        }
        return res;
    }
}
