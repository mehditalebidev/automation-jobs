namespace JobMatcher.Infrastructure.Ai;

public sealed class OpencodeCliAiMatcherException : Exception
{
    public OpencodeCliAiMatcherException(string message)
        : base(message)
    {
    }

    public OpencodeCliAiMatcherException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
