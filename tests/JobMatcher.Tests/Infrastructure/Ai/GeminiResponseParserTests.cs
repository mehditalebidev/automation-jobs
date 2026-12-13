using JobMatcher.Infrastructure.Ai;

namespace JobMatcher.Tests.Infrastructure.Ai;

public sealed class GeminiResponseParserTests
{
    [Fact]
    public void Parse_ShouldExtractScoreAndReason_WhenResponseContainsRepresentativePayload()
    {
        const string responseJson = """
            {
              "candidates": [
                {
                  "content": {
                    "parts": [
                      {
                        "text": "```json\n{\"score\":87,\"reason\":\"Strong .NET and API fit for backend scope.\"}\n```"
                      }
                    ]
                  }
                }
              ]
            }
            """;

        GeminiMatchPayload payload = GeminiResponseParser.Parse(responseJson);

        Assert.Equal(87, payload.Score);
        Assert.Equal("Strong .NET and API fit for backend scope.", payload.Reason);
    }
}
