using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using MyFashion.Infrastructure.Claude;

namespace MyFashion.Tests.Infrastructure;

public sealed class AnthropicMessageSenderTests : IDisposable
{
    private const string Key = "sk-ant-test-not-real";
    private readonly string _dir = Directory.CreateTempSubdirectory("myfashion-claude-img-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string MessageJson(string text, string stopReason = "end_turn") => new JsonObject
    {
        ["id"] = "msg_test",
        ["type"] = "message",
        ["role"] = "assistant",
        ["model"] = "claude-opus-5-5",
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["stop_reason"] = stopReason,
        ["stop_sequence"] = null,
        ["usage"] = new JsonObject { ["input_tokens"] = 1200, ["output_tokens"] = 300 },
    }.ToJsonString();

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        response.Headers.Add("x-should-retry", "false");
        return response;
    }

    private static AnthropicMessageSender Create(Func<HttpRequestMessage, HttpResponseMessage> respond, string? key = Key) =>
        new(new FixedKey(key), new ClaudeOptions(), new HttpClient(new Handler(respond)));

    private ClaudeRequest Request(int images)
    {
        var paths = Enumerable.Range(0, images).Select(i =>
        {
            var path = Path.Combine(_dir, $"{i}.jpg");
            File.WriteAllBytes(path, [0xFF, 0xD8, 0xFF, (byte)i]);
            return new ClaudeImage(path);
        }).ToList();
        var schema = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject(), ["additionalProperties"] = false };
        return new ClaudeRequest("system text", "user text", paths, schema);
    }

    [Fact]
    public async Task Sends_model_effort_schema_fallback_and_photos_as_base64_jpeg()
    {
        JsonNode? body = null;
        string? beta = null;
        var sender = Create(request =>
        {
            body = JsonNode.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            beta = string.Join(',', request.Headers.TryGetValues("anthropic-beta", out var v) ? v : []);
            return Json(HttpStatusCode.OK, MessageJson("""{"ok":true}"""));
        });

        await sender.SendAsync(Request(2), TestContext.Current.CancellationToken);

        Assert.Equal("claude-opus-5-5", (string?)body!["model"]);
        Assert.Equal(16000, (int)body["max_tokens"]!);
        Assert.Equal("high", (string?)body["output_config"]!["effort"]);
        Assert.Equal("json_schema", (string?)body["output_config"]!["format"]!["type"]);
        Assert.Equal("default", (string?)body["fallbacks"]);
        Assert.Contains(AnthropicMessageSender.ServerSideFallbackBeta, beta, StringComparison.Ordinal);
        Assert.Null(body["thinking"]);
        Assert.Null(body["temperature"]);
        Assert.Null(body["top_p"]);
        Assert.Null(body["top_k"]);
        var content = body["messages"]![0]!["content"]!.AsArray();
        Assert.Equal(3, content.Count);
        Assert.Equal("base64", (string?)content[0]!["source"]!["type"]);
        Assert.Equal("image/jpeg", (string?)content[0]!["source"]!["media_type"]);
        Assert.Equal(Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0]), (string?)content[0]!["source"]!["data"]);
        Assert.Equal("user text", (string?)content[2]!["text"]);
        Assert.Equal("system text", (string?)body["system"]);
    }

    [Fact]
    public async Task Returns_the_answer_usage_and_an_estimated_cost()
    {
        var sender = Create(_ => Json(HttpStatusCode.OK, MessageJson("""{"ok":true}""")));

        var reply = await sender.SendAsync(Request(0), TestContext.Current.CancellationToken);

        Assert.Equal("""{"ok":true}""", reply.Json);
        Assert.Equal(new ClaudeUsage(1200, 300), reply.Usage);
        Assert.Equal(0.0108m, reply.Usage.EstimatedUsd(new ClaudeOptions()));
        Assert.Equal("claude-opus-5-5", reply.Model);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ClaudeFailure.InvalidKey)]
    [InlineData(HttpStatusCode.TooManyRequests, ClaudeFailure.RateLimited)]
    [InlineData(HttpStatusCode.InternalServerError, ClaudeFailure.Unavailable)]
    public async Task Http_errors_become_turkish_failures_without_the_key(HttpStatusCode status, ClaudeFailure expected)
    {
        var sender = Create(_ => Json(status, """{"type":"error","error":{"type":"x","message":"x"}}"""));

        var ex = await Assert.ThrowsAsync<ClaudeException>(() => sender.SendAsync(Request(0), TestContext.Current.CancellationToken));

        Assert.Equal(expected, ex.Kind);
        Assert.DoesNotContain(Key, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("refusal", ClaudeFailure.Refused)]
    [InlineData("max_tokens", ClaudeFailure.Truncated)]
    public async Task Refused_or_cut_off_answers_are_failures(string stopReason, ClaudeFailure expected)
    {
        var sender = Create(_ => Json(HttpStatusCode.OK, MessageJson("{", stopReason)));

        var ex = await Assert.ThrowsAsync<ClaudeException>(() => sender.SendAsync(Request(0), TestContext.Current.CancellationToken));

        Assert.Equal(expected, ex.Kind);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent()
    {
        var calls = 0;
        var sender = Create(_ => { calls++; return Json(HttpStatusCode.OK, MessageJson("{}")); }, key: null);

        var ex = await Assert.ThrowsAsync<ClaudeException>(() => sender.SendAsync(Request(1), TestContext.Current.CancellationToken));

        Assert.Equal(ClaudeFailure.NoKey, ex.Kind);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Key_check_is_false_for_a_rejected_key_and_true_for_an_accepted_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var rejected = Create(_ => Json(HttpStatusCode.Unauthorized, """{"type":"error","error":{"type":"authentication_error","message":"x"}}"""));
        var accepted = Create(_ => Json(HttpStatusCode.OK, """{"type":"model","id":"claude-opus-5-5","display_name":"Claude Opus 5.5","created_at":"2026-01-01T00:00:00Z"}"""));

        Assert.False(await rejected.CheckKeyAsync("bad", ct));
        Assert.True(await accepted.CheckKeyAsync("good", ct));
    }

    private sealed class FixedKey(string? key) : IClaudeKeyProvider
    {
        public Task<string?> GetKeyAsync(CancellationToken cancellationToken) => Task.FromResult(key);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
