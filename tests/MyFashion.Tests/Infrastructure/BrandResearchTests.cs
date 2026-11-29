using System.Net;
using System.Text;
using MyFashion.Core.Brands;
using MyFashion.Infrastructure.Brands;

namespace MyFashion.Tests.Infrastructure;

public sealed class BrandResearchTests : IDisposable
{
    private const string HoodrichSearch = """
        {"search":[
          {"id":"Q62558390","label":"Hoodrich Tales","description":"extended play by Big Baby Tape"},
          {"id":"Q127735180","label":"Hoodrich","description":"UK fashion streetwear brand"}
        ]}
        """;

    private const string HoodrichEntity = """
        {"entities":{"Q127735180":{"claims":{"P856":[
          {"mainsnak":{"datavalue":{"value":"http://insecure.example"}}},
          {"mainsnak":{"datavalue":{"value":"https://www.hoodrich.com/"}}}
        ]}}}}
        """;

    private readonly SqliteTestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Finds_a_fashion_brand_with_its_https_website_and_identifies_itself()
    {
        var handler = new Handler(r => r.RequestUri!.Query.Contains("wbsearchentities", StringComparison.Ordinal) ? Json(HoodrichSearch) : Json(HoodrichEntity));

        var info = await new WikidataBrandResearcher(new HttpClient(handler)).LookupAsync("HOODRICH", TestContext.Current.CancellationToken);

        Assert.NotNull(info);
        Assert.Equal("Hoodrich", info.Name);
        Assert.Equal("UK fashion streetwear brand", info.Description);
        Assert.Equal(new Uri("https://www.hoodrich.com/"), info.Website);
        Assert.Equal(new Uri("https://www.wikidata.org/wiki/Q127735180"), info.SourceUrl);
        Assert.All(handler.Requests, r => Assert.Contains("myfashion", r.Headers.UserAgent.ToString(), StringComparison.Ordinal));
        Assert.Contains("search=hoodrich", handler.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Non_fashion_results_are_not_treated_as_brands()
    {
        var handler = new Handler(_ => Json("""{"search":[{"id":"Q36923567","label":"Benjamins","description":"family name"},{"id":"Q7716523","label":"The Benjamins","description":"US musical group"}]}"""));

        var info = await new WikidataBrandResearcher(new HttpClient(handler)).LookupAsync("S BENJAMINS", TestContext.Current.CancellationToken);

        Assert.Null(info);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Network_problems_return_null_instead_of_failing()
    {
        var handler = new Handler(_ => throw new HttpRequestException("offline"));

        Assert.Null(await new WikidataBrandResearcher(new HttpClient(handler)).LookupAsync("hoodrich", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Malformed_entity_ids_are_never_requested()
    {
        var handler = new Handler(_ => Json("""{"search":[{"id":"Q1&action=evil","label":"X","description":"fashion brand"}]}"""));

        Assert.Null(await new WikidataBrandResearcher(new HttpClient(handler)).LookupAsync("x brand", TestContext.Current.CancellationToken));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Cache_answers_repeated_lookups_including_misses_until_they_expire()
    {
        var inner = new CountingResearcher(text => text.Contains("hood", StringComparison.OrdinalIgnoreCase)
            ? new ExternalBrandInfo("Hoodrich", "UK fashion streetwear brand", new Uri("https://www.hoodrich.com/"), new Uri("https://www.wikidata.org/wiki/Q127735180"))
            : null);
        var clock = new ManualClock(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
        var cache = new CachedBrandResearcher(inner, _db, clock, TimeSpan.FromDays(30));
        var ct = TestContext.Current.CancellationToken;

        var first = await cache.LookupAsync("HOODRICH", ct);
        var second = await cache.LookupAsync("Hoodrich", ct);
        Assert.Null(await cache.LookupAsync("S BENJAMINS", ct));
        Assert.Null(await cache.LookupAsync("s benjamins", ct));

        Assert.Equal(first, second);
        Assert.Equal(2, inner.Calls);

        clock.Advance(TimeSpan.FromDays(31));
        await cache.LookupAsync("hoodrich", ct);
        Assert.Equal(3, inner.Calls);
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private sealed class CountingResearcher(Func<string, ExternalBrandInfo?> answer) : IBrandResearcher
    {
        public int Calls { get; private set; }

        public Task<ExternalBrandInfo?> LookupAsync(string text, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(answer(text));
        }
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
