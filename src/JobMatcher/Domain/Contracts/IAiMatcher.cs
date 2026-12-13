using JobMatcher.Domain.Models;

namespace JobMatcher.Domain.Contracts;

public interface IAiMatcher
{
    Task<MatchResult> MatchAsync(
        JobPosting jobPosting,
        CandidateProfile candidateProfile,
        CancellationToken cancellationToken);
}
