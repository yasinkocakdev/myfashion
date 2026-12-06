using MyFashion.Core.Analysis;

namespace MyFashion.Core.Wardrobe;

/// <param name="Id">Database id.</param>
/// <param name="Sha256">Hash of the original upload, used to skip duplicates.</param>
/// <param name="ImagePath">The prepared JPEG, relative to the data root ("media/~me/...").</param>
/// <param name="UploadedAt">When the photo was added.</param>
/// <param name="Analysis">What the local model found; null when it could not analyze the photo.</param>
public sealed record WardrobePhoto(int Id, string Sha256, string ImagePath, DateTimeOffset UploadedAt, ImageAnalysis? Analysis);

public enum UploadRejection
{
    NotAnImage,
    TooLarge,
    TooMany,
    Duplicate,
}

/// <summary>The outcome for one uploaded file: either a stored photo or the reason it was rejected.</summary>
public sealed record UploadResult(string FileName, WardrobePhoto? Photo, UploadRejection? Rejected);

/// <summary>A saved style review: the model's answer (validated JSON) and what it cost.</summary>
public sealed record StyleReviewRecord(
    int Id,
    DateTimeOffset CreatedAt,
    string? ReferenceAccount,
    string Model,
    long InputTokens,
    long OutputTokens,
    string ResultJson);

/// <summary>The user's own photos and their review history.</summary>
public interface IWardrobeStore
{
    Task<WardrobePhoto?> FindBySha256Async(string sha256, CancellationToken cancellationToken);

    Task<WardrobePhoto> AddAsync(string sha256, string imagePath, ImageAnalysis? analysis, CancellationToken cancellationToken);

    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<WardrobePhoto>> ListAsync(CancellationToken cancellationToken);

    Task<StyleReviewRecord> AddReviewAsync(StyleReviewRecord review, CancellationToken cancellationToken);

    /// <summary>Newest first.</summary>
    Task<IReadOnlyList<StyleReviewRecord>> ListReviewsAsync(CancellationToken cancellationToken);
}

public static class WardrobeItems
{
    /// <summary>Distinct pieces across the photos: same category, type and color count as one piece.</summary>
    public static IReadOnlyList<Garment> From(IEnumerable<WardrobePhoto> photos)
    {
        ArgumentNullException.ThrowIfNull(photos);
        return
        [
            .. photos
                .SelectMany(p => p.Analysis?.Garments ?? [])
                .GroupBy(g => (g.Category, Type: g.Type.ToLowerInvariant(), Color: g.Color.ToLowerInvariant()))
                .Select(g => g.OrderByDescending(x => x.Confidence).First())
                .OrderBy(g => g.Category)
                .ThenBy(g => g.Type, StringComparer.Ordinal),
        ];
    }
}
