using System.Text.Json;
using Microsoft.AspNetCore.Http;
using PhoneBox.Agent;
using Xunit;

/// <summary>StreamDESK: Claude's questions and cards on the panel (StreamDeskAsk, backs mcp/streamdesk-mcp.mjs).</summary>
public sealed class StreamDeskAskTests
{
    private sealed class Clock : TimeProvider
    {
        public long Now = 1_000_000;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Now);
    }

    private readonly Clock _clock = new();
    private readonly List<(string Kind, string Json)> _events = [];
    private StreamDeskBoard Board() => new((kind, data) => { lock (_events) _events.Add((kind, JsonSerializer.Serialize(data))); }, _clock);
    private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    [Fact]
    public async Task AQuestionIsPendingUntilThePhoneAnswersIt()
    {
        var board = Board();
        var (q, err) = board.Ask(Json("""{"question":"A oder B?","options":["A","B"],"timeoutSec":60}"""));
        Assert.Null(err);
        Assert.Equal("pending", q!.Status);
        Assert.Equal(_clock.Now + 60_000, q.ExpiresAt);
        Assert.Single(board.Pending());
        Assert.Contains(_events, e => e.Kind == "streamdesk-ask");

        var waiting = board.WaitAsync(q.Id, 30, CancellationToken.None);
        Assert.False(waiting.IsCompleted);
        Assert.Equal((true, (string?)null), board.Answer(q.Id, null, 1));
        var done = await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("answered", done!.Status);
        Assert.Equal("B", done.Answer);
        Assert.Empty(board.Pending());
        Assert.Contains(_events, e => e.Kind == "streamdesk-ask-done" && e.Json.Contains("\"answered\""));
        // answered once: a second tap (or a second phone) is refused
        Assert.NotNull(board.Answer(q.Id, "A", null).Error);
    }

    [Fact]
    public void AnAnswerMustBeOneOfTheOptions()
    {
        var board = Board();
        var (q, _) = board.Ask(Json("""{"question":"Weiter?","options":["Ja","Nein"]}"""));
        Assert.NotNull(board.Answer(q!.Id, "Vielleicht", null).Error);
        Assert.NotNull(board.Answer(q.Id, null, 2).Error);
        Assert.False(board.Answer("unknown", "Ja", null).Known);
        Assert.Null(board.Answer(q.Id, "Ja", null).Error);
        Assert.Equal("Ja", board.Get(q.Id)!.Answer);
    }

    [Fact]
    public async Task AQuestionExpiresAtItsTime()
    {
        var board = Board();
        var (q, _) = board.Ask(Json("""{"question":"Noch da?","options":["Ja","Nein"],"timeoutSec":10}"""));
        _clock.Now += 10_000;
        Assert.Empty(board.Pending());
        Assert.Equal("expired", board.Get(q!.Id)!.Status);
        Assert.NotNull(board.Answer(q.Id, "Ja", null).Error);
        // a long poll on an expired question answers at once
        var polled = await board.WaitAsync(q.Id, 55, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("expired", polled!.Status);
        Assert.Contains(_events, e => e.Kind == "streamdesk-ask-done" && e.Json.Contains("\"expired\""));
    }

    [Fact]
    public void ACancelledQuestionLeavesThePhone()
    {
        var board = Board();
        var (q, _) = board.Ask(Json("""{"question":"?","options":["1","2","3"]}"""));
        Assert.True(board.Cancel(q!.Id));
        Assert.False(board.Cancel(q.Id));
        Assert.Equal("cancelled", board.Get(q.Id)!.Status);
        Assert.Empty(board.Pending());
    }

    [Theory]
    [InlineData("""{"question":"","options":["A","B"]}""")]
    [InlineData("""{"question":"Q","options":["A"]}""")]
    [InlineData("""{"question":"Q","options":["A","B","C","D","E","F","G"]}""")]
    [InlineData("""{"question":"Q","options":["A","A"]}""")]
    [InlineData("""{"question":"Q","options":["A",""]}""")]
    [InlineData("""{"question":"Q"}""")]
    [InlineData("""["Q"]""")]
    public void BadQuestionsAreRefused(string body) => Assert.NotNull(Board().Ask(Json(body)).Error);

    [Fact]
    public void TheTimeoutIsClamped()
    {
        var board = Board();
        var (q, _) = board.Ask(Json("""{"question":"Q","options":["A","B"],"timeoutSec":99999}"""));
        Assert.Equal(StreamDeskBoard.MaxTimeoutSec * 1000L, q!.ExpiresAt - q.CreatedAt);
        var (d, _) = board.Ask(Json("""{"question":"Q","options":["A","B"]}"""));
        Assert.Equal(StreamDeskBoard.DefaultTimeoutSec * 1000L, d!.ExpiresAt - d.CreatedAt);
    }

    [Fact]
    public void CardsKeepTheLatestTen()
    {
        var board = Board();
        for (var i = 0; i < 12; i++)
            Assert.Null(board.AddCard(Json($$"""{"title":"Karte {{i}}","body":"Text","items":[{"label":"Tests","value":"42/42"}],"level":"warning"}""")).Error);
        var cards = board.Cards();
        Assert.Equal(StreamDeskBoard.MaxCards, cards.Count);
        Assert.Equal("Karte 11", cards[0].Title);
        Assert.Equal("warn", cards[0].Level);
        Assert.Equal("42/42", cards[0].Items[0].Value);
        Assert.True(board.RemoveCard(cards[0].Id));
        Assert.Equal("Karte 10", board.Cards()[0].Title);
        board.ClearCards();
        Assert.Empty(board.Cards());
        Assert.NotNull(board.AddCard(Json("""{"level":"ok"}""")).Error);
    }

    [Fact]
    public void ThePhoneMayAnswerButTheWebhookKeyMayNot()
    {
        foreach (var p in new[] { "/api/streamdesk/card", "/api/streamdesk/ask", "/api/streamdesk/ask/abc", "/api/streamdesk/ask/abc/answer" })
            Assert.True(Lan.AllowedOverLan(new PathString(p)), p);
        Assert.True(Lan.IsWebhook(new PathString("/api/streamdesk/card")));
        Assert.True(Lan.IsWebhook(new PathString("/api/streamdesk/ask")));
        Assert.True(Lan.IsWebhook(new PathString("/api/streamdesk/ask/abc")));
        Assert.False(Lan.IsWebhook(new PathString("/api/streamdesk/ask/abc/answer")));
        Assert.False(Lan.IsWebhook(new PathString("/api/streamdesk/ask/abc/ANSWER/")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/streamdesk")));
        Assert.False(Lan.AllowedOverLan(new PathString("/api/streamdeskx")));

        var lan = new LanConfig { Enabled = true, Token = "phone-key", WebhookToken = "hook-key" };
        Assert.Equal(Lan.LanAccess.Webhook, Lan.AuthorizeRequest(lan, "POST", "/api/streamdesk/ask", "", "Bearer hook-key", null));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, "POST", "/api/streamdesk/ask/abc/answer", "", "Bearer hook-key", null));
        Assert.Equal(Lan.LanAccess.Phone, Lan.AuthorizeRequest(lan, "POST", "/api/streamdesk/ask/abc/answer", "", "Bearer phone-key", null));
        Assert.Equal(Lan.LanAccess.Denied, Lan.AuthorizeRequest(lan, "POST", "/api/streamdesk/card", "", null, null));
    }
}
