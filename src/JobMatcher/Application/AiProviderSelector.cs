namespace JobMatcher.Application;

public enum AiProviderKind
{
    Gemini,
    OpencodeCli
}

public sealed record AiProviderSelectionResult(bool IsValid, AiProviderKind Kind, string? ErrorMessage);

public static class AiProviderSelector
{
    private const string GeminiProvider = "gemini";
    private const string OpencodeCliProvider = "opencode_cli";

    public static AiProviderSelectionResult Select(AppConfiguration configuration)
    {
        string provider = configuration.AiProvider.Trim().ToLowerInvariant();

        if (provider == GeminiProvider)
        {
            return new AiProviderSelectionResult(true, AiProviderKind.Gemini, null);
        }

        if (provider == OpencodeCliProvider)
        {
            return new AiProviderSelectionResult(true, AiProviderKind.OpencodeCli, null);
        }

        return new AiProviderSelectionResult(
            false,
            AiProviderKind.Gemini,
            $"Invalid JM_AI_PROVIDER value '{configuration.AiProvider}'. Allowed values: gemini, opencode_cli.");
    }
}
