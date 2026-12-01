using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.DTOs.Reservations;

public sealed record TicketResponse(
    Guid Id,
    Guid ReservationId,
    Guid EventId,
    Guid SeatId,
    string Code,
    string IdempotencyKey,
    DateTimeOffset IssuedAt)
{
    public static TicketResponse FromEntity(Ticket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        return new TicketResponse(
            ticket.Id,
            ticket.ReservationId,
            ticket.EventId,
            ticket.SeatId,
            ticket.Code,
            ticket.IdempotencyKey,
            ticket.IssuedAt);
    }
}

public sealed record ReservationResponse(
    Guid Id,
    Guid EventId,
    Guid SeatId,
    string CustomerEmail,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? CancelledAt,
    TicketResponse? Ticket)
{
    public static ReservationResponse FromEntity(Reservation reservation, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentNullException.ThrowIfNull(clock);

        var effectiveStatus = reservation.IsExpired(clock)
            ? ReservationStatus.Expired
            : reservation.Status;

        return new ReservationResponse(
            reservation.Id,
            reservation.EventId,
            reservation.SeatId,
            reservation.CustomerEmail,
            effectiveStatus.ToString(),
            reservation.CreatedAt,
            reservation.ExpiresAt,
            reservation.ConfirmedAt,
            reservation.CancelledAt,
            reservation.Ticket is null ? null : TicketResponse.FromEntity(reservation.Ticket));
    }
}
