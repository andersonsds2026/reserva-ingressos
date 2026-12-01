using Microsoft.EntityFrameworkCore;
using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Infrastructure.Persistence.Repositories;

internal sealed class EventRepository : IEventRepository
{
    private readonly AppDbContext _dbContext;

    public EventRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task AddAsync(Event @event, CancellationToken cancellationToken = default)
        => await _dbContext.Events.AddAsync(@event, cancellationToken);

    public async Task<Event?> GetByIdWithSeatsAsync(Guid eventId, CancellationToken cancellationToken = default)
        => await _dbContext.Events
            .Include(e => e.Seats)
            .FirstOrDefaultAsync(e => e.Id == eventId, cancellationToken);

    public async Task<IReadOnlyList<Event>> ListAsync(CancellationToken cancellationToken = default)
        => await _dbContext.Events
            .AsNoTracking()
            .Include(e => e.Seats)
            .OrderBy(e => e.Date)
            .ToListAsync(cancellationToken);

    public async Task<Seat?> LockSeatForUpdateAsync(Guid seatId, CancellationToken cancellationToken = default)
        => await _dbContext.Seats
            .FromSqlInterpolated($"SELECT * FROM seats WHERE id = {seatId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
}
