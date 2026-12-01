using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Infrastructure.Time;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
