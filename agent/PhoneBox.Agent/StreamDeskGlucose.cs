using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// StreamDESK: the glucose widget ("glucose"). It reads a CGM value from Home Assistant, normally from the official
/// Dexcom integration (sensor.&lt;name&gt;_glucose_value and sensor.&lt;name&gt;_glucose_trend), plus the last hours
/// of its history for the curve. Home Assistant does the Dexcom login; StreamDESK never sees the Dexcom password.
/// Only widgets of type "glucose" on enabled pages may read: a widget's "entity" option, or with none set, the first
/// "*_glucose_value" sensor Home Assistant has. Values go to the phone in mg/dL, with the unit Home Assistant shows.
/// </summary>
public sealed class StreamDeskGlucose(ConfigStore config, ILogger<StreamDeskGlucose> log)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string _key = "";
    private DateTime _stateAt = DateTime.MinValue, _historyAt = DateTime.MinValue;
    private Reading? _reading;
    private List<long[]> _history = [];
    private string? _error;

    public const double MmolFactor = 18.016;
    private const int MaxHours = 24;

    internal sealed record Reading(string Entity, string Name, string? Unit, double? MgDl, string? Trend, string? TrendEntity, long At);

    public static void Map(WebApplication app) =>
        app.MapGet("/api/glucose", async (string? entity, int? hours, StreamDeskGlucose g, CancellationToken ct) =>
            Results.Json(await g.ReadAsync(entity, hours, ct)));

    /// <summary>The phone may read it over USB and Wi-Fi, like the Home Assistant states (Lan.AllowedOverLan).</summary>
    public static bool PhonePath(PathString path) => path == "/api/glucose";

    private static IEnumerable<WidgetConfig> Widgets(AgentConfig cfg) => cfg.Widgets(enabledPagesOnly: true).Where(w => w.Type == "glucose");

    public async Task<object> ReadAsync(string? entity, int? hours, CancellationToken ct = default)
    {
        var cfg = config.Get();
        var widgets = Widgets(cfg).ToList();
        if (widgets.Count == 0) return new { configured = false, error = "No glucose widget on an enabled page" };
        var ha = cfg.HomeAssistant;
        if (string.IsNullOrWhiteSpace(ha.Url) || string.IsNullOrWhiteSpace(ha.Token))
            return new { configured = false, error = "Set up Home Assistant in Settings › General" };

        // the entity must be one a widget names; "" (or a widget without one) means: find the Dexcom sensor
        var named = widgets.Select(w => (w.Str("entity") ?? "").Trim()).Where(e => e.Contains('.')).ToHashSet();
        var auto = widgets.Any(w => !(w.Str("entity") ?? "").Trim().Contains('.'));
        var want = (entity ?? "").Trim();
        if (want.Length > 0 && !named.Contains(want)) want = "";
        if (want.Length == 0 && !auto) want = named.First();
        var span = Math.Clamp(hours ?? widgets.Select(w => w.Int("hours") ?? 3).Max(), 1, MaxHours);

        var server = $"{ha.Url!.TrimEnd('/')}\n{ha.Token}";
        var key = $"{server}\n{want}\n{span}";
        await _lock.WaitAsync(ct);
        try
        {
            if (_key != key) { _reading = null; _history = []; _stateAt = _historyAt = DateTime.MinValue; _key = key; }
            if (DateTime.UtcNow - _stateAt > TimeSpan.FromSeconds(20))
            {
                try
                {
                    _reading = await ReadStateAsync(ha, want, ct);
                    _error = _reading == null ? (want.Length == 0 ? "No Dexcom sensor in Home Assistant yet" : "Home Assistant does not know this entity") : null;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _error = ex is TaskCanceledException ? "Home Assistant did not answer" : ex.Message;
                    log.LogDebug("glucose: {Msg}", _error);
                }
                _stateAt = DateTime.UtcNow;
            }
            if (_reading != null && DateTime.UtcNow - _historyAt > TimeSpan.FromSeconds(60))
            {
                try { _history = await ReadHistoryAsync(ha, _reading.Entity, _reading.Unit, span, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    log.LogDebug("glucose history: {Msg}", ex.Message);
                }
                _historyAt = DateTime.UtcNow;
            }
            var r = _reading;
            return new
            {
                configured = true,
                error = _error,
                entity = r?.Entity,
                name = r?.Name,
                unit = r?.Unit,
                mgdl = r?.MgDl,
                trend = r?.Trend,
                at = r?.At ?? 0,
                hours = span,
                history = r == null ? new List<long[]>() : _history,
            };
        }
        finally { _lock.Release(); }
    }

    private static HttpRequestMessage Request(HomeAssistantConfig ha, string path)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, ha.Url!.TrimEnd('/') + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ha.Token);
        return req;
    }

    private static async Task<JsonDocument> GetAsync(HomeAssistantConfig ha, string path, CancellationToken ct)
    {
        using var req = Request(ha, path);
        using var res = await Http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"Home Assistant answered {(int)res.StatusCode} {res.ReasonPhrase}");
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
    }

    private static async Task<Reading?> ReadStateAsync(HomeAssistantConfig ha, string entity, CancellationToken ct)
    {
        using var doc = await GetAsync(ha, "/api/states", ct);
        return Pick(doc.RootElement, entity);
    }

    // the Dexcom integration names its entities in Home Assistant's language: "_glucose_value" in English,
    // "_glukosewert" in German; and a renamed device gets new ids. So the search also takes any sensor in mg/dL or mmol/L.
    private static readonly string[] ValueSuffixes = ["_glucose_value", "_glukosewert"];

    private static string? UnitOf(JsonElement e) =>
        e.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("unit_of_measurement", out var u)
            && u.ValueKind == JsonValueKind.String ? u.GetString() : null;

    private static bool GlucoseUnit(string? unit) => unit != null
        && (unit.Equals("mg/dL", StringComparison.OrdinalIgnoreCase) || unit.Contains("mmol", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The glucose reading in a Home Assistant /api/states answer: <paramref name="entity"/>, or with "" the Dexcom sensor
    /// (an id ending in "_glucose_value" / "_glukosewert" first, else the first sensor in mg/dL or mmol/L). Its trend comes
    /// from the sensor beside it whose state is a trend word ("steady", "rising_slightly", …), the one sharing the longest id prefix.
    /// </summary>
    internal static Reading? Pick(JsonElement states, string entity)
    {
        if (states.ValueKind != JsonValueKind.Array) return null;
        var byId = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var e in states.EnumerateArray())
            if (e.TryGetProperty("entity_id", out var id) && id.GetString() is { } s) byId[s] = e;
        var sensors = byId.Keys.Where(k => k.StartsWith("sensor.", StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        var chosen = entity.Length > 0 ? entity
            : sensors.FirstOrDefault(k => ValueSuffixes.Any(x => k.EndsWith(x, StringComparison.Ordinal)))
              ?? sensors.FirstOrDefault(k => GlucoseUnit(UnitOf(byId[k])));
        if (chosen == null || !byId.TryGetValue(chosen, out var st)) return null;
        var attrs = st.TryGetProperty("attributes", out var a) ? a : default;
        string? A(string n) => attrs.ValueKind == JsonValueKind.Object && attrs.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var unit = A("unit_of_measurement");
        var mgdl = ToMgDl(st.TryGetProperty("state", out var sv) ? sv.GetString() : null, unit);
        // Home Assistant keeps last_changed when Dexcom repeats a value; last_reported (2024.3+) moves with every reading
        long at = 0;
        foreach (var f in new[] { "last_reported", "last_updated", "last_changed" })
            if (st.TryGetProperty(f, out var t) && t.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(t.GetString(), CultureInfo.InvariantCulture, out var dt))
            { at = Math.Max(at, dt.ToUnixTimeMilliseconds()); }
        string? trendEntity = null, trend = null;
        var device = chosen.Contains('_') ? chosen[..chosen.LastIndexOf('_')] : chosen;
        trendEntity = sensors.Where(k => k != chosen && k.StartsWith(device, StringComparison.Ordinal) && k.Contains("trend", StringComparison.Ordinal)
                && byId[k].TryGetProperty("state", out var ts) && Trend(ts.GetString()) != null)
            .OrderByDescending(k => CommonPrefix(k, chosen)).FirstOrDefault();
        if (trendEntity != null) trend = Trend(byId[trendEntity].GetProperty("state").GetString());
        else trend = Trend(A("trend") ?? A("trend_description") ?? A("direction"));
        return new Reading(chosen, A("friendly_name") ?? chosen, unit, mgdl, trend, trendEntity, at);
    }

    private static int CommonPrefix(string a, string b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && a[n] == b[n]) n++;
        return n;
    }

    /// <summary>A Home Assistant state in mg/dL: a number, converted from mmol/L when that is the unit.</summary>
    internal static double? ToMgDl(string? state, string? unit)
    {
        if (!double.TryParse(state, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v <= 0 || double.IsNaN(v)) return null;
        var mmol = unit != null && unit.Contains("mmol", StringComparison.OrdinalIgnoreCase);
        return mmol ? Math.Round(v * MmolFactor) : Math.Round(v);
    }

    /// <summary>
    /// The trend as one of up2, up, up1, flat, down1, down, down2 (or null): from Home Assistant's Dexcom trend sensor
    /// ("rising_quickly", "rising quickly", …) or a Nightscout direction ("DoubleUp", "FortyFiveDown", …).
    /// </summary>
    internal static string? Trend(string? raw)
    {
        var s = (raw ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');
        return s switch
        {
            "rising_quickly" or "doubleup" or "double_up" => "up2",
            "rising" or "singleup" or "single_up" => "up",
            "rising_slightly" or "fortyfiveup" or "forty_five_up" => "up1",
            "steady" or "flat" => "flat",
            "falling_slightly" or "fortyfivedown" or "forty_five_down" => "down1",
            "falling" or "singledown" or "single_down" => "down",
            "falling_quickly" or "doubledown" or "double_down" => "down2",
            _ => null,
        };
    }

    private static async Task<List<long[]>> ReadHistoryAsync(HomeAssistantConfig ha, string entity, string? unit, int hours, CancellationToken ct)
    {
        var start = DateTimeOffset.UtcNow.AddHours(-hours).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        using var doc = await GetAsync(ha, $"/api/history/period/{Uri.EscapeDataString(start)}?filter_entity_id={Uri.EscapeDataString(entity)}&minimal_response&no_attributes", ct);
        return History(doc.RootElement, unit);
    }

    /// <summary>[time in ms, mg/dL] pairs from a Home Assistant history answer, oldest first, numbers only.</summary>
    internal static List<long[]> History(JsonElement root, string? unit)
    {
        var list = new List<long[]>();
        if (root.ValueKind != JsonValueKind.Array) return list;
        foreach (var series in root.EnumerateArray())
        {
            if (series.ValueKind != JsonValueKind.Array) continue;
            foreach (var p in series.EnumerateArray())
            {
                var v = ToMgDl(p.TryGetProperty("state", out var s) ? s.GetString() : null, unit);
                if (v == null) continue;
                if (!p.TryGetProperty("last_changed", out var t) && !p.TryGetProperty("last_updated", out t)) continue;
                if (t.ValueKind != JsonValueKind.String || !DateTimeOffset.TryParse(t.GetString(), CultureInfo.InvariantCulture, out var dt)) continue;
                list.Add([dt.ToUnixTimeMilliseconds(), (long)v.Value]);
            }
            break; // one entity asked, one series
        }
        list.Sort((a, b) => a[0].CompareTo(b[0]));
        return list.Count > 2000 ? list.Skip(list.Count - 2000).ToList() : list;
    }
}
