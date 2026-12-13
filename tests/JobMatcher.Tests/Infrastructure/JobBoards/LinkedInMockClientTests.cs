using JobMatcher.Infrastructure.JobBoards;

namespace JobMatcher.Tests.Infrastructure.JobBoards;

public sealed class LinkedInMockClientTests
{
    [Fact]
    public async Task GetLatestJobsAsync_ShouldReturnDeterministicSampleJobs_WithExpectedVariety()
    {
        LinkedInMockClient client = new();

        var firstCall = await client.GetLatestJobsAsync(CancellationToken.None);
        var secondCall = await client.GetLatestJobsAsync(CancellationToken.None);

        Assert.True(firstCall.Count >= 6);
        Assert.Equal(firstCall, secondCall);
        Assert.All(firstCall, job => Assert.Equal("LinkedIn", job.Source));
        Assert.Contains(firstCall, job => job.Location.Contains("Munich", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(firstCall, job => job.Location.Contains("Remote", StringComparison.OrdinalIgnoreCase) || job.Title.Contains("Remote", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(firstCall, job => job.Location.Contains("Berlin", StringComparison.OrdinalIgnoreCase) || job.Location.Contains("Hamburg", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(firstCall, job => job.Title.Contains("Software Engineer", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(firstCall, job => job.Title.Contains("Office Manager", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(firstCall, job =>
            job.Title.Contains("Platform Engineer", StringComparison.OrdinalIgnoreCase)
            && job.PostedAtUtc == new DateTimeOffset(2026, 2, 22, 6, 0, 0, TimeSpan.Zero));
    }
}
