using System.Net;
using System.Text;
using JobMatcher.Domain.Models;
using JobMatcher.Infrastructure.Ai;

namespace JobMatcher.Tests.Infrastructure.Ai;

public sealed class GeminiAiMatcherTests
{
    [Fact]
    public async Task MatchAsync_ShouldRetryOnTransientStatusCode_AndEventuallySucceed()
    {
        int attempts = 0;
        using HttpClient httpClient = CreateHttpClient((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;

            if (attempts == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Content = new StringContent("{\"error\":\"rate_limited\"}", Encoding.UTF8, "application/json")
                };
            }

            return CreateSuccessResponse(86, "Strong .NET fit for backend role.");
        });

        GeminiAiMatcher matcher = new(httpClient, "test-api-key", "gemini-2.5-flash");

        MatchResult result = await matcher.MatchAsync(CreateJobPosting("job-retry"), CreateCandidateProfile(), CancellationToken.None);

        Assert.Equal(86, result.Score);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task MatchAsync_ShouldRetryOnHttpRequestException_AndEventuallySucceed()
    {
        int attempts = 0;
        using HttpClient httpClient = CreateHttpClient((request, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            attempts++;

            if (attempts == 1)
            {
                throw new HttpRequestException("temporary network issue");
            }

            return CreateSuccessResponse(72, "Good skills overlap.");
        });

        GeminiAiMatcher matcher = new(httpClient, "test-api-key", "gemini-2.5-flash");

        MatchResult result = await matcher.MatchAsync(CreateJobPosting("job-network"), CreateCandidateProfile(), CancellationToken.None);

        Assert.Equal(72, result.Score);
        Assert.Equal(2, attempts);
    }

    private static HttpResponseMessage CreateSuccessResponse(int score, string reason)
    {
        string escapedReason = reason.Replace("\"", "\\\"", StringComparison.Ordinal);
        string payload = $$"""
            {
              "candidates": [
                {
                  "content": {
                    "parts": [
                      {
                        "text": "{\"score\": {{score}}, \"reason\": \"{{escapedReason}}\"}"
                      }
                    ]
                  }
                }
              ]
            }
            """;

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
    }

    private static HttpClient CreateHttpClient(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> handler)
    {
        StubHttpMessageHandler messageHandler = new(handler);
        return new HttpClient(messageHandler);
    }

    private static JobPosting CreateJobPosting(string sourceJobId)
    {
        return new JobPosting(
            Source: "LinkedIn",
            SourceJobId: sourceJobId,
            Title: "Software Engineer",
            Location: "Munich, Germany",
            PostedAtUtc: new DateTimeOffset(2026, 2, 23, 11, 0, 0, TimeSpan.Zero),
            RawPayload: "{}");
    }

    private static CandidateProfile CreateCandidateProfile()
    {
        return new CandidateProfile("Test Candidate", "Experienced .NET engineer", ["C#", ".NET"]);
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
}
