using TicketReservation.Domain.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Domain.Entities;

public sealed class Event
{
    private readonly List<Seat> _seats = [];

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset Date { get; private set; }
    public IReadOnlyCollection<Seat> Seats => _seats.AsReadOnly();

    private Event()
    {
    }

    public static Event Create(
        string name,
        DateTimeOffset date,
        IEnumerable<string> seatCodes,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(seatCodes);

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidReservationStateException("O nome do evento é obrigatório.");
        }

        if (date <= clock.UtcNow)
        {
            throw new InvalidReservationStateException("A data do evento deve estar no futuro.");
        }

        var normalizedCodes = seatCodes
            .Select(code => code?.Trim().ToUpperInvariant() ?? string.Empty)
            .ToList();

        if (normalizedCodes.Count == 0)
        {
            throw new InvalidReservationStateException("O evento deve possuir pelo menos um assento.");
        }

        if (normalizedCodes.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidReservationStateException("Todos os códigos de assento devem ser preenchidos.");
        }

        var distinctCount = normalizedCodes.Distinct(StringComparer.Ordinal).Count();
        if (distinctCount != normalizedCodes.Count)
        {
            throw new InvalidReservationStateException("O evento não pode conter códigos de assento duplicados.");
        }

        var @event = new Event
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Date = date.ToUniversalTime()
        };

        foreach (var code in normalizedCodes)
        {
            @event._seats.Add(Seat.Create(@event.Id, code));
        }

        return @event;
    }

    public void EnsureAcceptingReservations(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (Date <= clock.UtcNow)
        {
            throw new InvalidReservationStateException("Não é permitido reservar assentos para eventos que já ocorreram.");
        }
    }

    public Seat? FindSeat(Guid seatId) => _seats.FirstOrDefault(s => s.Id == seatId);
}
