using JobMatcher.Infrastructure.JobBoards;

namespace JobMatcher.Tests.Infrastructure.JobBoards;

public sealed class IndeedDirectClientTests
{
    [Fact]
    public void ParseFromSearchHtml_ShouldParseExpectedFields()
    {
        const string html = """
            <div>
              <a href="/viewjob?jk=abc123" aria-label="Backend Engineer C#">
                Backend Engineer C#
              </a>
              <div data-testid="text-location">Munich, Bavaria</div>
              <span>2 hours ago</span>
            </div>
            """;

        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

        IReadOnlyList<Domain.Models.JobPosting> jobs = IndeedDirectClient.ParseFromSearchHtml(html, now, "Munich", 25);

        Assert.Single(jobs);
        Assert.Equal("abc123", jobs[0].SourceJobId);
        Assert.Equal("Backend Engineer C#", jobs[0].Title);
        Assert.Equal("Munich, Bavaria", jobs[0].Location);
        Assert.Equal(now.AddHours(-2), jobs[0].PostedAtUtc);
        Assert.Equal("https://de.indeed.com/viewjob?jk=abc123", jobs[0].JobUrl);
    }

    [Fact]
    public void ParseFromSearchHtml_ShouldUseDefaultLocation_WhenNotPresent()
    {
        const string html = """
            <div>
              <a href="/rc/clk?jk=def456" aria-label="Platform Engineer">
                Platform Engineer
              </a>
            </div>
            """;

        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

        IReadOnlyList<Domain.Models.JobPosting> jobs = IndeedDirectClient.ParseFromSearchHtml(html, now, "Munich", 25);

        Assert.Single(jobs);
        Assert.Equal("Munich", jobs[0].Location);
        Assert.Equal(now, jobs[0].PostedAtUtc);
    }
}
