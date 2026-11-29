using MyFashion.Core.Analysis;
using MyFashion.Core.Brands;
using MyFashion.Core.Media;
using MyFashion.Core.Profile;

namespace MyFashion.Tests.Core;

public sealed class BrandInsightsTests
{
    private static Garment G(string? brand = null, BrandEvidence evidence = BrandEvidence.None, string? text = null, string? model = null) =>
        new(GarmentCategory.Top, "hoodie", "black", GarmentPattern.Solid, GarmentFit.Regular, brand, brand is null ? BrandEvidence.None : evidence, 0.9, model, text);

    private static StyleProfile Profile(params Garment[] garments) =>
        StyleProfileBuilder.Build("hesap", [.. garments.Select((g, i) => new AnalyzedImage(i, MediaKind.Post, "x.jpg", null, [g], ["streetwear"]))]);

    [Fact]
    public async Task Merges_spellings_into_catalog_cards_with_site_tier_and_shop_links()
    {
        var profile = Profile(
            G("Nike", BrandEvidence.Logo),
            G("NIKE", BrandEvidence.Text, text: "NIKE"),
            G("Supreme", BrandEvidence.Logo),
            G(text: "Pleas"));

        var insights = await BrandInsightsBuilder.BuildAsync(profile, BrandCatalog.Default, null, 10, TestContext.Current.CancellationToken);

        var nike = insights.Cards[0];
        Assert.Equal("Nike", nike.Name);
        Assert.Equal(3, nike.Count);
        Assert.Equal(BrandSource.Catalog, nike.Source);
        Assert.Equal(BrandTier.Mid, nike.Tier);
        Assert.Equal("www.nike.com", nike.Website!.Host);
        Assert.Contains(nike.ShopLinks, l => l.Url.Host == "www.trendyol.com");
        Assert.Contains(insights.Cards, c => c.Name == "PLEASURES" && c.SeenAs.Contains("Pleas"));
    }

    [Fact]
    public async Task Researches_unknown_text_once_and_keeps_slogans_as_unresolved_with_a_search_link()
    {
        var researcher = new FakeResearcher(new Dictionary<string, ExternalBrandInfo>(StringComparer.OrdinalIgnoreCase)
        {
            ["MYSTERYLABEL"] = new("Mystery Label", "Turkish fashion brand", new Uri("https://mystery.example/"), new Uri("https://www.wikidata.org/wiki/Q1")),
        });
        var profile = Profile(G(text: "MYSTERYLABEL"), G(text: "MYSTERYLABEL"), G(text: "STAY HUMBLE"));

        var insights = await BrandInsightsBuilder.BuildAsync(profile, BrandCatalog.Default, researcher, 10, TestContext.Current.CancellationToken);

        var card = Assert.Single(insights.Cards);
        Assert.Equal(BrandSource.Research, card.Source);
        Assert.Equal(2, card.Count);
        Assert.Equal("Turkish fashion brand", card.Description);
        Assert.Equal(new Uri("https://www.wikidata.org/wiki/Q1"), card.InfoSource);
        var slogan = Assert.Single(insights.Unresolved);
        Assert.Equal("STAY HUMBLE", slogan.Text);
        Assert.Equal("www.google.com", slogan.SearchUrl.Host);
        Assert.Equal(2, researcher.Calls);
    }

    [Fact]
    public async Task Respects_the_lookup_limit_and_marks_unknown_model_brands()
    {
        var researcher = new FakeResearcher([]);
        var profile = Profile(G("Zzzbrand", BrandEvidence.Text), G(text: "AAA"), G(text: "BBB"));

        var insights = await BrandInsightsBuilder.BuildAsync(profile, BrandCatalog.Default, researcher, maxLookups: 1, TestContext.Current.CancellationToken);

        Assert.Equal(1, researcher.Calls);
        var unknown = Assert.Single(insights.Cards);
        Assert.Equal(BrandSource.Unknown, unknown.Source);
        Assert.Null(unknown.Website);
        Assert.Equal("www.google.com", Assert.Single(unknown.ShopLinks).Url.Host);
        Assert.Equal(2, insights.Unresolved.Count);
    }

    [Fact]
    public async Task Suggests_similar_brands_that_are_not_already_worn_ranked_by_overlap()
    {
        var profile = Profile(G("Supreme", BrandEvidence.Logo), G("Stüssy", BrandEvidence.Text), G("Palace", BrandEvidence.Logo));

        var insights = await BrandInsightsBuilder.BuildAsync(profile, BrandCatalog.Default, null, 0, TestContext.Current.CancellationToken);

        var ids = insights.Similar.Select(s => s.Brand.Id).ToList();
        Assert.DoesNotContain("supreme", ids);
        Assert.DoesNotContain("palace", ids);
        Assert.DoesNotContain("stussy", ids);
        Assert.Equal("corteiz", ids[0]);
        Assert.Equal(["Palace", "Supreme"], insights.Similar[0].BecauseOf);
    }

    [Fact]
    public void Profile_collects_models_printed_texts_and_formula_examples()
    {
        AnalyzedImage Outfit(int id) => new(id, MediaKind.Post, $"{id}.jpg", null,
        [
            new Garment(GarmentCategory.Top, "tee", "black", GarmentPattern.Graphic, GarmentFit.Regular, null, BrandEvidence.None, 0.9, null, "Stay Humble"),
            new Garment(GarmentCategory.Footwear, "sneakers", "white", GarmentPattern.Solid, GarmentFit.Regular, "Nike", BrandEvidence.Logo, 0.9, "Air Force 1"),
        ], []);

        var profile = StyleProfileBuilder.Build("hesap", [Outfit(1), Outfit(2), Outfit(3)]);

        Assert.Equal("Nike Air Force 1", Assert.Single(profile.Models).Name);
        Assert.Equal(("Stay Humble", 3), (profile.PrintedTexts[0].Name, profile.PrintedTexts[0].Count));
        Assert.Equal([1, 2, 3], Assert.Single(profile.Formulas).ExampleMediaIds);
    }

    private sealed class FakeResearcher(Dictionary<string, ExternalBrandInfo> known) : IBrandResearcher
    {
        public int Calls { get; private set; }

        public Task<ExternalBrandInfo?> LookupAsync(string text, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(known.GetValueOrDefault(text));
        }
    }
}
