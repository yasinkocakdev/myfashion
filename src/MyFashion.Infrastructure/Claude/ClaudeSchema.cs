using System.Text.Json.Nodes;

namespace MyFashion.Infrastructure.Claude;

/// <summary>
/// Adapts a JSON schema to Claude structured outputs: every object is closed (additionalProperties: false)
/// and numeric, length and size limits are removed (the parsers enforce those limits instead).
/// </summary>
public static class ClaudeSchema
{
    private static readonly string[] UnsupportedKeywords = ["minimum", "maximum", "exclusiveMinimum", "exclusiveMaximum", "maxItems", "minLength", "maxLength", "multipleOf"];

    public static JsonObject Prepare(JsonObject schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var copy = (JsonObject)schema.DeepClone();
        Visit(copy);
        return copy;
    }

    private static void Visit(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var keyword in UnsupportedKeywords)
                {
                    obj.Remove(keyword);
                }

                if (obj["minItems"] is JsonValue min && min.TryGetValue<int>(out var minItems) && minItems > 1)
                {
                    obj.Remove("minItems");
                }

                if ((string?)obj["type"] == "object")
                {
                    obj["additionalProperties"] = false;
                }

                foreach (var (_, child) in obj.ToList())
                {
                    Visit(child);
                }

                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    Visit(child);
                }

                break;
        }
    }
}
