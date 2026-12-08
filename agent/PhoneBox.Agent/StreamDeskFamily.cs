using System.Net.Http.Headers;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>
/// StreamDESK: FamilyDESK on the panel (widgets "family" and "schultag"). The agent asks FamilyDESK's read-only endpoint
/// {Url}/api/panel with the panel token (Settings › General › FamilyDESK) at most once a minute, and only while a
/// widget that needs it is on an enabled page. The phone gets FamilyDESK's answer as it is (the family-wide view:
/// who finishes school when, shopping list, countdowns, holidays); the address and the token stay on this computer.
/// </summary>
public sealed class StreamDeskFamily(ConfigStore config, ILogger<StreamDeskFamily> log)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private string _key = "";
    private DateTime _readAt = DateTime.MinValue;
    private JsonElement? _data;
    private long _dataAt;
    private string? _error;

    public static readonly string[] WidgetTypes = ["family", "schultag"];

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/family", async (StreamDeskFamily f, CancellationToken ct) => Results.Json(await f.ReadAsync(ct)));
        // Settings › General › FamilyDESK › Test (local only: not on the Wi-Fi allow-list)
        app.MapPost("/api/family/test", async (FamilyDeskConfig body, CancellationToken ct) => Results.Json(new { result = await TestAsync(body, ct) }));
    }

    /// <summary>The phone may read it over USB and Wi-Fi (Lan.AllowedOverLan); /api/family/test stays local.</summary>
    public static bool PhonePath(PathString path) => path == "/api/family";

    public async Task<object> ReadAsync(CancellationToken ct = default)
    {
        var cfg = config.Get();
        if (!cfg.Widgets(enabledPagesOnly: true).Any(w => WidgetTypes.Contains(w.Type)))
            return new { configured = false, error = "No FamilyDESK widget on an enabled page" };
        var fd = cfg.FamilyDesk;
        if (string.IsNullOrWhiteSpace(fd.Url) || string.IsNullOrWhiteSpace(fd.Token))
            return new { configured = false, error = "Set up FamilyDESK in Settings › General" };
        var key = $"{fd.Url}\n{fd.Token}";
        await _lock.WaitAsync(ct);
        try
        {
            if (_key != key) { _data = null; _dataAt = 0; _readAt = DateTime.MinValue; _key = key; }
            if (DateTime.UtcNow - _readAt > TimeSpan.FromSeconds(60))
            {
                try
                {
                    _data = await GetPanelAsync(fd, ct);
                    _dataAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    _error = null;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _error = Describe(ex);
                    log.LogDebug("familydesk: {Msg}", _error);
                }
                _readAt = DateTime.UtcNow;
            }
            return new { configured = true, error = _error, at = _dataAt, data = _data };
        }
        finally { _lock.Release(); }
    }

    private static string Describe(Exception ex) => ex switch
    {
        TaskCanceledException => "FamilyDESK did not answer",
        HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized } => "FamilyDESK refused the token",
        HttpRequestException { StatusCode: System.Net.HttpStatusCode.ServiceUnavailable } => "FamilyDESK has no panel token set up yet",
        HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } => "FamilyDESK has no panel endpoint yet",
        JsonException => "FamilyDESK sent no usable answer",
        _ => ex.Message,
    };

    private static async Task<JsonElement> GetPanelAsync(FamilyDeskConfig fd, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, fd.Url!.TrimEnd('/') + "/api/panel");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", fd.Token);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var res = await Http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"FamilyDESK answered {(int)res.StatusCode} {res.ReasonPhrase}", null, res.StatusCode);
        var text = await res.Content.ReadAsStringAsync(ct);
        if (text.Length > 512 * 1024) throw new JsonException("too large");
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException("not an object");
        return doc.RootElement.Clone();
    }

    public static async Task<string> TestAsync(FamilyDeskConfig body, CancellationToken ct = default)
    {
        var url = body.Url?.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return "Enter the address (https://…)";
        if (string.IsNullOrWhiteSpace(body.Token)) return "Enter the token";
        try
        {
            var data = await GetPanelAsync(new FamilyDeskConfig { Url = url, Token = body.Token.Trim() }, ct);
            var people = data.TryGetProperty("tag", out var tag) && tag.ValueKind == JsonValueKind.Object
                && tag.TryGetProperty("personen", out var p) && p.ValueKind == JsonValueKind.Array ? p.GetArrayLength() : 0;
            return $"OK ({people})";
        }
        catch (Exception ex) { return Describe(ex); }
    }
}
