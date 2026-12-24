using Microsoft.EntityFrameworkCore;
using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Infrastructure.Persistence.Repositories;

internal sealed class ReservationRepository : IReservationRepository
{
    private readonly AppDbContext _dbContext;

    public ReservationRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Reservation reservation, CancellationToken cancellationToken = default)
        => await _dbContext.Reservations.AddAsync(reservation, cancellationToken);

    public async Task AddTicketAsync(Ticket ticket, CancellationToken cancellationToken = default)
        => await _dbContext.Tickets.AddAsync(ticket, cancellationToken);

    public async Task<Reservation?> GetByIdWithTicketAsync(Guid reservationId, CancellationToken cancellationToken = default)
        => await _dbContext.Reservations
            .Include(r => r.Ticket)
            .FirstOrDefaultAsync(r => r.Id == reservationId, cancellationToken);

    public async Task<Reservation?> GetByIdWithTicketForUpdateAsync(Guid reservationId, CancellationToken cancellationToken = default)
    {
        var reservation = await _dbContext.Reservations
            .FromSqlInterpolated($"SELECT * FROM reservations WHERE id = {reservationId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

        if (reservation is not null)
        {
            await _dbContext.Entry(reservation)
                .Reference(r => r.Ticket)
                .LoadAsync(cancellationToken);
        }

        return reservation;
    }

    public async Task<Reservation?> GetActiveBySeatIdAsync(Guid seatId, CancellationToken cancellationToken = default)
        => await _dbContext.Reservations
            .FromSqlInterpolated($"""
                SELECT * FROM reservations
                WHERE seat_id = {seatId}
                  AND status IN ('Pending', 'Confirmed')
                FOR UPDATE
                """)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Reservation>> GetActiveByEventIdAsync(Guid eventId, CancellationToken cancellationToken = default)
        => await _dbContext.Reservations
            .AsNoTracking()
            .Where(r => r.EventId == eventId && (r.Status == ReservationStatus.Pending || r.Status == ReservationStatus.Confirmed))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Reservation>> GetExpiredPendingAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken = default)
        => await _dbContext.Reservations
            .FromSqlInterpolated($"""
                SELECT * FROM reservations
                WHERE status = 'Pending' AND expires_at <= {utcNow}
                ORDER BY expires_at
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(cancellationToken);
}
