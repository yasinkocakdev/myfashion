using MyFashion.Core.Analysis;
using MyFashion.Core.Media;

namespace MyFashion.Core.Profile;

/// <summary>Turns per-image analyses into a style profile. Pure function: same input, same output.</summary>
public static class StyleProfileBuilder
{
    /// <summary>Garments below this confidence are treated as noise.</summary>
    public const double MinConfidence = 0.3;

    private const int TopTypesPerCategory = 5;
    private const int MaxSignaturePieces = 10;
    private const int MaxFormulas = 8;
    private const int MaxFormulaExamples = 4;
    private const int MaxModels = 10;
    private const int MaxPrintedTexts = 15;

    // Pieces that define an outfit's silhouette; accessories and bags are left out of formulas.
    private static readonly GarmentCategory[] FormulaCategories =
        [GarmentCategory.Outerwear, GarmentCategory.Top, GarmentCategory.Dress, GarmentCategory.Bottom, GarmentCategory.Footwear];

    public static StyleProfile Build(string username, IReadOnlyCollection<AnalyzedImage> images)
    {
        ArgumentNullException.ThrowIfNull(images);

        var withOutfit = images
            .Select(i => i with { Garments = [.. i.Garments.Where(g => g.Confidence >= MinConfidence)] })
            .Where(i => i.Garments.Count > 0)
            .ToList();
        var garments = withOutfit.SelectMany(i => i.Garments).ToList();

        return new StyleProfile(
            username,
            withOutfit.Count,
            garments.Count,
            withOutfit.GroupBy(i => i.Kind).ToDictionary(g => g.Key, g => g.Count()),
            Palette(garments),
            Categories(garments),
            Brands(garments),
            Shares(garments.Where(g => g.Pattern != GarmentPattern.Other).Select(g => Lower(g.Pattern))),
            Shares(garments.Where(g => g.Fit != GarmentFit.Unknown).Select(g => Lower(g.Fit))),
            Shares(withOutfit.SelectMany(i => i.StyleTags.Distinct()), total: withOutfit.Count),
            SignaturePieces(garments),
            Formulas(withOutfit),
            Models(garments),
            PrintedTexts(garments));
    }

    private static List<ColorShare> Palette(List<Garment> garments) =>
        [.. Shares(garments.Select(g => g.Color)).Select(s => new ColorShare(s.Name, StyleColors.Hex(s.Name), s.Count, s.Percent))];

    private static List<CategoryShare> Categories(List<Garment> garments) =>
        [.. garments
            .GroupBy(g => g.Category)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Select(g => new CategoryShare(
                g.Key,
                g.Count(),
                Percent(g.Count(), garments.Count),
                [.. Shares(g.Select(x => x.Type.ToLowerInvariant())).Take(TopTypesPerCategory)]))];

    private static List<BrandShare> Brands(List<Garment> garments) =>
        [.. garments
            .Where(g => g.Brand is not null)
            .GroupBy(g => g.Brand!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new BrandShare(
                // Show the spelling used most often ("Nike" rather than "nike").
                g.GroupBy(x => x.Brand!, StringComparer.Ordinal).OrderByDescending(s => s.Count()).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key,
                g.Count(),
                [.. g.Select(x => x.BrandEvidence).Distinct().Order()]))
            .OrderByDescending(b => b.Count)
            .ThenBy(b => b.Brand, StringComparer.OrdinalIgnoreCase)];

    private static List<Share> SignaturePieces(List<Garment> garments) =>
        [.. Shares(garments.Select(g => $"{g.Color} {g.Type.ToLowerInvariant()}"))
            .Where(s => s.Count >= 2)
            .Take(MaxSignaturePieces)];

    private static List<OutfitFormula> Formulas(List<AnalyzedImage> images)
    {
        var keyed = images
            .Select(image => (Image: image, Pieces: FormulaCategories
                .Select(category => image.Garments.FirstOrDefault(g => g.Category == category))
                .OfType<Garment>()
                .Select(g => $"{g.Color} {Lower(g.Category)}")
                .ToList()))
            .Where(x => x.Pieces.Count >= 2)
            .Select(x => (x.Image, Key: string.Join(" + ", x.Pieces)));

        return [.. keyed
            .GroupBy(x => x.Key, StringComparer.Ordinal)
            .Where(g => g.Count() >= 2)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(MaxFormulas)
            .Select(g => new OutfitFormula(
                g.Key.Split(" + "),
                g.Count(),
                [.. g.Where(x => x.Image.PreparedPath is not null).Select(x => x.Image.MediaId).Take(MaxFormulaExamples)]))];
    }

    /// <summary>"Nike Air Force 1" style names: brand plus model when both are known (without repeating the brand).</summary>
    private static List<Share> Models(List<Garment> garments) =>
        [.. Shares(garments
            .Where(g => g.Model is not null)
            .Select(g => g.Brand is not null && !g.Model!.StartsWith(g.Brand, StringComparison.OrdinalIgnoreCase)
                ? $"{g.Brand} {g.Model}"
                : g.Model!))
            .Take(MaxModels)];

    /// <summary>Text printed on clothing, grouped case-insensitively; researched later to identify brands.</summary>
    private static List<Share> PrintedTexts(List<Garment> garments) =>
        [.. garments
            .Where(g => g.VisibleText is not null)
            .GroupBy(g => g.VisibleText!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new Share(g.First().VisibleText!.Trim(), g.Count(), Percent(g.Count(), garments.Count)))
            .OrderByDescending(s => s.Count)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Take(MaxPrintedTexts)];

    private static List<Share> Shares(IEnumerable<string> values, int? total = null)
    {
        var list = values.ToList();
        var denominator = total ?? list.Count;
        return [.. list
            .GroupBy(v => v, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new Share(g.Key, g.Count(), Percent(g.Count(), denominator)))];
    }

    private static double Percent(int count, int total) => total == 0 ? 0 : Math.Round(count * 100.0 / total, 1);

    private static string Lower<TEnum>(TEnum value)
        where TEnum : struct, Enum => value.ToString().ToLowerInvariant();
}
