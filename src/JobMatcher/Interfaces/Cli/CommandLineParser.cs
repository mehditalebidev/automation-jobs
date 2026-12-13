namespace JobMatcher.Interfaces.Cli;

public static class CommandLineParser
{
    public static CommandLineParseResult Parse(string[] args)
    {
        if (args.Length == 0)
        {
            return new CommandLineParseResult(CommandLineCommand.Run);
        }

        if (args.Length > 1)
        {
            return new CommandLineParseResult(CommandLineCommand.Unknown, string.Join(' ', args));
        }

        return args[0] switch
        {
            "schedule-run" => new CommandLineParseResult(CommandLineCommand.Run),
            "--help" => new CommandLineParseResult(CommandLineCommand.Help),
            _ => new CommandLineParseResult(CommandLineCommand.Unknown, args[0])
        };
    }

    public static string GetUsage()
    {
        return "Usage: dotnet run --project src/JobMatcher/JobMatcher.csproj [schedule-run|--help]";
    }
}

public enum CommandLineCommand
{
    Run,
    Help,
    Unknown
}

public sealed record CommandLineParseResult(CommandLineCommand Command, string? Input = null);
