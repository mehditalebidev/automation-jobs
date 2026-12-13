namespace JobMatcher.Infrastructure.JobBoards;

public sealed class IndeedDirectClientException : Exception
{
    public IndeedDirectClientException(string message)
        : base(message)
    {
    }

    public IndeedDirectClientException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
