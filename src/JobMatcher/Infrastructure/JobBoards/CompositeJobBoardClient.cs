using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Infrastructure.JobBoards;

public sealed class CompositeJobBoardClient : IJobBoardClient
{
    private readonly IReadOnlyList<IJobBoardClient> _clients;

    public CompositeJobBoardClient(IReadOnlyList<IJobBoardClient> clients)
    {
        _clients = clients ?? throw new ArgumentNullException(nameof(clients));
    }

    public async Task<IReadOnlyList<JobPosting>> GetLatestJobsAsync(CancellationToken cancellationToken)
    {
        List<JobPosting> aggregated = [];
        HashSet<string> seenKeys = new(StringComparer.OrdinalIgnoreCase);

        foreach (IJobBoardClient client in _clients)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string sourceName = client.GetType().Name;
            Console.WriteLine($"[Source] Fetching from {sourceName}...");

            IReadOnlyList<JobPosting> postings;
            try
            {
                postings = await client.GetLatestJobsAsync(cancellationToken);
                Console.WriteLine($"[Source] {sourceName} returned {postings.Count} job(s).");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"Job source failed ({sourceName}): {exception.Message}");
                continue;
            }

            foreach (JobPosting posting in postings)
            {
                string dedupKey = $"{posting.Source}|{posting.SourceJobId}";
                if (!seenKeys.Add(dedupKey))
                {
                    continue;
                }

                aggregated.Add(posting);
            }

            Console.WriteLine($"[Source] Aggregated total so far: {aggregated.Count} job(s).");
        }

        return aggregated
            .OrderByDescending(posting => posting.PostedAtUtc)
            .ToList();
    }
}
