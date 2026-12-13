using JobMatcher.Application;

namespace JobMatcher.Tests.Application;

public sealed class JobSourceSelectorTests
{
    [Fact]
    public void Select_ShouldChooseMock_WhenSourceIsNotSet()
    {
        using TemporaryEnvironmentVariable source = new("JM_JOB_SOURCE", null);

        AppConfiguration configuration = AppConfiguration.CreateDefault();
        JobSourceSelectionResult result = JobSourceSelector.Select(configuration);

        Assert.True(result.IsValid);
        Assert.Equal(JobSourceKind.Mock, result.Kind);
    }

    [Fact]
    public void Select_ShouldRejectLinkedInApi_WhenUrlIsMissing()
    {
        AppConfiguration configuration = new(
            ProfilePath: "data/profile.md",
            OutputDirectory: "output",
            SqlitePath: "output/state.db",
            GeminiModel: "gemini-2.5-flash",
            GeminiApiKey: "gemini-key",
            JobSource: "linkedin_api",
            LinkedInApiUrl: null,
            LinkedInApiKey: null,
            TelegramBotToken: null,
            TelegramChatId: null);

        JobSourceSelectionResult result = JobSourceSelector.Select(configuration);

        Assert.False(result.IsValid);
        Assert.Equal(JobSourceKind.LinkedInApi, result.Kind);
        Assert.Contains("JM_LINKEDIN_API_URL", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Select_ShouldRejectUnknownSource_WithAllowedValuesInMessage()
    {
        AppConfiguration configuration = new(
            ProfilePath: "data/profile.md",
            OutputDirectory: "output",
            SqlitePath: "output/state.db",
            GeminiModel: "gemini-2.5-flash",
            GeminiApiKey: "gemini-key",
            JobSource: "some_new_source",
            LinkedInApiUrl: "https://example.com/jobs",
            LinkedInApiKey: null,
            TelegramBotToken: null,
            TelegramChatId: null);

        JobSourceSelectionResult result = JobSourceSelector.Select(configuration);

        Assert.False(result.IsValid);
        Assert.Contains("mock", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("linkedin_api", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("linkedin_direct", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Select_ShouldChooseLinkedInDirect_WhenConfigured()
    {
        AppConfiguration configuration = new(
            ProfilePath: "data/profile.md",
            OutputDirectory: "output",
            SqlitePath: "output/state.db",
            GeminiModel: "gemini-2.5-flash",
            GeminiApiKey: "gemini-key",
            JobSource: "linkedin_direct",
            LinkedInApiUrl: null,
            LinkedInApiKey: null,
            TelegramBotToken: null,
            TelegramChatId: null,
            LinkedInDirectKeywords: "backend engineer",
            LinkedInDirectLocation: "Munich",
            LinkedInDirectMaxJobs: 20);

        JobSourceSelectionResult result = JobSourceSelector.Select(configuration);

        Assert.True(result.IsValid);
        Assert.Equal(JobSourceKind.LinkedInDirect, result.Kind);
    }

    private sealed class TemporaryEnvironmentVariable : IDisposable
    {
        private readonly string _key;
        private readonly string? _originalValue;

        public TemporaryEnvironmentVariable(string key, string? value)
        {
            _key = key;
            _originalValue = Environment.GetEnvironmentVariable(key);
            Environment.SetEnvironmentVariable(key, value);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable(_key, _originalValue);
        }
    }
}
