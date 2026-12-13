using JobMatcher.Application;
using JobMatcher.Domain.Models;
using JobMatcher.Infrastructure.Notifications;

namespace JobMatcher.Tests.Infrastructure.Notifications;

public sealed class TelegramMessageFormatterTests
{
    [Fact]
    public void Format_ShouldIncludeRequestedFields_ForEachMatch()
    {
        JobPosting posting = new(
            Source: "LinkedIn",
            SourceJobId: "li-101",
            Title: "Senior Software Engineer",
            Location: "Munich, Germany",
            PostedAtUtc: new DateTimeOffset(2026, 2, 23, 10, 0, 0, TimeSpan.Zero),
            RawPayload: "{}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-101");

        MatchResult match = new(posting, 92, "Strong .NET backend match.");
        JobMatchingRunResult runResult = new(
            [match],
            new JobMatchingRunSummary(Fetched: 3, Filtered: 1, DedupSkipped: 1, MatchedSuccess: 1, MatchFailures: 0));

        string message = TelegramMessageFormatter.Format(runResult);

        Assert.Contains("🚀 *JobMatcher Run Complete*", message, StringComparison.Ordinal);
        Assert.Contains("1. *Title:* Senior Software Engineer", message, StringComparison.Ordinal);
        Assert.Contains("*Match score:* `92/100`", message, StringComparison.Ordinal);
        Assert.Contains("*Description:* Strong .NET backend match.", message, StringComparison.Ordinal);
        Assert.Contains("*Link:* [Open job posting](https://www.linkedin.com/jobs/view/li-101)", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Format_ShouldPrintNaWhenJobLinkMissing()
    {
        JobPosting posting = new(
            Source: "LinkedIn",
            SourceJobId: "li-102",
            Title: "Platform Engineer",
            Location: "Remote",
            PostedAtUtc: new DateTimeOffset(2026, 2, 23, 10, 0, 0, TimeSpan.Zero),
            RawPayload: "{}");

        MatchResult match = new(posting, 80, "Good profile fit.");
        JobMatchingRunResult runResult = new(
            [match],
            new JobMatchingRunSummary(Fetched: 1, Filtered: 1, DedupSkipped: 0, MatchedSuccess: 1, MatchFailures: 0));

        string message = TelegramMessageFormatter.Format(runResult);

        Assert.Contains("*Link:* n/a", message, StringComparison.Ordinal);
    }
}
