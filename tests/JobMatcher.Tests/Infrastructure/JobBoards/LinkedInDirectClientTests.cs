using System.Net;
using JobMatcher.Domain.Contracts;
using JobMatcher.Infrastructure.JobBoards;

namespace JobMatcher.Tests.Infrastructure.JobBoards;

public sealed class LinkedInDirectClientTests
{
    [Fact]
    public void ParseKeywordTerms_ShouldKeepPhraseTerms_WhenSeparatedByDelimiters()
    {
        IReadOnlyList<string> terms = LinkedInDirectClient.ParseKeywordTerms("software engineer; c# developer; .net engineer; backend developer");

        Assert.Equal(4, terms.Count);
        Assert.Contains("software engineer", terms, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("c# developer", terms, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(".net engineer", terms, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("backend developer", terms, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseKeywordTerms_ShouldSupportCommaPipeAndNewLineAndDeduplicate()
    {
        IReadOnlyList<string> terms = LinkedInDirectClient.ParseKeywordTerms("backend engineer,backend engineer|c# developer\nplatform engineer");

        Assert.Equal(3, terms.Count);
        Assert.Contains("backend engineer", terms, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("c# developer", terms, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("platform engineer", terms, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseFromSearchHtml_ShouldParseExpectedFields()
    {
        const string html = """
            <ul>
              <li data-entity-urn="urn:li:jobPosting:12345">
                <a href="/jobs/view/12345">open</a>
                <h3 class="base-search-card__title">Senior Software Engineer</h3>
                <span class="job-search-card__location">Munich, Bavaria, Germany</span>
                <time datetime="2026-02-23T10:00:00Z">2 hours ago</time>
              </li>
            </ul>
            """;

        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

        IReadOnlyList<Domain.Models.JobPosting> jobs = LinkedInDirectClient.ParseFromSearchHtml(html, now, 25);

        Assert.Single(jobs);
        Assert.Equal("12345", jobs[0].SourceJobId);
        Assert.Equal("Senior Software Engineer", jobs[0].Title);
        Assert.Equal("Munich, Bavaria, Germany", jobs[0].Location);
        Assert.Equal(new DateTimeOffset(2026, 2, 23, 10, 0, 0, TimeSpan.Zero), jobs[0].PostedAtUtc);
        Assert.Equal("https://www.linkedin.com/jobs/view/12345", jobs[0].JobUrl);
    }

    [Fact]
    public void ParseFromSearchHtml_ShouldParseRelativeTime_WhenDatetimeMissing()
    {
        const string html = """
            <ul>
              <li data-entity-urn="urn:li:jobPosting:98765">
                <a href="/jobs/view/98765">open</a>
                <h3 class="base-search-card__title">Backend Engineer</h3>
                <span class="job-search-card__location">Remote</span>
                <time>3 hours ago</time>
              </li>
            </ul>
            """;

        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

        IReadOnlyList<Domain.Models.JobPosting> jobs = LinkedInDirectClient.ParseFromSearchHtml(html, now, 25);

        Assert.Single(jobs);
        Assert.Equal(now.AddHours(-3), jobs[0].PostedAtUtc);
    }

    [Fact]
    public void ParseFromSearchHtml_ShouldSkipInvalidOrDuplicateCards()
    {
        const string html = """
            <ul>
              <li data-entity-urn="urn:li:jobPosting:11111">
                <a href="/jobs/view/11111">open</a>
                <h3 class="base-search-card__title">Software Engineer</h3>
                <span class="job-search-card__location">Munich</span>
                <time>1 day ago</time>
              </li>
              <li data-entity-urn="urn:li:jobPosting:11111">
                <a href="/jobs/view/11111">open</a>
                <h3 class="base-search-card__title">Software Engineer</h3>
                <span class="job-search-card__location">Munich</span>
                <time>1 day ago</time>
              </li>
              <li>
                <h3 class="base-search-card__title">Missing Id</h3>
                <span class="job-search-card__location">Munich</span>
                <time>1 day ago</time>
              </li>
            </ul>
            """;

        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

        IReadOnlyList<Domain.Models.JobPosting> jobs = LinkedInDirectClient.ParseFromSearchHtml(html, now, 25);

        Assert.Single(jobs);
        Assert.Equal("11111", jobs[0].SourceJobId);
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldReturnPartialResults_WhenRateLimited()
    {
        const string firstPageHtml = """
            <ul>
              <li data-entity-urn="urn:li:jobPosting:12345">
                <a href="/jobs/view/12345">open</a>
                <h3 class="base-search-card__title">Senior Software Engineer</h3>
                <span class="job-search-card__location">Munich, Bavaria, Germany</span>
                <time datetime="2026-02-23T10:00:00Z">2 hours ago</time>
              </li>
            </ul>
            """;

        const string authWallBody = "<html><body>authwall sessionRedirect</body></html>";
        int calls = 0;
        HttpClient httpClient = CreateHttpClient((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            calls++;

            if (calls == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(firstPageHtml)
                };
            }

            return new HttpResponseMessage((HttpStatusCode)429)
            {
                Content = new StringContent(authWallBody)
            };
        });

        LinkedInDirectClient client = new(
            httpClient,
            new FakeClock(new DateTimeOffset(2026, 2, 23, 12, 0, 0, TimeSpan.Zero)),
            "software engineer",
            "Munich",
            maxJobs: 50,
            maxPagesPerTerm: 3,
            minFilteredCandidates: 5,
            maxDescriptionFetches: 5,
            requestDelayMinMs: 5,
            requestDelayMaxMs: 5,
            throttleCooldownMinMs: 5,
            throttleCooldownMaxMs: 5,
            maxThrottleRetriesPerPage: 1,
            maxThrottleEventsPerRun: 10,
            exhaustiveMode: false,
            maxConsecutiveNoNewPages: 2);

        IReadOnlyList<Domain.Models.JobPosting> jobs = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.Single(jobs);
        Assert.Equal("12345", jobs[0].SourceJobId);
        Assert.True(calls >= 2);
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldRetryThrottledPageAndContinue()
    {
        const string firstPageHtml = """
            <ul>
              <li data-entity-urn="urn:li:jobPosting:12345">
                <a href="/jobs/view/12345">open</a>
                <h3 class="base-search-card__title">Senior Software Engineer</h3>
                <span class="job-search-card__location">Munich, Bavaria, Germany</span>
                <time datetime="2026-02-23T10:00:00Z">2 hours ago</time>
              </li>
            </ul>
            """;

        int calls = 0;
        HttpClient httpClient = CreateHttpClient((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            calls++;

            if (calls <= 2)
            {
                return new HttpResponseMessage((HttpStatusCode)429)
                {
                    Content = new StringContent("<html><body>authwall sessionRedirect</body></html>")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(firstPageHtml)
            };
        });

        LinkedInDirectClient client = new(
            httpClient,
            new FakeClock(new DateTimeOffset(2026, 2, 23, 12, 0, 0, TimeSpan.Zero)),
            "software engineer",
            "Munich",
            maxJobs: 25,
            maxPagesPerTerm: 1,
            minFilteredCandidates: 1,
            maxDescriptionFetches: 0,
            requestDelayMinMs: 5,
            requestDelayMaxMs: 5,
            throttleCooldownMinMs: 5,
            throttleCooldownMaxMs: 5,
            maxThrottleRetriesPerPage: 3,
            maxThrottleEventsPerRun: 10,
            exhaustiveMode: false,
            maxConsecutiveNoNewPages: 2);

        IReadOnlyList<Domain.Models.JobPosting> jobs = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.Single(jobs);
        Assert.Equal("12345", jobs[0].SourceJobId);
        Assert.True(calls >= 3);
    }

    private static HttpClient CreateHttpClient(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
    {
        return new HttpClient(new StubHttpMessageHandler(handler));
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_handler(request, cancellationToken));
        }
    }

    private sealed class FakeClock : IClock
    {
        public FakeClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
