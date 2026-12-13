using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Infrastructure.JobBoards;

public sealed class LinkedInMockClient : IJobBoardClient
{
    private static readonly DateTimeOffset ReferenceNowUtc = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<JobPosting> SampleJobs =
    [
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1001",
            Title: "Senior Software Engineer",
            Location: "Munich, Germany",
            PostedAtUtc: ReferenceNowUtc.AddHours(-2),
            RawPayload: "{\"id\":\"li-1001\",\"title\":\"Senior Software Engineer\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1001"),
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1002",
            Title: "Backend Developer (.NET)",
            Location: "Remote - Germany",
            PostedAtUtc: ReferenceNowUtc.AddHours(-6),
            RawPayload: "{\"id\":\"li-1002\",\"title\":\"Backend Developer (.NET)\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1002"),
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1003",
            Title: "Cloud Engineer",
            Location: "Berlin, Germany",
            PostedAtUtc: ReferenceNowUtc.AddHours(-4),
            RawPayload: "{\"id\":\"li-1003\",\"title\":\"Cloud Engineer\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1003"),
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1004",
            Title: "Office Manager",
            Location: "Munich, Germany",
            PostedAtUtc: ReferenceNowUtc.AddHours(-3),
            RawPayload: "{\"id\":\"li-1004\",\"title\":\"Office Manager\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1004"),
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1005",
            Title: "Platform Engineer",
            Location: "Munich, Germany",
            PostedAtUtc: ReferenceNowUtc.AddHours(-30),
            RawPayload: "{\"id\":\"li-1005\",\"title\":\"Platform Engineer\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1005"),
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1006",
            Title: "Software Entwickler",
            Location: "Remote - EU",
            PostedAtUtc: ReferenceNowUtc.AddHours(-10),
            RawPayload: "{\"id\":\"li-1006\",\"title\":\"Software Entwickler\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1006"),
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1007",
            Title: "Integration Engineer",
            Location: "Hamburg, Germany",
            PostedAtUtc: ReferenceNowUtc.AddHours(-1),
            RawPayload: "{\"id\":\"li-1007\",\"title\":\"Integration Engineer\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1007"),
        new(
            Source: "LinkedIn",
            SourceJobId: "li-1008",
            Title: "Principal Software Engineer - Remote",
            Location: "Germany",
            PostedAtUtc: ReferenceNowUtc.AddHours(-20),
            RawPayload: "{\"id\":\"li-1008\",\"title\":\"Principal Software Engineer - Remote\"}",
            JobUrl: "https://www.linkedin.com/jobs/view/li-1008")
    ];

    public Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(SampleJobs);
    }
}
