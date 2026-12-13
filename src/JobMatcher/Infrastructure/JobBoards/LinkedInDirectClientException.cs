using System.Net;

namespace JobMatcher.Infrastructure.JobBoards;

public sealed class LinkedInDirectClientException : Exception
{
    public HttpStatusCode? StatusCode { get; }

    public bool IsAuthWall { get; }

    public bool IsThrottling => StatusCode == (HttpStatusCode)429 || IsAuthWall;

    public LinkedInDirectClientException(string message)
        : base(message)
    {
    }

    public LinkedInDirectClientException(string message, HttpStatusCode? statusCode, bool isAuthWall)
        : base(message)
    {
        StatusCode = statusCode;
        IsAuthWall = isAuthWall;
    }

    public LinkedInDirectClientException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
