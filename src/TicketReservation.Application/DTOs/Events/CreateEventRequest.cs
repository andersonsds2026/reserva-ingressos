namespace TicketReservation.Application.DTOs.Events;

public sealed record CreateEventRequest(
    string Name,
    DateTimeOffset Date,
    IReadOnlyList<string> SeatCodes);
