using JobMatcher.Application;
using JobMatcher.Domain.Contracts;
using JobMatcher.Infrastructure.Ai;
using JobMatcher.Infrastructure.Configuration;
using JobMatcher.Infrastructure.JobBoards;
using JobMatcher.Infrastructure.Notifications;
using JobMatcher.Infrastructure.Storage;
using JobMatcher.Infrastructure.Time;
using JobMatcher.Interfaces.Cli;

return await ProgramEntry.RunAsync(args);

internal static class ProgramEntry
{
    public static async Task<int> RunAsync(string[] args)
    {
        Console.WriteLine("[JobMatcher] Starting run...");
        CommandLineParseResult parseResult = CommandLineParser.Parse(args);
        if (parseResult.Command == CommandLineCommand.Help)
        {
            Console.WriteLine(CommandLineParser.GetUsage());
            return 0;
        }

        if (parseResult.Command == CommandLineCommand.Unknown)
        {
            Console.Error.WriteLine($"Unknown command: {parseResult.Input}");
            Console.Error.WriteLine(CommandLineParser.GetUsage());
            return 1;
        }

        DotEnvLoader.LoadIfExists(Directory.GetCurrentDirectory());
        Console.WriteLine("[JobMatcher] Environment loaded (.env if present).");

        AppConfiguration configuration = AppConfiguration.CreateDefault();
        Console.WriteLine($"[JobMatcher] Config: profile='{configuration.ProfilePath}', output='{configuration.OutputDirectory}', sqlite='{configuration.SqlitePath}'");

        if (!File.Exists(configuration.ProfilePath))
        {
            Console.Error.WriteLine($"Profile file not found: {configuration.ProfilePath}");
            return 1;
        }

        AiProviderSelectionResult aiSelection = AiProviderSelector.Select(configuration);
        if (!aiSelection.IsValid)
        {
            Console.Error.WriteLine(aiSelection.ErrorMessage);
            return 1;
        }

        if (aiSelection.Kind == AiProviderKind.Gemini && string.IsNullOrWhiteSpace(configuration.GeminiApiKey))
        {
            Console.Error.WriteLine("Missing required environment variable for gemini: GEMINI_API_KEY");
            return 1;
        }

        using CancellationTokenSource cancellationTokenSource = new();
        IClock clock = new SystemClock();
        JobSourceSelectionResult sourceSelection = JobSourceSelector.Select(configuration);
        if (!sourceSelection.IsValid)
        {
            Console.Error.WriteLine(sourceSelection.ErrorMessage);
            return 1;
        }

        HttpClient? linkedInHttpClient = null;
        HttpClient? aiHttpClient = null;
        IJobBoardClient jobBoardClient;

        Console.WriteLine($"[JobMatcher] Selected AI provider: {aiSelection.Kind}");
        Console.WriteLine($"[JobMatcher] Selected job source: {sourceSelection.Kind}");

        switch (sourceSelection.Kind)
        {
            case JobSourceKind.Mock:
                jobBoardClient = new LinkedInMockClient();
                break;
            case JobSourceKind.LinkedInApi:
                linkedInHttpClient = new HttpClient();
                jobBoardClient = new LinkedInApiWrapperClient(
                    linkedInHttpClient,
                    configuration.LinkedInApiUrl!,
                    configuration.LinkedInApiKey);
                break;
            case JobSourceKind.LinkedInDirect:
                linkedInHttpClient = new HttpClient();
                jobBoardClient = new LinkedInDirectClient(
                    linkedInHttpClient,
                    clock,
                    configuration.LinkedInDirectKeywords,
                    configuration.LinkedInDirectLocation,
                    configuration.LinkedInDirectMaxJobs,
                    configuration.LinkedInDirectMaxPagesPerTerm,
                    configuration.LinkedInDirectMinFilteredCandidates,
                    configuration.LinkedInDirectMaxDescriptionFetches,
                    configuration.LinkedInDirectRequestDelayMinMs,
                    configuration.LinkedInDirectRequestDelayMaxMs,
                    configuration.LinkedInDirectThrottleCooldownMinMs,
                    configuration.LinkedInDirectThrottleCooldownMaxMs,
                    configuration.LinkedInDirectMaxThrottleRetriesPerPage,
                    configuration.LinkedInDirectMaxThrottleEventsPerRun,
                    configuration.LinkedInDirectExhaustiveMode,
                    configuration.LinkedInDirectMaxConsecutiveNoNewPages);
                break;
            default:
                Console.Error.WriteLine("Invalid job source configuration.");
                return 1;
        }

        try
        {
            JobFilteringService filteringService = new(clock);
            ISeenJobRepository seenJobRepository = new SqliteSeenJobRepository(configuration.SqlitePath);
            IAiMatcher aiMatcher;
            switch (aiSelection.Kind)
            {
                case AiProviderKind.Gemini:
                    aiHttpClient = new HttpClient();
                    aiMatcher = new GeminiAiMatcher(aiHttpClient, configuration.GeminiApiKey!, configuration.GeminiModel);
                    Console.WriteLine($"[JobMatcher] Gemini matcher initialized with model '{configuration.GeminiModel}'.");
                    break;
                case AiProviderKind.OpencodeCli:
                    aiMatcher = new OpencodeCliAiMatcher(configuration.OpencodeCommand, configuration.OpencodeModel);
                    Console.WriteLine($"[JobMatcher] OpenCode CLI matcher initialized with model '{configuration.OpencodeModel}' and command '{configuration.OpencodeCommand}'.");
                    break;
                default:
                    Console.Error.WriteLine("Invalid AI provider configuration.");
                    return 1;
            }

            JobMatchingPipeline pipeline = new(
                jobBoardClient,
                filteringService,
                aiMatcher,
                seenJobRepository,
                clock,
                configuration.ProfilePath,
                TimeSpan.FromHours(configuration.SeenJobTtlHours));

            JobMatchingRunResult runResult = await pipeline.RunAsync(cancellationTokenSource.Token);
            Console.WriteLine("[JobMatcher] Pipeline finished. Preparing outputs...");

            CliTableWriter tableWriter = new(Console.Out);
            tableWriter.WriteTopMatches(runResult.Results, topCount: 10);

            JsonOutputWriter jsonOutputWriter = new(configuration.OutputDirectory, clock);
            JsonOutputPaths outputPaths = await jsonOutputWriter.WriteAsync(runResult.Results, cancellationTokenSource.Token);

            Console.WriteLine();
            Console.WriteLine($"Latest JSON: {outputPaths.LatestPath}");
            Console.WriteLine($"Archive JSON: {outputPaths.ArchivePath}");
            Console.WriteLine(
                $"Run summary: fetched={runResult.Summary.Fetched}, filtered={runResult.Summary.Filtered}, dedupSkipped={runResult.Summary.DedupSkipped}, matchedSuccess={runResult.Summary.MatchedSuccess}, matchFailures={runResult.Summary.MatchFailures}");

            bool hasTelegramToken = !string.IsNullOrWhiteSpace(configuration.TelegramBotToken);
            bool hasTelegramChatId = !string.IsNullOrWhiteSpace(configuration.TelegramChatId);
            int newNonDuplicateJobs = Math.Max(0, runResult.Summary.Filtered - runResult.Summary.DedupSkipped);

            if (hasTelegramToken && hasTelegramChatId)
            {
                if (newNonDuplicateJobs <= 0)
                {
                    Console.WriteLine("Telegram notification skipped: no new non-duplicate jobs found.");
                }
                else
                {
                    using HttpClient telegramHttpClient = new();
                    TelegramNotifier telegramNotifier = new(telegramHttpClient, configuration.TelegramBotToken!, configuration.TelegramChatId!);

                    try
                    {
                        await telegramNotifier.SendRunResultAsync(runResult, cancellationTokenSource.Token);
                        Console.WriteLine("Telegram notification sent.");
                    }
                    catch (Exception exception)
                    {
                        Console.Error.WriteLine($"Telegram notification failed: {exception.Message}");
                    }
                }
            }
            else if (hasTelegramToken || hasTelegramChatId)
            {
                Console.Error.WriteLine("Telegram notification skipped: set both JM_TELEGRAM_BOT_TOKEN and JM_TELEGRAM_CHAT_ID.");
            }

            return 0;
        }
        finally
        {
            aiHttpClient?.Dispose();
            linkedInHttpClient?.Dispose();
        }
    }
}
