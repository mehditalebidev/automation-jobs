namespace JobMatcher.Infrastructure.Ai;

public sealed class GeminiAiMatcherException : Exception
{
    public GeminiAiMatcherException(string message)
        : base(message)
    {
    }

    public GeminiAiMatcherException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
