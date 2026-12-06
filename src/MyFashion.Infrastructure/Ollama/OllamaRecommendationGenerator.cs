using System.Text.Json.Nodes;
using MyFashion.Core.Analysis;
using MyFashion.Core.Brands;
using MyFashion.Core.Profile;
using MyFashion.Core.Recommendations;

namespace MyFashion.Infrastructure.Ollama;

/// <summary>Asks the local model to be a stylist: style rules, a branded shopping list and outfit ideas.</summary>
public sealed class OllamaRecommendationGenerator(OllamaChatClient client, OllamaOptions options, BrandCatalog catalog) : IRecommendationGenerator
{
    internal const string SystemPrompt =
        """
        You are a personal stylist and the "eye" of someone who has no sense for fashion yet.
        You get a statistical summary of how another person dresses (palette, pieces, brands, models, formulas)
        and facts about the user who wants to look as good. Do not make the user copy that person:
        capture the vibe and the quality level, then give the user their own version.
        Rules:
        - Write every text field in Turkish, simply and concretely, as a friend who knows fashion would.
        - style_rules: 4 to 6 short rules that explain the style, for example the palette to stick to,
          the silhouettes and fits, the signature pieces, how pieces are combined and what this style avoids.
        - shopping_list: at most 10 items, most impactful first, priority 1 (buy first) to 3 (nice to have).
          For each item pick a brand from the allowed list when it fits, otherwise "". Respect the budget:
          mix price levels, and offer budget or mid brands when the budget is small or not specified.
          "why" is one short sentence. search_query is 2-6 plain Turkish shopping words describing the item (no URLs).
        - outfits: at most 6 complete outfits, each with 3-6 pieces described with color and type, an occasion and one short "why".
        - Never invent brands outside the allowed list, prices, links or facts about the person.
        Answer only with JSON that matches the schema.
        """;

    public async Task<Recommendations> GenerateAsync(StyleProfile profile, BrandInsights brands, UserPreferences preferences, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(brands);
        ArgumentNullException.ThrowIfNull(preferences);
        if (profile.IsEmpty)
        {
            return Recommendations.Empty;
        }

        var allowed = ProfilePromptWriter.AllowedBrands(profile, brands, catalog);
        OllamaMessage[] messages =
        [
            new("system", SystemPrompt),
            new("user", ProfilePromptWriter.Write(profile, brands, preferences, allowed)),
        ];
        var schema = BuildSchema(allowed);
        var allowedCatalog = new BrandCatalog(allowed);

        Exception? last = null;
        for (var attempt = 1; attempt <= Math.Max(1, options.MaxAttempts); attempt++)
        {
            try
            {
                var content = await client.ChatAsync(options.VisionModel, messages, schema, options.MaxRecommendationTokens, cancellationToken).ConfigureAwait(false);
                return RecommendationParser.Parse(content, preferences.Stores, allowedCatalog) with { GeneratedBy = options.VisionModel };
            }
            catch (OllamaException ex) when (ex.IsTransient)
            {
                last = ex;
            }
            catch (AnalysisFailedException ex)
            {
                last = ex;
            }
            catch (OllamaException ex)
            {
                throw new AnalysisFailedException(ex.Message, ex);
            }
        }

        throw new AnalysisFailedException(last?.Message ?? "Öneriler oluşturulamadı.", last!);
    }

    /// <summary>The brand field may only hold an allowed catalog brand or "" (enforced by the schema and again by the parser).</summary>
    internal static JsonObject BuildSchema(IReadOnlyList<BrandEntry> allowed)
    {
        var brandNames = new JsonArray([.. allowed.Select(b => (JsonNode)JsonValue.Create(b.Name)), JsonValue.Create(string.Empty)]);
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["style_rules"] = new JsonObject { ["type"] = "array", ["maxItems"] = 6, ["items"] = new JsonObject { ["type"] = "string" } },
                ["shopping_list"] = new JsonObject
                {
                    ["type"] = "array",
                    ["maxItems"] = RecommendationParser.MaxShoppingItems,
                    ["items"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["item"] = new JsonObject { ["type"] = "string" },
                            ["brand"] = new JsonObject { ["type"] = "string", ["enum"] = brandNames },
                            ["why"] = new JsonObject { ["type"] = "string" },
                            ["priority"] = new JsonObject { ["type"] = "integer", ["minimum"] = 1, ["maximum"] = 3 },
                            ["search_query"] = new JsonObject { ["type"] = "string" },
                        },
                        ["required"] = new JsonArray("item", "brand", "why", "priority", "search_query"),
                    },
                },
                ["outfits"] = new JsonObject
                {
                    ["type"] = "array",
                    ["maxItems"] = RecommendationParser.MaxOutfits,
                    ["items"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["name"] = new JsonObject { ["type"] = "string" },
                            ["pieces"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
                            ["occasion"] = new JsonObject { ["type"] = "string" },
                            ["why"] = new JsonObject { ["type"] = "string" },
                        },
                        ["required"] = new JsonArray("name", "pieces", "occasion", "why"),
                    },
                },
            },
            ["required"] = new JsonArray("style_rules", "shopping_list", "outfits"),
        };
    }
}
