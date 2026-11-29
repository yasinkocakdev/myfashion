using MyFashion.Core.Brands;
using MyFashion.Core.Profile;
using MyFashion.Core.Recommendations;
using MyFashion.Infrastructure.Ollama;

namespace MyFashion.Infrastructure.Claude;

/// <summary>Uses Claude Opus when a key is configured, otherwise the local model. Decided per call, so adding a key needs no restart.</summary>
public sealed class SwitchingRecommendationGenerator(
    IClaudeKeyProvider keys,
    ClaudeRecommendationGenerator claude,
    OllamaRecommendationGenerator local) : IRecommendationGenerator
{
    public async Task<Recommendations> GenerateAsync(StyleProfile profile, BrandInsights brands, UserPreferences preferences, CancellationToken cancellationToken) =>
        await keys.GetKeyAsync(cancellationToken).ConfigureAwait(false) is null
            ? await local.GenerateAsync(profile, brands, preferences, cancellationToken).ConfigureAwait(false)
            : await claude.GenerateAsync(profile, brands, preferences, cancellationToken).ConfigureAwait(false);
}
