using JobMatcher.Infrastructure.Ai;

namespace JobMatcher.Tests.Infrastructure.Ai;

public sealed class OpencodeCliResponseParserTests
{
    [Fact]
    public void Parse_ShouldReadDirectJsonPayload()
    {
        string output = """
            {"score":88,"reason":"Strong match on .NET backend and cloud tooling."}
            """;

        OpencodeCliMatchPayload payload = OpencodeCliResponseParser.Parse(output);

        Assert.Equal(88, payload.Score);
        Assert.Equal("Strong match on .NET backend and cloud tooling.", payload.Reason);
    }

    [Fact]
    public void Parse_ShouldReadPayloadFromJsonEventStream()
    {
        string output = """
            {"type":"status","message":"running"}
            {"type":"assistant","text":"{\"score\": 91, \"reason\": \"Excellent profile fit for backend C# role.\"}"}
            {"type":"done"}
            """;

        OpencodeCliMatchPayload payload = OpencodeCliResponseParser.Parse(output);

        Assert.Equal(91, payload.Score);
        Assert.Equal("Excellent profile fit for backend C# role.", payload.Reason);
    }

    [Fact]
    public void Parse_ShouldThrow_WhenNoPayloadIsPresent()
    {
        string output = """
            {"type":"status","message":"running"}
            {"type":"done"}
            """;

        Assert.Throws<OpencodeCliAiMatcherException>(() => OpencodeCliResponseParser.Parse(output));
    }

    [Fact]
    public void ExtractSessionId_ShouldReadSessionIdFromJsonEventStream()
    {
        string output = """
            {"type":"step_start","sessionID":"sess_abc123","message":"started"}
            {"type":"assistant","text":"{\"score\":80,\"reason\":\"good\"}"}
            """;

        string? sessionId = OpencodeCliResponseParser.ExtractSessionId(output);

        Assert.Equal("sess_abc123", sessionId);
    }
}
