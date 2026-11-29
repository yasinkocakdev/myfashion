using Microsoft.EntityFrameworkCore;
using MyFashion.Core.Analysis;
using MyFashion.Core.Wardrobe;
using MyFashion.Infrastructure.Data;

namespace MyFashion.Tests.Infrastructure;

public sealed class EfWardrobeStoreTests : IDisposable
{
    private readonly SqliteTestDatabase _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Round_trips_photos_with_analysis_and_reviews_newest_first()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new EfWardrobeStore(_db, TimeProvider.System);
        var analysis = new ImageAnalysis(true,
            [new Garment(GarmentCategory.Bottom, "jeans", "denim", GarmentPattern.Solid, GarmentFit.Regular, "Levi's", BrandEvidence.Logo, 0.8, "501")],
            ["casual"]);

        await store.AddAsync("aa", "media/~me/aa.jpg", analysis, ct);
        await store.AddAsync("bb", "media/~me/bb.jpg", null, ct);
        var first = await store.AddReviewAsync(new StyleReviewRecord(0, DateTimeOffset.UtcNow.AddMinutes(-5), "hesap", "claude-opus-5-5", 10, 2, "{}"), ct);
        await store.AddReviewAsync(new StyleReviewRecord(0, DateTimeOffset.UtcNow, null, "claude-opus-5-5", 20, 4, "{\"a\":1}"), ct);

        var photos = await store.ListAsync(ct);
        Assert.Equal(["bb", "aa"], photos.Select(p => p.Sha256));
        Assert.Equal("501", photos[1].Analysis!.Garments[0].Model);
        Assert.Equal(GarmentCategory.Bottom, photos[1].Analysis!.Garments[0].Category);
        Assert.Null(photos[0].Analysis);
        Assert.NotNull(await store.FindBySha256Async("aa", ct));
        Assert.True(first.Id > 0);
        var reviews = await store.ListReviewsAsync(ct);
        Assert.Equal(["{\"a\":1}", "{}"], reviews.Select(r => r.ResultJson));
    }

    [Fact]
    public async Task Sha256_is_unique()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new EfWardrobeStore(_db, TimeProvider.System);
        await store.AddAsync("same", "media/~me/a.jpg", null, ct);

        await Assert.ThrowsAsync<DbUpdateException>(() => store.AddAsync("same", "media/~me/b.jpg", null, ct));
    }
}
