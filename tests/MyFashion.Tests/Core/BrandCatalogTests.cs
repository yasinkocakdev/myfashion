using MyFashion.Core.Analysis;
using MyFashion.Core.Brands;

namespace MyFashion.Tests.Core;

public sealed class BrandCatalogTests
{
    private static readonly BrandCatalog Catalog = BrandCatalog.Default;

    [Theory]
    [InlineData("NIKE", "nike")]
    [InlineData("Nike Air Max", "nike")]
    [InlineData("Air Jordan", "jordan")]
    [InlineData("Supreme", "supreme")]
    [InlineData("STÜSSY", "stussy")]
    [InlineData("stussy", "stussy")]
    [InlineData("Pleas", "pleasures")]
    [InlineData("PLEASURES", "pleasures")]
    [InlineData("HOODRICH", "hoodrich")]
    [InlineData("Louis Vuitton", "louis-vuitton")]
    [InlineData("LV", "louis-vuitton")]
    [InlineData("the north face", "the-north-face")]
    [InlineData("Carhartt WIP", "carhartt-wip")]
    [InlineData("Arc'teryx", "arcteryx")]
    [InlineData("C.P. Company", "cp-company")]
    [InlineData("Pull & Bear", "pull-and-bear")]
    [InlineData("LC Waikiki", "lc-waikiki")]
    public void Match_finds_brands_from_text_seen_on_clothing(string text, string expectedId)
    {
        Assert.Equal(expectedId, Catalog.Match(text)?.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("S BENJAMINS")]
    [InlineData("BOY")]
    [InlineData("I love lvl up")]
    [InlineData("abc")]
    [InlineData("polos and more")]
    public void Match_does_not_guess_for_unknown_or_ambiguous_text(string? text)
    {
        Assert.Null(Catalog.Match(text));
    }

    [Fact]
    public void Catalog_is_consistent()
    {
        var ids = Catalog.All.Select(b => b.Id).ToHashSet(StringComparer.Ordinal);

        Assert.True(Catalog.All.Count >= 50);
        Assert.All(Catalog.All, brand =>
        {
            Assert.Equal(Uri.UriSchemeHttps, brand.Website.Scheme);
            Assert.NotEmpty(brand.Styles);
            Assert.All(brand.Styles, style => Assert.NotNull(StyleTags.Normalize(style)));
            Assert.All(brand.Similar, similar => Assert.Contains(similar, ids));
            Assert.DoesNotContain(brand.Id, brand.Similar);
        });
    }

    [Fact]
    public void No_alias_points_to_two_brands()
    {
        var owners = Catalog.All
            .SelectMany(b => b.Aliases.Append(b.Name).Select(a => (Alias: BrandCatalog.Normalize(a), b.Id)))
            .GroupBy(x => x.Alias)
            .Where(g => g.Select(x => x.Id).Distinct().Count() > 1)
            .Select(g => g.Key)
            .ToList();

        Assert.Empty(owners);
    }

    [Theory]
    [InlineData("Stüssy", "stussy")]
    [InlineData("  ARC'TERYX ", "arc'teryx")]
    [InlineData("C.P.   Company", "c p company")]
    [InlineData("Işık", "isik")]
    public void Normalize_removes_accents_case_and_punctuation(string input, string expected)
    {
        Assert.Equal(expected, BrandCatalog.Normalize(input));
    }
}
