using System.Text.Json;

namespace JobMatcher.Infrastructure.Ai;

public static class GeminiResponseParser
{
    public static GeminiMatchPayload Parse(string responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
        {
            throw new GeminiAiMatcherException("Gemini response is empty.");
        }

        using JsonDocument responseDocument = JsonDocument.Parse(responseJson);
        JsonElement root = responseDocument.RootElement;

        if (!root.TryGetProperty("candidates", out JsonElement candidatesElement)
            || candidatesElement.ValueKind != JsonValueKind.Array
            || candidatesElement.GetArrayLength() == 0)
        {
            throw new GeminiAiMatcherException("Gemini response has no candidates.");
        }

        JsonElement candidate = candidatesElement[0];
        if (!candidate.TryGetProperty("content", out JsonElement contentElement)
            || !contentElement.TryGetProperty("parts", out JsonElement partsElement)
            || partsElement.ValueKind != JsonValueKind.Array)
        {
            throw new GeminiAiMatcherException("Gemini response content is malformed.");
        }

        string? textPayload = null;
        foreach (JsonElement partElement in partsElement.EnumerateArray())
        {
            if (!partElement.TryGetProperty("text", out JsonElement textElement))
            {
                continue;
            }

            string? value = textElement.GetString();
            if (!string.IsNullOrWhiteSpace(value))
            {
                textPayload = value;
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(textPayload))
        {
            throw new GeminiAiMatcherException("Gemini response text payload is missing.");
        }

        string jsonPayload = ExtractJsonPayload(textPayload);
        using JsonDocument payloadDocument = JsonDocument.Parse(jsonPayload);
        JsonElement payloadRoot = payloadDocument.RootElement;

        if (!payloadRoot.TryGetProperty("score", out JsonElement scoreElement))
        {
            throw new GeminiAiMatcherException("Gemini payload is missing score.");
        }

        int score = scoreElement.ValueKind switch
        {
            JsonValueKind.Number when scoreElement.TryGetInt32(out int scoreValue) => scoreValue,
            JsonValueKind.Number when scoreElement.TryGetDouble(out double scoreDoubleValue) => (int)Math.Round(scoreDoubleValue),
            _ => throw new GeminiAiMatcherException("Gemini payload score is not numeric.")
        };

        if (!payloadRoot.TryGetProperty("reason", out JsonElement reasonElement))
        {
            throw new GeminiAiMatcherException("Gemini payload is missing reason.");
        }

        string? reason = reasonElement.GetString();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new GeminiAiMatcherException("Gemini payload reason is empty.");
        }

        return new GeminiMatchPayload(score, reason.Trim());
    }

    private static string ExtractJsonPayload(string textPayload)
    {
        string trimmed = textPayload.Trim();

        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            int firstNewline = trimmed.IndexOf('\n');
            int lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (firstNewline >= 0 && lastFence > firstNewline)
            {
                trimmed = trimmed.Substring(firstNewline + 1, lastFence - firstNewline - 1).Trim();
            }
        }

        int startIndex = trimmed.IndexOf('{');
        int endIndex = trimmed.LastIndexOf('}');

        if (startIndex < 0 || endIndex < startIndex)
        {
            throw new GeminiAiMatcherException("Gemini response did not contain a JSON object.");
        }

        return trimmed.Substring(startIndex, endIndex - startIndex + 1);
    }
}

public sealed record GeminiMatchPayload(int Score, string Reason);
