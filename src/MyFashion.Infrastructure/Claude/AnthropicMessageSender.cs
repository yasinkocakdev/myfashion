using System.Net;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace MyFashion.Infrastructure.Claude;

/// <summary>
/// Sends requests to Claude with the official SDK. Uses the beta endpoint only for server-side fallback:
/// when the model declines, the server retries on a fallback model inside the same call.
/// </summary>
public sealed class AnthropicMessageSender(IClaudeKeyProvider keys, ClaudeOptions options, HttpClient? httpClient = null) : IClaudeMessageSender
{
    internal const string ServerSideFallbackBeta = "server-side-fallback-2026-07-01";

    public async Task<ClaudeReply> SendAsync(ClaudeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var key = await keys.GetKeyAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ClaudeException(ClaudeFailure.NoKey);
        }

        var parameters = await BuildParamsAsync(request, options, cancellationToken).ConfigureAwait(false);
        BetaMessage message;
        try
        {
            message = await CreateClient(key).Beta.Messages.Create(parameters, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (Map(ex) is { } kind)
        {
            throw new ClaudeException(kind, ex);
        }

        var stopReason = message.StopReason?.ToString() ?? string.Empty;
        if (stopReason.Contains("refusal", StringComparison.OrdinalIgnoreCase))
        {
            throw new ClaudeException(ClaudeFailure.Refused);
        }

        if (stopReason.Contains("max_tokens", StringComparison.OrdinalIgnoreCase) || stopReason.Contains("MaxTokens", StringComparison.Ordinal))
        {
            throw new ClaudeException(ClaudeFailure.Truncated);
        }

        var text = string.Concat(message.Content.Select(b => b.TryPickText(out var t) ? t.Text : string.Empty));
        return new ClaudeReply(text, new ClaudeUsage(message.Usage.InputTokens, message.Usage.OutputTokens), message.Model.ToString()?.Trim('"') ?? options.Model);
    }

    public async Task<bool> CheckKeyAsync(string key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        try
        {
            await CreateClient(key).Models.Retrieve(options.Model, cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (Map(ex) == ClaudeFailure.InvalidKey)
        {
            return false;
        }
        catch (Exception ex) when (Map(ex) is { } kind)
        {
            throw new ClaudeException(kind, ex);
        }
    }

    /// <summary>Builds the SDK request. Photos are read from disk and sent as base64 JPEG.</summary>
    internal static async Task<MessageCreateParams> BuildParamsAsync(ClaudeRequest request, ClaudeOptions options, CancellationToken cancellationToken)
    {
        List<BetaContentBlockParam> content = [];
        foreach (var image in request.Images)
        {
            var bytes = await File.ReadAllBytesAsync(image.Path, cancellationToken).ConfigureAwait(false);
            content.Add(new BetaImageBlockParam
            {
                Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(bytes), MediaType = MediaType.ImageJpeg },
            });
        }

        content.Add(new BetaTextBlockParam { Text = request.UserText });

        return new MessageCreateParams
        {
            Model = options.Model,
            MaxTokens = options.MaxTokens,
            System = request.System,
            Betas = [ServerSideFallbackBeta],
            Fallbacks = new Default(),
            OutputConfig = new BetaOutputConfig
            {
                Effort = ParseEffort(options.Effort),
                Format = new BetaJsonOutputFormat { Schema = ToSchema(request.Schema) },
            },
            Messages = [new BetaUserMessageParam { Content = content }],
        };
    }

    /// <summary>Maps SDK and network errors to a failure the user can act on; null for anything else.</summary>
    internal static ClaudeFailure? Map(Exception exception) => exception switch
    {
        AnthropicUnauthorizedException => ClaudeFailure.InvalidKey,
        AnthropicRateLimitException => ClaudeFailure.RateLimited,
        Anthropic5xxException => ClaudeFailure.Unavailable,
        AnthropicIOException => ClaudeFailure.Unavailable,
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } => ClaudeFailure.InvalidKey,
        HttpRequestException => ClaudeFailure.Unavailable,
        TaskCanceledException { InnerException: TimeoutException } => ClaudeFailure.Unavailable,
        _ => null,
    };

    private AnthropicClient CreateClient(string key) => httpClient is null
        ? new AnthropicClient { ApiKey = key }
        : new AnthropicClient { ApiKey = key, HttpClient = httpClient };

    private static Effort ParseEffort(string value) => value.ToUpperInvariant() switch
    {
        "LOW" => Effort.Low,
        "MEDIUM" => Effort.Medium,
        "MAX" => Effort.Max,
        _ => Effort.High,
    };

    private static Dictionary<string, JsonElement> ToSchema(System.Text.Json.Nodes.JsonObject schema) =>
        schema.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value));
}
