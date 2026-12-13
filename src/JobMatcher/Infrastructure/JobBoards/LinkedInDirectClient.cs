using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Linq;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;
using static System.StringComparison;

namespace JobMatcher.Infrastructure.JobBoards;

public sealed partial class LinkedInDirectClient : IJobBoardClient
{
    private const int MaxAttempts = 3;
    private const int LinkedInPageSize = 25;
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)];
    private static readonly Uri LinkedInBaseUri = new("https://www.linkedin.com");
    private static readonly string[] RelevantTitleKeywords =
    [
        "software engineer",
        "software developer",
        "software entwickler",
        "backend developer",
        "backend engineer",
        "c# developer",
        "c# engineer",
        ".net developer",
        ".net engineer",
        "full stack developer",
        "full stack engineer",
        "platform engineer",
        "api developer",
        "api engineer",
        "cloud engineer",
        "integration engineer"
    ];
    private static readonly string[] GreaterMunichLocationKeywords = ["munich", "muenchen", "münchen"];

    private readonly HttpClient _httpClient;
    private readonly IClock _clock;
    private readonly string _keywords;
    private readonly string _location;
    private readonly int _maxJobs;
    private readonly int _maxPagesPerTerm;
    private readonly int _minFilteredCandidates;
    private readonly int _maxDescriptionFetches;
    private readonly int _requestDelayMinMs;
    private readonly int _requestDelayMaxMs;
    private readonly int _throttleCooldownMinMs;
    private readonly int _throttleCooldownMaxMs;
    private readonly int _maxThrottleRetriesPerPage;
    private readonly int _maxThrottleEventsPerRun;
    private readonly bool _exhaustiveMode;
    private readonly int _maxConsecutiveNoNewPages;

    public LinkedInDirectClient(
        HttpClient httpClient,
        IClock clock,
        string keywords,
        string location,
        int maxJobs,
        int maxPagesPerTerm,
        int minFilteredCandidates,
        int maxDescriptionFetches,
        int requestDelayMinMs,
        int requestDelayMaxMs,
        int throttleCooldownMinMs,
        int throttleCooldownMaxMs,
        int maxThrottleRetriesPerPage,
        int maxThrottleEventsPerRun,
        bool exhaustiveMode,
        int maxConsecutiveNoNewPages)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _keywords = string.IsNullOrWhiteSpace(keywords) ? "software engineer" : keywords;
        _location = string.IsNullOrWhiteSpace(location) ? "Munich" : location;
        _maxJobs = maxJobs > 0 ? maxJobs : 25;
        _maxPagesPerTerm = maxPagesPerTerm > 0 ? maxPagesPerTerm : 8;
        _minFilteredCandidates = minFilteredCandidates > 0 ? minFilteredCandidates : 20;
        _maxDescriptionFetches = maxDescriptionFetches > 0 ? maxDescriptionFetches : 20;
        _requestDelayMinMs = Math.Max(200, requestDelayMinMs);
        _requestDelayMaxMs = Math.Max(_requestDelayMinMs, requestDelayMaxMs);
        _throttleCooldownMinMs = Math.Max(1000, throttleCooldownMinMs);
        _throttleCooldownMaxMs = Math.Max(_throttleCooldownMinMs, throttleCooldownMaxMs);
        _maxThrottleRetriesPerPage = maxThrottleRetriesPerPage > 0 ? maxThrottleRetriesPerPage : 4;
        _maxThrottleEventsPerRun = maxThrottleEventsPerRun > 0 ? maxThrottleEventsPerRun : 40;
        _exhaustiveMode = exhaustiveMode;
        _maxConsecutiveNoNewPages = Math.Max(1, maxConsecutiveNoNewPages);
        _httpClient.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<string> keywordTerms = ParseKeywordTerms(_keywords);
        List<JobPosting> aggregated = [];
        HashSet<string> seenIds = new(StringComparer.Ordinal);
        DateTimeOffset recencyThreshold = _clock.UtcNow.AddHours(-24);
        int likelyFilteredCandidates = 0;
        int throttlingEvents = 0;
        bool stoppedByThrottleBudget = false;
        int detailedDescriptionsFetched = 0;
        bool skipFurtherDescriptionFetches = false;

        foreach (string keywordTerm in keywordTerms)
        {
            int consecutiveNoNewPages = 0;
            for (int pageIndex = 0;
                 pageIndex < _maxPagesPerTerm
                 && aggregated.Count < _maxJobs
                 && (_exhaustiveMode || likelyFilteredCandidates < _minFilteredCandidates);
                 pageIndex++)
            {
                string endpoint = BuildSearchEndpoint(keywordTerm, pageIndex * LinkedInPageSize);
                string? html = null;
                int pageThrottleRetries = 0;

                while (html is null)
                {
                    try
                    {
                        html = await FetchWithRetriesAsync(endpoint, cancellationToken);
                    }
                    catch (LinkedInDirectClientException exception)
                    {
                        if (!exception.IsThrottling)
                        {
                            Console.Error.WriteLine($"[Source][LinkedIn] Fetch failed for term='{keywordTerm}' page={pageIndex + 1}. Skipping this page. Details: {exception.Message}");
                            break;
                        }

                        throttlingEvents++;
                        if (throttlingEvents > _maxThrottleEventsPerRun)
                        {
                            stoppedByThrottleBudget = true;
                            Console.Error.WriteLine($"[Source][LinkedIn] Throttle budget exceeded ({_maxThrottleEventsPerRun} events). Returning partial results.");
                            break;
                        }

                        if (pageThrottleRetries >= _maxThrottleRetriesPerPage)
                        {
                            Console.Error.WriteLine($"[Source][LinkedIn] Max throttle retries reached for term='{keywordTerm}' page={pageIndex + 1}. Skipping page.");
                            break;
                        }

                        pageThrottleRetries++;
                        TimeSpan cooldown = ComputeThrottleCooldown(pageThrottleRetries);
                        Console.Error.WriteLine($"[Source][LinkedIn] Throttled/authwall on term='{keywordTerm}' page={pageIndex + 1}. Retry {pageThrottleRetries}/{_maxThrottleRetriesPerPage} after {cooldown.TotalSeconds:N1}s.");
                        await Task.Delay(cooldown, cancellationToken);
                    }
                }

                if (stoppedByThrottleBudget)
                {
                    break;
                }

                if (html is null)
                {
                    continue;
                }

                IReadOnlyList<JobPosting> jobsForPage = ParseFromSearchHtml(html, _clock.UtcNow, LinkedInPageSize);
                int addedThisPage = 0;
                int likelyFilteredAddedThisPage = 0;

                foreach (JobPosting job in jobsForPage)
                {
                    if (!seenIds.Add(job.SourceJobId))
                    {
                        continue;
                    }

                    bool likelyFiltered = IsLikelyFilteredIn(job, recencyThreshold);
                    JobPosting jobToStore = job;

                    if (likelyFiltered
                        && !skipFurtherDescriptionFetches
                        && detailedDescriptionsFetched < _maxDescriptionFetches)
                    {
                        try
                        {
                            jobToStore = await TryFetchFullJobDescriptionAsync(job, cancellationToken);
                            detailedDescriptionsFetched++;
                        }
                        catch (LinkedInDirectClientException exception)
                        {
                            Console.Error.WriteLine($"[Source][LinkedIn] Failed to fetch full description for job '{job.SourceJobId}'. Continuing with snippet payload. Details: {exception.Message}");
                            if (exception.IsThrottling)
                            {
                                skipFurtherDescriptionFetches = true;
                                Console.Error.WriteLine("[Source][LinkedIn] Stopping further description fetches due to throttling/authwall.");
                            }
                        }
                    }

                    aggregated.Add(jobToStore);
                    addedThisPage++;
                    if (likelyFiltered)
                    {
                        likelyFilteredAddedThisPage++;
                    }

                    if (aggregated.Count >= _maxJobs)
                    {
                        Console.WriteLine($"[Source][LinkedIn] term='{keywordTerm}' page={pageIndex + 1}/{_maxPagesPerTerm} parsed={jobsForPage.Count} added={addedThisPage} addedLikelyFiltered={likelyFilteredAddedThisPage} totalAdded={aggregated.Count} totalLikelyFiltered={likelyFilteredCandidates + likelyFilteredAddedThisPage}");
                        return aggregated
                            .OrderByDescending(jobPosting => jobPosting.PostedAtUtc)
                            .ToList();
                    }
                }

                likelyFilteredCandidates += likelyFilteredAddedThisPage;
                Console.WriteLine($"[Source][LinkedIn] term='{keywordTerm}' page={pageIndex + 1}/{_maxPagesPerTerm} parsed={jobsForPage.Count} added={addedThisPage} addedLikelyFiltered={likelyFilteredAddedThisPage} totalAdded={aggregated.Count} totalLikelyFiltered={likelyFilteredCandidates}");

                if (jobsForPage.Count == 0)
                {
                    break;
                }

                if (addedThisPage == 0)
                {
                    consecutiveNoNewPages++;
                    if (consecutiveNoNewPages >= _maxConsecutiveNoNewPages)
                    {
                        break;
                    }

                    continue;
                }

                consecutiveNoNewPages = 0;
                await DelayBetweenPagesAsync(_requestDelayMinMs, _requestDelayMaxMs, cancellationToken);
            }

            if (stoppedByThrottleBudget)
            {
                break;
            }
        }

        if (stoppedByThrottleBudget)
        {
            Console.Error.WriteLine("[Source][LinkedIn] Stopped early due to sustained throttling/authwall protection.");
        }

        Console.WriteLine($"[Source][LinkedIn] completed with totalAdded={aggregated.Count}, totalLikelyFiltered={likelyFilteredCandidates}, minLikelyFilteredTarget={_minFilteredCandidates}");

        return aggregated
            .OrderByDescending(jobPosting => jobPosting.PostedAtUtc)
            .ToList();
    }

    private string BuildSearchEndpoint(string keywordTerm, int start)
    {
        string escapedKeywords = Uri.EscapeDataString(keywordTerm);
        string escapedLocation = Uri.EscapeDataString(_location);
        return $"https://www.linkedin.com/jobs-guest/jobs/api/seeMoreJobPostings/search?keywords={escapedKeywords}&location={escapedLocation}&f_TPR=r86400&sortBy=DD&start={start}";
    }

    private static string BuildJobDetailsEndpoint(string sourceJobId)
    {
        string escapedJobId = Uri.EscapeDataString(sourceJobId);
        return $"https://www.linkedin.com/jobs-guest/jobs/api/jobPosting/{escapedJobId}";
    }

    public static IReadOnlyList<string> ParseKeywordTerms(string keywords)
    {
        if (string.IsNullOrWhiteSpace(keywords))
        {
            return ["software engineer"];
        }

        string normalized = keywords.Replace("\r", "\n", StringComparison.Ordinal);
        string[] tokens = normalized.Split(['|', ',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<string> terms = tokens
            .Select(token => MultiWhitespaceRegex().Replace(token.Trim(), " "))
            .Where(token => !string.IsNullOrWhiteSpace(token))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return terms.Count == 0 ? ["software engineer"] : terms;
    }

    private static bool IsLikelyFilteredIn(JobPosting jobPosting, DateTimeOffset recencyThreshold)
    {
        bool isRecent = jobPosting.PostedAtUtc >= recencyThreshold;
        bool isLocationMatch = GreaterMunichLocationKeywords.Any(keyword => Contains(jobPosting.Location, keyword))
            || Contains(jobPosting.Location, "remote")
            || Contains(jobPosting.Title, "remote");
        bool isTitleMatch = RelevantTitleKeywords.Any(keyword => Contains(jobPosting.Title, keyword));

        return isRecent && isLocationMatch && isTitleMatch;
    }

    private static bool Contains(string value, string candidate)
    {
        return value.Contains(candidate, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<JobPosting> TryFetchFullJobDescriptionAsync(JobPosting jobPosting, CancellationToken cancellationToken)
    {
        string endpoint = BuildJobDetailsEndpoint(jobPosting.SourceJobId);
        string detailsHtml = await FetchWithRetriesAsync(endpoint, cancellationToken);
        if (string.IsNullOrWhiteSpace(detailsHtml))
        {
            return jobPosting;
        }

        string normalized = MultiWhitespaceRegex().Replace(detailsHtml, " ").Trim();
        if (normalized.Length < 250)
        {
            return jobPosting;
        }

        await DelayBetweenPagesAsync(_requestDelayMinMs, _requestDelayMaxMs, cancellationToken);
        return jobPosting with { RawPayload = detailsHtml };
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
                lastTransientException = new TimeoutException("LinkedIn direct request timed out.");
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
            throw new LinkedInDirectClientException("LinkedIn direct request failed after retries.", lastTransientException);
        }

        if (failedStatusCode is not null)
        {
            bool isAuthWall = LooksLikeAuthWall(failedBody);
            throw new LinkedInDirectClientException(
                $"LinkedIn direct request failed with status {(int)failedStatusCode.Value} ({failedStatusCode.Value}). Response: {failedBody}",
                failedStatusCode,
                isAuthWall);
        }

        throw new LinkedInDirectClientException("LinkedIn direct request failed without response.");
    }

    private static bool IsTransientStatusCode(HttpStatusCode statusCode)
    {
        int code = (int)statusCode;
        return statusCode == HttpStatusCode.RequestTimeout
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

    private static Task DelayBetweenPagesAsync(int minDelayMs, int maxDelayMs, CancellationToken cancellationToken)
    {
        int jitterMs = Random.Shared.Next(minDelayMs, maxDelayMs + 1);
        return Task.Delay(TimeSpan.FromMilliseconds(jitterMs), cancellationToken);
    }

    private TimeSpan ComputeThrottleCooldown(int pageThrottleRetry)
    {
        int jitterMs = Random.Shared.Next(_throttleCooldownMinMs, _throttleCooldownMaxMs + 1);
        int multiplier = Math.Clamp(pageThrottleRetry, 1, 4);
        long scaled = (long)jitterMs * multiplier;
        long capped = Math.Min(scaled, Math.Max((long)_throttleCooldownMaxMs * 4, _throttleCooldownMinMs));
        return TimeSpan.FromMilliseconds(capped);
    }

    private static bool LooksLikeAuthWall(string? responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return false;
        }

        return responseBody.Contains("authwall", StringComparison.OrdinalIgnoreCase)
            || responseBody.Contains("sessionRedirect", StringComparison.OrdinalIgnoreCase);
    }

    public static IReadOnlyList<JobPosting> ParseFromSearchHtml(string html, DateTimeOffset nowUtc, int maxJobs)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return [];
        }

        int limit = maxJobs > 0 ? maxJobs : 25;
        List<JobPosting> jobs = [];
        HashSet<string> seenIds = new(StringComparer.Ordinal);

        foreach (Match cardMatch in JobCardRegex().Matches(html))
        {
            string cardHtml = cardMatch.Value;
            string? jobId = ExtractJobId(cardHtml);
            string? title = ExtractText(cardHtml, TitleRegex());
            string? location = ExtractText(cardHtml, LocationRegex());
            string? jobUrl = ExtractJobUrl(cardHtml, jobId);

            if (string.IsNullOrWhiteSpace(jobId)
                || string.IsNullOrWhiteSpace(title)
                || string.IsNullOrWhiteSpace(location)
                || !seenIds.Add(jobId))
            {
                continue;
            }

            if (!TryExtractPostedAtUtc(cardHtml, nowUtc, out DateTimeOffset postedAtUtc))
            {
                continue;
            }

            jobs.Add(new JobPosting(
                Source: "LinkedIn",
                SourceJobId: jobId,
                Title: title,
                Location: location,
                PostedAtUtc: postedAtUtc,
                RawPayload: cardHtml,
                JobUrl: jobUrl));

            if (jobs.Count >= limit)
            {
                break;
            }
        }

        return jobs;
    }

    private static string? ExtractJobId(string cardHtml)
    {
        Match urnMatch = JobIdUrnRegex().Match(cardHtml);
        if (urnMatch.Success)
        {
            return urnMatch.Groups["id"].Value;
        }

        Match linkIdMatch = JobIdFromUrlRegex().Match(cardHtml);
        return linkIdMatch.Success ? linkIdMatch.Groups["id"].Value : null;
    }

    private static string? ExtractJobUrl(string cardHtml, string? jobId)
    {
        Match linkMatch = JobUrlRegex().Match(cardHtml);
        if (linkMatch.Success)
        {
            string href = linkMatch.Groups["url"].Value.Trim();

            if (href.StartsWith("/", Ordinal))
            {
                return $"https://www.linkedin.com{href}";
            }

            if (Uri.TryCreate(href, UriKind.Absolute, out Uri? absoluteUri))
            {
                return absoluteUri.ToString();
            }

            if (Uri.TryCreate(LinkedInBaseUri, href, out Uri? joinedUri))
            {
                return joinedUri.ToString();
            }
        }

        return string.IsNullOrWhiteSpace(jobId) ? null : $"https://www.linkedin.com/jobs/view/{jobId}";
    }

    private static bool TryExtractPostedAtUtc(string cardHtml, DateTimeOffset nowUtc, out DateTimeOffset postedAtUtc)
    {
        postedAtUtc = default;

        Match timeMatch = TimeRegex().Match(cardHtml);
        if (!timeMatch.Success)
        {
            return false;
        }

        string datetimeValue = timeMatch.Groups["datetime"].Value.Trim();
        if (!string.IsNullOrWhiteSpace(datetimeValue)
            && DateTimeOffset.TryParse(datetimeValue, out DateTimeOffset parsedDatetime))
        {
            postedAtUtc = parsedDatetime.ToUniversalTime();
            return true;
        }

        string relativeText = CleanupText(timeMatch.Groups["text"].Value);
        return TryParseRelativePostedAt(relativeText, nowUtc, out postedAtUtc);
    }

    private static bool TryParseRelativePostedAt(string text, DateTimeOffset nowUtc, out DateTimeOffset postedAtUtc)
    {
        postedAtUtc = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string lower = text.ToLowerInvariant();
        Match numberMatch = RelativeNumberRegex().Match(lower);
        if (!numberMatch.Success || !int.TryParse(numberMatch.Groups["value"].Value, out int value) || value < 0)
        {
            return false;
        }

        if (lower.Contains("minute", Ordinal))
        {
            postedAtUtc = nowUtc.AddMinutes(-value);
            return true;
        }

        if (lower.Contains("hour", Ordinal))
        {
            postedAtUtc = nowUtc.AddHours(-value);
            return true;
        }

        if (lower.Contains("day", Ordinal))
        {
            postedAtUtc = nowUtc.AddDays(-value);
            return true;
        }

        if (lower.Contains("week", Ordinal))
        {
            postedAtUtc = nowUtc.AddDays(-(7 * value));
            return true;
        }

        return false;
    }

    private static string? ExtractText(string html, Regex regex)
    {
        Match match = regex.Match(html);
        if (!match.Success)
        {
            return null;
        }

        return CleanupText(match.Groups["value"].Value);
    }

    private static string CleanupText(string value)
    {
        string withoutTags = StripHtmlRegex().Replace(value, " ");
        string normalizedWhitespace = MultiWhitespaceRegex().Replace(withoutTags, " ");
        return WebUtility.HtmlDecode(normalizedWhitespace).Trim();
    }

    [GeneratedRegex("<li[\\s\\S]*?</li>", RegexOptions.IgnoreCase)]
    private static partial Regex JobCardRegex();

    [GeneratedRegex("data-entity-urn=\"urn:li:jobPosting:(?<id>\\d+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex JobIdUrnRegex();

    [GeneratedRegex("/jobs/view/(?<id>\\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex JobIdFromUrlRegex();

    [GeneratedRegex("href=\"(?<url>[^\"]*?/jobs/view/[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex JobUrlRegex();

    [GeneratedRegex("base-search-card__title[^>]*>(?<value>[\\s\\S]*?)<", RegexOptions.IgnoreCase)]
    private static partial Regex TitleRegex();

    [GeneratedRegex("job-search-card__location[^>]*>(?<value>[\\s\\S]*?)<", RegexOptions.IgnoreCase)]
    private static partial Regex LocationRegex();

    [GeneratedRegex("<time[^>]*(?:datetime=\"(?<datetime>[^\"]*)\")?[^>]*>(?<text>[\\s\\S]*?)</time>", RegexOptions.IgnoreCase)]
    private static partial Regex TimeRegex();

    [GeneratedRegex("(?<value>\\d+)")]
    private static partial Regex RelativeNumberRegex();

    [GeneratedRegex("<[^>]+>", RegexOptions.IgnoreCase)]
    private static partial Regex StripHtmlRegex();

    [GeneratedRegex("\\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
