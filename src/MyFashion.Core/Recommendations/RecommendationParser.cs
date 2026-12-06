using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyFashion.Core.Analysis;
using MyFashion.Core.Brands;

namespace MyFashion.Core.Recommendations;

/// <summary>Validates the model's recommendation JSON. Links are never taken from it; they are built by <see cref="StoreCatalog"/>.</summary>
public static partial class RecommendationParser
{
    public const int MaxShoppingItems = 10;
    public const int MaxOutfits = 6;
    private const int MaxPieces = 6;
    private const int MaxRules = 6;

    /// <param name="json">The model's answer.</param>
    /// <param name="stores">Stores to build search links for.</param>
    /// <param name="catalog">Brands the model may name; a brand outside it is ignored, so every brand link is checked data.</param>
    public static Recommendations Parse(string json, IReadOnlyList<string> stores, BrandCatalog? catalog = null)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new AnalysisFailedException("Öneri yanıtı bir JSON nesnesi değil.");
            }

            var shopping = new List<ShoppingItem>();
            foreach (var item in Array(root, "shopping_list").Take(MaxShoppingItems))
            {
                var name = Clean(Text(item, "item"), 80);
                if (name is null)
                {
                    continue;
                }

                var query = StoreCatalog.SanitizeQuery(Text(item, "search_query"));
                if (query.Length == 0)
                {
                    query = StoreCatalog.SanitizeQuery(name);
                }

                var priority = item.TryGetProperty("priority", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var value)
                    ? Math.Clamp(value, 1, 3)
                    : 2;
                var brand = catalog?.Match(Text(item, "brand"));
                if (brand is not null && !BrandCatalog.Normalize(query).Contains(BrandCatalog.Normalize(brand.Name), StringComparison.Ordinal))
                {
                    query = StoreCatalog.SanitizeQuery($"{brand.Name} {query}");
                }

                shopping.Add(new ShoppingItem(
                    name,
                    Clean(Text(item, "why"), 240) ?? string.Empty,
                    priority,
                    query,
                    StoreCatalog.BuildLinks(query, stores),
                    brand?.Name,
                    brand?.Website,
                    brand?.Tier));
            }

            var outfits = new List<OutfitSuggestion>();
            foreach (var outfit in Array(root, "outfits").Take(MaxOutfits))
            {
                var pieces = Array(outfit, "pieces")
                    .Where(p => p.ValueKind == JsonValueKind.String)
                    .Select(p => Clean(p.GetString(), 80))
                    .OfType<string>()
                    .Take(MaxPieces)
                    .ToList();
                var name = Clean(Text(outfit, "name"), 80);
                if (name is null || pieces.Count < 2)
                {
                    continue;
                }

                outfits.Add(new OutfitSuggestion(name, pieces, Clean(Text(outfit, "occasion"), 80) ?? string.Empty, Clean(Text(outfit, "why"), 240) ?? string.Empty));
            }

            var rules = Array(root, "style_rules")
                .Where(r => r.ValueKind == JsonValueKind.String)
                .Select(r => Clean(r.GetString(), 160))
                .OfType<string>()
                .Take(MaxRules)
                .ToList();

            return new Recommendations([.. shopping.OrderBy(s => s.Priority)], outfits) { StyleRules = rules };
        }
        catch (JsonException ex)
        {
            throw new AnalysisFailedException("Model geçerli JSON döndürmedi.", ex);
        }
    }

    private static readonly JsonElement EmptyArray = JsonSerializer.Deserialize<JsonElement>("[]");

    internal static JsonElement.ArrayEnumerator Array(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : EmptyArray.EnumerateArray();

    internal static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    [GeneratedRegex(@"(https?://|www\.)\S+", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    /// <summary>Trims, drops control characters and any link the model wrote, and cuts to <paramref name="max"/> characters.</summary>
    internal static string? Clean(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        text = Link().Replace(text, string.Empty);

        var builder = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsControl(ch))
            {
                if (builder.Length > 0 && builder[^1] != ' ')
                {
                    builder.Append(' ');
                }

                continue;
            }

            builder.Append(ch);
            if (builder.Length >= max)
            {
                break;
            }
        }

        var result = builder.ToString().Trim();
        return result.Length == 0 ? null : result;
    }
}
