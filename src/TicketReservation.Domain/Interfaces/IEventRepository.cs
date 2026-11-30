using TicketReservation.Domain.Entities;

namespace TicketReservation.Domain.Interfaces;

public interface IEventRepository
{
    Task AddAsync(Event @event, CancellationToken cancellationToken = default);
    Task<Event?> GetByIdWithSeatsAsync(Guid eventId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Event>> ListAsync(CancellationToken cancellationToken = default);
    Task<Seat?> LockSeatForUpdateAsync(Guid seatId, CancellationToken cancellationToken = default);
}
