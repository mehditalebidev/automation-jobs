using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;
using JobMatcher.Interfaces.Cli;

namespace JobMatcher.Tests.Interfaces.Cli;

public sealed class JsonOutputWriterTests
{
    [Fact]
    public async Task WriteAsync_ShouldCreateLatestAndArchiveFiles_WhenCalled()
    {
        string outputDirectory = Path.Combine(Path.GetTempPath(), $"jobmatcher-output-{Guid.NewGuid():N}");

        try
        {
            DateTimeOffset fixedNow = new(2026, 2, 23, 14, 45, 59, TimeSpan.Zero);
            JsonOutputWriter writer = new(outputDirectory, new FakeClock(fixedNow));

            JobPosting jobPosting = new(
                Source: "LinkedIn",
                SourceJobId: "li-1",
                Title: "Senior Software Engineer",
                Location: "Munich, Germany",
                PostedAtUtc: fixedNow.AddHours(-2),
                RawPayload: "{}",
                JobUrl: "https://www.linkedin.com/jobs/view/li-1");

            IReadOnlyList<MatchResult> results =
            [
                new MatchResult(jobPosting, 90, "Strong backend and .NET alignment.")
            ];

            JsonOutputPaths outputPaths = await writer.WriteAsync(results, CancellationToken.None);

            Assert.True(File.Exists(outputPaths.LatestPath));
            Assert.True(File.Exists(outputPaths.ArchivePath));

            string latestContent = await File.ReadAllTextAsync(outputPaths.LatestPath, CancellationToken.None);
            Assert.Contains("\"score\": 90", latestContent, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("\"link\": \"https://www.linkedin.com/jobs/view/li-1\"", latestContent, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("run_20260223_144559", outputPaths.ArchivePath, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(outputDirectory))
            {
                Directory.Delete(outputDirectory, recursive: true);
            }
        }
    }

    private sealed class FakeClock : IClock
    {
        public FakeClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
