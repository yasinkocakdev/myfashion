using MyFashion.Core.Application;
using MyFashion.Core.Brands;
using MyFashion.Core.Wardrobe;
using MyFashion.Infrastructure.Claude;

namespace MyFashion.Web.Services;

/// <summary>Reviews with the Claude API from the app. The shared steps live in <see cref="StyleReviewWorkflow"/>.</summary>
public sealed class StyleReviewService(
    IWardrobeStore store,
    IStyleReviewer reviewer,
    IAnalysisReader reader,
    RecommendationService recommendations,
    IPreferencesStore preferences,
    BrandCatalog catalog,
    ClaudeOptions options,
    TimeProvider clock)
{
    private readonly StyleReviewWorkflow _workflow = new(store, reader, preferences, catalog, options, clock, recommendations.GetBrandInsightsAsync);

    /// <summary>How many photos a review would send, shown before the user confirms.</summary>
    public Task<(int Own, int Reference)> PhotosToSendAsync(string? referenceAccount, CancellationToken cancellationToken) =>
        _workflow.PhotosToSendAsync(referenceAccount, cancellationToken);

    /// <exception cref="ClaudeException">Claude did not answer; nothing is saved.</exception>
    /// <exception cref="MyFashion.Core.Analysis.AnalysisFailedException">No photos, or the answer was unusable; nothing is saved.</exception>
    public async Task<SavedReview> RunAsync(string? referenceAccount, CancellationToken cancellationToken)
    {
        var input = await _workflow.BuildInputAsync(referenceAccount, cancellationToken).ConfigureAwait(false);
        var result = await reviewer.ReviewAsync(input, cancellationToken).ConfigureAwait(false);
        return await _workflow.SaveAsync(referenceAccount, result.Json, result.Model, result.Usage, cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<SavedReview>> HistoryAsync(CancellationToken cancellationToken) => _workflow.HistoryAsync(cancellationToken);
}
