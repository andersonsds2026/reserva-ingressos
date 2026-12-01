using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.UnitTests.Fakes;

internal sealed class InMemoryEventRepository : IEventRepository
{
    private readonly List<Event> _events = [];

    public Task AddAsync(Event @event, CancellationToken cancellationToken = default)
    {
        _events.Add(@event);
        return Task.CompletedTask;
    }

    public Task<Event?> GetByIdWithSeatsAsync(Guid eventId, CancellationToken cancellationToken = default)
        => Task.FromResult(_events.FirstOrDefault(e => e.Id == eventId));

    public Task<IReadOnlyList<Event>> ListAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Event>>(_events.ToList());

    public Task<Seat?> LockSeatForUpdateAsync(Guid seatId, CancellationToken cancellationToken = default)
        => Task.FromResult(_events.SelectMany(e => e.Seats).FirstOrDefault(s => s.Id == seatId));
}

internal sealed class InMemoryReservationRepository : IReservationRepository
{
    private readonly List<Reservation> _reservations = [];
    private readonly List<Ticket> _tickets = [];

    public IReadOnlyList<Reservation> Reservations => _reservations;
    public IReadOnlyList<Ticket> Tickets => _tickets;

    public Task AddAsync(Reservation reservation, CancellationToken cancellationToken = default)
    {
        _reservations.Add(reservation);
        return Task.CompletedTask;
    }

    public Task AddTicketAsync(Ticket ticket, CancellationToken cancellationToken = default)
    {
        _tickets.Add(ticket);
        return Task.CompletedTask;
    }

    public Task<Reservation?> GetByIdWithTicketAsync(Guid reservationId, CancellationToken cancellationToken = default)
        => Task.FromResult(_reservations.FirstOrDefault(r => r.Id == reservationId));

    public Task<Reservation?> GetByIdWithTicketForUpdateAsync(Guid reservationId, CancellationToken cancellationToken = default)
        => GetByIdWithTicketAsync(reservationId, cancellationToken);

    public Task<Reservation?> GetActiveBySeatIdAsync(Guid seatId, CancellationToken cancellationToken = default)
        => Task.FromResult(_reservations.FirstOrDefault(r =>
            r.SeatId == seatId && (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Confirmed)));

    public Task<IReadOnlyList<Reservation>> GetActiveByEventIdAsync(Guid eventId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Reservation>>(_reservations
            .Where(r => r.EventId == eventId && (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Confirmed))
            .ToList());

    public Task<IReadOnlyList<Reservation>> GetExpiredPendingAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Reservation>>(_reservations
            .Where(r => r.Status == ReservationStatus.Pending && r.ExpiresAt <= utcNow)
            .Take(batchSize)
            .ToList());
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveChangesCount { get; private set; }
    public int TransactionCount { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveChangesCount++;
        return Task.FromResult(1);
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        TransactionCount++;
        return await operation(cancellationToken);
    }
}
