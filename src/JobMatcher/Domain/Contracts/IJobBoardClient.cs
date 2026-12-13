using JobMatcher.Domain.Models;

namespace JobMatcher.Domain.Contracts;

public interface IJobBoardClient
{
    Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken);
}
