namespace JobMatcher.Domain.Models;

public sealed record JobPosting(
    string Source,
    string SourceJobId,
    string Title,
    string Location,
    DateTimeOffset PostedAtUtc,
    string RawPayload,
    string? JobUrl = null);
