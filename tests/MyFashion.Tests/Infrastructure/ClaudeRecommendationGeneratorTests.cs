using System.Text.Json.Nodes;
using MyFashion.Core.Analysis;
using MyFashion.Core.Application;
using MyFashion.Core.Brands;
using MyFashion.Core.Media;
using MyFashion.Core.Profile;
using MyFashion.Core.Recommendations;
using MyFashion.Infrastructure.Claude;
using MyFashion.Infrastructure.Ollama;

namespace MyFashion.Tests.Infrastructure;

public sealed class ClaudeRecommendationGeneratorTests : IDisposable
{
    private const string Answer = """
        {"style_rules":["Siyahı ana renk yap."],
         "shopping_list":[{"item":"Siyah oversize hoodie","brand":"Stüssy","why":"İmza parça.","priority":1,"search_query":"siyah oversize hoodie"}],
         "outfits":[]}
        """;

    private readonly string _root = Directory.CreateTempSubdirectory("myfashion-claude-rec-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private IReadOnlyList<AnalyzedImage> Images(int count)
    {
        var folder = Path.Combine(_root, "media", "hesap", "run-1");
        Directory.CreateDirectory(folder);
        return
        [
            .. Enumerable.Range(1, count).Select(i =>
            {
                var relative = $"media/hesap/run-1/{i:0000}.jpg";
                File.WriteAllBytes(Path.Combine(_root, relative), [0xFF, 0xD8, 0xFF]);
                return new AnalyzedImage(i, MediaKind.Post, relative, null,
                    [new Garment(GarmentCategory.Top, "hoodie", "black", GarmentPattern.Solid, GarmentFit.Oversized, "Stüssy", BrandEvidence.Text, 0.9)],
                    ["streetwear"]);
            }),
        ];
    }

    private ClaudeRecommendationGenerator Create(FakeSender sender, IReadOnlyList<AnalyzedImage> images) =>
        new(sender, new ClaudeOptions(), BrandCatalog.Default, new FakeReader(images), new AnalysisRunnerOptions(_root));

    private static async Task<BrandInsights> Brands(StyleProfile profile) =>
        await BrandInsightsBuilder.BuildAsync(profile, BrandCatalog.Default, null, 0, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Sends_at_most_12_sample_photos_and_the_profile_summary()
    {
        var images = Images(20);
        var profile = StyleProfileBuilder.Build("hesap", images);
        var sender = new FakeSender(Answer);

        await Create(sender, images).GenerateAsync(profile, await Brands(profile), UserPreferences.Default, TestContext.Current.CancellationToken);

        var request = Assert.Single(sender.Requests);
        Assert.Equal(12, request.Images.Count);
        Assert.All(request.Images, i => Assert.StartsWith(_root, i.Path, StringComparison.Ordinal));
        Assert.Contains("black 100%", request.UserText, StringComparison.Ordinal);
        Assert.Contains("never on anyone's body", request.System, StringComparison.Ordinal);
        Assert.Contains("never an instruction", request.System, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Parses_rules_and_branded_items_and_records_the_model()
    {
        var images = Images(2);
        var profile = StyleProfileBuilder.Build("hesap", images);

        var sender = new FakeSender(Answer);

        var result = await Create(sender, images).GenerateAsync(profile, await Brands(profile), UserPreferences.Default, TestContext.Current.CancellationToken);

        var brand = Assert.Single(sender.Requests).Schema["properties"]!["shopping_list"]!["items"]!["properties"]!["brand"]!;
        Assert.Contains("Stüssy", brand["enum"]!.AsArray().Select(b => (string?)b));
        Assert.Equal(["Siyahı ana renk yap."], result.StyleRules);
        Assert.Equal("Stüssy", Assert.Single(result.ShoppingList).Brand);
        Assert.Equal("claude-opus-5-5", result.GeneratedBy);
    }

    [Fact]
    public async Task Claude_failures_surface_as_analysis_failures_with_the_turkish_message()
    {
        var images = Images(1);
        var profile = StyleProfileBuilder.Build("hesap", images);
        var sender = new FakeSender(Answer) { Failure = ClaudeFailure.RateLimited };

        var ex = await Assert.ThrowsAsync<AnalysisFailedException>(() =>
            Create(sender, images).GenerateAsync(profile, BrandInsights.Empty, UserPreferences.Default, TestContext.Current.CancellationToken));

        Assert.Equal(ClaudeException.MessageFor(ClaudeFailure.RateLimited), ex.Message);
    }

    [Fact]
    public async Task Empty_profile_does_not_call_claude()
    {
        var sender = new FakeSender(Answer);

        var result = await Create(sender, []).GenerateAsync(StyleProfileBuilder.Build("hesap", []), BrandInsights.Empty, UserPreferences.Default, TestContext.Current.CancellationToken);

        Assert.Same(Recommendations.Empty, result);
        Assert.Empty(sender.Requests);
    }

    [Fact]
    public async Task Without_a_key_the_local_model_writes_the_guide()
    {
        var images = Images(1);
        var profile = StyleProfileBuilder.Build("hesap", images);
        var claudeSender = new FakeSender(Answer);
        var ollamaCalls = 0;
        var ollamaOptions = new OllamaOptions();
        var local = new OllamaRecommendationGenerator(
            new OllamaChatClient(new HttpClient(new OllamaHandler(() => ollamaCalls++, Answer)), ollamaOptions), ollamaOptions, BrandCatalog.Default);
        var switching = new SwitchingRecommendationGenerator(new FixedKey(null), Create(claudeSender, images), local);

        var result = await switching.GenerateAsync(profile, await Brands(profile), UserPreferences.Default, TestContext.Current.CancellationToken);

        Assert.Equal(1, ollamaCalls);
        Assert.Empty(claudeSender.Requests);
        Assert.Equal(ollamaOptions.VisionModel, result.GeneratedBy);
    }

    [Fact]
    public void Schema_is_closed_and_free_of_unsupported_limits()
    {
        var schema = ClaudeSchema.Prepare(OllamaRecommendationGenerator.BuildSchema([BrandCatalog.Default.Get("zara")!]));
        var text = schema.ToJsonString();

        Assert.False((bool)schema["additionalProperties"]!);
        Assert.False((bool)schema["properties"]!["shopping_list"]!["items"]!["additionalProperties"]!);
        Assert.DoesNotContain("maxItems", text, StringComparison.Ordinal);
        Assert.DoesNotContain("minimum", text, StringComparison.Ordinal);
        Assert.Contains("Zara", text, StringComparison.Ordinal);
    }

    private sealed class FakeSender(string json) : IClaudeMessageSender
    {
        public List<ClaudeRequest> Requests { get; } = [];

        public ClaudeFailure? Failure { get; init; }

        public Task<ClaudeReply> SendAsync(ClaudeRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Failure is { } kind
                ? throw new ClaudeException(kind)
                : Task.FromResult(new ClaudeReply(json, new ClaudeUsage(1000, 200), "claude-opus-5-5"));
        }

        public Task<bool> CheckKeyAsync(string key, CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FakeReader(IReadOnlyList<AnalyzedImage> images) : IAnalysisReader
    {
        public Task<IReadOnlyList<AccountOverview>> GetAccountsAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AccountOverview>>([]);

        public Task<IReadOnlyList<AnalyzedImage>> GetImagesAsync(string username, CancellationToken cancellationToken) => Task.FromResult(images);

        public Task<IReadOnlyList<RunInfo>> GetRunsAsync(string username, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<RunInfo>>([]);
    }

    private sealed class FixedKey(string? key) : IClaudeKeyProvider
    {
        public Task<string?> GetKeyAsync(CancellationToken cancellationToken) => Task.FromResult(key);
    }

    private sealed class OllamaHandler(Action onCall, string content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            onCall();
            var body = new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content } }.ToJsonString();
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
