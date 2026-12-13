using JobMatcher.Infrastructure.JobBoards;

namespace JobMatcher.Tests.Infrastructure.JobBoards;

public sealed class XingDirectClientTests
{
    [Fact]
    public void ParseFromSearchHtml_ShouldParseExpectedFields()
    {
        const string html = """
            <section>
              <a href="/jobs/backend-engineer-csharp-98765">Backend Engineer C#</a>
              <span class="location">Munich, Bavaria</span>
              <time datetime="2026-02-23T08:00:00Z">4 hours ago</time>
            </section>
            """;

        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

        IReadOnlyList<Domain.Models.JobPosting> jobs = XingDirectClient.ParseFromSearchHtml(html, now, "Munich", 25);

        Assert.Single(jobs);
        Assert.Equal("98765", jobs[0].SourceJobId);
        Assert.Equal("Backend Engineer C#", jobs[0].Title);
        Assert.Equal("Munich, Bavaria", jobs[0].Location);
        Assert.Equal(new DateTimeOffset(2026, 2, 23, 8, 0, 0, TimeSpan.Zero), jobs[0].PostedAtUtc);
        Assert.Equal("https://www.xing.com/jobs/backend-engineer-csharp-98765", jobs[0].JobUrl);
    }

    [Fact]
    public void ParseFromSearchHtml_ShouldUseDefaultLocation_WhenMissing()
    {
        const string html = """
            <section>
              <a href="/jobs/fullstack-engineer-12345">Fullstack Engineer</a>
            </section>
            """;

        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

        IReadOnlyList<Domain.Models.JobPosting> jobs = XingDirectClient.ParseFromSearchHtml(html, now, "Munich", 25);

        Assert.Single(jobs);
        Assert.Equal("Munich", jobs[0].Location);
        Assert.Equal(now, jobs[0].PostedAtUtc);
    }
}
