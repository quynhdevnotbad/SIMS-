// SIMS.Infrastructure/Services/IClock.cs
// Testable clock abstraction so registration period checks never call DateTime.Now directly.

namespace SIMS.Infrastructure.Services;

public interface IClock
{
    DateTime UtcNow { get; }
    DateOnly VietnamToday => DateOnly.FromDateTime(UtcNow.AddHours(7));
}

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
