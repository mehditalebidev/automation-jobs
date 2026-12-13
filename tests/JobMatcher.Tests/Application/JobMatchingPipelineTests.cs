using JobMatcher.Application;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;
using JobMatcher.Infrastructure.Storage;

namespace JobMatcher.Tests.Application;

public sealed class JobMatchingPipelineTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunAsync_ShouldReturnRankedResultsDescending_WhenMatcherProvidesScores()
    {
        string profilePath = CreateTempProfile();

        try
        {
            JobPosting first = CreateJobPosting("job-1", "Senior Software Engineer");
            JobPosting second = CreateJobPosting("job-2", "Backend Developer (.NET)");
            JobPosting third = CreateJobPosting("job-3", "Platform Engineer");

            FakeJobBoardClient jobBoard = new([first, second, third]);
            FakeSeenJobRepository seenRepository = new();
            FakeAiMatcher matcher = new(new Dictionary<string, int>
            {
                ["job-1"] = 41,
                ["job-2"] = 95,
                ["job-3"] = 73
            });

            JobMatchingPipeline pipeline = new(
                jobBoard,
                new JobFilteringService(new FakeClock(FixedNow)),
                matcher,
                seenRepository,
                new FakeClock(FixedNow),
                profilePath,
                TimeSpan.FromDays(7));

            JobMatchingRunResult runResult = await pipeline.RunAsync(CancellationToken.None);
            IReadOnlyList<MatchResult> results = runResult.Results;

            Assert.Equal(3, results.Count);
            Assert.Equal("job-2", results[0].JobPosting.SourceJobId);
            Assert.Equal("job-3", results[1].JobPosting.SourceJobId);
            Assert.Equal("job-1", results[2].JobPosting.SourceJobId);
            Assert.Equal(3, runResult.Summary.Fetched);
            Assert.Equal(3, runResult.Summary.Filtered);
            Assert.Equal(0, runResult.Summary.DedupSkipped);
            Assert.Equal(3, runResult.Summary.MatchedSuccess);
            Assert.Equal(0, runResult.Summary.MatchFailures);
        }
        finally
        {
            File.Delete(profilePath);
        }
    }

    [Fact]
    public async Task RunAsync_ShouldSkipAlreadySeenJobs_WhenFingerprintExists()
    {
        string profilePath = CreateTempProfile();

        try
        {
            JobPosting seenJob = CreateJobPosting("job-seen", "Software Engineer");
            JobPosting freshJob = CreateJobPosting("job-fresh", "Software Developer");

            string seenFingerprint = JobFingerprintGenerator.Create(seenJob);
            FakeSeenJobRepository seenRepository = new([seenFingerprint]);

            FakeAiMatcher matcher = new(new Dictionary<string, int>
            {
                ["job-seen"] = 10,
                ["job-fresh"] = 88
            });

            JobMatchingPipeline pipeline = new(
                new FakeJobBoardClient([seenJob, freshJob]),
                new JobFilteringService(new FakeClock(FixedNow)),
                matcher,
                seenRepository,
                new FakeClock(FixedNow),
                profilePath,
                TimeSpan.FromDays(7));

            JobMatchingRunResult runResult = await pipeline.RunAsync(CancellationToken.None);
            IReadOnlyList<MatchResult> results = runResult.Results;

            Assert.Single(results);
            Assert.Equal("job-fresh", results[0].JobPosting.SourceJobId);
            Assert.Single(matcher.ReceivedSourceJobIds);
            Assert.Contains("job-fresh", matcher.ReceivedSourceJobIds);
            Assert.Equal(2, runResult.Summary.Fetched);
            Assert.Equal(2, runResult.Summary.Filtered);
            Assert.Equal(1, runResult.Summary.DedupSkipped);
            Assert.Equal(1, runResult.Summary.MatchedSuccess);
            Assert.Equal(0, runResult.Summary.MatchFailures);
        }
        finally
        {
            File.Delete(profilePath);
        }
    }

    [Fact]
    public async Task RunAsync_ShouldTrackMatchFailuresAndContinue_WhenMatcherThrows()
    {
        string profilePath = CreateTempProfile();

        try
        {
            JobPosting first = CreateJobPosting("job-ok", "Software Engineer");
            JobPosting second = CreateJobPosting("job-fail", "Backend Engineer");

            JobMatchingPipeline pipeline = new(
                new FakeJobBoardClient([first, second]),
                new JobFilteringService(new FakeClock(FixedNow)),
                new FakeAiMatcher(
                    new Dictionary<string, int> { ["job-ok"] = 91 },
                    new HashSet<string>(StringComparer.Ordinal) { "job-fail" }),
                new FakeSeenJobRepository(),
                new FakeClock(FixedNow),
                profilePath,
                TimeSpan.FromDays(7));

            JobMatchingRunResult runResult = await pipeline.RunAsync(CancellationToken.None);

            Assert.Single(runResult.Results);
            Assert.Equal("job-ok", runResult.Results[0].JobPosting.SourceJobId);
            Assert.Equal(2, runResult.Summary.Fetched);
            Assert.Equal(2, runResult.Summary.Filtered);
            Assert.Equal(0, runResult.Summary.DedupSkipped);
            Assert.Equal(1, runResult.Summary.MatchedSuccess);
            Assert.Equal(1, runResult.Summary.MatchFailures);
        }
        finally
        {
            File.Delete(profilePath);
        }
    }

    private static JobPosting CreateJobPosting(string sourceJobId, string title)
    {
        return new JobPosting(
            Source: "LinkedIn",
            SourceJobId: sourceJobId,
            Title: title,
            Location: "Munich, Germany",
            PostedAtUtc: FixedNow.AddHours(-1),
            RawPayload: "{}");
    }

    private static string CreateTempProfile()
    {
        string path = Path.Combine(Path.GetTempPath(), $"jobmatcher-profile-{Guid.NewGuid():N}.md");
        File.WriteAllText(path, "# Test Candidate\n\n- C#\n- .NET\n");
        return path;
    }

    private sealed class FakeClock : IClock
    {
        public FakeClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; }
    }

    private sealed class FakeJobBoardClient : IJobBoardClient
    {
        private readonly IReadOnlyList<JobPosting> _jobs;

        public FakeJobBoardClient(IReadOnlyList<JobPosting> jobs)
        {
            _jobs = jobs;
        }

        public Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_jobs);
        }
    }

    private sealed class FakeAiMatcher : IAiMatcher
    {
        private readonly IReadOnlyDictionary<string, int> _scoresByJobId;
        private readonly ISet<string> _failingJobIds;

        public FakeAiMatcher(IReadOnlyDictionary<string, int> scoresByJobId, ISet<string>? failingJobIds = null)
        {
            _scoresByJobId = scoresByJobId;
            _failingJobIds = failingJobIds ?? new HashSet<string>(StringComparer.Ordinal);
        }

        public List<string> ReceivedSourceJobIds { get; } = [];

        public Task<MatchResult> MatchAsync(JobPosting jobPosting, CandidateProfile candidateProfile, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReceivedSourceJobIds.Add(jobPosting.SourceJobId);

            if (_failingJobIds.Contains(jobPosting.SourceJobId))
            {
                throw new InvalidOperationException("simulated matcher failure");
            }

            int score = _scoresByJobId[jobPosting.SourceJobId];
            return Task.FromResult(new MatchResult(jobPosting, score, "fit"));
        }
    }

    private sealed class FakeSeenJobRepository : ISeenJobRepository
    {
        private readonly HashSet<string> _seenFingerprints;

        public FakeSeenJobRepository(IEnumerable<string>? seedFingerprints = null)
        {
            _seenFingerprints = seedFingerprints is null
                ? []
                : new HashSet<string>(seedFingerprints, StringComparer.Ordinal);
        }

        public Task<bool> HasSeenAsync(string fingerprint, DateTimeOffset? seenSinceUtc, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(_seenFingerprints.Contains(fingerprint));
        }

        public Task MarkSeenAsync(string fingerprint, DateTimeOffset seenAtUtc, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _seenFingerprints.Add(fingerprint);
            return Task.CompletedTask;
        }
    }
}
