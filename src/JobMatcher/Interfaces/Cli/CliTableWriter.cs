using JobMatcher.Domain.Models;

namespace JobMatcher.Interfaces.Cli;

public sealed class CliTableWriter
{
    private readonly TextWriter _textWriter;

    public CliTableWriter(TextWriter textWriter)
    {
        _textWriter = textWriter;
    }

    public void WriteTopMatches(IReadOnlyList<MatchResult> matches, int topCount)
    {
        if (matches.Count == 0)
        {
            _textWriter.WriteLine("No matches found.");
            return;
        }

        IReadOnlyList<MatchResult> topMatches = matches.Take(topCount).ToList();
        _textWriter.WriteLine($"{"Score",5}  {"Posted (UTC)",-20}  {"Title",-40}  {"Location",-22}  Reason");
        _textWriter.WriteLine(new string('-', 120));

        foreach (MatchResult match in topMatches)
        {
            string title = PadOrTrim(match.JobPosting.Title, 40);
            string location = PadOrTrim(match.JobPosting.Location, 22);
            string postedAt = match.JobPosting.PostedAtUtc.ToString("yyyy-MM-dd HH:mm");

            _textWriter.WriteLine($"{match.Score,5}  {postedAt,-20}  {title,-40}  {location,-22}  {match.Reason}");
        }
    }

    private static string PadOrTrim(string input, int maxLength)
    {
        if (input.Length <= maxLength)
        {
            return input;
        }

        if (maxLength <= 3)
        {
            return input[..maxLength];
        }

        return string.Concat(input.AsSpan(0, maxLength - 3), "...");
    }
}
