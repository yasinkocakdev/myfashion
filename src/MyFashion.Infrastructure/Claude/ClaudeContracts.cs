using System.Text.Json.Nodes;

namespace MyFashion.Infrastructure.Claude;

/// <summary>Settings for Claude. Nothing here is secret; the API key lives in <see cref="IClaudeKeyProvider"/>.</summary>
public sealed record ClaudeOptions
{
    public string Model { get; init; } = "claude-opus-5-5";

    /// <summary>low, medium, high, xhigh or max. Opus 5.5 defaults to medium, so it is set explicitly.</summary>
    public string Effort { get; init; } = "high";

    public int MaxTokens { get; init; } = 16000;

    /// <summary>Most of the user's own photos sent in one review.</summary>
    public int MaxOwnPhotos { get; init; } = 12;

    /// <summary>Most reference-account photos sent in one review.</summary>
    public int MaxReferencePhotos { get; init; } = 6;

    /// <summary>Most sample photos sent when writing a style guide for another account.</summary>
    public int MaxSamplePhotos { get; init; } = 12;

    /// <summary>Price per million input tokens, used only to show an estimate.</summary>
    public decimal InputUsdPerMillion { get; init; } = 4m;

    /// <summary>Price per million output tokens, used only to show an estimate.</summary>
    public decimal OutputUsdPerMillion { get; init; } = 20m;
}

/// <summary>A prepared JPEG on disk that will be sent to Claude.</summary>
public sealed record ClaudeImage(string Path);

/// <summary>One request: system prompt, user text, photos and the JSON schema the answer must follow.</summary>
public sealed record ClaudeRequest(string System, string UserText, IReadOnlyList<ClaudeImage> Images, JsonObject Schema);

public sealed record ClaudeUsage(long InputTokens, long OutputTokens)
{
    public decimal EstimatedUsd(ClaudeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return (InputTokens * options.InputUsdPerMillion + OutputTokens * options.OutputUsdPerMillion) / 1_000_000m;
    }
}

/// <param name="Json">The answer text, which the schema constrains to JSON.</param>
/// <param name="Usage">Tokens billed for this call.</param>
/// <param name="Model">The model that answered (a server-side fallback may differ from the requested one).</param>
public sealed record ClaudeReply(string Json, ClaudeUsage Usage, string Model);

/// <summary>Supplies the API key, or null when none is configured.</summary>
public interface IClaudeKeyProvider
{
    Task<string?> GetKeyAsync(CancellationToken cancellationToken);
}

/// <summary>Sends one request to Claude. Kept small so callers can be tested with a fake.</summary>
public interface IClaudeMessageSender
{
    /// <exception cref="ClaudeException">No key, invalid key, rate limit, outage, refusal or a cut-off answer.</exception>
    Task<ClaudeReply> SendAsync(ClaudeRequest request, CancellationToken cancellationToken);

    /// <summary>True when the key is accepted. Uses a free endpoint.</summary>
    Task<bool> CheckKeyAsync(string key, CancellationToken cancellationToken);
}

public enum ClaudeFailure
{
    NoKey,
    InvalidKey,
    RateLimited,
    Unavailable,
    Refused,
    Truncated,
}

/// <summary>A Claude call that did not produce an answer. The message is safe to show and never contains the key.</summary>
public sealed class ClaudeException : Exception
{
    public ClaudeException()
    {
    }

    public ClaudeException(string message)
        : base(message)
    {
    }

    public ClaudeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ClaudeException(ClaudeFailure kind, Exception? innerException = null)
        : base(MessageFor(kind), innerException) => Kind = kind;

    public ClaudeFailure Kind { get; }

    public static string MessageFor(ClaudeFailure kind) => kind switch
    {
        ClaudeFailure.NoKey => "Claude anahtarı yok. Ayarlar sayfasından ekleyebilirsin.",
        ClaudeFailure.InvalidKey => "Claude anahtarı geçersiz ya da süresi dolmuş. Ayarlar sayfasından yeni bir anahtar gir.",
        ClaudeFailure.RateLimited => "Claude şu an çok yoğun ya da kota doldu. Biraz sonra tekrar dene.",
        ClaudeFailure.Unavailable => "Claude şu an yanıt vermiyor. İnternet bağlantını kontrol edip biraz sonra tekrar dene.",
        ClaudeFailure.Refused => "Claude bu isteği yanıtlamadı. Farklı fotoğraflarla tekrar dene.",
        ClaudeFailure.Truncated => "Claude'un cevabı yarıda kesildi. Daha az fotoğrafla tekrar dene.",
        _ => "Claude ile ilgili beklenmeyen bir sorun oldu.",
    };
}
