using System.Net.Http.Json;
using System.Text.Json.Serialization;
using JobMatcher.Application;

namespace JobMatcher.Infrastructure.Notifications;

public sealed class TelegramNotifier
{
    private readonly HttpClient _httpClient;
    private readonly string _botToken;
    private readonly string _chatId;

    public TelegramNotifier(HttpClient httpClient, string botToken, string chatId)
    {
        if (string.IsNullOrWhiteSpace(botToken))
        {
            throw new ArgumentException("Telegram bot token is required.", nameof(botToken));
        }

        if (string.IsNullOrWhiteSpace(chatId))
        {
            throw new ArgumentException("Telegram chat id is required.", nameof(chatId));
        }

        _httpClient = httpClient;
        _botToken = botToken;
        _chatId = chatId;
    }

    public async Task SendRunResultAsync(JobMatchingRunResult runResult, CancellationToken cancellationToken)
    {
        string endpoint = $"https://api.telegram.org/bot{Uri.EscapeDataString(_botToken)}/sendMessage";
        string message = TelegramMessageFormatter.Format(runResult);
        TelegramSendMessageRequest payload = new(
            ChatId: _chatId,
            Text: message,
            ParseMode: "Markdown",
            DisableWebPagePreview: true);

        using CancellationTokenSource timeoutTokenSource = new(TimeSpan.FromSeconds(30));
        using CancellationTokenSource linkedTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutTokenSource.Token);

        try
        {
            using HttpResponseMessage response = await _httpClient.PostAsJsonAsync(endpoint, payload, linkedTokenSource.Token);
            string responseContent = await response.Content.ReadAsStringAsync(linkedTokenSource.Token);
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            throw new TelegramNotifierException(
                $"Telegram sendMessage failed with status {(int)response.StatusCode} ({response.StatusCode}). Body: {responseContent}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TelegramNotifierException("Telegram sendMessage timed out.");
        }
        catch (TelegramNotifierException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new TelegramNotifierException("Telegram sendMessage call failed.", exception);
        }
    }

    private sealed record TelegramSendMessageRequest(
        [property: JsonPropertyName("chat_id")] string ChatId,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("parse_mode")] string ParseMode,
        [property: JsonPropertyName("disable_web_page_preview")] bool DisableWebPagePreview);
}
