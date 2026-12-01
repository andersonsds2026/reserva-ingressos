using TicketReservation.Domain.Entities;

namespace TicketReservation.Domain.Interfaces;

public interface IReservationRepository
{
    Task AddAsync(Reservation reservation, CancellationToken cancellationToken = default);
    Task AddTicketAsync(Ticket ticket, CancellationToken cancellationToken = default);
    Task<Reservation?> GetByIdWithTicketAsync(Guid reservationId, CancellationToken cancellationToken = default);
    Task<Reservation?> GetByIdWithTicketForUpdateAsync(Guid reservationId, CancellationToken cancellationToken = default);
    Task<Reservation?> GetActiveBySeatIdAsync(Guid seatId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Reservation>> GetActiveByEventIdAsync(Guid eventId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Reservation>> GetExpiredPendingAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken = default);
}
