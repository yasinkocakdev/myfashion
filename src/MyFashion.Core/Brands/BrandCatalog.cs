using System.Globalization;
using System.Text;
using System.Text.Json;

namespace MyFashion.Core.Brands;

/// <summary>Rough price level of a brand.</summary>
public enum BrandTier
{
    Budget,
    Mid,
    Premium,
    Luxury,
}

/// <summary>A curated brand: official site, price level, style and similar brands. Sites were checked when the catalog was written.</summary>
public sealed record BrandEntry(
    string Id,
    string Name,
    IReadOnlyList<string> Aliases,
    Uri Website,
    BrandTier Tier,
    IReadOnlyList<string> Styles,
    IReadOnlyList<string> Similar);

/// <summary>
/// The curated brand catalog shipped with the app (Brands/brands.json). It turns text read on clothing
/// ("NIKE", "Pleas", "stüssy") into a known brand, so links come from checked data, never from the model.
/// </summary>
public sealed class BrandCatalog
{
    private const int MinPrefixLength = 4;
    private const int MinContainedAliasLength = 4;

    // Must be declared before Default: static fields initialize in source order.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, BrandEntry> _byId;
    private readonly Dictionary<string, BrandEntry> _byAlias;

    public BrandCatalog(IEnumerable<BrandEntry> brands)
    {
        ArgumentNullException.ThrowIfNull(brands);
        _byId = new Dictionary<string, BrandEntry>(StringComparer.Ordinal);
        _byAlias = new Dictionary<string, BrandEntry>(StringComparer.Ordinal);
        foreach (var brand in brands)
        {
            _byId.Add(brand.Id, brand);
            foreach (var alias in brand.Aliases.Append(brand.Name))
            {
                _byAlias.TryAdd(Normalize(alias), brand);
            }
        }
    }

    public IReadOnlyCollection<BrandEntry> All => _byId.Values;

    /// <summary>The catalog embedded in this assembly.</summary>
    public static BrandCatalog Default { get; } = LoadEmbedded();

    public BrandEntry? Get(string id) => _byId.GetValueOrDefault(id);

    /// <summary>
    /// Finds the brand for text seen on clothing. Order: exact alias; a longer alias contained as whole words
    /// ("nike air max" → Nike); a unique brand name that starts with the text ("pleas" → PLEASURES).
    /// Short aliases (under 4 letters, like "lv" or "ck") only match the whole text, to avoid false hits.
    /// </summary>
    public BrandEntry? Match(string? text)
    {
        var normalized = Normalize(text);
        if (normalized.Length == 0)
        {
            return null;
        }

        if (_byAlias.TryGetValue(normalized, out var exact))
        {
            return exact;
        }

        var padded = $" {normalized} ";
        var contained = _byAlias
            .Where(kv => kv.Key.Length >= MinContainedAliasLength && padded.Contains($" {kv.Key} ", StringComparison.Ordinal))
            .OrderByDescending(kv => kv.Key.Length)
            .Select(kv => kv.Value)
            .FirstOrDefault();
        if (contained is not null)
        {
            return contained;
        }

        if (normalized.Length >= MinPrefixLength && !normalized.Contains(' ', StringComparison.Ordinal))
        {
            var candidates = _byId.Values
                .Where(b => Normalize(b.Name).Replace(" ", string.Empty, StringComparison.Ordinal).StartsWith(normalized, StringComparison.Ordinal))
                .ToList();
            if (candidates.Count == 1)
            {
                return candidates[0];
            }
        }

        return null;
    }

    /// <summary>Lower-case, accents removed (ü → u), punctuation except "&amp;" and "'" turned into spaces, spaces collapsed.</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var decomposed = text.Trim().ToLowerInvariant().Replace('ı', 'i').Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsLetterOrDigit(ch) || ch is '&' or '\'' ? ch : ' ');
        }

        return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static BrandCatalog LoadEmbedded()
    {
        using var stream = typeof(BrandCatalog).Assembly.GetManifestResourceStream("MyFashion.Core.Brands.brands.json")
            ?? throw new InvalidOperationException("Marka kataloğu bulunamadı.");
        var file = JsonSerializer.Deserialize<CatalogFile>(stream, JsonOptions)
            ?? throw new InvalidOperationException("Marka kataloğu okunamadı.");
        return new BrandCatalog(file.Brands.Select(b => new BrandEntry(
            b.Id,
            b.Name,
            b.Aliases,
            new Uri(b.Website),
            Enum.Parse<BrandTier>(b.Tier, ignoreCase: true),
            b.Styles,
            b.Similar)));
    }

    private sealed record CatalogFile(IReadOnlyList<CatalogBrand> Brands);

    private sealed record CatalogBrand(string Id, string Name, IReadOnlyList<string> Aliases, string Website, string Tier, IReadOnlyList<string> Styles, IReadOnlyList<string> Similar);
}
