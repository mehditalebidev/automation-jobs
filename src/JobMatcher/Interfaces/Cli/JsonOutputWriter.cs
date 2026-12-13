using System.Text.Json;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Interfaces.Cli;

public sealed class JsonOutputWriter
{
    private readonly string _outputDirectory;
    private readonly IClock _clock;

    public JsonOutputWriter(string outputDirectory, IClock clock)
    {
        _outputDirectory = outputDirectory;
        _clock = clock;
    }

    public async Task<JsonOutputPaths> WriteAsync(IReadOnlyList<MatchResult> results, CancellationToken cancellationToken)
    {
        DateTimeOffset generatedAtUtc = _clock.UtcNow;
        string archiveDirectory = Path.Combine(_outputDirectory, "archive");

        Directory.CreateDirectory(_outputDirectory);
        Directory.CreateDirectory(archiveDirectory);

        string latestPath = Path.Combine(_outputDirectory, "latest.json");
        string archivePath = Path.Combine(archiveDirectory, $"run_{generatedAtUtc:yyyyMMdd_HHmmss}.json");

        SerializableOutput payload = new(
            GeneratedAtUtc: generatedAtUtc,
            Results: results.Select(result => new SerializableMatchResult(
                Source: result.JobPosting.Source,
                SourceJobId: result.JobPosting.SourceJobId,
                Title: result.JobPosting.Title,
                Location: result.JobPosting.Location,
                PostedAtUtc: result.JobPosting.PostedAtUtc,
                Score: result.Score,
                Reason: result.Reason,
                Link: result.JobPosting.JobUrl)).ToList());

        JsonSerializerOptions serializerOptions = new()
        {
            WriteIndented = true
        };

        string json = JsonSerializer.Serialize(payload, serializerOptions);
        await File.WriteAllTextAsync(latestPath, json, cancellationToken);
        await File.WriteAllTextAsync(archivePath, json, cancellationToken);

        return new JsonOutputPaths(latestPath, archivePath);
    }

    private sealed record SerializableOutput(DateTimeOffset GeneratedAtUtc, IReadOnlyList<SerializableMatchResult> Results);

    private sealed record SerializableMatchResult(
        string Source,
        string SourceJobId,
        string Title,
        string Location,
        DateTimeOffset PostedAtUtc,
        int Score,
        string Reason,
        string? Link);
}

public sealed record JsonOutputPaths(string LatestPath, string ArchivePath);
