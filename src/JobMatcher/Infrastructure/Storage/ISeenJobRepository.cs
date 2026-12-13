namespace JobMatcher.Infrastructure.Storage;

public interface ISeenJobRepository
{
    Task<bool> HasSeenAsync(string fingerprint, DateTimeOffset? seenSinceUtc, CancellationToken ct);

    Task MarkSeenAsync(string fingerprint, DateTimeOffset seenAtUtc, CancellationToken ct);
}
