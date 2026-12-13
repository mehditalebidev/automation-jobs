using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Infrastructure.JobBoards;

public sealed class LinkedInApiWrapperClient : IJobBoardClient
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)];

    private readonly HttpClient _httpClient;
    private readonly string _endpointUrl;
    private readonly string? _apiKey;

    public LinkedInApiWrapperClient(HttpClient httpClient, string endpointUrl, string? apiKey)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

        if (string.IsNullOrWhiteSpace(endpointUrl))
        {
            throw new ArgumentException("LinkedIn API wrapper URL is required.", nameof(endpointUrl));
        }

        _endpointUrl = endpointUrl;
        _apiKey = apiKey;
        _httpClient.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
    {
        string? responseBody = null;
        HttpStatusCode? failedStatusCode = null;
        Exception? lastTransientException = null;

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            using HttpRequestMessage request = BuildRequest();

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
                responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    return ParseOrThrow(responseBody);
                }

                if (IsTransientStatusCode(response.StatusCode) && attempt < MaxAttempts)
                {
                    await DelayBeforeRetryAsync(attempt, cancellationToken);
                    continue;
                }

                failedStatusCode = response.StatusCode;
                break;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastTransientException = new TimeoutException("LinkedIn API wrapper request timed out.");
                if (attempt >= MaxAttempts)
                {
                    break;
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                lastTransientException = exception;
                if (attempt >= MaxAttempts)
                {
                    break;
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken);
            }
        }

        if (lastTransientException is not null)
        {
            throw new LinkedInApiWrapperClientException("LinkedIn API wrapper request failed after 3 attempts due to transient failures.", lastTransientException);
        }

        if (failedStatusCode is not null)
        {
            throw new LinkedInApiWrapperClientException(
                $"LinkedIn API wrapper request failed with status {(int)failedStatusCode.Value} ({failedStatusCode.Value}). Response: {responseBody}");
        }

        throw new LinkedInApiWrapperClientException("LinkedIn API wrapper request failed without a response.");
    }

    private HttpRequestMessage BuildRequest()
    {
        HttpRequestMessage request = new(HttpMethod.Get, _endpointUrl);
        if (!string.IsNullOrWhiteSpace(_apiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        }

        return request;
    }

    private static IReadOnlyList<JobPosting> ParseOrThrow(string responseBody)
    {
        try
        {
            return ParseJobPostings(responseBody);
        }
        catch (JsonException exception)
        {
            throw new LinkedInApiWrapperClientException("LinkedIn API wrapper returned invalid JSON.", exception);
        }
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

    private static IReadOnlyList<JobPosting> ParseJobPostings(string responseBody)
    {
        using JsonDocument document = JsonDocument.Parse(responseBody);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new LinkedInApiWrapperClientException("LinkedIn API wrapper response must be a JSON array.");
        }

        List<JobPosting> jobs = [];

        foreach (JsonElement item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            string? sourceJobId = ReadString(item, "id", "jobId", "sourceJobId");
            string? title = ReadString(item, "title", "jobTitle");
            string? location = ReadString(item, "location", "jobLocation", "formattedLocation");
            string? jobUrl = ReadString(item, "url", "jobUrl", "job_url", "link", "jobLink", "applyUrl", "apply_url");
            JsonElement postedAtElement = ReadFirstProperty(item, "postedAt", "posted_at", "postedAtUtc", "createdAt");

            if (string.IsNullOrWhiteSpace(sourceJobId)
                || string.IsNullOrWhiteSpace(title)
                || string.IsNullOrWhiteSpace(location)
                || !TryParsePostedAt(postedAtElement, out DateTimeOffset postedAtUtc))
            {
                continue;
            }

            jobs.Add(new JobPosting(
                Source: "LinkedIn",
                SourceJobId: sourceJobId,
                Title: title,
                Location: location,
                PostedAtUtc: postedAtUtc,
                RawPayload: ExtractRawPayload(item),
                JobUrl: jobUrl));
        }

        return jobs;
    }

    private static string ExtractRawPayload(JsonElement item)
    {
        JsonElement rawElement = ReadFirstProperty(item, "raw", "rawPayload");
        if (rawElement.ValueKind == JsonValueKind.String)
        {
            string? rawString = rawElement.GetString();
            if (!string.IsNullOrWhiteSpace(rawString))
            {
                return rawString;
            }
        }

        if (rawElement.ValueKind != JsonValueKind.Undefined && rawElement.ValueKind != JsonValueKind.Null)
        {
            return rawElement.GetRawText();
        }

        return item.GetRawText();
    }

    private static string? ReadString(JsonElement item, params string[] propertyNames)
    {
        JsonElement value = ReadFirstProperty(item, propertyNames);
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static JsonElement ReadFirstProperty(JsonElement item, params string[] propertyNames)
    {
        foreach (string propertyName in propertyNames)
        {
            if (item.TryGetProperty(propertyName, out JsonElement value))
            {
                return value;
            }
        }

        return default;
    }

    private static bool TryParsePostedAt(JsonElement postedAtElement, out DateTimeOffset postedAtUtc)
    {
        postedAtUtc = default;

        if (postedAtElement.ValueKind == JsonValueKind.Number
            && postedAtElement.TryGetInt64(out long numericTimestamp))
        {
            return TryParseUnixTimestamp(numericTimestamp, out postedAtUtc);
        }

        if (postedAtElement.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        string? text = postedAtElement.GetString();
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long numericTextTimestamp)
            && TryParseUnixTimestamp(numericTextTimestamp, out postedAtUtc))
        {
            return true;
        }

        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out postedAtUtc);
    }

    private static bool TryParseUnixTimestamp(long timestamp, out DateTimeOffset postedAtUtc)
    {
        postedAtUtc = default;

        try
        {
            postedAtUtc = timestamp >= 1_000_000_000_000
                ? DateTimeOffset.FromUnixTimeMilliseconds(timestamp)
                : DateTimeOffset.FromUnixTimeSeconds(timestamp);

            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
