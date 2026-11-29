using System.Net.Http.Json;
using System.Text.Json;
using MyFashion.Core.Brands;

namespace MyFashion.Infrastructure.Brands;

/// <summary>
/// Finds unknown brands on Wikidata (free, no key). Sends only the brand text. Accepts a result only when its
/// description is about fashion, so "Benjamins" (a family name) is not mistaken for a brand.
/// </summary>
public sealed class WikidataBrandResearcher(HttpClient http) : IBrandResearcher
{
    /// <summary>Wikimedia asks automated clients to identify themselves. No personal data is included.</summary>
    public const string UserAgent = "myfashion/0.1 (local personal app; https://github.com/yasinkocakdev/myfashion)";

    private static readonly Uri Api = new("https://www.wikidata.org/w/api.php");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly string[] FashionWords =
    [
        "fashion", "clothing", "apparel", "streetwear", "sportswear", "footwear", "shoe", "brand", "designer",
        "luxury", "garment", "fashion house", "outerwear", "denim", "skateboard",
    ];

    public async Task<ExternalBrandInfo?> LookupAsync(string text, CancellationToken cancellationToken)
    {
        var query = BrandCatalog.Normalize(text);
        if (query.Length < 2 || query.Length > 60)
        {
            return null;
        }

        try
        {
            using var timeout = new CancellationTokenSource(Timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

            var search = await GetAsync<SearchReply>(
                $"?action=wbsearchentities&format=json&language=en&uselang=en&type=item&limit=7&search={Uri.EscapeDataString(query)}",
                linked.Token).ConfigureAwait(false);
            var hit = search?.Search?.FirstOrDefault(IsFashion);
            if (hit?.Id is null || !IsEntityId(hit.Id))
            {
                return null;
            }

            var entity = await GetAsync<EntityReply>(
                $"?action=wbgetentities&format=json&props=claims&ids={hit.Id}",
                linked.Token).ConfigureAwait(false);
            var website = entity?.Entities?.GetValueOrDefault(hit.Id)?.Claims?.GetValueOrDefault("P856")?
                .Select(c => c.Mainsnak?.Datavalue?.Value)
                .Select(v => v.HasValue && v.Value.ValueKind == JsonValueKind.String ? v.Value.GetString() : null)
                .Select(HttpsOrNull)
                .FirstOrDefault(u => u is not null);

            return new ExternalBrandInfo(
                Clean(hit.Label) ?? text.Trim(),
                Clean(hit.Description),
                website,
                new Uri($"https://www.wikidata.org/wiki/{hit.Id}"));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // Research is a bonus: offline or a Wikidata hiccup must never break the report.
            return null;
        }
    }

    internal static bool IsFashion(SearchItem item) =>
        item.Description is { } description
        && FashionWords.Any(word => description.Contains(word, StringComparison.OrdinalIgnoreCase));

    private async Task<T?> GetAsync<T>(string query, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Api, query));
        request.Headers.UserAgent.ParseAdd(UserAgent);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsEntityId(string id) => id.Length is > 1 and < 20 && id[0] == 'Q' && id[1..].All(char.IsAsciiDigit);

    private static Uri? HttpsOrNull(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;

    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var cleaned = new string([.. text.Where(c => !char.IsControl(c))]).Trim();
        return cleaned.Length > 120 ? cleaned[..120] : cleaned;
    }

    internal sealed record SearchReply(IReadOnlyList<SearchItem>? Search);

    internal sealed record SearchItem(string? Id, string? Label, string? Description);

    private sealed record EntityReply(Dictionary<string, Entity>? Entities);

    private sealed record Entity(Dictionary<string, List<Claim>>? Claims);

    private sealed record Claim(Snak? Mainsnak);

    private sealed record Snak(DataValue? Datavalue);

    private sealed record DataValue(JsonElement? Value);
}
