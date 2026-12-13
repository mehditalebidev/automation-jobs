namespace JobMatcher.Application;

public enum JobSourceKind
{
    Mock,
    LinkedInApi,
    LinkedInDirect
}

public sealed record JobSourceSelectionResult(
    bool IsValid,
    JobSourceKind Kind,
    string? ErrorMessage);

public static class JobSourceSelector
{
    private const string MockSource = "mock";
    private const string LinkedInApiSource = "linkedin_api";
    private const string LinkedInDirectSource = "linkedin_direct";

    public static JobSourceSelectionResult Select(AppConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        string source = configuration.JobSource.Trim().ToLowerInvariant();

        if (source == MockSource)
        {
            return new JobSourceSelectionResult(
                IsValid: true,
                Kind: JobSourceKind.Mock,
                ErrorMessage: null);
        }

        if (source == LinkedInApiSource)
        {
            if (string.IsNullOrWhiteSpace(configuration.LinkedInApiUrl))
            {
                return new JobSourceSelectionResult(
                    IsValid: false,
                    Kind: JobSourceKind.LinkedInApi,
                    ErrorMessage: "JM_LINKEDIN_API_URL is required when JM_JOB_SOURCE=linkedin_api.");
            }

            return new JobSourceSelectionResult(
                IsValid: true,
                Kind: JobSourceKind.LinkedInApi,
                ErrorMessage: null);
        }

        if (source == LinkedInDirectSource)
        {
            return new JobSourceSelectionResult(
                IsValid: true,
                Kind: JobSourceKind.LinkedInDirect,
                ErrorMessage: null);
        }

        return new JobSourceSelectionResult(
            IsValid: false,
            Kind: JobSourceKind.Mock,
            ErrorMessage: $"Invalid JM_JOB_SOURCE value '{configuration.JobSource}'. Allowed values: mock, linkedin_api, linkedin_direct.");
    }
}
