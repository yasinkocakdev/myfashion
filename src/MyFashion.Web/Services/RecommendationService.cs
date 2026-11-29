using System.Collections.Concurrent;
using MyFashion.Core.Application;
using MyFashion.Core.Brands;
using MyFashion.Core.Profile;
using MyFashion.Core.Recommendations;

namespace MyFashion.Web.Services;

/// <summary>Settings for brand research.</summary>
public sealed record BrandOptions
{
    /// <summary>Look up unknown text on Wikidata. Only the text leaves the computer.</summary>
    public bool OnlineResearch { get; init; } = true;

    /// <summary>Most online lookups per report (results are cached for 30 days).</summary>
    public int MaxLookups { get; init; } = 12;
}

/// <summary>Builds profiles and brand insights, and keeps generated recommendations in memory until the data or preferences change.</summary>
public sealed class RecommendationService(
    IAnalysisReader reader,
    IPreferencesStore preferences,
    IServiceScopeFactory scopes,
    BrandCatalog catalog,
    BrandOptions brandOptions)
{
    private readonly ConcurrentDictionary<string, (string Key, Recommendations Value)> _cache = new(StringComparer.Ordinal);

    public async Task<StyleProfile> GetProfileAsync(string username, CancellationToken cancellationToken)
    {
        var images = await reader.GetImagesAsync(username, cancellationToken).ConfigureAwait(false);
        return StyleProfileBuilder.Build(username, images);
    }

    /// <summary>Brand cards and similar brands; researches unknown text online when enabled.</summary>
    public async Task<BrandInsights> GetBrandInsightsAsync(StyleProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        using var scope = scopes.CreateScope();
        var researcher = brandOptions.OnlineResearch ? scope.ServiceProvider.GetRequiredService<IBrandResearcher>() : null;
        return await BrandInsightsBuilder.BuildAsync(profile, catalog, researcher, brandOptions.MaxLookups, cancellationToken).ConfigureAwait(false);
    }

    public Recommendations? GetCached(StyleProfile profile, BrandInsights brands, UserPreferences prefs) =>
        _cache.TryGetValue(profile.Username, out var entry) && entry.Key == CacheKey(profile, brands, prefs) ? entry.Value : null;

    public async Task<Recommendations> GenerateAsync(StyleProfile profile, BrandInsights brands, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(brands);
        var prefs = await preferences.GetAsync(cancellationToken).ConfigureAwait(false);
        using var scope = scopes.CreateScope();
        var generator = scope.ServiceProvider.GetRequiredService<IRecommendationGenerator>();
        var result = await generator.GenerateAsync(profile, brands, prefs, cancellationToken).ConfigureAwait(false);
        _cache[profile.Username] = (CacheKey(profile, brands, prefs), result);
        return result;
    }

    private static string CacheKey(StyleProfile profile, BrandInsights brands, UserPreferences prefs) =>
        $"{profile.ImagesWithOutfit}|{profile.GarmentCount}|{string.Join(',', brands.Cards.Select(c => c.Name))}|" +
        $"{prefs.Gender}|{prefs.Sizes}|{prefs.Budget}|{string.Join(',', prefs.Stores)}|{prefs.Notes}";
}
