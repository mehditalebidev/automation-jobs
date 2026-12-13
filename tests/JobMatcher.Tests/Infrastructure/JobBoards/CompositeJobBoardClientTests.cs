using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;
using JobMatcher.Infrastructure.JobBoards;

namespace JobMatcher.Tests.Infrastructure.JobBoards;

public sealed class CompositeJobBoardClientTests
{
    [Fact]
    public async Task GetLatestJobsAsync_ShouldAggregateAndDeduplicateAcrossSources()
    {
        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);
        FakeClient linkedInClient = new(
        [
            new JobPosting("LinkedIn", "1", "A", "Munich", now.AddHours(-1), "{}", "https://linkedin/1"),
            new JobPosting("LinkedIn", "2", "B", "Munich", now.AddHours(-2), "{}", "https://linkedin/2")
        ]);
        FakeClient indeedClient = new(
        [
            new JobPosting("Indeed", "2", "B2", "Munich", now.AddHours(-3), "{}", "https://indeed/2"),
            new JobPosting("Indeed", "3", "C", "Munich", now.AddHours(-4), "{}", "https://indeed/3")
        ]);

        CompositeJobBoardClient composite = new([linkedInClient, indeedClient]);

        IReadOnlyList<JobPosting> jobs = await composite.GetLatestJobsAsync(CancellationToken.None);

        Assert.Equal(4, jobs.Count);
        Assert.Contains(jobs, job => job.Source == "LinkedIn" && job.SourceJobId == "1");
        Assert.Contains(jobs, job => job.Source == "LinkedIn" && job.SourceJobId == "2");
        Assert.Contains(jobs, job => job.Source == "Indeed" && job.SourceJobId == "2");
        Assert.Contains(jobs, job => job.Source == "Indeed" && job.SourceJobId == "3");
    }

    [Fact]
    public async Task GetLatestJobsAsync_ShouldContinueWhenSingleClientFails()
    {
        DateTimeOffset now = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);
        FakeClient goodClient = new(
        [
            new JobPosting("LinkedIn", "10", "A", "Munich", now, "{}", "https://linkedin/10")
        ]);
        ThrowingClient badClient = new();

        CompositeJobBoardClient composite = new([goodClient, badClient]);

        IReadOnlyList<JobPosting> jobs = await composite.GetLatestJobsAsync(CancellationToken.None);

        Assert.Single(jobs);
        Assert.Equal("10", jobs[0].SourceJobId);
    }

    private sealed class FakeClient : IJobBoardClient
    {
        private readonly IReadOnlyList<JobPosting> _jobs;

        public FakeClient(IReadOnlyList<JobPosting> jobs)
        {
            _jobs = jobs;
        }

        public Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(_jobs);
        }
    }

    private sealed class ThrowingClient : IJobBoardClient
    {
        public Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("boom");
        }
    }
}
