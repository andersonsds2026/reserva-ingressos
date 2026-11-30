using TicketReservation.Domain.Interfaces;

namespace TicketReservation.UnitTests.Fakes;

public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; private set; }

    public FakeClock(DateTimeOffset initialUtcNow)
    {
        UtcNow = initialUtcNow.ToUniversalTime();
    }

    public void Advance(TimeSpan duration)
    {
        UtcNow = UtcNow.Add(duration);
    }
}
