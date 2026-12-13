namespace JobMatcher.Application;

public sealed record AppConfiguration(
    string ProfilePath,
    string OutputDirectory,
    string SqlitePath,
    string GeminiModel,
    string? GeminiApiKey,
    string JobSource,
    string? LinkedInApiUrl,
    string? LinkedInApiKey,
    string? TelegramBotToken = null,
    string? TelegramChatId = null,
    string AiProvider = "gemini",
    string OpencodeModel = "openai/gpt-5.3-codex",
    string OpencodeCommand = "opencode",
    string LinkedInDirectKeywords = "software engineer; backend engineer; .net developer; c# developer; platform engineer; full stack engineer",
    string LinkedInDirectLocation = "Munich",
    int LinkedInDirectMaxJobs = 100,
    int LinkedInDirectMaxPagesPerTerm = 8,
    int LinkedInDirectMinFilteredCandidates = 20,
    int LinkedInDirectMaxDescriptionFetches = 20,
    int LinkedInDirectRequestDelayMinMs = 1200,
    int LinkedInDirectRequestDelayMaxMs = 2500,
    int LinkedInDirectThrottleCooldownMinMs = 10000,
    int LinkedInDirectThrottleCooldownMaxMs = 20000,
    int LinkedInDirectMaxThrottleRetriesPerPage = 4,
    int LinkedInDirectMaxThrottleEventsPerRun = 40,
    bool LinkedInDirectExhaustiveMode = false,
    int LinkedInDirectMaxConsecutiveNoNewPages = 2,
    int SeenJobTtlHours = 168)
{
    public static AppConfiguration CreateDefault()
    {
        return new AppConfiguration(
            ProfilePath: GetEnvironmentVariableOrDefault("JM_PROFILE_PATH", "data/profile.md"),
            OutputDirectory: GetEnvironmentVariableOrDefault("JM_OUTPUT_DIR", "output"),
            SqlitePath: GetEnvironmentVariableOrDefault("JM_SQLITE_PATH", "output/state.db"),
            GeminiModel: GetEnvironmentVariableOrDefault("JM_GEMINI_MODEL", "gemini-2.5-flash"),
            GeminiApiKey: Environment.GetEnvironmentVariable("GEMINI_API_KEY"),
            JobSource: GetEnvironmentVariableOrDefault("JM_JOB_SOURCE", "mock"),
            LinkedInApiUrl: Environment.GetEnvironmentVariable("JM_LINKEDIN_API_URL"),
            LinkedInApiKey: Environment.GetEnvironmentVariable("JM_LINKEDIN_API_KEY"),
            TelegramBotToken: Environment.GetEnvironmentVariable("JM_TELEGRAM_BOT_TOKEN"),
            TelegramChatId: Environment.GetEnvironmentVariable("JM_TELEGRAM_CHAT_ID"),
            AiProvider: GetEnvironmentVariableOrDefault("JM_AI_PROVIDER", "gemini"),
            OpencodeModel: GetEnvironmentVariableOrDefault("JM_OPENCODE_MODEL", "openai/gpt-5.3-codex"),
            OpencodeCommand: GetEnvironmentVariableOrDefault("JM_OPENCODE_COMMAND", "opencode"),
            LinkedInDirectKeywords: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_KEYWORDS", "software engineer; backend engineer; .net developer; c# developer; platform engineer; full stack engineer"),
            LinkedInDirectLocation: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_LOCATION", "Munich"),
            LinkedInDirectMaxJobs: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_MAX_JOBS", 100),
            LinkedInDirectMaxPagesPerTerm: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_MAX_PAGES_PER_TERM", 8),
            LinkedInDirectMinFilteredCandidates: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_MIN_FILTERED_CANDIDATES", 20),
            LinkedInDirectMaxDescriptionFetches: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_MAX_DESCRIPTION_FETCHES", 20),
            LinkedInDirectRequestDelayMinMs: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_REQUEST_DELAY_MIN_MS", 1200),
            LinkedInDirectRequestDelayMaxMs: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_REQUEST_DELAY_MAX_MS", 2500),
            LinkedInDirectThrottleCooldownMinMs: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_THROTTLE_COOLDOWN_MIN_MS", 10000),
            LinkedInDirectThrottleCooldownMaxMs: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_THROTTLE_COOLDOWN_MAX_MS", 20000),
            LinkedInDirectMaxThrottleRetriesPerPage: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_MAX_THROTTLE_RETRIES_PER_PAGE", 4),
            LinkedInDirectMaxThrottleEventsPerRun: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_MAX_THROTTLE_EVENTS_PER_RUN", 40),
            LinkedInDirectExhaustiveMode: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_EXHAUSTIVE_MODE", false),
            LinkedInDirectMaxConsecutiveNoNewPages: GetEnvironmentVariableOrDefault("JM_LINKEDIN_DIRECT_MAX_CONSECUTIVE_NO_NEW_PAGES", 2),
            SeenJobTtlHours: GetEnvironmentVariableOrDefault("JM_SEEN_JOB_TTL_HOURS", 168));
    }

    private static string GetEnvironmentVariableOrDefault(string key, string defaultValue)
    {
        string? value = Environment.GetEnvironmentVariable(key);
        return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
    }

    private static int GetEnvironmentVariableOrDefault(string key, int defaultValue)
    {
        string? value = Environment.GetEnvironmentVariable(key);
        if (!int.TryParse(value, out int parsedValue) || parsedValue <= 0)
        {
            return defaultValue;
        }

        return parsedValue;
    }

    private static bool GetEnvironmentVariableOrDefault(string key, bool defaultValue)
    {
        string? value = Environment.GetEnvironmentVariable(key);
        if (!bool.TryParse(value, out bool parsedValue))
        {
            return defaultValue;
        }

        return parsedValue;
    }
}
