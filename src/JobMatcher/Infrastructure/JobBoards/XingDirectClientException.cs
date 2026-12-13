namespace JobMatcher.Infrastructure.JobBoards;

public sealed class XingDirectClientException : Exception
{
    public XingDirectClientException(string message)
        : base(message)
    {
    }

    public XingDirectClientException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
