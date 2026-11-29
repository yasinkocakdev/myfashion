using MyFashion.Core.Analysis;
using MyFashion.Core.Profile;
using MyFashion.Core.Recommendations;

namespace MyFashion.Core.Brands;

/// <summary>Where a brand card's information came from.</summary>
public enum BrandSource
{
    /// <summary>The curated catalog: checked site, tier and similar brands.</summary>
    Catalog,

    /// <summary>Found online (Wikidata) from text seen on clothing.</summary>
    Research,

    /// <summary>The model named a brand, but neither the catalog nor research knows it.</summary>
    Unknown,
}

/// <summary>One brand worn by the account, with everything needed to find and buy it.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Count">How many garments showed it.</param>
/// <param name="SeenAs">The spellings read on clothing ("NIKE", "Nike Air").</param>
/// <param name="Evidence">How it was recognized (logo, text, caption).</param>
/// <param name="Source">Where the information comes from.</param>
/// <param name="Tier">Price level, when known.</param>
/// <param name="Styles">Style tags, when known.</param>
/// <param name="Description">Short description (from research), when known.</param>
/// <param name="Website">Official site (https), when known.</param>
/// <param name="InfoSource">Page the researched information came from.</param>
/// <param name="ShopLinks">Search links built by code from an allow-list of stores.</param>
public sealed record BrandCard(
    string Name,
    int Count,
    IReadOnlyList<string> SeenAs,
    IReadOnlyList<BrandEvidence> Evidence,
    BrandSource Source,
    BrandTier? Tier,
    IReadOnlyList<string> Styles,
    string? Description,
    Uri? Website,
    Uri? InfoSource,
    IReadOnlyList<StoreLink> ShopLinks);

/// <summary>A catalog brand not worn by the account but close to the ones it wears.</summary>
/// <param name="Brand">The suggested brand.</param>
/// <param name="Score">Higher when it is similar to more (and more often worn) brands.</param>
/// <param name="BecauseOf">The worn brands it resembles.</param>
public sealed record SimilarBrand(BrandEntry Brand, int Score, IReadOnlyList<string> BecauseOf);

/// <summary>Text read on clothing that is neither a known nor a researched brand (often a slogan or a small label).</summary>
public sealed record UnresolvedText(string Text, int Count, Uri SearchUrl);

public sealed record BrandInsights(IReadOnlyList<BrandCard> Cards, IReadOnlyList<SimilarBrand> Similar, IReadOnlyList<UnresolvedText> Unresolved)
{
    public static BrandInsights Empty { get; } = new([], [], []);
}

/// <summary>
/// Turns the brands and printed text of a profile into brand cards: catalog first, then online research for
/// text the catalog does not know (limited, cached by the researcher), and similar-brand suggestions.
/// </summary>
public static class BrandInsightsBuilder
{
    private const int MaxSimilar = 8;
    private const int MaxLookupTextLength = 40;
    private static readonly string[] ShopStores = [StoreCatalog.GoogleShopping, StoreCatalog.Trendyol];

    public static async Task<BrandInsights> BuildAsync(
        StyleProfile profile,
        BrandCatalog catalog,
        IBrandResearcher? researcher,
        int maxLookups,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(catalog);

        var candidates = profile.Brands
            .Select(b => new Candidate(b.Brand, b.Count, b.Evidence, NamedByModel: true))
            .Concat(profile.PrintedTexts.Select(t => new Candidate(t.Name, t.Count, [BrandEvidence.Text], NamedByModel: false)))
            .ToList();

        var cards = new Dictionary<string, CardBuilder>(StringComparer.Ordinal);
        var unresolved = new List<UnresolvedText>();
        var lookups = 0;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = catalog.Match(candidate.Text);
            if (entry is not null)
            {
                Get(cards, $"catalog:{entry.Id}", () => CardBuilder.FromCatalog(entry)).Add(candidate);
                continue;
            }

            ExternalBrandInfo? found = null;
            if (researcher is not null && lookups < maxLookups && candidate.Text.Length <= MaxLookupTextLength)
            {
                lookups++;
                found = await researcher.LookupAsync(candidate.Text, cancellationToken).ConfigureAwait(false);
            }

            if (found is not null)
            {
                // The researched name may itself be a catalog brand (for example text "CRTZ RTW" → Corteiz).
                var byName = catalog.Match(found.Name);
                var card = byName is not null
                    ? Get(cards, $"catalog:{byName.Id}", () => CardBuilder.FromCatalog(byName))
                    : Get(cards, $"research:{BrandCatalog.Normalize(found.Name)}", () => CardBuilder.FromResearch(found));
                card.Add(candidate);
            }
            else if (candidate.NamedByModel)
            {
                Get(cards, $"unknown:{BrandCatalog.Normalize(candidate.Text)}", () => CardBuilder.Unknown(candidate.Text)).Add(candidate);
            }
            else
            {
                unresolved.Add(new UnresolvedText(candidate.Text, candidate.Count, GoogleSearch($"\"{candidate.Text}\" clothing brand")));
            }
        }

        var built = cards.Values.Select(c => c.Build()).OrderByDescending(c => c.Count).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new BrandInsights(built, Similar(cards.Values, catalog), unresolved);
    }

    private static List<SimilarBrand> Similar(IEnumerable<CardBuilder> cards, BrandCatalog catalog)
    {
        var worn = cards.Where(c => c.Entry is not null).ToList();
        var wornIds = worn.Select(c => c.Entry!.Id).ToHashSet(StringComparer.Ordinal);
        return [.. worn
            .SelectMany(card => card.Entry!.Similar.Select(id => (Id: id, Card: card)))
            .Where(x => !wornIds.Contains(x.Id) && catalog.Get(x.Id) is not null)
            .GroupBy(x => x.Id, StringComparer.Ordinal)
            .Select(g => new SimilarBrand(
                catalog.Get(g.Key)!,
                g.Sum(x => x.Card.Count),
                [.. g.OrderByDescending(x => x.Card.Count).ThenBy(x => x.Card.Name, StringComparer.OrdinalIgnoreCase).Select(x => x.Card.Name).Distinct(StringComparer.Ordinal)]))
            .OrderByDescending(s => s.BecauseOf.Count)
            .ThenByDescending(s => s.Score)
            .ThenBy(s => s.Brand.Name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxSimilar)];
    }

    private static CardBuilder Get(Dictionary<string, CardBuilder> cards, string key, Func<CardBuilder> create)
    {
        if (!cards.TryGetValue(key, out var card))
        {
            card = create();
            cards[key] = card;
        }

        return card;
    }

    internal static Uri GoogleSearch(string query) => new($"https://www.google.com/search?q={Uri.EscapeDataString(query)}");

    private sealed record Candidate(string Text, int Count, IReadOnlyList<BrandEvidence> Evidence, bool NamedByModel);

    private sealed class CardBuilder
    {
        private readonly List<string> _seenAs = [];
        private readonly HashSet<BrandEvidence> _evidence = [];

        private CardBuilder(string name, BrandSource source, BrandEntry? entry, ExternalBrandInfo? research)
        {
            Name = name;
            Source = source;
            Entry = entry;
            Research = research;
        }

        public string Name { get; }

        public BrandSource Source { get; }

        public BrandEntry? Entry { get; }

        public ExternalBrandInfo? Research { get; }

        public int Count { get; private set; }

        public static CardBuilder FromCatalog(BrandEntry entry) => new(entry.Name, BrandSource.Catalog, entry, null);

        public static CardBuilder FromResearch(ExternalBrandInfo info) => new(info.Name, BrandSource.Research, null, info);

        public static CardBuilder Unknown(string text) => new(text, BrandSource.Unknown, null, null);

        public void Add(Candidate candidate)
        {
            Count += candidate.Count;
            if (!_seenAs.Contains(candidate.Text, StringComparer.OrdinalIgnoreCase))
            {
                _seenAs.Add(candidate.Text);
            }

            _evidence.UnionWith(candidate.Evidence);
        }

        public BrandCard Build() => new(
            Name,
            Count,
            _seenAs,
            [.. _evidence.Order()],
            Source,
            Entry?.Tier,
            Entry?.Styles ?? [],
            Research?.Description,
            Entry?.Website ?? Research?.Website,
            Research?.SourceUrl,
            Source == BrandSource.Unknown
                ? [new StoreLink("Google", GoogleSearch($"\"{Name}\" clothing brand"))]
                : StoreCatalog.BuildLinks(Name, ShopStores));
    }
}
