namespace JobMatcher.Domain.Models;

public sealed record CandidateProfile(
    string FullName,
    string Summary,
    IReadOnlyList<string> Skills);
