using System.Text.Json;
using PhoneBox.Agent;
using Xunit;

/// <summary>StreamDESK control tower: the project a folder belongs to, and the short activity text per tool.</summary>
public sealed class StreamDeskLeitstandTests
{
    private const string Home = "/Users/x";

    [Theory]
    [InlineData("/Users/x/Programmierung/TeachDESK/.claude/worktrees/foo", "TeachDESK")]
    [InlineData("/Users/x/Programmierung/SteamDESK", "SteamDESK")]
    [InlineData("/Users/x/Programmierung/SteamDESK/agent/PhoneBox.Agent", "SteamDESK")]
    [InlineData("/Users/x/Programmierung/SteamDESK/", "SteamDESK")]
    [InlineData("/Users/x/elsewhere/Thing/.claude/worktrees/bar", "Thing")]
    [InlineData("/Users/x/Documents/Notes", "Notes")]
    [InlineData("/tmp", "tmp")]
    public void ProjectFromFolder(string cwd, string expected) =>
        Assert.Equal(expected, StreamDeskLeitstand.ProjectName(cwd, Home));

    private static JsonElement Input(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Theory]
    [InlineData("Edit", """{"file_path":"/Users/x/p/www/main.js","old_string":"a","new_string":"b"}""", "main.js")]
    [InlineData("Write", """{"file_path":"C:\\work\\notes.md","content":"secret"}""", "notes.md")]
    [InlineData("Read", """{"file_path":"/a/b/SessionMonitor.cs"}""", "SessionMonitor.cs")]
    [InlineData("Grep", """{"pattern":"SessionMonitor","path":"/a"}""", "SessionMonitor")]
    [InlineData("Bash", """{"command":"dotnet build agent/PhoneBox.Agent --nologo -v q","description":"Build"}""", "dotnet build PhoneBox.Agent")]
    [InlineData("Bash", """{"command":"cd /Users/x/p && export A=1; dotnet test"}""", "dotnet test")]
    [InlineData("Bash", """{"command":"TOKEN=abc123 curl -H \"Authorization: Bearer x\" https://h"}""", "curl")]
    [InlineData("Bash", """{"command":"gh auth login ghp1234567890abcdefXYZ"}""", "gh auth login")]
    [InlineData("Bash", """{"command":"echo \"hi\"","description":"Say hi"}""", "echo")]
    [InlineData("Bash", """{"command":"\"$X\" run","description":"Run the thing"}""", "Run the thing")]
    [InlineData("WebFetch", """{"url":"https://learn.microsoft.com/de-de/dotnet?x=1","prompt":"p"}""", "learn.microsoft.com")]
    [InlineData("mcp__github__create_pr", """{"title":"t"}""", "github › create_pr")]
    public void ShortTarget(string tool, string toolInput, string expected) =>
        Assert.Equal(expected, StreamDeskLeitstand.Summarize(tool, Input(toolInput)));

    [Fact]
    public void LongTargetsAreClippedToOneLine()
    {
        var s = StreamDeskLeitstand.Summarize("Grep", Input("{\"pattern\":\"" + new string('a', 50) + "\\n" + new string('b', 50) + "\"}"));
        Assert.NotNull(s);
        Assert.True(s!.Length <= 60);
        Assert.EndsWith("…", s);
        Assert.DoesNotContain('\n', s);
    }

    [Fact]
    public void TodoWriteHasNoTarget() =>
        Assert.Null(StreamDeskLeitstand.Summarize("TodoWrite", Input("""{"todos":[]}""")));

    [Fact]
    public void HooksBuildTheActivityOfASession()
    {
        StreamDeskLeitstand.Reset();
        var sessions = new[] { new AgentSession("claude:s1", "claude", "Name", "foo", "busy", null, 0, 0) };
        StreamDeskLeitstand.Record(Input("""{"session_id":"s1","hook_event_name":"UserPromptSubmit","cwd":"/Users/x/Programmierung/TeachDESK/.claude/worktrees/foo","prompt":"do it"}"""), 1000);
        StreamDeskLeitstand.Record(Input("""{"session_id":"s1","hook_event_name":"PostToolUse","cwd":"/Users/x/Programmierung/TeachDESK","tool_name":"Edit","tool_input":{"file_path":"/a/main.js"}}"""), 2000);
        var json = JsonSerializer.Serialize(StreamDeskLeitstand.Snapshot(sessions, Home), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        var e = doc.RootElement.GetProperty("claude:s1");
        Assert.Equal("TeachDESK", e.GetProperty("project").GetString());
        Assert.Equal("Edit", e.GetProperty("tool").GetString());
        Assert.Equal("main.js", e.GetProperty("target").GetString());
        Assert.Equal(2000, e.GetProperty("at").GetInt64());
        Assert.Equal(1000, e.GetProperty("promptAt").GetInt64());
        Assert.Equal(JsonValueKind.Null, e.GetProperty("stopAt").ValueKind);

        StreamDeskLeitstand.Record(Input("""{"session_id":"s1","hook_event_name":"Stop"}"""), 3000);
        StreamDeskLeitstand.Record(Input("""{"session_id":"other","hook_event_name":"Stop"}"""), 3000);
        json = JsonSerializer.Serialize(StreamDeskLeitstand.Snapshot(sessions, Home), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc2 = JsonDocument.Parse(json);
        Assert.Equal(3000, doc2.RootElement.GetProperty("claude:s1").GetProperty("stopAt").GetInt64());
        // a session the monitor does not show is not reported
        Assert.False(doc2.RootElement.TryGetProperty("claude:other", out _));
        Assert.False(json.Contains("/Users/x"), "no folder path may reach the phone");
    }
}
