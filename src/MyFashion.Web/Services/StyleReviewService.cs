using MyFashion.Core.Application;
using MyFashion.Core.Brands;
using MyFashion.Core.Profile;
using MyFashion.Core.Recommendations;
using MyFashion.Core.Wardrobe;
using MyFashion.Infrastructure.Claude;

namespace MyFashion.Web.Services;

/// <summary>A saved review, parsed for display, with its estimated cost.</summary>
public sealed record SavedReview(StyleReviewRecord Record, StyleReview Review, decimal EstimatedUsd);

/// <summary>Gathers everything a review needs, asks Claude, and keeps only successful reviews.</summary>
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
    /// <summary>How many photos a review would send, shown before the user confirms.</summary>
    public async Task<(int Own, int Reference)> PhotosToSendAsync(string? referenceAccount, CancellationToken cancellationToken)
    {
        var own = (await store.ListAsync(cancellationToken).ConfigureAwait(false)).Count;
        var reference = referenceAccount is null ? 0 : (await ReferencePhotosAsync(referenceAccount, cancellationToken).ConfigureAwait(false)).Count;
        return (Math.Min(own, options.MaxOwnPhotos), Math.Min(reference, options.MaxReferencePhotos));
    }

    /// <exception cref="ClaudeException">Claude did not answer; nothing is saved.</exception>
    /// <exception cref="MyFashion.Core.Analysis.AnalysisFailedException">No photos, or the answer was unusable; nothing is saved.</exception>
    public async Task<SavedReview> RunAsync(string? referenceAccount, CancellationToken cancellationToken)
    {
        var prefs = await preferences.GetAsync(cancellationToken).ConfigureAwait(false);
        var photos = await store.ListAsync(cancellationToken).ConfigureAwait(false);
        var history = await HistoryAsync(cancellationToken).ConfigureAwait(false);
        var previous = history.Count > 0 ? history[0].Review : null;

        StyleProfile? profile = null;
        BrandInsights? brands = null;
        IReadOnlyList<string> referencePhotos = [];
        if (referenceAccount is not null)
        {
            profile = await recommendations.GetProfileAsync(referenceAccount, cancellationToken).ConfigureAwait(false);
            brands = await recommendations.GetBrandInsightsAsync(profile, cancellationToken).ConfigureAwait(false);
            referencePhotos = await ReferencePhotosAsync(referenceAccount, cancellationToken).ConfigureAwait(false);
        }

        var result = await reviewer.ReviewAsync(
            new ReviewInput(photos, referenceAccount, profile, brands, referencePhotos, prefs, previous),
            cancellationToken).ConfigureAwait(false);

        var record = await store.AddReviewAsync(
            new StyleReviewRecord(0, clock.GetUtcNow(), referenceAccount, result.Model, result.Usage.InputTokens, result.Usage.OutputTokens, result.Json),
            cancellationToken).ConfigureAwait(false);
        return new SavedReview(record, result.Review, result.Usage.EstimatedUsd(options));
    }

    /// <summary>Saved reviews, newest first. Re-validated on read, so a stored answer can never show a link or a foreign brand.</summary>
    public async Task<IReadOnlyList<SavedReview>> HistoryAsync(CancellationToken cancellationToken)
    {
        var prefs = await preferences.GetAsync(cancellationToken).ConfigureAwait(false);
        var records = await store.ListReviewsAsync(cancellationToken).ConfigureAwait(false);
        var list = new List<SavedReview>(records.Count);
        foreach (var r in records)
        {
            try
            {
                list.Add(new SavedReview(r, StyleReviewParser.Parse(r.ResultJson, prefs.Stores, catalog), new ClaudeUsage(r.InputTokens, r.OutputTokens).EstimatedUsd(options)));
            }
            catch (MyFashion.Core.Analysis.AnalysisFailedException)
            {
                // A stored answer that no longer parses is skipped rather than breaking the page.
            }
        }

        return list;
    }

    private async Task<IReadOnlyList<string>> ReferencePhotosAsync(string account, CancellationToken cancellationToken) =>
    [
        .. (await reader.GetImagesAsync(account, cancellationToken).ConfigureAwait(false))
            .Where(i => i.Garments.Count > 0 && i.PreparedPath is not null)
            .Select(i => i.PreparedPath!)
            .Take(options.MaxReferencePhotos),
    ];
}
