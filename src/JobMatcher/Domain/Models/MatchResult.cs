namespace JobMatcher.Domain.Models;

public sealed record MatchResult
{
    public MatchResult(JobPosting JobPosting, int Score, string Reason)
    {
        if (Score is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(Score), "Score must be between 0 and 100.");
        }

        this.JobPosting = JobPosting;
        this.Score = Score;
        this.Reason = Reason;
    }

    public JobPosting JobPosting { get; }

    public int Score { get; }

    public string Reason { get; }
}
