using Microsoft.Data.Sqlite;

namespace JobMatcher.Infrastructure.Storage;

public sealed class SqliteSeenJobRepository : ISeenJobRepository
{
    private readonly string _connectionString;

    public SqliteSeenJobRepository(string databaseFilePath)
    {
        if (string.IsNullOrWhiteSpace(databaseFilePath))
        {
            throw new ArgumentException("Database file path is required.", nameof(databaseFilePath));
        }

        string? parentDirectory = Path.GetDirectoryName(databaseFilePath);
        if (!string.IsNullOrWhiteSpace(parentDirectory))
        {
            Directory.CreateDirectory(parentDirectory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseFilePath
        }.ToString();

        Initialize();
    }

    public async Task<bool> HasSeenAsync(string fingerprint, DateTimeOffset? seenSinceUtc, CancellationToken ct)
    {
        ValidateFingerprint(fingerprint);

        await using SqliteConnection connection = new(_connectionString);
        await connection.OpenAsync(ct);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = seenSinceUtc is null
            ? """
              SELECT 1
              FROM SeenJobs
              WHERE Fingerprint = $fingerprint
              LIMIT 1;
              """
            : """
              SELECT 1
              FROM SeenJobs
              WHERE Fingerprint = $fingerprint
                AND SeenAtUtc >= $seenSinceUtc
              LIMIT 1;
              """;
        command.Parameters.AddWithValue("$fingerprint", fingerprint);
        if (seenSinceUtc is not null)
        {
            command.Parameters.AddWithValue("$seenSinceUtc", seenSinceUtc.Value.UtcDateTime.ToString("O"));
        }

        object? result = await command.ExecuteScalarAsync(ct);
        return result is not null;
    }

    public async Task MarkSeenAsync(string fingerprint, DateTimeOffset seenAtUtc, CancellationToken ct)
    {
        ValidateFingerprint(fingerprint);

        await using SqliteConnection connection = new(_connectionString);
        await connection.OpenAsync(ct);

        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO SeenJobs (Fingerprint, SeenAtUtc)
            VALUES ($fingerprint, $seenAtUtc)
            ON CONFLICT(Fingerprint) DO NOTHING;
            """;
        command.Parameters.AddWithValue("$fingerprint", fingerprint);
        command.Parameters.AddWithValue("$seenAtUtc", seenAtUtc.UtcDateTime.ToString("O"));

        await command.ExecuteNonQueryAsync(ct);
    }

    private void Initialize()
    {
        using SqliteConnection connection = new(_connectionString);
        connection.Open();

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS SeenJobs (
                Fingerprint TEXT NOT NULL PRIMARY KEY,
                SeenAtUtc TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    private static void ValidateFingerprint(string fingerprint)
    {
        if (string.IsNullOrWhiteSpace(fingerprint))
        {
            throw new ArgumentException("Fingerprint is required.", nameof(fingerprint));
        }
    }
}
