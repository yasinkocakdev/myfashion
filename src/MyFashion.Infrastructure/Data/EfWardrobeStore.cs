using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using MyFashion.Core.Analysis;
using MyFashion.Core.Wardrobe;

namespace MyFashion.Infrastructure.Data;

public sealed class EfWardrobeStore(IDbContextFactory<MyFashionDbContext> factory, TimeProvider clock) : IWardrobeStore
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    public async Task<WardrobePhoto?> FindBySha256Async(string sha256, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entity = await db.WardrobePhotos.AsNoTracking().FirstOrDefaultAsync(p => p.Sha256 == sha256, cancellationToken).ConfigureAwait(false);
        return entity is null ? null : ToModel(entity);
    }

    public async Task<WardrobePhoto> AddAsync(string sha256, string imagePath, ImageAnalysis? analysis, CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entity = new WardrobePhotoEntity
        {
            Sha256 = sha256,
            ImagePath = imagePath,
            UploadedAtUtc = clock.GetUtcNow().UtcDateTime,
            AnalysisJson = analysis is null ? null : JsonSerializer.Serialize(analysis, Json),
        };
        db.WardrobePhotos.Add(entity);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToModel(entity);
    }

    public async Task<IReadOnlyList<WardrobePhoto>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entities = await db.WardrobePhotos.AsNoTracking().OrderByDescending(p => p.UploadedAtUtc).ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. entities.Select(ToModel)];
    }

    public async Task<StyleReviewRecord> AddReviewAsync(StyleReviewRecord review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entity = new StyleReviewEntity
        {
            CreatedAtUtc = review.CreatedAt.UtcDateTime,
            ReferenceAccount = review.ReferenceAccount,
            Model = review.Model,
            InputTokens = review.InputTokens,
            OutputTokens = review.OutputTokens,
            ResultJson = review.ResultJson,
        };
        db.StyleReviews.Add(entity);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return review with { Id = entity.Id };
    }

    public async Task<IReadOnlyList<StyleReviewRecord>> ListReviewsAsync(CancellationToken cancellationToken)
    {
        await using var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var entities = await db.StyleReviews.AsNoTracking().OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return
        [
            .. entities.Select(r => new StyleReviewRecord(
                r.Id, new DateTimeOffset(r.CreatedAtUtc, TimeSpan.Zero), r.ReferenceAccount, r.Model, r.InputTokens, r.OutputTokens, r.ResultJson)),
        ];
    }

    private static WardrobePhoto ToModel(WardrobePhotoEntity e) => new(
        e.Id,
        e.Sha256,
        e.ImagePath,
        new DateTimeOffset(DateTime.SpecifyKind(e.UploadedAtUtc, DateTimeKind.Utc)),
        e.AnalysisJson is null ? null : JsonSerializer.Deserialize<ImageAnalysis>(e.AnalysisJson, Json));
}
