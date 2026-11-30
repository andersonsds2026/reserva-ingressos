using TicketReservation.Domain.Exceptions;

namespace TicketReservation.Domain.Entities;

public sealed class Ticket
{
    public Guid Id { get; private set; }
    public Guid ReservationId { get; private set; }
    public Guid EventId { get; private set; }
    public Guid SeatId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAt { get; private set; }

    private Ticket()
    {
    }

    internal static Ticket Issue(Reservation reservation, string idempotencyKey, DateTimeOffset issuedAt)
    {
        ArgumentNullException.ThrowIfNull(reservation);

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new InvalidReservationStateException("A chave de idempotência é obrigatória para emitir o ingresso.");
        }

        var id = Guid.NewGuid();
        var code = $"TKT-{id.ToString("N")[..12].ToUpperInvariant()}";

        return new Ticket
        {
            Id = id,
            ReservationId = reservation.Id,
            EventId = reservation.EventId,
            SeatId = reservation.SeatId,
            Code = code,
            IdempotencyKey = idempotencyKey.Trim(),
            IssuedAt = issuedAt.ToUniversalTime()
        };
    }
}
