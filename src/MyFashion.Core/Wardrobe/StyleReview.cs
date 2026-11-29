using System.Text.Json;
using MyFashion.Core.Analysis;
using MyFashion.Core.Brands;
using MyFashion.Core.Recommendations;

namespace MyFashion.Core.Wardrobe;

/// <param name="Title">What it is about, for example "Siyah hoodie + düz pantolon".</param>
/// <param name="Why">Why it works or does not.</param>
/// <param name="Fix">The concrete change to make; null for things that already work.</param>
public sealed record ReviewPoint(string Title, string Why, string? Fix);

/// <summary>A stylist's review of the user's own outfits.</summary>
public sealed record StyleReview(
    IReadOnlyList<ReviewPoint> Good,
    IReadOnlyList<ReviewPoint> Fix,
    IReadOnlyList<string> Wardrobe,
    IReadOnlyList<ShoppingItem> Buy,
    IReadOnlyList<OutfitSuggestion> Outfits,
    IReadOnlyList<string> SinceLastTime);

/// <summary>Validates the model's review JSON: limits sizes and lengths, drops links and brands outside the allowed catalog.</summary>
public static class StyleReviewParser
{
    public const int MaxPoints = 6;
    public const int MaxWardrobe = 30;
    public const int MaxSinceLastTime = 5;
    private const int MaxText = 240;

    public static StyleReview Parse(string json, IReadOnlyList<string> stores, BrandCatalog catalog)
    {
        // Shopping list and outfits share their format (and checks) with the style guide.
        var recommendations = RecommendationParser.Parse(json, stores, catalog);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return new StyleReview(
                Points(root, "good", withFix: false),
                Points(root, "fix", withFix: true),
                Strings(root, "wardrobe", MaxWardrobe, 80),
                recommendations.ShoppingList,
                recommendations.Outfits,
                Strings(root, "since_last_time", MaxSinceLastTime, MaxText));
        }
        catch (JsonException ex)
        {
            throw new AnalysisFailedException("Model geçerli JSON döndürmedi.", ex);
        }
    }

    private static List<ReviewPoint> Points(JsonElement root, string name, bool withFix) =>
    [
        .. RecommendationParser.Array(root, name)
            .Select(p => (Title: RecommendationParser.Clean(RecommendationParser.Text(p, "title"), 80), Why: RecommendationParser.Clean(RecommendationParser.Text(p, "why"), MaxText), Fix: RecommendationParser.Clean(RecommendationParser.Text(p, "fix"), MaxText)))
            .Where(p => p.Title is not null)
            .Take(MaxPoints)
            .Select(p => new ReviewPoint(p.Title!, p.Why ?? string.Empty, withFix ? p.Fix : null)),
    ];

    private static List<string> Strings(JsonElement root, string name, int maxItems, int maxLength) =>
    [
        .. RecommendationParser.Array(root, name)
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => RecommendationParser.Clean(e.GetString(), maxLength))
            .OfType<string>()
            .Take(maxItems),
    ];
}
