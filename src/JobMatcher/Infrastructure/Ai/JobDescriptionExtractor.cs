using System.Text.Json;
using System.Text.RegularExpressions;
using JobMatcher.Domain.Models;

namespace JobMatcher.Infrastructure.Ai;

internal static partial class JobDescriptionExtractor
{
    private static readonly string[] DescriptionKeys =
    [
        "description",
        "jobDescription",
        "descriptionText",
        "snippet",
        "summary",
        "body"
    ];

    public static string Extract(JobPosting jobPosting)
    {
        if (TryExtractFromJson(jobPosting.RawPayload, out string description))
        {
            return description;
        }

        string plainText = ToPlainText(jobPosting.RawPayload);
        if (!string.IsNullOrWhiteSpace(plainText))
        {
            return plainText;
        }

        return "n/a";
    }

    private static bool TryExtractFromJson(string rawPayload, out string description)
    {
        description = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPayload))
        {
            return false;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(rawPayload);
            return TryFindDescription(document.RootElement, out description);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryFindDescription(JsonElement element, out string description)
    {
        description = string.Empty;
        string bestCandidate = string.Empty;

        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (string key in DescriptionKeys)
            {
                if (!element.TryGetProperty(key, out JsonElement value) || value.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                string candidate = value.GetString() ?? string.Empty;
                candidate = ToPlainText(candidate);
                if (!string.IsNullOrWhiteSpace(candidate) && candidate.Length > bestCandidate.Length)
                {
                    bestCandidate = candidate;
                }
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!TryFindDescription(property.Value, out string nestedCandidate)
                    || string.IsNullOrWhiteSpace(nestedCandidate)
                    || nestedCandidate.Length <= bestCandidate.Length)
                {
                    continue;
                }

                bestCandidate = nestedCandidate;
            }

            if (!string.IsNullOrWhiteSpace(bestCandidate))
            {
                description = bestCandidate;
                return true;
            }

            return false;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement child in element.EnumerateArray())
            {
                if (!TryFindDescription(child, out string nestedCandidate)
                    || string.IsNullOrWhiteSpace(nestedCandidate)
                    || nestedCandidate.Length <= bestCandidate.Length)
                {
                    continue;
                }

                bestCandidate = nestedCandidate;
            }

            if (!string.IsNullOrWhiteSpace(bestCandidate))
            {
                description = bestCandidate;
                return true;
            }
        }

        return false;
    }

    private static string ToPlainText(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string withoutTags = HtmlTagRegex().Replace(value, " ");
        string normalized = MultiWhitespaceRegex().Replace(withoutTags, " ").Trim();
        return normalized;
    }

    [GeneratedRegex("<[^>]+>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex("\\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
