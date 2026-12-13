using System.Text;
using JobMatcher.Application;

namespace JobMatcher.Infrastructure.Notifications;

public static class TelegramMessageFormatter
{
    private const int MaxMessageLength = 4000;

    public static string Format(JobMatchingRunResult runResult, int topCount = 20)
    {
        StringBuilder builder = new();
        builder.AppendLine("🚀 *JobMatcher Run Complete*");
        builder.AppendLine("📊 *Summary*");
        builder.AppendLine($"Fetched: `{runResult.Summary.Fetched}` | Filtered: `{runResult.Summary.Filtered}`");
        builder.AppendLine($"Dedup skipped: `{runResult.Summary.DedupSkipped}` | Matched: `{runResult.Summary.MatchedSuccess}` | Failures: `{runResult.Summary.MatchFailures}`");
        builder.AppendLine();

        if (runResult.Results.Count == 0)
        {
            builder.AppendLine("😕 _No matches found this run._");
            return builder.ToString();
        }

        builder.AppendLine("🏆 *Top Matches*");
        int rank = 1;
        foreach (var result in runResult.Results.Take(topCount))
        {
            string link = string.IsNullOrWhiteSpace(result.JobPosting.JobUrl)
                ? "n/a"
                : result.JobPosting.JobUrl;

            builder.AppendLine($"{rank}. *Title:* {EscapeMarkdown(result.JobPosting.Title)}");
            builder.AppendLine($"*Match score:* `{result.Score}/100`");
            builder.AppendLine($"*Description:* {EscapeMarkdown(result.Reason)}");
            builder.AppendLine($"*Link:* {FormatLink(link)}");
            builder.AppendLine();
            rank++;
        }

        string message = builder.ToString();
        if (message.Length <= MaxMessageLength)
        {
            return message;
        }

        return message[..(MaxMessageLength - 3)] + "...";
    }

    private static string FormatLink(string value)
    {
        if (string.Equals(value, "n/a", StringComparison.OrdinalIgnoreCase))
        {
            return "n/a";
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out _))
        {
            return $"[Open job posting]({value})";
        }

        return EscapeMarkdown(value);
    }

    private static string EscapeMarkdown(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("*", "\\*", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("`", "\\`", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal)
            .Replace("]", "\\]", StringComparison.Ordinal)
            .Replace("(", "\\(", StringComparison.Ordinal)
            .Replace(")", "\\)", StringComparison.Ordinal);
    }
}
