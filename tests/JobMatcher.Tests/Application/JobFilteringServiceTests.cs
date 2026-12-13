using JobMatcher.Application;
using JobMatcher.Domain.Contracts;
using JobMatcher.Domain.Models;

namespace JobMatcher.Tests.Application;

public sealed class JobFilteringServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 2, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Filter_ShouldKeepRecentMunichJob_WhenAllFiltersMatch()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Senior Software Engineer",
            location: "Munich, Germany",
            postedAtUtc: FixedNow.AddHours(-2));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Single(result);
        Assert.Equal(jobPosting, result[0]);
    }

    [Fact]
    public void Filter_ShouldKeepRecentGreaterMunichJob_WhenLocationIsMetroArea()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Senior Software Engineer",
            location: "Garching bei München, Bavaria, Germany",
            postedAtUtc: FixedNow.AddHours(-2));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Single(result);
        Assert.Equal(jobPosting, result[0]);
    }

    [Fact]
    public void Filter_ShouldKeepRecentGreaterMunichJob_WhenLocationTextIsGreaterMunich()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Backend Engineer",
            location: "Greater Munich Metropolitan Area",
            postedAtUtc: FixedNow.AddHours(-1));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Single(result);
        Assert.Equal(jobPosting, result[0]);
    }

    [Fact]
    public void Filter_ShouldKeepRecentRemoteJob_WhenLocationIsRemote()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Backend Engineer",
            location: "Remote - Germany",
            postedAtUtc: FixedNow.AddHours(-4));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Single(result);
        Assert.Equal(jobPosting, result[0]);
    }

    [Fact]
    public void Filter_ShouldDropOldJob_WhenPostedMoreThan24HoursAgo()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Backend Engineer",
            location: "Munich",
            postedAtUtc: FixedNow.AddHours(-24).AddSeconds(-1));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Empty(result);
    }

    [Fact]
    public void Filter_ShouldDropIrrelevantTitle_WhenTitleDoesNotMatchKeywords()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Office Manager",
            location: "Munich",
            postedAtUtc: FixedNow.AddHours(-1));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Empty(result);
    }

    [Fact]
    public void Filter_ShouldDropNonMetroNonRemoteJob_WhenLocationIsOutsideGreaterMunich()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Backend Engineer",
            location: "Nuremberg, Bavaria, Germany",
            postedAtUtc: FixedNow.AddHours(-1));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Empty(result);
    }

    [Fact]
    public void Filter_ShouldKeepJob_WhenPostedExactly24HoursAgo()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Platform Engineer",
            location: "Munich",
            postedAtUtc: FixedNow.AddHours(-24));

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Single(result);
        Assert.Equal(jobPosting, result[0]);
    }

    [Fact]
    public void Filter_ShouldDropJob_WhenGermanLanguageIsRequired()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Senior Backend Engineer",
            location: "Munich, Germany",
            postedAtUtc: FixedNow.AddHours(-2),
            rawPayload: "Candidates must speak German fluently. German language required for customer-facing communication.");

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Empty(result);
    }

    [Fact]
    public void Filter_ShouldKeepJob_WhenGermanIsExplicitlyNotRequired()
    {
        JobFilteringService service = CreateService();
        JobPosting jobPosting = CreateJobPosting(
            title: "Senior Backend Engineer",
            location: "Munich, Germany",
            postedAtUtc: FixedNow.AddHours(-2),
            rawPayload: "German not required. English is the working language.");

        IReadOnlyList<JobPosting> result = service.Filter([jobPosting]);

        Assert.Single(result);
        Assert.Equal(jobPosting, result[0]);
    }

    private static JobFilteringService CreateService()
    {
        return new JobFilteringService(new FakeClock(FixedNow));
    }

    private static JobPosting CreateJobPosting(string title, string location, DateTimeOffset postedAtUtc, string rawPayload = "{}")
    {
        return new JobPosting(
            Source: "LinkedIn",
            SourceJobId: Guid.NewGuid().ToString(),
            Title: title,
            Location: location,
            PostedAtUtc: postedAtUtc,
            RawPayload: rawPayload);
    }

    private sealed class FakeClock : IClock
    {
        public FakeClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
