using System.Globalization;
using System.Text;
using MyFashion.Core.Brands;
using MyFashion.Core.Profile;

namespace MyFashion.Core.Recommendations;

/// <summary>Writes a compact, model-friendly summary of a style profile, its brands and the user's preferences.</summary>
public static class ProfilePromptWriter
{
    private const int MaxAllowedBrands = 30;

    /// <summary>
    /// The only brands the model may suggest: worn catalog brands, their similar brands, then catalog brands that share
    /// the profile's main styles (so cheaper alternatives exist). Each one has a checked website.
    /// </summary>
    public static IReadOnlyList<BrandEntry> AllowedBrands(StyleProfile profile, BrandInsights brands, BrandCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(brands);
        ArgumentNullException.ThrowIfNull(catalog);

        var worn = brands.Cards.Where(c => c.Source == BrandSource.Catalog).Select(c => catalog.Match(c.Name)).OfType<BrandEntry>();
        var similar = brands.Similar.Select(s => s.Brand);
        var mainStyles = profile.StyleTags.Take(3).Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var sameStyle = catalog.All
            .Where(b => b.Styles.Any(mainStyles.Contains))
            .OrderBy(b => b.Tier)
            .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase);

        return [.. worn.Concat(similar).Concat(sameStyle).DistinctBy(b => b.Id).Take(MaxAllowedBrands)];
    }

    public static string Write(StyleProfile profile, BrandInsights brands, UserPreferences preferences, IReadOnlyList<BrandEntry> allowed)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(brands);
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(allowed);
        var c = CultureInfo.InvariantCulture;
        var b = new StringBuilder();

        b.AppendLine(c, $"Analyzed images with outfits: {profile.ImagesWithOutfit}, garments: {profile.GarmentCount}.");
        b.AppendLine("Color palette: " + string.Join(", ", profile.Palette.Take(8).Select(p => $"{p.Color} {p.Percent.ToString(c)}%")));
        foreach (var category in profile.Categories.Take(7))
        {
            b.AppendLine(c, $"{category.Category} ({category.Percent.ToString(c)}%): {string.Join(", ", category.TopTypes.Select(t => $"{t.Name} x{t.Count}"))}");
        }

        if (brands.Cards.Count > 0)
        {
            b.AppendLine("Brands worn: " + string.Join(", ", brands.Cards.Take(12).Select(card =>
                $"{card.Name} x{card.Count}{(card.Tier is { } tier ? $" ({tier.ToString().ToLowerInvariant()})" : string.Empty)}")));
        }

        if (profile.Models.Count > 0)
        {
            b.AppendLine("Product models seen: " + string.Join(", ", profile.Models.Select(m => $"{m.Name} x{m.Count}")));
        }

        b.AppendLine("Style tags: " + string.Join(", ", profile.StyleTags.Take(6).Select(t => $"{t.Name} {t.Percent.ToString(c)}%")));
        b.AppendLine("Fits: " + string.Join(", ", profile.Fits.Take(4).Select(f => $"{f.Name} {f.Percent.ToString(c)}%")));
        b.AppendLine("Patterns: " + string.Join(", ", profile.Patterns.Take(4).Select(f => $"{f.Name} {f.Percent.ToString(c)}%")));
        if (profile.SignaturePieces.Count > 0)
        {
            b.AppendLine("Signature pieces: " + string.Join(", ", profile.SignaturePieces.Select(s => $"{s.Name} x{s.Count}")));
        }

        if (profile.Formulas.Count > 0)
        {
            b.AppendLine("Repeated outfit formulas: " + string.Join("; ", profile.Formulas.Select(f => $"{string.Join(" + ", f.Pieces)} x{f.Count}")));
        }

        b.AppendLine();
        b.AppendLine("Brands you may suggest (name: price level): " + string.Join(", ", allowed.Select(a => $"{a.Name}: {a.Tier.ToString().ToLowerInvariant()}")));

        b.AppendLine();
        b.AppendLine("About the user who wants to adopt this style:");
        b.AppendLine("Gender: " + Or(preferences.Gender));
        b.AppendLine("Sizes: " + Or(preferences.Sizes));
        b.AppendLine("Budget: " + Or(preferences.Budget));
        b.AppendLine("Notes: " + Or(preferences.Notes));
        return b.ToString();
    }

    private static string Or(string? value) => string.IsNullOrWhiteSpace(value) ? "not specified" : value.Trim();
}
