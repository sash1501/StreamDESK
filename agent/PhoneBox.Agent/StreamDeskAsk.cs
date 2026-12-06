using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>One line of a card's key/value list.</summary>
public sealed record StreamDeskCardItem(string Label, string Value);

/// <summary>A card Claude shows on the panel ("Claude zeigt"): a title, a short text, optional key/value lines.</summary>
/// <param name="Level">info | ok | warn | error</param>
/// <param name="Source">Who sent it, e.g. the project or session, shown small on the card.</param>
public sealed record StreamDeskCard(string Id, string Title, string Body, StreamDeskCardItem[] Items, string Level, string? Source, long At);

/// <summary>A question Claude asks on the panel ("Claude fragt"), with the answers to tap.</summary>
/// <param name="Status">pending | answered | expired | cancelled</param>
public sealed record StreamDeskQuestion(string Id, string Question, string[] Options, string? Detail, string? Session, string? Project,
    long CreatedAt, long ExpiresAt, string Status, string? Answer, long? EndedAt);

/// <summary>
/// The cards and questions behind the streamdesk MCP server (mcp/streamdesk-mcp.mjs). Kept in memory only: a card is a
/// passing message and a question waits for its asker, so neither has to outlive the agent. Every change is announced to
/// the panel as a live event (see <see cref="PushStore.Emit"/>), so the phone shows it within the second; the phone also
/// lists the open questions itself, because the live stream does not replay events it missed while it was reconnecting.
/// </summary>
internal sealed class StreamDeskBoard
{
    public const int MaxCards = 10;
    public const int MinOptions = 2, MaxOptions = 6;
    public const int DefaultTimeoutSec = 180, MinTimeoutSec = 10, MaxTimeoutSec = 900;
    /// <summary>How long one long poll may wait: below the minute after which proxies and the phone's tunnel give up.</summary>
    public const int MaxWaitSec = 55;
    private const int MaxPending = 20;
    private const int MaxKept = 100;
    /// <summary>How long a finished question can still be read by its asker.</summary>
    private const long KeepFinishedMs = 10 * 60_000;

    private readonly Action<string, object> _emit;
    private readonly TimeProvider _clock;
    private readonly Lock _lock = new();
    private readonly LinkedList<StreamDeskCard> _cards = new();
    private readonly Dictionary<string, Entry> _questions = new(StringComparer.Ordinal);

    private sealed class Entry(StreamDeskQuestion q)
    {
        public StreamDeskQuestion Q = q;
        public readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <param name="emit">Announces a change to the panel: event kind and its data.</param>
    public StreamDeskBoard(Action<string, object> emit, TimeProvider? clock = null)
    {
        _emit = emit;
        _clock = clock ?? TimeProvider.System;
    }

    public long Now() => _clock.GetUtcNow().ToUnixTimeMilliseconds();

    // ------------------------------------------------------------------------------------------------ cards

    public (StreamDeskCard? Card, string? Error) AddCard(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return (null, "send a JSON object: {\"title\", \"body\", \"items\"?, \"level\"?}");
        var title = Text(body, "title", 120);
        var text = Text(body, "body", 4000) ?? Text(body, "text", 4000) ?? "";
        if (string.IsNullOrEmpty(title) && text.Length == 0) return (null, "give a title or a body");
        var items = new List<StreamDeskCardItem>();
        if (body.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var it in list.EnumerateArray())
            {
                if (items.Count >= 20) break;
                if (it.ValueKind == JsonValueKind.Object)
                {
                    var label = Text(it, "label", 80) ?? "";
                    var value = Text(it, "value", 200) ?? "";
                    if (label.Length > 0 || value.Length > 0) items.Add(new(label, value));
                }
                else if (Scalar(it) is { Length: > 0 } s) items.Add(new("", Cap(s, 200)));
            }
        var level = (Text(body, "level", 16) ?? "info").ToLowerInvariant() switch
        {
            "ok" or "success" => "ok",
            "warn" or "warning" => "warn",
            "error" or "err" or "fail" => "error",
            _ => "info",
        };
        var card = new StreamDeskCard(NewId(), title ?? "", text, items.ToArray(), level, Text(body, "source", 80), Now());
        lock (_lock)
        {
            _cards.AddFirst(card);
            while (_cards.Count > MaxCards) _cards.RemoveLast();
        }
        _emit("streamdesk-card", new { card });
        return (card, null);
    }

    /// <summary>The cards, newest first.</summary>
    public IReadOnlyList<StreamDeskCard> Cards() { lock (_lock) return _cards.ToList(); }

    public bool RemoveCard(string id)
    {
        lock (_lock)
        {
            var node = _cards.First;
            while (node is not null && node.Value.Id != id) node = node.Next;
            if (node is null) return false;
            _cards.Remove(node);
        }
        _emit("streamdesk-cards", new { removed = id });
        return true;
    }

    public void ClearCards()
    {
        lock (_lock) _cards.Clear();
        _emit("streamdesk-cards", new { clear = true });
    }

    // ------------------------------------------------------------------------------------------------ questions

    public (StreamDeskQuestion? Question, string? Error) Ask(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) return (null, "send a JSON object: {\"question\", \"options\": [...], \"detail\"?, \"timeoutSec\"?}");
        var question = Text(body, "question", 300);
        if (string.IsNullOrEmpty(question)) return (null, "give a question");
        if (!body.TryGetProperty("options", out var opts) || opts.ValueKind != JsonValueKind.Array)
            return (null, $"give {MinOptions} to {MaxOptions} options");
        var options = new List<string>();
        foreach (var o in opts.EnumerateArray())
        {
            var s = Scalar(o)?.Trim();
            if (string.IsNullOrEmpty(s)) return (null, "an option is empty");
            if (s.Length > 80) return (null, "an option is longer than 80 characters");
            if (options.Contains(s, StringComparer.Ordinal)) return (null, $"the option '{s}' is given twice");
            options.Add(s);
        }
        if (options.Count is < MinOptions or > MaxOptions) return (null, $"give {MinOptions} to {MaxOptions} options");
        var timeout = DefaultTimeoutSec;
        foreach (var key in new[] { "timeoutSec", "timeout_sec", "timeout" })
            if (body.TryGetProperty(key, out var t) && t.ValueKind == JsonValueKind.Number && t.TryGetDouble(out var d) && double.IsFinite(d))
            {
                timeout = (int)Math.Clamp(d, MinTimeoutSec, MaxTimeoutSec);
                break;
            }
        var now = Now();
        var q = new StreamDeskQuestion(NewId(), question, options.ToArray(), Text(body, "detail", 2000), Text(body, "session", 80),
            Text(body, "project", 80), now, now + timeout * 1000L, "pending", null, null);
        lock (_lock)
        {
            SweepLocked(now, out var ended);
            Announce(ended);
            if (_questions.Values.Count(e => e.Q.Status == "pending") >= MaxPending)
                return (null, $"too many open questions (max {MaxPending}); cancel some first");
            _questions[q.Id] = new Entry(q);
        }
        _emit("streamdesk-ask", new { question = q });
        _ = ExpireLater(q.Id, TimeSpan.FromSeconds(timeout));
        return (q, null);
    }

    /// <summary>The questions the phone can still answer, oldest first (the phone shows them in this order).</summary>
    public IReadOnlyList<StreamDeskQuestion> Pending()
    {
        List<StreamDeskQuestion> ended;
        List<StreamDeskQuestion> open;
        lock (_lock)
        {
            SweepLocked(Now(), out ended);
            open = _questions.Values.Select(e => e.Q).Where(q => q.Status == "pending").OrderBy(q => q.CreatedAt).ToList();
        }
        Announce(ended);
        return open;
    }

    public StreamDeskQuestion? Get(string id)
    {
        List<StreamDeskQuestion> ended;
        StreamDeskQuestion? q;
        lock (_lock)
        {
            SweepLocked(Now(), out ended);
            q = _questions.TryGetValue(id, out var e) ? e.Q : null;
        }
        Announce(ended);
        return q;
    }

    /// <summary>Waits up to <paramref name="waitSec"/> (at most <see cref="MaxWaitSec"/>) for the question to end; null = unknown id.</summary>
    public async Task<StreamDeskQuestion?> WaitAsync(string id, int waitSec, CancellationToken ct)
    {
        Entry? entry;
        lock (_lock) entry = _questions.GetValueOrDefault(id);
        if (entry is null) return null;
        var left = Math.Min(Math.Clamp(waitSec, 0, MaxWaitSec) * 1000L, entry.Q.ExpiresAt - Now());
        if (entry.Q.Status == "pending" && left > 0)
        {
            try { await Task.WhenAny(entry.Done.Task, Task.Delay(TimeSpan.FromMilliseconds(left), ct)); }
            catch (OperationCanceledException) { }
        }
        return Get(id);
    }

    /// <summary>The phone's answer: one of the question's options, by its text or its index (0-based).</summary>
    /// <returns>null on success, otherwise why it was refused (and whether the id is known at all).</returns>
    public (bool Known, string? Error) Answer(string id, string? answer, int? index)
    {
        StreamDeskQuestion done;
        Entry entry;
        lock (_lock)
        {
            SweepLocked(Now(), out var ended);
            Announce(ended);
            if (!_questions.TryGetValue(id, out entry!)) return (false, "no such question");
            var q = entry.Q;
            if (q.Status != "pending") return (true, $"the question is already {q.Status}");
            string? pick = null;
            if (index is { } i && i >= 0 && i < q.Options.Length) pick = q.Options[i];
            else if (answer is not null)
                pick = Array.Find(q.Options, o => o == answer) ?? Array.Find(q.Options, o => o == answer.Trim());
            if (pick is null) return (true, "not one of the question's options");
            done = entry.Q = q with { Status = "answered", Answer = pick, EndedAt = Now() };
        }
        entry.Done.TrySetResult();
        _emit("streamdesk-ask-done", new { id, status = done.Status, answer = done.Answer });
        return (true, null);
    }

    public bool Cancel(string id) => End(id, "cancelled");

    private bool End(string id, string status)
    {
        Entry? entry;
        lock (_lock)
        {
            if (!_questions.TryGetValue(id, out entry) || entry.Q.Status != "pending") return false;
            entry.Q = entry.Q with { Status = status, EndedAt = Now() };
        }
        entry.Done.TrySetResult();
        _emit("streamdesk-ask-done", new { id, status });
        return true;
    }

    private async Task ExpireLater(string id, TimeSpan after)
    {
        try { await Task.Delay(after); } catch { return; }
        End(id, "expired");
    }

    /// <summary>Marks questions past their time as expired and forgets finished ones after a while. Caller holds the lock.</summary>
    private void SweepLocked(long now, out List<StreamDeskQuestion> ended)
    {
        ended = [];
        foreach (var (id, e) in _questions.ToList())
        {
            if (e.Q.Status == "pending" && e.Q.ExpiresAt <= now)
            {
                e.Q = e.Q with { Status = "expired", EndedAt = now };
                e.Done.TrySetResult();
                ended.Add(e.Q);
            }
            else if (e.Q.Status != "pending" && e.Q.EndedAt is { } at && now - at > KeepFinishedMs) _questions.Remove(id);
        }
        // a flood of questions must not grow the list without end: the oldest finished ones go first
        if (_questions.Count > MaxKept)
            foreach (var old in _questions.Values.Where(e => e.Q.Status != "pending").OrderBy(e => e.Q.CreatedAt)
                         .Take(_questions.Count - MaxKept).ToList())
                _questions.Remove(old.Q.Id);
    }

    private void Announce(List<StreamDeskQuestion> ended)
    {
        foreach (var q in ended) _emit("streamdesk-ask-done", new { id = q.Id, status = q.Status });
    }

    // ------------------------------------------------------------------------------------------------ helpers

    private static string? Scalar(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => e.GetRawText(),
        _ => null,
    };

    /// <summary>A text property, trimmed and capped; null when missing or empty.</summary>
    private static string? Text(JsonElement obj, string key, int max) =>
        obj.TryGetProperty(key, out var v) && Scalar(v)?.Trim() is { Length: > 0 } s ? Cap(s, max) : null;

    private static string Cap(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    public static string NewId() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
}

/// <summary>StreamDESK: Claude shows things on the Fold and asks questions there (backs the streamdesk MCP server).</summary>
/// <remarks>
/// Who may call what follows the existing gates (RequestGate, Lan): on the local port every caller on this computer may,
/// as for /api/notify. The phone (USB tunnel or Wi-Fi, with its key) may use all of it, see <see cref="PhonePath"/>.
/// Another machine on the network may show cards and ask questions only with the webhook key, like /api/notify, and it
/// can never answer one: <see cref="WebhookPath"/> leaves out the answer path.
/// <code>
/// POST   /api/streamdesk/card              {title, body, items?: [{label, value}], level?: info|ok|warn|error, source?} → card
/// GET    /api/streamdesk/card              → {items: [cards, newest first]}
/// DELETE /api/streamdesk/card[/{id}]       removes one card, or all
/// POST   /api/streamdesk/ask               {question, options: [2..6], detail?, timeoutSec? (180, 10..900), session?, project?} → question
/// GET    /api/streamdesk/ask               → {items: [open questions, oldest first], now}
/// GET    /api/streamdesk/ask/{id}?wait=s   long poll (at most 55 s) → question with status pending|answered|expired|cancelled
/// POST   /api/streamdesk/ask/{id}/answer   ?index=n (0-based) or ?answer=text, or a JSON body {answer} / {index}; from the phone
/// DELETE /api/streamdesk/ask/{id}          cancels
/// </code>
/// Questions and cards answer in the same shape as the records above (camelCase).
/// </remarks>
public static class StreamDeskAsk
{
    private const string Root = "/api/streamdesk";

    /// <summary>The phone may use every StreamDESK path (with its key, over USB or Wi-Fi).</summary>
    public static bool PhonePath(PathString path) => path.StartsWithSegments(Root + "/card") || path.StartsWithSegments(Root + "/ask");

    /// <summary>What the webhook key opens: cards and asking, waiting and cancelling — not answering, that is the phone's.</summary>
    public static bool WebhookPath(PathString path) =>
        path.StartsWithSegments(Root + "/card")
        || (path.StartsWithSegments(Root + "/ask") && !path.Value!.TrimEnd('/').EndsWith("/answer", StringComparison.OrdinalIgnoreCase));

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public static void Map(WebApplication app)
    {
        var push = app.Services.GetRequiredService<PushStore>();
        var board = new StreamDeskBoard((kind, data) => push.Emit(kind, JsonSerializer.SerializeToElement(data, WebJson)));
        var log = app.Logger;

        app.MapPost(Root + "/card", async (HttpRequest req) =>
        {
            var (body, error) = await ReadJson(req);
            if (error is not null) return Results.BadRequest(new { error });
            var (card, err) = board.AddCard(body!.Value);
            if (err is not null) return Results.BadRequest(new { error = err });
            log.LogInformation("StreamDESK card {Id} shown: {Title}", card!.Id, card.Title);
            return Results.Json(card);
        });
        app.MapGet(Root + "/card", () => Results.Json(new { items = board.Cards() }));
        app.MapDelete(Root + "/card/{id}", (string id) => board.RemoveCard(id) ? Results.Ok() : Results.NotFound());
        app.MapDelete(Root + "/card", () => { board.ClearCards(); return Results.Ok(); });

        app.MapPost(Root + "/ask", async (HttpRequest req) =>
        {
            var (body, error) = await ReadJson(req);
            if (error is not null) return Results.BadRequest(new { error });
            var (q, err) = board.Ask(body!.Value);
            if (err is not null) return Results.BadRequest(new { error = err });
            log.LogInformation("StreamDESK question {Id} sent to the phone ({Options} options, {Sec} s)", q!.Id, q.Options.Length,
                (q.ExpiresAt - q.CreatedAt) / 1000);
            // said back so the asker can tell a phone that is away (screen off, unplugged) from one that just did not answer
            return Results.Json(new { q.Id, q.ExpiresAt, now = board.Now(), phoneConnected = ApprovalStore.PhoneConnected, question = q });
        });
        app.MapGet(Root + "/ask", () => Results.Json(new { items = board.Pending(), now = board.Now() }));
        app.MapGet(Root + "/ask/{id}", async (string id, int? wait, CancellationToken ct) =>
            await board.WaitAsync(id, wait ?? 0, ct) is { } q ? Results.Json(q) : Results.NotFound(new { error = "no such question" }));
        // The phone's proxy forwards no request body, so the answer travels in the query string (as for /api/approvals).
        app.MapPost(Root + "/ask/{id}/answer", async (string id, HttpRequest req) =>
        {
            string? answer = req.Query["answer"].FirstOrDefault();
            int? index = int.TryParse(req.Query["index"], out var i) ? i : null;
            if (answer is null && index is null && req.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
            {
                var (body, error) = await ReadJson(req);
                if (error is not null) return Results.BadRequest(new { error });
                if (body is { ValueKind: JsonValueKind.Object } b)
                {
                    if (b.TryGetProperty("answer", out var a) && a.ValueKind == JsonValueKind.String) answer = a.GetString();
                    if (b.TryGetProperty("index", out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out var ni)) index = ni;
                }
            }
            var (known, err) = board.Answer(id, answer, index);
            if (!known) return Results.NotFound(new { error = err });
            if (err is not null) return Results.Json(new { error = err }, statusCode: StatusCodes.Status409Conflict);
            log.LogInformation("StreamDESK question {Id} answered on the phone", id);
            return Results.Ok(new { ok = true });
        });
        app.MapDelete(Root + "/ask/{id}", (string id) => board.Cancel(id) ? Results.Ok() : Results.NotFound());
    }

    private static async Task<(JsonElement? Body, string? Error)> ReadJson(HttpRequest req)
    {
        if (req.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true)
            return (null, "send JSON (Content-Type: application/json)");
        var (data, error) = await PushStore.ReadBody(req);
        return error is not null ? (null, error) : (data, null);
    }
}
