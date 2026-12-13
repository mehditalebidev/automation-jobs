namespace JobMatcher.Infrastructure.JobBoards;

public sealed class LinkedInApiWrapperClientException : Exception
{
    public LinkedInApiWrapperClientException(string message)
        : base(message)
    {
    }

    public LinkedInApiWrapperClientException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
