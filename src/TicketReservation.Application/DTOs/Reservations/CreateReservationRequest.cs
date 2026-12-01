namespace TicketReservation.Application.DTOs.Reservations;

public sealed record CreateReservationRequest(
    Guid EventId,
    Guid SeatId,
    string CustomerEmail);
