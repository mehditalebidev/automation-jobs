using JobMatcher.Application;

namespace JobMatcher.Tests.Application;

public sealed class AiProviderSelectorTests
{
    [Fact]
    public void Select_ShouldChooseGemini_WhenConfigured()
    {
        AppConfiguration configuration = CreateConfiguration(aiProvider: "gemini");

        AiProviderSelectionResult result = AiProviderSelector.Select(configuration);

        Assert.True(result.IsValid);
        Assert.Equal(AiProviderKind.Gemini, result.Kind);
    }

    [Fact]
    public void Select_ShouldChooseOpencodeCli_WhenConfigured()
    {
        AppConfiguration configuration = CreateConfiguration(aiProvider: "opencode_cli");

        AiProviderSelectionResult result = AiProviderSelector.Select(configuration);

        Assert.True(result.IsValid);
        Assert.Equal(AiProviderKind.OpencodeCli, result.Kind);
    }

    [Fact]
    public void Select_ShouldRejectUnknownProvider_WithAllowedValuesInMessage()
    {
        AppConfiguration configuration = CreateConfiguration(aiProvider: "unknown");

        AiProviderSelectionResult result = AiProviderSelector.Select(configuration);

        Assert.False(result.IsValid);
        Assert.Contains("gemini", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Contains("opencode_cli", result.ErrorMessage, StringComparison.Ordinal);
    }

    private static AppConfiguration CreateConfiguration(string aiProvider)
    {
        return new AppConfiguration(
            ProfilePath: "data/profile.md",
            OutputDirectory: "output",
            SqlitePath: "output/state.db",
            GeminiModel: "gemini-2.5-flash",
            GeminiApiKey: "gemini-key",
            JobSource: "mock",
            LinkedInApiUrl: null,
            LinkedInApiKey: null,
            AiProvider: aiProvider,
            OpencodeModel: "openai/gpt-5.3-codex",
            OpencodeCommand: "opencode");
    }
}
