using System.Text.Json;

namespace JobMatcher.Infrastructure.Ai;

public static class OpencodeCliResponseParser
{
    public static string? ExtractSessionId(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        if (TryParseJsonDocument(output, out JsonDocument? document) && document is not null)
        {
            using (document)
            {
                if (TryFindSessionIdInElement(document.RootElement, out string sessionId))
                {
                    return sessionId;
                }
            }
        }

        string[] lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string line in lines)
        {
            if (!TryParseJsonDocument(line, out document) || document is null)
            {
                continue;
            }

            using (document)
            {
                if (TryFindSessionIdInElement(document.RootElement, out string sessionId))
                {
                    return sessionId;
                }
            }
        }

        return null;
    }

    public static OpencodeCliMatchPayload Parse(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            throw new OpencodeCliAiMatcherException("OpenCode CLI output is empty.");
        }

        if (TryParseJson(output, out OpencodeCliMatchPayload payload))
        {
            return payload;
        }

        List<string> textCandidates = [];
        string[] lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string line in lines)
        {
            if (!TryParseJson(line, out payload))
            {
                continue;
            }

            return payload;
        }

        foreach (string line in lines)
        {
            if (!TryParseJsonDocument(line, out JsonDocument? jsonDocument))
            {
                continue;
            }

            if (jsonDocument is null)
            {
                continue;
            }

            using (jsonDocument)
            {
                CollectTextNodes(jsonDocument.RootElement, textCandidates);
            }
        }

        if (textCandidates.Count > 0)
        {
            string combinedText = string.Join('\n', textCandidates);
            if (TryParsePayloadText(combinedText, out payload))
            {
                return payload;
            }
        }

        if (TryParsePayloadText(output, out payload))
        {
            return payload;
        }

        throw new OpencodeCliAiMatcherException("Could not parse score/reason from OpenCode CLI output.");
    }

    private static bool TryParseJson(string value, out OpencodeCliMatchPayload payload)
    {
        payload = new OpencodeCliMatchPayload(0, string.Empty);
        if (!TryParseJsonDocument(value, out JsonDocument? document))
        {
            return false;
        }

        if (document is null)
        {
            return false;
        }

        using (document)
        {
            return TryFindPayloadInElement(document.RootElement, out payload);
        }
    }

    private static bool TryParseJsonDocument(string value, out JsonDocument? document)
    {
        try
        {
            document = JsonDocument.Parse(value);
            return true;
        }
        catch
        {
            document = null;
            return false;
        }
    }

    private static bool TryParsePayloadText(string text, out OpencodeCliMatchPayload payload)
    {
        payload = new OpencodeCliMatchPayload(0, string.Empty);
        string candidate = ExtractJsonPayload(text);
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        if (!TryParseJson(candidate, out payload))
        {
            return false;
        }

        return true;
    }

    private static bool TryFindPayloadInElement(JsonElement element, out OpencodeCliMatchPayload payload)
    {
        payload = new OpencodeCliMatchPayload(0, string.Empty);

        if (element.ValueKind == JsonValueKind.Object)
        {
            if (TryBuildPayload(element, out payload))
            {
                return true;
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (TryFindPayloadInElement(property.Value, out payload))
                {
                    return true;
                }
            }

            return false;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                if (TryFindPayloadInElement(child, out payload))
                {
                    return true;
                }
            }

            return false;
        }

        return false;
    }

    private static bool TryFindSessionIdInElement(JsonElement element, out string sessionId)
    {
        sessionId = string.Empty;

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if ((property.NameEquals("sessionID") || property.NameEquals("sessionId"))
                    && property.Value.ValueKind == JsonValueKind.String)
                {
                    string? value = property.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        sessionId = value;
                        return true;
                    }
                }

                if (TryFindSessionIdInElement(property.Value, out sessionId))
                {
                    return true;
                }
            }

            return false;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                if (TryFindSessionIdInElement(child, out sessionId))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryBuildPayload(JsonElement element, out OpencodeCliMatchPayload payload)
    {
        payload = new OpencodeCliMatchPayload(0, string.Empty);
        if (!element.TryGetProperty("score", out JsonElement scoreElement)
            || !element.TryGetProperty("reason", out JsonElement reasonElement))
        {
            return false;
        }

        int score;
        if (scoreElement.ValueKind == JsonValueKind.Number)
        {
            if (!scoreElement.TryGetInt32(out score))
            {
                score = (int)Math.Round(scoreElement.GetDouble());
            }
        }
        else
        {
            return false;
        }

        if (reasonElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        string reason = reasonElement.GetString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reason))
        {
            return false;
        }

        payload = new OpencodeCliMatchPayload(score, reason.Trim());
        return true;
    }

    private static void CollectTextNodes(JsonElement element, List<string> accumulator)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            string value = element.GetString() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(value))
            {
                accumulator.Add(value);
            }

            return;
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                CollectTextNodes(property.Value, accumulator);
            }

            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                CollectTextNodes(child, accumulator);
            }
        }
    }

    private static string ExtractJsonPayload(string value)
    {
        string trimmed = value.Trim();
        int fenceIndex = trimmed.IndexOf("```");
        if (fenceIndex >= 0)
        {
            int firstBraceInFence = trimmed.IndexOf('{', fenceIndex);
            if (firstBraceInFence >= 0)
            {
                trimmed = trimmed[firstBraceInFence..];
            }
        }

        int start = trimmed.IndexOf('{');
        int end = trimmed.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return string.Empty;
        }

        return trimmed[start..(end + 1)];
    }
}

public sealed record OpencodeCliMatchPayload(int Score, string Reason);
