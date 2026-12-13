using System.Text.RegularExpressions;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Application;

public sealed class JobFilteringService
{
    private static readonly string[] RelevantTitleKeywords =
    [
        "software engineer",
        "software developer",
        "software entwickler",
        "backend developer",
        "backend engineer",
        "c# developer",
        "c# engineer",
        ".net developer",
        ".net engineer",
        "full stack developer",
        "full stack engineer",
        "platform engineer",
        "api developer",
        "api engineer",
        "cloud engineer",
        "integration engineer"
    ];

    private static readonly string[] GreaterMunichLocationKeywords =
    [
        "munich",
        "muenchen",
        "münchen",
        "greater munich",
        "metropolitan area",
        "metropolregion",
        "garching",
        "unterhaching",
        "aschheim",
        "dachau",
        "freising",
        "erding",
        "ebersberg",
        "starnberg",
        "fürstenfeldbruck",
        "fuerstenfeldbruck",
        "germering",
        "ottobrunn",
        "haar",
        "hallbergmoos",
        "neubiberg",
        "poing",
        "gräfelfing",
        "graefelfing",
        "oberschleißheim",
        "oberschleissheim",
        "unterschleißheim",
        "unterschleissheim",
        "ismaning"
    ];

    private readonly IClock _clock;
    private static readonly Regex MultiWhitespaceRegex = new("\\s+", RegexOptions.Compiled);

    public JobFilteringService(IClock clock)
    {
        _clock = clock;
    }

    public IReadOnlyList<JobPosting> Filter(IReadOnlyList<JobPosting> jobPostings)
    {
        DateTimeOffset recencyThreshold = _clock.UtcNow.AddHours(-24);

        return jobPostings
            .Where(jobPosting => IsRecent(jobPosting, recencyThreshold))
            .Where(IsInSupportedLocation)
            .Where(HasRelevantTitle)
            .Where(jobPosting => !RequiresGermanLanguage(jobPosting))
            .ToList();
    }

    private static bool IsRecent(JobPosting jobPosting, DateTimeOffset recencyThreshold)
    {
        return jobPosting.PostedAtUtc >= recencyThreshold;
    }

    private static bool IsInSupportedLocation(JobPosting jobPosting)
    {
        bool isGreaterMunich = GreaterMunichLocationKeywords.Any(keyword => Contains(jobPosting.Location, keyword));
        bool isRemote = Contains(jobPosting.Location, "remote") || Contains(jobPosting.Title, "remote");

        return isGreaterMunich || isRemote;
    }

    private static bool HasRelevantTitle(JobPosting jobPosting)
    {
        return RelevantTitleKeywords.Any(keyword => Contains(jobPosting.Title, keyword));
    }

    private static bool Contains(string value, string candidate)
    {
        return value.Contains(candidate, StringComparison.OrdinalIgnoreCase);
    }

    private static bool RequiresGermanLanguage(JobPosting jobPosting)
    {
        string haystack = BuildSearchText(jobPosting);

        if (Contains(haystack, "german not required")
            || Contains(haystack, "no german required")
            || Contains(haystack, "deutsch nicht erforderlich")
            || Contains(haystack, "keine deutschkenntnisse erforderlich"))
        {
            return false;
        }

        return (Contains(haystack, "german") && ContainsAny(haystack, ["required", "must", "mandatory", "fluent", "proficient", "c1", "c2"]))
            || (ContainsAny(haystack, ["deutsch", "deutschkenntnisse"]) && ContainsAny(haystack, ["erforderlich", "voraussetzung", "pflicht", "fließend", "fliessend", "c1", "c2"]))
            || Contains(haystack, "must speak german")
            || Contains(haystack, "german language required")
            || Contains(haystack, "deutschkenntnisse erforderlich");
    }

    private static string BuildSearchText(JobPosting jobPosting)
    {
        string combined = $"{jobPosting.Title} {jobPosting.Location} {jobPosting.RawPayload}";
        return MultiWhitespaceRegex.Replace(combined, " ");
    }

    private static bool ContainsAny(string value, IReadOnlyList<string> candidates)
    {
        return candidates.Any(candidate => Contains(value, candidate));
    }
}
