using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;
using static System.StringComparison;

namespace JobMatcher.Infrastructure.JobBoards;

public sealed partial class IndeedDirectClient : IJobBoardClient
{
    private const int MaxAttempts = 3;
    private const int IndeedPageSize = 10;
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)];

    private readonly HttpClient _httpClient;
    private readonly IClock _clock;
    private readonly string _keywords;
    private readonly string _location;
    private readonly int _maxJobs;

    public IndeedDirectClient(HttpClient httpClient, IClock clock, string keywords, string location, int maxJobs)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _keywords = string.IsNullOrWhiteSpace(keywords) ? "software engineer" : keywords;
        _location = string.IsNullOrWhiteSpace(location) ? "Munich" : location;
        _maxJobs = maxJobs > 0 ? maxJobs : 25;
        _httpClient.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<string> keywordTerms = LinkedInDirectClient.ParseKeywordTerms(_keywords);
        List<JobPosting> jobs = [];
        HashSet<string> seenIds = new(StringComparer.OrdinalIgnoreCase);
        int pagesPerTerm = Math.Max(1, (_maxJobs + IndeedPageSize - 1) / IndeedPageSize);

        foreach (string keywordTerm in keywordTerms)
        {
            for (int pageIndex = 0; pageIndex < pagesPerTerm && jobs.Count < _maxJobs; pageIndex++)
            {
                string endpoint = BuildSearchEndpoint(keywordTerm, pageIndex * IndeedPageSize);
                string html = await FetchWithRetriesAsync(endpoint, cancellationToken);
                IReadOnlyList<JobPosting> parsed = ParseFromSearchHtml(html, _clock.UtcNow, _location, IndeedPageSize);
                int addedThisPage = 0;

                foreach (JobPosting posting in parsed)
                {
                    if (!seenIds.Add(posting.SourceJobId))
                    {
                        continue;
                    }

                    jobs.Add(posting);
                    addedThisPage++;
                    if (jobs.Count >= _maxJobs)
                    {
                        return jobs;
                    }
                }

                if (parsed.Count == 0 || addedThisPage == 0)
                {
                    break;
                }
            }
        }

        return jobs;
    }

    private string BuildSearchEndpoint(string keywordTerm, int start)
    {
        string query = Uri.EscapeDataString(keywordTerm);
        string location = Uri.EscapeDataString(_location);
        return $"https://de.indeed.com/jobs?q={query}&l={location}&fromage=1&sort=date&start={start}";
    }

    private async Task<string> FetchWithRetriesAsync(string endpoint, CancellationToken cancellationToken)
    {
        HttpStatusCode? failedStatusCode = null;
        string? failedBody = null;
        Exception? lastTransientException = null;

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, endpoint);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (X11; Linux x86_64) JobMatcherBot/1.0");

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
                string body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    return body;
                }

                if (IsTransientStatusCode(response.StatusCode) && attempt < MaxAttempts)
                {
                    await DelayBeforeRetryAsync(attempt, cancellationToken);
                    continue;
                }

                failedStatusCode = response.StatusCode;
                failedBody = body;
                break;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastTransientException = new TimeoutException("Indeed direct request timed out.");
                if (attempt < MaxAttempts)
                {
                    await DelayBeforeRetryAsync(attempt, cancellationToken);
                }
            }
            catch (HttpRequestException exception)
            {
                lastTransientException = exception;
                if (attempt < MaxAttempts)
                {
                    await DelayBeforeRetryAsync(attempt, cancellationToken);
                }
            }
        }

        if (lastTransientException is not null)
        {
            throw new IndeedDirectClientException("Indeed direct request failed after retries.", lastTransientException);
        }

        if (failedStatusCode is not null)
        {
            throw new IndeedDirectClientException(
                $"Indeed direct request failed with status {(int)failedStatusCode.Value} ({failedStatusCode.Value}). Response: {failedBody}");
        }

        throw new IndeedDirectClientException("Indeed direct request failed without response.");
    }

    public static IReadOnlyList<JobPosting> ParseFromSearchHtml(string html, DateTimeOffset nowUtc, string defaultLocation, int maxJobs)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        int limit = maxJobs > 0 ? maxJobs : 25;
        List<JobPosting> jobs = [];
        HashSet<string> seenIds = new(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in JobAnchorRegex().Matches(html))
        {
            string jobId = match.Groups["id"].Value.Trim();
            if (string.IsNullOrWhiteSpace(jobId) || !seenIds.Add(jobId))
            {
                continue;
            }

            string titleRaw = match.Groups["title"].Value;
            string title = CleanupText(string.IsNullOrWhiteSpace(titleRaw) ? match.Groups["inner"].Value : titleRaw);
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            string url = NormalizeUrl(match.Groups["url"].Value);
            string neighborhood = ExtractNeighborhood(html, match.Index, 500);
            string location = ExtractLocation(neighborhood, defaultLocation);
            DateTimeOffset postedAtUtc = ExtractPostedAt(neighborhood, nowUtc);

            jobs.Add(new JobPosting(
                Source: "Indeed",
                SourceJobId: jobId,
                Title: title,
                Location: location,
                PostedAtUtc: postedAtUtc,
                RawPayload: neighborhood,
                JobUrl: url));

            if (jobs.Count >= limit)
            {
                break;
            }
        }

        return jobs;
    }

    private static string ExtractNeighborhood(string html, int index, int radius)
    {
        int start = Math.Max(0, index - radius);
        int length = Math.Min(html.Length - start, radius * 2);
        return html.Substring(start, length);
    }

    private static string ExtractLocation(string text, string defaultLocation)
    {
        Match locationMatch = LocationRegex().Match(text);
        if (!locationMatch.Success)
        {
            return defaultLocation;
        }

        string value = CleanupText(locationMatch.Groups["value"].Value);
        return string.IsNullOrWhiteSpace(value) ? defaultLocation : value;
    }

    private static DateTimeOffset ExtractPostedAt(string text, DateTimeOffset nowUtc)
    {
        Match postedMatch = RelativePostedRegex().Match(CleanupText(text).ToLowerInvariant());
        if (!postedMatch.Success)
        {
            return nowUtc;
        }

        if (!int.TryParse(postedMatch.Groups["value"].Value, out int value) || value < 0)
        {
            return nowUtc;
        }

        string unit = postedMatch.Groups["unit"].Value;
        if (unit.StartsWith("minute", Ordinal) || unit.StartsWith("min", Ordinal))
        {
            return nowUtc.AddMinutes(-value);
        }

        if (unit.StartsWith("hour", Ordinal) || unit.StartsWith("stunde", Ordinal))
        {
            return nowUtc.AddHours(-value);
        }

        if (unit.StartsWith("day", Ordinal) || unit.StartsWith("tag", Ordinal))
        {
            return nowUtc.AddDays(-value);
        }

        return nowUtc;
    }

    private static string NormalizeUrl(string url)
    {
        string trimmed = url.Trim();
        if (trimmed.StartsWith("http", OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (trimmed.StartsWith("/", Ordinal))
        {
            return $"https://de.indeed.com{trimmed}";
        }

        return $"https://de.indeed.com/{trimmed}";
    }

    private static string CleanupText(string value)
    {
        string withoutTags = StripHtmlRegex().Replace(value, " ");
        string normalizedWhitespace = MultiWhitespaceRegex().Replace(withoutTags, " ");
        return WebUtility.HtmlDecode(normalizedWhitespace).Trim();
    }

    private static bool IsTransientStatusCode(HttpStatusCode statusCode)
    {
        int code = (int)statusCode;
        return statusCode == HttpStatusCode.RequestTimeout
            || statusCode == (HttpStatusCode)429
            || code >= 500;
    }

    private static Task DelayBeforeRetryAsync(int attempt, CancellationToken cancellationToken)
    {
        if (attempt > RetryDelays.Length)
        {
            return Task.CompletedTask;
        }

        return Task.Delay(RetryDelays[attempt - 1], cancellationToken);
    }

    [GeneratedRegex("<a[^>]*href=\"(?<url>[^\"]*(?:viewjob|rc/clk)[^\"]*jk=(?<id>[a-zA-Z0-9_-]+)[^\"]*)\"[^>]*(?:aria-label=\"(?<title>[^\"]+)\")?[^>]*>(?<inner>[\\s\\S]*?)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex JobAnchorRegex();

    [GeneratedRegex("(?:data-testid=\"text-location\"|companylocation)[^>]*>(?<value>[\\s\\S]*?)<", RegexOptions.IgnoreCase)]
    private static partial Regex LocationRegex();

    [GeneratedRegex("(?<value>\\d+)\\s*(?<unit>minutes?|mins?|hours?|days?|stunden?|stunde|tage|tag)", RegexOptions.IgnoreCase)]
    private static partial Regex RelativePostedRegex();

    [GeneratedRegex("<[^>]+>", RegexOptions.IgnoreCase)]
    private static partial Regex StripHtmlRegex();

    [GeneratedRegex("\\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
