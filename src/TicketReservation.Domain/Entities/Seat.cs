using TicketReservation.Domain.Exceptions;

namespace TicketReservation.Domain.Entities;

public sealed class Seat
{
    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public string Code { get; private set; } = string.Empty;

    private Seat()
    {
    }

    internal static Seat Create(Guid eventId, string code)
    {
        if (eventId == Guid.Empty)
        {
            throw new InvalidReservationStateException("O identificador do evento é obrigatório para o assento.");
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new InvalidReservationStateException("O código do assento é obrigatório.");
        }

        return new Seat
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            Code = code.Trim().ToUpperInvariant()
        };
    }
}
