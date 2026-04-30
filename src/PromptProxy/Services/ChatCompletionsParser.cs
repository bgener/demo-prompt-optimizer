using System.Text;
using System.Text.Json;

namespace PromptProxy.Services;

internal static class ChatCompletionsParser
{
    internal static string? ExtractContent(JsonElement root)
    {
        if (!root.TryGetProperty("choices", out JsonElement choices) || choices.GetArrayLength() == 0)
            return null;

        if (!choices[0].TryGetProperty("message", out JsonElement message))
            return null;

        if (!message.TryGetProperty("content", out JsonElement content))
            return null;

        return content.ValueKind switch
        {
            JsonValueKind.String => content.GetString(),
            JsonValueKind.Array => ExtractTextFromParts(content),
            _ => null
        };
    }

    private static string? ExtractTextFromParts(JsonElement array)
    {
        StringBuilder sb = new();
        foreach (JsonElement item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("type", out JsonElement type)
                && type.GetString() == "text"
                && item.TryGetProperty("text", out JsonElement text))
            {
                sb.Append(text.GetString());
            }
        }
        return sb.Length == 0 ? null : sb.ToString();
    }
}
