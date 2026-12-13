using JobMatcher.Infrastructure.Storage;

namespace JobMatcher.Tests.Infrastructure.Storage;

public sealed class SqliteSeenJobRepositoryTests
{
    [Fact]
    public async Task HasSeenAsync_ShouldReturnFalse_WhenFingerprintIsNotInDatabase()
    {
        string databasePath = CreateTempDatabasePath();

        try
        {
            SqliteSeenJobRepository repository = new(databasePath);

            bool seen = await repository.HasSeenAsync("fp-unseen", null, CancellationToken.None);

            Assert.False(seen);
        }
        finally
        {
            DeleteIfExists(databasePath);
        }
    }

    [Fact]
    public async Task MarkSeenAsync_ShouldPersistFingerprint_WhenQueriedAfterMarking()
    {
        string databasePath = CreateTempDatabasePath();

        try
        {
            SqliteSeenJobRepository repository = new(databasePath);
            string fingerprint = "fp-seen";

            await repository.MarkSeenAsync(fingerprint, DateTimeOffset.UtcNow, CancellationToken.None);
            bool seen = await repository.HasSeenAsync(fingerprint, null, CancellationToken.None);

            Assert.True(seen);
        }
        finally
        {
            DeleteIfExists(databasePath);
        }
    }

    [Fact]
    public async Task MarkSeenAsync_ShouldNotThrow_WhenFingerprintAlreadyExists()
    {
        string databasePath = CreateTempDatabasePath();

        try
        {
            SqliteSeenJobRepository repository = new(databasePath);
            string fingerprint = "fp-duplicate";
            DateTimeOffset seenAtUtc = DateTimeOffset.UtcNow;

            await repository.MarkSeenAsync(fingerprint, seenAtUtc, CancellationToken.None);
            await repository.MarkSeenAsync(fingerprint, seenAtUtc.AddMinutes(1), CancellationToken.None);
            bool seen = await repository.HasSeenAsync(fingerprint, null, CancellationToken.None);

            Assert.True(seen);
        }
        finally
        {
            DeleteIfExists(databasePath);
        }
    }

    private static string CreateTempDatabasePath()
    {
        return Path.Combine(Path.GetTempPath(), $"jobmatcher-seen-{Guid.NewGuid():N}.db");
    }

    private static void DeleteIfExists(string filePath)
    {
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
    }
}
