namespace JobMatcher.Infrastructure.Notifications;

public sealed class TelegramNotifierException : Exception
{
    public TelegramNotifierException(string message)
        : base(message)
    {
    }

    public TelegramNotifierException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
