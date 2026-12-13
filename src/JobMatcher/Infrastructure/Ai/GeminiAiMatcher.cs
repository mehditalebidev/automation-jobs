using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Infrastructure.Ai;

public sealed class GeminiAiMatcher : IAiMatcher
{
    private const string BaseUrl = "https://generativelanguage.googleapis.com/v1beta";
    private const int MaxAttempts = 3;
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)];

    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly string _model;

    public GeminiAiMatcher(HttpClient httpClient, string apiKey, string model)
    {
        _httpClient = httpClient;
        _apiKey = apiKey;
        _model = model;
    }

    public async Task<MatchResult> MatchAsync(
        JobPosting jobPosting,
        CandidateProfile candidateProfile,
        CancellationToken cancellationToken)
    {
        string prompt = BuildPrompt(jobPosting, candidateProfile);
        Console.WriteLine($"[AI:Gemini] Preparing request for job '{jobPosting.SourceJobId}' using model '{_model}'.");
        Console.WriteLine("[AI:Gemini] Prompt sent to model:");
        Console.WriteLine(prompt);

        GeminiGenerateRequest request = new(
            [new GeminiContent([new GeminiPart(prompt)])],
            new GeminiGenerationConfig(Temperature: 0, ResponseMimeType: "application/json"));

        string endpoint = $"{BaseUrl}/models/{Uri.EscapeDataString(_model)}:generateContent?key={Uri.EscapeDataString(_apiKey)}";
        string? responseContent = null;
        HttpStatusCode? failedStatusCode = null;
        Exception? lastTransientException = null;

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            using CancellationTokenSource timeoutTokenSource = new(TimeSpan.FromSeconds(30));
            using CancellationTokenSource linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutTokenSource.Token);

            try
            {
                using HttpResponseMessage response = await _httpClient.PostAsJsonAsync(endpoint, request, linkedTokenSource.Token);
                responseContent = await response.Content.ReadAsStringAsync(linkedTokenSource.Token);
                Console.WriteLine($"[AI:Gemini] Attempt {attempt}/{MaxAttempts} returned status {(int)response.StatusCode} ({response.StatusCode}).");
                Console.WriteLine("[AI:Gemini] Raw response received:");
                Console.WriteLine(responseContent);

                if (response.IsSuccessStatusCode)
                {
                    MatchResult parsedResult = ParseMatchResult(responseContent, jobPosting);
                    Console.WriteLine($"[AI:Gemini] Parsed result: score={parsedResult.Score}, reason='{parsedResult.Reason}'");
                    return parsedResult;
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
                lastTransientException = new TimeoutException("Gemini API call timed out.");
                Console.Error.WriteLine($"[AI:Gemini] Attempt {attempt}/{MaxAttempts} timed out.");
                if (attempt >= MaxAttempts)
                {
                    break;
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                lastTransientException = exception;
                Console.Error.WriteLine($"[AI:Gemini] Attempt {attempt}/{MaxAttempts} failed with network error: {exception.Message}");
                if (attempt >= MaxAttempts)
                {
                    break;
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken);
            }
        }

        if (lastTransientException is not null)
        {
            throw new GeminiAiMatcherException("Gemini API call failed after 3 attempts due to transient failures.", lastTransientException);
        }

        if (failedStatusCode is not null)
        {
            throw new GeminiAiMatcherException(
                $"Gemini API call failed with status {(int)failedStatusCode.Value} ({failedStatusCode.Value}). Body: {responseContent}");
        }

        throw new GeminiAiMatcherException("Gemini API call failed without a response.");
    }

    private static MatchResult ParseMatchResult(string responseContent, JobPosting jobPosting)
    {
        GeminiMatchPayload parsedPayload;
        try
        {
            parsedPayload = GeminiResponseParser.Parse(responseContent);
        }
        catch (JsonException exception)
        {
            throw new GeminiAiMatcherException("Gemini response JSON could not be parsed.", exception);
        }
        catch (GeminiAiMatcherException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new GeminiAiMatcherException("Gemini response payload could not be interpreted.", exception);
        }

        return new MatchResult(jobPosting, parsedPayload.Score, parsedPayload.Reason);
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

    private static string BuildPrompt(JobPosting jobPosting, CandidateProfile candidateProfile)
    {
        return JobMatchPromptBuilder.Build(jobPosting, candidateProfile);
    }

    private sealed record GeminiGenerateRequest(
        [property: JsonPropertyName("contents")] IReadOnlyList<GeminiContent> Contents,
        [property: JsonPropertyName("generationConfig")] GeminiGenerationConfig GenerationConfig);

    private sealed record GeminiContent(
        [property: JsonPropertyName("parts")] IReadOnlyList<GeminiPart> Parts);

    private sealed record GeminiPart(
        [property: JsonPropertyName("text")] string Text);

    private sealed record GeminiGenerationConfig(
        [property: JsonPropertyName("temperature")] int Temperature,
        [property: JsonPropertyName("responseMimeType")] string ResponseMimeType);
}
