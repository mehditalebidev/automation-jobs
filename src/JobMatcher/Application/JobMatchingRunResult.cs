using JobMatcher.Domain.Models;

namespace JobMatcher.Application;

public sealed record JobMatchingRunSummary(
    int Fetched,
    int Filtered,
    int DedupSkipped,
    int MatchedSuccess,
    int MatchFailures);

public sealed record JobMatchingRunResult(
    IReadOnlyList<MatchResult> Results,
    JobMatchingRunSummary Summary);
