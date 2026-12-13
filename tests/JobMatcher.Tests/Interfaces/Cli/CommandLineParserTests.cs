using JobMatcher.Interfaces.Cli;

namespace JobMatcher.Tests.Interfaces.Cli;

public sealed class CommandLineParserTests
{
    [Fact]
    public void Parse_ShouldReturnRun_WhenNoArguments()
    {
        CommandLineParseResult result = CommandLineParser.Parse([]);

        Assert.Equal(CommandLineCommand.Run, result.Command);
    }

    [Fact]
    public void Parse_ShouldReturnRun_WhenScheduleRunCommandIsProvided()
    {
        CommandLineParseResult result = CommandLineParser.Parse(["schedule-run"]);

        Assert.Equal(CommandLineCommand.Run, result.Command);
    }

    [Fact]
    public void Parse_ShouldReturnHelp_WhenHelpFlagIsProvided()
    {
        CommandLineParseResult result = CommandLineParser.Parse(["--help"]);

        Assert.Equal(CommandLineCommand.Help, result.Command);
    }

    [Fact]
    public void Parse_ShouldReturnUnknown_WhenCommandIsUnsupported()
    {
        CommandLineParseResult result = CommandLineParser.Parse(["anything-else"]);

        Assert.Equal(CommandLineCommand.Unknown, result.Command);
        Assert.Equal("anything-else", result.Input);
    }

    [Fact]
    public void Parse_ShouldReturnUnknown_WhenMultipleArgumentsAreProvided()
    {
        CommandLineParseResult result = CommandLineParser.Parse(["schedule-run", "extra"]);

        Assert.Equal(CommandLineCommand.Unknown, result.Command);
        Assert.Equal("schedule-run extra", result.Input);
    }
}
