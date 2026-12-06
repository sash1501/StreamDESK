using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

/// <summary>
/// StreamDESK's ask and card endpoints over real HTTP, behind the agent's request gate on a free loopback port (never the
/// agent's own). The last test drives them with the MCP server itself (mcp/streamdesk-mcp.mjs) when Node is installed.
/// </summary>
public sealed class StreamDeskAskHttpTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pb-streamdesk-ask-" + Guid.NewGuid());
    private WebApplication? _app;
    private PushStore? _push;
    private HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private int _port;
    private string Base => $"http://127.0.0.1:{_port}";

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "config.json"), "{}");
        var config = new ConfigStore(Path.Combine(_root, "config.json"));
        _push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_root, "data.json"));
        for (var attempt = 0; ; attempt++)
        {
            _port = UsbLink.FreeLoopbackPort();
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, _port));
            builder.Services.AddSingleton(_push);
            builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
            var app = builder.Build();
            var gate = new RequestGate(_port, [$"http://127.0.0.1:{_port}", $"http://localhost:{_port}"], new UsbLink(UsbLink.FreeLoopbackPort(), "pin"),
                null, config, _ => false, NullLogger.Instance);
            app.UseRouting();
            app.Use(gate.InvokeAsync);
            StreamDeskAsk.Map(app);
            try { await app.StartAsync(); _app = app; break; }
            catch (IOException) when (attempt < 5) { await app.DisposeAsync(); }
        }
    }

    public async Task DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
        _push?.Dispose();
        _http.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private HttpRequestMessage Req(HttpMethod method, string path, string? json = null, string site = "same-origin")
    {
        var r = new HttpRequestMessage(method, Base + path);
        r.Headers.Add("Sec-Fetch-Site", site);
        r.Headers.Add("Sec-Fetch-Mode", "cors");
        r.Headers.Add("Sec-Fetch-Dest", "empty");
        if (json is not null) r.Content = new StringContent(json, Encoding.UTF8, "application/json");
        return r;
    }

    private async Task<(HttpStatusCode Status, JsonElement Json)> Send(HttpRequestMessage r)
    {
        using var res = await _http.SendAsync(r);
        var text = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, text.Length > 0 ? JsonDocument.Parse(text).RootElement.Clone() : default);
    }

    [Fact]
    public async Task AQuestionGoesToThePhoneAndItsAnswerComesBack()
    {
        var (status, created) = await Send(Req(HttpMethod.Post, "/api/streamdesk/ask", """{"question":"A oder B?","options":["A","B"],"timeoutSec":30}"""));
        Assert.Equal(HttpStatusCode.OK, status);
        var id = created.GetProperty("id").GetString()!;
        Assert.Contains(_push!.Since(0), e => e.Kind == "streamdesk-ask");

        var (_, list) = await Send(Req(HttpMethod.Get, "/api/streamdesk/ask"));
        Assert.Equal(id, list.GetProperty("items")[0].GetProperty("id").GetString());

        var poll = Send(Req(HttpMethod.Get, $"/api/streamdesk/ask/{id}?wait=20"));
        await Task.Delay(200);
        Assert.False(poll.IsCompleted);
        // the phone's proxy sends no body: the answer is in the query string
        var (answered, _) = await Send(Req(HttpMethod.Post, $"/api/streamdesk/ask/{id}/answer?index=1"));
        Assert.Equal(HttpStatusCode.OK, answered);
        var (_, done) = await poll.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("answered", done.GetProperty("status").GetString());
        Assert.Equal("B", done.GetProperty("answer").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(Req(HttpMethod.Post, $"/api/streamdesk/ask/{id}/answer?answer=A"))).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(Req(HttpMethod.Get, "/api/streamdesk/ask/nope"))).Status);
    }

    [Fact]
    public async Task CardsAndTheLocalGate()
    {
        var (status, card) = await Send(Req(HttpMethod.Post, "/api/streamdesk/card", """{"title":"Fertig","body":"- a\n- b","level":"ok"}"""));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("ok", card.GetProperty("level").GetString());
        var (_, list) = await Send(Req(HttpMethod.Get, "/api/streamdesk/card"));
        Assert.Equal("Fertig", list.GetProperty("items")[0].GetProperty("title").GetString());
        // another web site in the Mac's browser is kept out, as for every local endpoint
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(Req(HttpMethod.Post, "/api/streamdesk/card", """{"title":"x"}""", site: "cross-site"))).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(Req(HttpMethod.Post, "/api/streamdesk/ask", """{"question":"x","options":["a"]}"""))).Status);
        Assert.Equal(HttpStatusCode.OK, (await Send(Req(HttpMethod.Delete, "/api/streamdesk/card"))).Status);
    }

    /// <summary>The MCP server against these endpoints: it asks, the "phone" answers, the tool returns the answer.</summary>
    [Fact]
    public async Task TheMcpServerAsksAndGetsTheAnswer()
    {
        var script = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "mcp", "streamdesk-mcp.mjs"));
        if (!File.Exists(script) || FindNode() is not { } node) return; // no Node here: mcp/test-mcp.mjs covers the server alone
        var psi = new ProcessStartInfo(node, $"\"{script}\"") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.Environment["STREAMDESK_URL"] = Base;
        using var mcp = Process.Start(psi)!;
        try
        {
            async Task<JsonElement> Rpc(int id, string method, string paramsJson)
            {
                await mcp.StandardInput.WriteLineAsync($$"""{"jsonrpc":"2.0","id":{{id}},"method":"{{method}}","params":{{paramsJson}}}""");
                await mcp.StandardInput.FlushAsync();
                while (true)
                {
                    var line = await mcp.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)) ?? throw new Exception("MCP server ended");
                    var msg = JsonDocument.Parse(line).RootElement.Clone();
                    if (msg.TryGetProperty("id", out var got) && got.ValueKind == JsonValueKind.Number && got.GetInt32() == id) return msg;
                }
            }
            await Rpc(1, "initialize", """{"protocolVersion":"2025-06-18","capabilities":{}}""");
            var show = await Rpc(2, "tools/call", """{"name":"streamdesk_show","arguments":{"title":"Hallo vom Test"}}""");
            Assert.False(show.GetProperty("result").TryGetProperty("isError", out var e) && e.GetBoolean(), show.ToString());

            var asking = Rpc(3, "tools/call", """{"name":"streamdesk_ask","arguments":{"question":"Weiter?","options":["Ja","Nein"],"timeout_sec":30}}""");
            string? id = null;
            for (var i = 0; i < 50 && id is null; i++)
            {
                var (_, list) = await Send(Req(HttpMethod.Get, "/api/streamdesk/ask"));
                if (list.GetProperty("items").GetArrayLength() > 0) id = list.GetProperty("items")[0].GetProperty("id").GetString();
                else await Task.Delay(100);
            }
            Assert.NotNull(id);
            Assert.Equal(HttpStatusCode.OK, (await Send(Req(HttpMethod.Post, $"/api/streamdesk/ask/{id}/answer?answer=Nein"))).Status);
            var result = (await asking).GetProperty("result");
            Assert.Equal("Nein", result.GetProperty("content")[0].GetProperty("text").GetString());
        }
        finally
        {
            try { mcp.Kill(); } catch (InvalidOperationException) { }
        }
    }

    private static string? FindNode()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                     .Concat(["/opt/homebrew/bin", "/usr/local/bin", "/opt/homebrew/opt/node@22/bin"]))
        {
            var p = Path.Combine(dir, OperatingSystem.IsWindows() ? "node.exe" : "node");
            if (File.Exists(p)) return p;
        }
        return null;
    }
}
