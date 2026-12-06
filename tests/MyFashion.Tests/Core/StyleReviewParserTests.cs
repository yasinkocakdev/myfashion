using MyFashion.Core.Analysis;
using MyFashion.Core.Brands;
using MyFashion.Core.Recommendations;
using MyFashion.Core.Wardrobe;

namespace MyFashion.Tests.Core;

public sealed class StyleReviewParserTests
{
    private static readonly string[] Stores = [StoreCatalog.GoogleShopping];

    [Fact]
    public void Drops_unknown_brands_and_links_and_trims_long_text()
    {
        var longWhy = new string('a', 600);
        var json = $$"""
            {
              "good": [{ "title": "Siyah hoodie + düz pantolon", "why": "Temiz siluet. Bak: https://evil.example/x" }],
              "fix": [{ "title": "Paça yığılıyor", "why": "{{longWhy}}", "fix": "Bilekte biten paça seç, www.phish.example" }],
              "wardrobe": ["siyah hoodie", "beyaz sneaker"],
              "shopping_list": [
                { "item": "Kanvas ceket", "brand": "Carhartt WIP", "why": "Katman.", "priority": 1, "search_query": "kanvas ceket" },
                { "item": "Tişört", "brand": "Fake Luxury Co", "why": "x", "priority": 2, "search_query": "tişört" }
              ],
              "outfits": [{ "name": "Hafta sonu", "pieces": ["siyah hoodie", "kanvas ceket", "beyaz sneaker"], "occasion": "Günlük", "why": "Rahat." }],
              "since_last_time": ["Paça artık düzgün."]
            }
            """;

        var review = StyleReviewParser.Parse(json, Stores, new BrandCatalog([BrandCatalog.Default.Get("carhartt-wip")!]));

        var good = Assert.Single(review.Good);
        Assert.DoesNotContain("evil.example", good.Why, StringComparison.Ordinal);
        Assert.Null(good.Fix);
        var fix = Assert.Single(review.Fix);
        Assert.Equal(240, fix.Why.Length);
        Assert.DoesNotContain("phish", fix.Fix!, StringComparison.Ordinal);
        Assert.Equal(["siyah hoodie", "beyaz sneaker"], review.Wardrobe);
        Assert.Equal("Carhartt WIP", review.Buy[0].Brand);
        Assert.Null(review.Buy[1].Brand);
        Assert.Single(review.Outfits);
        Assert.Equal(["Paça artık düzgün."], review.SinceLastTime);
    }

    [Fact]
    public void Caps_list_sizes()
    {
        var points = string.Join(',', Enumerable.Range(0, 20).Select(i => $$"""{ "title": "Madde {{i}}", "why": "x", "fix": "y" }"""));
        var notes = string.Join(',', Enumerable.Range(0, 20).Select(i => $"\"not {i}\""));
        var json = $$"""{ "good": [{{points}}], "fix": [{{points}}], "wardrobe": [], "shopping_list": [], "outfits": [], "since_last_time": [{{notes}}] }""";

        var review = StyleReviewParser.Parse(json, Stores, BrandCatalog.Default);

        Assert.Equal(StyleReviewParser.MaxPoints, review.Good.Count);
        Assert.Equal(StyleReviewParser.MaxPoints, review.Fix.Count);
        Assert.Equal(StyleReviewParser.MaxSinceLastTime, review.SinceLastTime.Count);
    }

    [Fact]
    public void Invalid_json_throws()
    {
        Assert.Throws<AnalysisFailedException>(() => StyleReviewParser.Parse("nope", Stores, BrandCatalog.Default));
    }
}
