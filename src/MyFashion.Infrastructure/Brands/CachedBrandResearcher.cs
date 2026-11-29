using Microsoft.EntityFrameworkCore;
using MyFashion.Core.Brands;
using MyFashion.Infrastructure.Data;

namespace MyFashion.Infrastructure.Brands;

/// <summary>A remembered lookup (found or not), so the same text is not researched again for a while.</summary>
public sealed class BrandLookupEntity
{
    public required string Query { get; set; }

    public bool Found { get; set; }

    public string? Name { get; set; }

    public string? Description { get; set; }

    public string? Website { get; set; }

    public string? SourceUrl { get; set; }

    public DateTime CheckedAtUtc { get; set; }
}

/// <summary>Decorator: answers from SQLite when a lookup is younger than <c>maxAge</c>, otherwise asks the inner researcher and stores the answer.</summary>
public sealed class CachedBrandResearcher(
    IBrandResearcher inner,
    IDbContextFactory<MyFashionDbContext> contextFactory,
    TimeProvider clock,
    TimeSpan? maxAge = null) : IBrandResearcher
{
    private readonly TimeSpan _maxAge = maxAge ?? TimeSpan.FromDays(30);

    public async Task<ExternalBrandInfo?> LookupAsync(string text, CancellationToken cancellationToken)
    {
        var key = BrandCatalog.Normalize(text);
        if (key.Length == 0 || key.Length > 60)
        {
            return null;
        }

        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var cached = await db.BrandLookups.SingleOrDefaultAsync(b => b.Query == key, cancellationToken).ConfigureAwait(false);
            if (cached is not null && now - cached.CheckedAtUtc < _maxAge)
            {
                return ToInfo(cached);
            }

            var found = await inner.LookupAsync(text, cancellationToken).ConfigureAwait(false);
            cached ??= db.BrandLookups.Add(new BrandLookupEntity { Query = key }).Entity;
            cached.Found = found is not null;
            cached.Name = found?.Name;
            cached.Description = found?.Description;
            cached.Website = found?.Website?.AbsoluteUri;
            cached.SourceUrl = found?.SourceUrl.AbsoluteUri;
            cached.CheckedAtUtc = now;
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return found;
        }
    }

    private static ExternalBrandInfo? ToInfo(BrandLookupEntity entity) =>
        entity.Found && entity.Name is not null && entity.SourceUrl is not null
            ? new ExternalBrandInfo(
                entity.Name,
                entity.Description,
                entity.Website is null ? null : new Uri(entity.Website),
                new Uri(entity.SourceUrl))
            : null;
}
