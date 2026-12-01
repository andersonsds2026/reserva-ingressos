using TicketReservation.Domain.Entities;

namespace TicketReservation.Application.DTOs.Events;

public sealed record SeatResponse(
    Guid Id,
    string Code,
    bool IsAvailable);

public sealed record EventResponse(
    Guid Id,
    string Name,
    DateTimeOffset Date,
    IReadOnlyList<SeatResponse> Seats)
{
    public static EventResponse FromEntity(Event @event, IReadOnlySet<Guid>? occupiedSeatIds = null)
    {
        ArgumentNullException.ThrowIfNull(@event);

        var seats = @event.Seats
            .OrderBy(seat => seat.Code, StringComparer.Ordinal)
            .Select(seat => new SeatResponse(
                seat.Id,
                seat.Code,
                occupiedSeatIds is null || !occupiedSeatIds.Contains(seat.Id)))
            .ToList();

        return new EventResponse(@event.Id, @event.Name, @event.Date, seats);
    }
}
