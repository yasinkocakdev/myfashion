using MyFashion.Core.Analysis;
using MyFashion.Core.Application;
using MyFashion.Core.Brands;
using MyFashion.Core.Profile;
using MyFashion.Core.Recommendations;
using MyFashion.Core.Wardrobe;

namespace MyFashion.Infrastructure.Claude;

/// <summary>A saved review, parsed for display, with its estimated cost (zero for reviews done in Claude Code).</summary>
public sealed record SavedReview(StyleReviewRecord Record, StyleReview Review, decimal EstimatedUsd);

/// <summary>
/// Gathers what a review needs and saves results. Shared by the in-app API path and by reviews done in Claude Code
/// (tools/MyFashion.Cli), so both use the same photos, prompt, schema and validation.
/// </summary>
/// <param name="store">The user's photos and saved reviews.</param>
/// <param name="reader">Analyzed accounts, for the reference account.</param>
/// <param name="preferences">The user's settings.</param>
/// <param name="catalog">The brand catalog.</param>
/// <param name="options">Photo limits and prices.</param>
/// <param name="clock">Time source.</param>
/// <param name="brandInsights">Brand cards for the reference account (online research in the app, catalog only in the CLI).</param>
public sealed class StyleReviewWorkflow(
    IWardrobeStore store,
    IAnalysisReader reader,
    IPreferencesStore preferences,
    BrandCatalog catalog,
    ClaudeOptions options,
    TimeProvider clock,
    Func<StyleProfile, CancellationToken, Task<BrandInsights>> brandInsights)
{
    /// <summary>Model name stored for reviews written in Claude Code (covered by the user's subscription, no API cost).</summary>
    public const string ClaudeCodeModel = "claude-opus-5-5 · Claude Code";

    /// <summary>How many photos a review would use, shown before the user confirms.</summary>
    public async Task<(int Own, int Reference)> PhotosToSendAsync(string? referenceAccount, CancellationToken cancellationToken)
    {
        var own = (await store.ListAsync(cancellationToken).ConfigureAwait(false)).Count;
        var reference = referenceAccount is null ? 0 : (await ReferencePhotosAsync(referenceAccount, cancellationToken).ConfigureAwait(false)).Count;
        return (Math.Min(own, options.MaxOwnPhotos), Math.Min(reference, options.MaxReferencePhotos));
    }

    public async Task<ReviewInput> BuildInputAsync(string? referenceAccount, CancellationToken cancellationToken)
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
            profile = StyleProfileBuilder.Build(referenceAccount, await reader.GetImagesAsync(referenceAccount, cancellationToken).ConfigureAwait(false));
            brands = await brandInsights(profile, cancellationToken).ConfigureAwait(false);
            referencePhotos = await ReferencePhotosAsync(referenceAccount, cancellationToken).ConfigureAwait(false);
        }

        return new ReviewInput(photos, referenceAccount, profile, brands, referencePhotos, prefs, previous);
    }

    /// <summary>Validates an answer (from the API or written in Claude Code) and stores it.</summary>
    /// <exception cref="AnalysisFailedException">The answer is not valid review JSON; nothing is saved.</exception>
    public async Task<SavedReview> SaveAsync(string? referenceAccount, string json, string model, ClaudeUsage usage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(usage);
        var prefs = await preferences.GetAsync(cancellationToken).ConfigureAwait(false);
        var review = StyleReviewParser.Parse(json, prefs.Stores, catalog);
        if (review.Good.Count == 0 && review.Fix.Count == 0)
        {
            throw new AnalysisFailedException("Değerlendirmede ne iyi giden ne de düzeltilecek bir madde var; kaydedilmedi.");
        }

        var record = await store.AddReviewAsync(
            new StyleReviewRecord(0, clock.GetUtcNow(), referenceAccount, model, usage.InputTokens, usage.OutputTokens, json),
            cancellationToken).ConfigureAwait(false);
        return new SavedReview(record, review, usage.EstimatedUsd(options));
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
            catch (AnalysisFailedException)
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
