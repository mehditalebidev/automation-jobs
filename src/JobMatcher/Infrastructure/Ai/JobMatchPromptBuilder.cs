using System.Text;
using JobMatcher.Domain.Models;

namespace JobMatcher.Infrastructure.Ai;

internal static class JobMatchPromptBuilder
{
    private const string PromptResourceName = "JobMatcher.Infrastructure.Ai.Prompts.JobMatcherAgent.md";
    private static readonly Lazy<string> AgentInstructions = new(LoadAgentInstructions);

    public static string Build(JobPosting jobPosting, CandidateProfile candidateProfile)
    {
        IReadOnlyList<string> normalizedSkills = NormalizeSkills(candidateProfile.Skills);
        string jobDescription = JobDescriptionExtractor.Extract(jobPosting);
        string jobUrl = string.IsNullOrWhiteSpace(jobPosting.JobUrl) ? "n/a" : jobPosting.JobUrl;

        StringBuilder builder = new();
        builder.AppendLine(AgentInstructions.Value);
        builder.AppendLine();
        builder.AppendLine("Candidate profile:");
        builder.AppendLine($"Name: {candidateProfile.FullName}");
        builder.AppendLine($"Summary: {candidateProfile.Summary}");
        builder.AppendLine($"Skills: {string.Join(", ", normalizedSkills)}");
        builder.AppendLine();
        AppendJobPosting(builder, jobPosting, jobDescription, jobUrl);

        return builder.ToString();
    }

    public static string BuildProfilePrimer(CandidateProfile candidateProfile)
    {
        IReadOnlyList<string> normalizedSkills = NormalizeSkills(candidateProfile.Skills);

        StringBuilder builder = new();
        builder.AppendLine(AgentInstructions.Value);
        builder.AppendLine();
        builder.AppendLine("Store this candidate profile context for this session and use it for all subsequent job evaluations in this session.");
        builder.AppendLine("Respond with strict JSON only: { \"ack\": \"ok\" }");
        builder.AppendLine();
        builder.AppendLine("Candidate profile:");
        builder.AppendLine($"Name: {candidateProfile.FullName}");
        builder.AppendLine($"Summary: {candidateProfile.Summary}");
        builder.AppendLine($"Skills: {string.Join(", ", normalizedSkills)}");

        return builder.ToString();
    }

    public static string BuildJobOnly(JobPosting jobPosting)
    {
        string jobDescription = JobDescriptionExtractor.Extract(jobPosting);
        string jobUrl = string.IsNullOrWhiteSpace(jobPosting.JobUrl) ? "n/a" : jobPosting.JobUrl;

        StringBuilder builder = new();
        builder.AppendLine(AgentInstructions.Value);
        builder.AppendLine();
        builder.AppendLine("Use the previously stored candidate profile context from this session.");
        builder.AppendLine("Do not ask for the profile again. Evaluate this job now.");
        builder.AppendLine();
        AppendJobPosting(builder, jobPosting, jobDescription, jobUrl);

        return builder.ToString();
    }

    private static IReadOnlyList<string> NormalizeSkills(IReadOnlyList<string> skills)
    {
        List<string> uniqueSkills = [];
        HashSet<string> seenSkills = new(StringComparer.OrdinalIgnoreCase);

        foreach (string skill in skills)
        {
            string normalized = skill.Trim();
            if (string.IsNullOrWhiteSpace(normalized) || !seenSkills.Add(normalized))
            {
                continue;
            }

            uniqueSkills.Add(normalized);
        }

        return uniqueSkills;
    }

    private static void AppendJobPosting(StringBuilder builder, JobPosting jobPosting, string jobDescription, string jobUrl)
    {
        builder.AppendLine("Job posting:");
        builder.AppendLine($"Source: {jobPosting.Source}");
        builder.AppendLine($"SourceJobId: {jobPosting.SourceJobId}");
        builder.AppendLine($"Title: {jobPosting.Title}");
        builder.AppendLine($"Location: {jobPosting.Location}");
        builder.AppendLine($"PostedAtUtc: {jobPosting.PostedAtUtc:O}");
        builder.AppendLine($"JobUrl: {jobUrl}");
        builder.AppendLine($"Description: {jobDescription}");
    }

    private static string LoadAgentInstructions()
    {
        using Stream? stream = typeof(JobMatchPromptBuilder).Assembly.GetManifestResourceStream(PromptResourceName);
        if (stream is null)
        {
            throw new InvalidOperationException($"Embedded AI prompt template '{PromptResourceName}' was not found.");
        }

        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string instructions = reader.ReadToEnd().Trim();
        if (string.IsNullOrWhiteSpace(instructions))
        {
            throw new InvalidOperationException("AI prompt template is empty.");
        }

        return instructions;
    }
}
