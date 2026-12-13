using System.Security.Cryptography;
using System.Text;
using JobMatcher.Domain.Models;

namespace JobMatcher.Application;

public static class JobFingerprintGenerator
{
    public static string Create(JobPosting jobPosting)
    {
        ArgumentNullException.ThrowIfNull(jobPosting);

        string payload = BuildStablePayload(jobPosting);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string BuildStablePayload(JobPosting jobPosting)
    {
        string normalizedSource = Normalize(jobPosting.Source);

        if (!string.IsNullOrWhiteSpace(jobPosting.SourceJobId))
        {
            return $"src:{normalizedSource}|id:{Normalize(jobPosting.SourceJobId)}";
        }

        string normalizedTitle = Normalize(jobPosting.Title);
        string normalizedLocation = Normalize(jobPosting.Location);
        string postedDate = jobPosting.PostedAtUtc.UtcDateTime.ToString("yyyy-MM-dd");

        return $"src:{normalizedSource}|title:{normalizedTitle}|location:{normalizedLocation}|posted:{postedDate}";
    }

    private static string Normalize(string value)
    {
        return string.Join(' ', value.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}
