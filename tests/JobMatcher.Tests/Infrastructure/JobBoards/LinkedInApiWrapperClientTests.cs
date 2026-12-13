using System.Net;
using System.Text;
using JobMatcher.Infrastructure.JobBoards;

namespace JobMatcher.Tests.Infrastructure.JobBoards;

public sealed class LinkedInApiWrapperClientTests
{
    [Fact]
    public async Task GetLatestJobsAsync_ShouldParseValidPayload_WithVariantFieldNames()
    {
        const string payload = """
            [
              {
                "id": "li-1",
                "title": "Senior Software Engineer",
                "location": "Munich, Germany",
                "postedAt": "2026-02-23T10:00:00Z",
                "url": "https://www.linkedin.com/jobs/view/li-1",
                "company": "Acme",
                "raw": { "source": "wrapper" }
              },
              {
                "jobId": "li-2",
                "jobTitle": "Backend Engineer",
                "jobLocation": "Remote - Germany",
                "posted_at": 1761204000
              }
            ]
            """;

        using HttpClient httpClient = CreateHttpClient(payload);
        LinkedInApiWrapperClient client = new(httpClient, "https://example.com/jobs", apiKey: null);

        IReadOnlyList<Domain.Models.JobPosting> jobs = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.Equal(2, jobs.Count);
        Assert.Equal("LinkedIn", jobs[0].Source);
        Assert.Equal("li-1", jobs[0].SourceJobId);
        Assert.Equal("Senior Software Engineer", jobs[0].Title);
        Assert.Equal("Munich, Germany", jobs[0].Location);
        Assert.Equal(new DateTimeOffset(2026, 2, 23, 10, 0, 0, TimeSpan.Zero), jobs[0].PostedAtUtc);
        Assert.Equal("https://www.linkedin.com/jobs/view/li-1", jobs[0].JobUrl);

        Assert.Equal("li-2", jobs[1].SourceJobId);
        Assert.Equal("Backend Engineer", jobs[1].Title);
        Assert.Equal("Remote - Germany", jobs[1].Location);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1761204000), jobs[1].PostedAtUtc);
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldHandleMissingOptionalFields()
    {
        const string payload = """
            [
              {
                "id": "li-optional",
                "title": "Platform Engineer",
                "formattedLocation": "Munich, Germany",
                "postedAtUtc": "2026-02-23T07:30:00+00:00"
              }
            ]
            """;

        using HttpClient httpClient = CreateHttpClient(payload);
        LinkedInApiWrapperClient client = new(httpClient, "https://example.com/jobs", apiKey: "test-key");

        IReadOnlyList<Domain.Models.JobPosting> jobs = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.Single(jobs);
        Assert.Equal("li-optional", jobs[0].SourceJobId);
        Assert.Equal("Platform Engineer", jobs[0].Title);
        Assert.Equal("Munich, Germany", jobs[0].Location);
        Assert.Null(jobs[0].JobUrl);
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldSkipItemsWithUnparseablePostedAt()
    {
        const string payload = """
            [
              {
                "id": "li-bad",
                "title": "Software Engineer",
                "location": "Munich, Germany",
                "postedAt": "not-a-date"
              },
              {
                "id": "li-good",
                "title": "Full Stack Engineer",
                "location": "Remote - Germany",
                "postedAt": "2026-02-23T11:00:00Z"
              }
            ]
            """;

        using HttpClient httpClient = CreateHttpClient(payload);
        LinkedInApiWrapperClient client = new(httpClient, "https://example.com/jobs", apiKey: null);

        IReadOnlyList<Domain.Models.JobPosting> jobs = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.Single(jobs);
        Assert.Equal("li-good", jobs[0].SourceJobId);
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldThrowClearException_OnNonSuccessStatusCode()
    {
        using HttpClient httpClient = CreateHttpClient("{\"error\":\"unauthorized\"}", HttpStatusCode.Unauthorized);
        LinkedInApiWrapperClient client = new(httpClient, "https://example.com/jobs", apiKey: null);

        LinkedInApiWrapperClientException exception = await Assert.ThrowsAsync<LinkedInApiWrapperClientException>(() =>
            client.GetLatestJobsAsync(CancellationToken.None));

        Assert.Contains("401", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldRetryOnTransientStatusCode_AndEventuallySucceed()
    {
        const string payload = """
            [
              {
                "id": "li-retry",
                "title": "Software Engineer",
                "location": "Munich, Germany",
                "postedAt": "2026-02-23T10:00:00Z"
              }
            ]
            """;

        int attempts = 0;
        using HttpClient httpClient = CreateHttpClient((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;

            if (attempts == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("{\"error\":\"busy\"}", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        });

        LinkedInApiWrapperClient client = new(httpClient, "https://example.com/jobs", apiKey: null);

        IReadOnlyList<Domain.Models.JobPosting> jobs = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.Single(jobs);
        Assert.Equal("li-retry", jobs[0].SourceJobId);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldRetryOnHttpRequestException_AndEventuallySucceed()
    {
        const string payload = """
            [
              {
                "id": "li-network-retry",
                "title": "Backend Engineer",
                "location": "Remote - Germany",
                "postedAt": "2026-02-23T10:00:00Z"
              }
            ]
            """;

        int attempts = 0;
        using HttpClient httpClient = CreateHttpClient((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;

            if (attempts == 1)
            {
                throw new HttpRequestException("transient network");
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        });

        LinkedInApiWrapperClient client = new(httpClient, "https://example.com/jobs", apiKey: "test-key");

        IReadOnlyList<Domain.Models.JobPosting> jobs = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.Single(jobs);
        Assert.Equal("li-network-retry", jobs[0].SourceJobId);
        Assert.Equal(2, attempts);
    }

    private static HttpClient CreateHttpClient(string responseBody, HttpStatusCode statusCode = HttpStatusCode.OK)
    {
        return CreateHttpClient((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            HttpResponseMessage response = new(statusCode)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };

            return response;
        });
    }

    private static HttpClient CreateHttpClient(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
    {
        StubHttpMessageHandler messageHandler = new(handler);

        return new HttpClient(messageHandler);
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
            if (request.Headers.Authorization is not null)
            {
                Assert.Equal("Bearer", request.Headers.Authorization.Scheme);
            }

            return Task.FromResult(_handler(request, cancellationToken));
        }
    }
}
