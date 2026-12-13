using JobMatcher.Domain.Contracts;

namespace JobMatcher.Infrastructure.Time;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
