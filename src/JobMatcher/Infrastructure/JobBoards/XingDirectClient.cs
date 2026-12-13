using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;
using static System.StringComparison;

namespace JobMatcher.Infrastructure.JobBoards;

public sealed partial class XingDirectClient : IJobBoardClient
{
    private const int MaxAttempts = 3;
    private const int XingPageSize = 25;
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)];

    private readonly HttpClient _httpClient;
    private readonly IClock _clock;
    private readonly string _keywords;
    private readonly string _location;
    private readonly int _maxJobs;

    public XingDirectClient(HttpClient httpClient, IClock clock, string keywords, string location, int maxJobs)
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
        int pagesPerTerm = Math.Max(1, (_maxJobs + XingPageSize - 1) / XingPageSize);

        foreach (string keywordTerm in keywordTerms)
        {
            for (int pageIndex = 0; pageIndex < pagesPerTerm && jobs.Count < _maxJobs; pageIndex++)
            {
                string endpoint = BuildSearchEndpoint(keywordTerm, pageIndex + 1);
                string html = await FetchWithRetriesAsync(endpoint, cancellationToken);
                IReadOnlyList<JobPosting> parsed = ParseFromSearchHtml(html, _clock.UtcNow, _location, XingPageSize);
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

    private string BuildSearchEndpoint(string keywordTerm, int page)
    {
        string query = Uri.EscapeDataString(keywordTerm);
        string location = Uri.EscapeDataString(_location);
        return $"https://www.xing.com/jobs/search?keywords={query}&location={location}&page={page}";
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
                lastTransientException = new TimeoutException("Xing direct request timed out.");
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
            throw new XingDirectClientException("Xing direct request failed after retries.", lastTransientException);
        }

        if (failedStatusCode is not null)
        {
            throw new XingDirectClientException(
                $"Xing direct request failed with status {(int)failedStatusCode.Value} ({failedStatusCode.Value}). Response: {failedBody}");
        }

        throw new XingDirectClientException("Xing direct request failed without response.");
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
            string rawUrl = match.Groups["url"].Value;
            string? jobId = ExtractJobId(rawUrl);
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

            string url = NormalizeUrl(rawUrl);
            string neighborhood = ExtractNeighborhood(html, match.Index, 600);
            string location = ExtractLocation(neighborhood, defaultLocation);
            DateTimeOffset postedAtUtc = ExtractPostedAt(neighborhood, nowUtc);

            jobs.Add(new JobPosting(
                Source: "Xing",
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
        Match timeTag = TimeRegex().Match(text);
        if (timeTag.Success)
        {
            string datetimeValue = timeTag.Groups["datetime"].Value;
            if (!string.IsNullOrWhiteSpace(datetimeValue)
                && DateTimeOffset.TryParse(datetimeValue, out DateTimeOffset parsed))
            {
                return parsed.ToUniversalTime();
            }

            string textValue = CleanupText(timeTag.Groups["text"].Value).ToLowerInvariant();
            if (TryParseRelative(textValue, nowUtc, out DateTimeOffset relativeParsed))
            {
                return relativeParsed;
            }
        }

        return nowUtc;
    }

    private static bool TryParseRelative(string text, DateTimeOffset nowUtc, out DateTimeOffset parsed)
    {
        parsed = default;
        Match match = RelativePostedRegex().Match(text);
        if (!match.Success || !int.TryParse(match.Groups["value"].Value, out int value) || value < 0)
        {
            return false;
        }

        string unit = match.Groups["unit"].Value;
        if (unit.StartsWith("minute", Ordinal) || unit.StartsWith("min", Ordinal))
        {
            parsed = nowUtc.AddMinutes(-value);
            return true;
        }

        if (unit.StartsWith("hour", Ordinal) || unit.StartsWith("stunde", Ordinal))
        {
            parsed = nowUtc.AddHours(-value);
            return true;
        }

        if (unit.StartsWith("day", Ordinal) || unit.StartsWith("tag", Ordinal))
        {
            parsed = nowUtc.AddDays(-value);
            return true;
        }

        return false;
    }

    private static string? ExtractJobId(string url)
    {
        string trimmed = url.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        Match numericMatch = NumericIdFromUrlRegex().Match(trimmed);
        if (numericMatch.Success)
        {
            return numericMatch.Groups["id"].Value;
        }

        Match slugMatch = SlugFromUrlRegex().Match(trimmed);
        if (slugMatch.Success)
        {
            return slugMatch.Groups["slug"].Value;
        }

        return null;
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
            return $"https://www.xing.com{trimmed}";
        }

        return $"https://www.xing.com/{trimmed}";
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

    [GeneratedRegex("<a[^>]*href=\"(?<url>(?:https?://www\\.xing\\.com)?/jobs/(?!search/)[^\"]+)\"[^>]*(?:aria-label=\"(?<title>[^\"]+)\")?[^>]*>(?<inner>[\\s\\S]*?)</a>", RegexOptions.IgnoreCase)]
    private static partial Regex JobAnchorRegex();

    [GeneratedRegex("-(?<id>\\d+)(?:[/?#].*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex NumericIdFromUrlRegex();

    [GeneratedRegex("/jobs/(?<slug>[^/?#]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SlugFromUrlRegex();

    [GeneratedRegex("(?:class=\"[^\"]*location[^\"]*\"|data-testid=\"job-location\")[^>]*>(?<value>[\\s\\S]*?)<", RegexOptions.IgnoreCase)]
    private static partial Regex LocationRegex();

    [GeneratedRegex("<time[^>]*(?:datetime=\"(?<datetime>[^\"]*)\")?[^>]*>(?<text>[\\s\\S]*?)</time>", RegexOptions.IgnoreCase)]
    private static partial Regex TimeRegex();

    [GeneratedRegex("(?<value>\\d+)\\s*(?<unit>minutes?|mins?|hours?|days?|stunden?|stunde|tage|tag)", RegexOptions.IgnoreCase)]
    private static partial Regex RelativePostedRegex();

    [GeneratedRegex("<[^>]+>", RegexOptions.IgnoreCase)]
    private static partial Regex StripHtmlRegex();

    [GeneratedRegex("\\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
