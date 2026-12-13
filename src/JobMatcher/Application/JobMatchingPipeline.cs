using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;
using JobMatcher.Infrastructure.Storage;

namespace JobMatcher.Application;

public sealed class JobMatchingPipeline
{
    private readonly IJobBoardClient _jobBoardClient;
    private readonly JobFilteringService _filteringService;
    private readonly IAiMatcher _aiMatcher;
    private readonly ISeenJobRepository _seenJobRepository;
    private readonly IClock _clock;
    private readonly string _profilePath;
    private readonly TimeSpan _seenJobTtl;

    public JobMatchingPipeline(
        IJobBoardClient jobBoardClient,
        JobFilteringService filteringService,
        IAiMatcher aiMatcher,
        ISeenJobRepository seenJobRepository,
        IClock clock,
        string profilePath,
        TimeSpan seenJobTtl)
    {
        _jobBoardClient = jobBoardClient;
        _filteringService = filteringService;
        _aiMatcher = aiMatcher;
        _seenJobRepository = seenJobRepository;
        _clock = clock;
        _profilePath = profilePath;
        _seenJobTtl = seenJobTtl;
    }

    public async Task<JobMatchingRunResult> RunAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine($"[Pipeline] Loading profile from '{_profilePath}'...");
        string profileMarkdown = await File.ReadAllTextAsync(_profilePath, cancellationToken);
        CandidateProfile candidateProfile = BuildCandidateProfile(profileMarkdown);
        Console.WriteLine($"[Pipeline] Profile loaded for '{candidateProfile.FullName}' with {candidateProfile.Skills.Count} skill entries.");

        Console.WriteLine("[Pipeline] Fetching jobs from configured source(s)...");
        IReadOnlyList<JobPosting> fetchedJobs = await _jobBoardClient.GetLatestJobsAsync(cancellationToken);
        Console.WriteLine($"[Pipeline] Fetched {fetchedJobs.Count} jobs.");

        IReadOnlyList<JobPosting> filteredJobs = _filteringService.Filter(fetchedJobs);
        Console.WriteLine($"[Pipeline] Filtered down to {filteredJobs.Count} jobs (location/title/recency).");
        int dedupSkipped = 0;
        int matchFailures = 0;

        List<MatchResult> results = new(filteredJobs.Count);

        foreach (JobPosting jobPosting in filteredJobs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Console.WriteLine($"[Pipeline] Evaluating job '{jobPosting.Source}:{jobPosting.SourceJobId}' - {jobPosting.Title} ({jobPosting.Location})");

            string fingerprint = JobFingerprintGenerator.Create(jobPosting);
            DateTimeOffset? seenSinceUtc = _seenJobTtl > TimeSpan.Zero ? _clock.UtcNow.Subtract(_seenJobTtl) : null;
            if (await _seenJobRepository.HasSeenAsync(fingerprint, seenSinceUtc, cancellationToken))
            {
                dedupSkipped++;
                Console.WriteLine($"[Pipeline] Skipping already seen job '{jobPosting.SourceJobId}'.");
                continue;
            }

            try
            {
                Console.WriteLine($"[Pipeline] Sending job '{jobPosting.SourceJobId}' to AI matcher...");
                MatchResult matchResult = await _aiMatcher.MatchAsync(jobPosting, candidateProfile, cancellationToken);
                results.Add(matchResult);
                Console.WriteLine($"[Pipeline] AI result for '{jobPosting.SourceJobId}': score={matchResult.Score}, reason='{matchResult.Reason}'");
                await _seenJobRepository.MarkSeenAsync(fingerprint, _clock.UtcNow, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                matchFailures++;
                Console.Error.WriteLine($"Failed matching job '{jobPosting.SourceJobId}': {exception.Message}");
            }
        }

        IReadOnlyList<MatchResult> orderedResults = results
            .OrderByDescending(result => result.Score)
            .ThenByDescending(result => result.JobPosting.PostedAtUtc)
            .ToList();

        JobMatchingRunSummary summary = new(
            Fetched: fetchedJobs.Count,
            Filtered: filteredJobs.Count,
            DedupSkipped: dedupSkipped,
            MatchedSuccess: orderedResults.Count,
            MatchFailures: matchFailures);

        Console.WriteLine($"[Pipeline] Summary: fetched={summary.Fetched}, filtered={summary.Filtered}, dedupSkipped={summary.DedupSkipped}, matchedSuccess={summary.MatchedSuccess}, matchFailures={summary.MatchFailures}");

        return new JobMatchingRunResult(orderedResults, summary);
    }

    private static CandidateProfile BuildCandidateProfile(string profileMarkdown)
    {
        string fullName = "Candidate";
        string summary = profileMarkdown.Trim();
        List<string> skills = [];
        HashSet<string> seenSkills = new(StringComparer.OrdinalIgnoreCase);

        string[] lines = profileMarkdown.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();

            if (fullName == "Candidate" && line.StartsWith("# ", StringComparison.Ordinal))
            {
                fullName = line[2..].Trim();
                continue;
            }

            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                string skill = line[2..].Trim();
                if (!string.IsNullOrWhiteSpace(skill) && seenSkills.Add(skill))
                {
                    skills.Add(skill);
                }
            }
        }

        return new CandidateProfile(fullName, summary, skills);
    }
}
