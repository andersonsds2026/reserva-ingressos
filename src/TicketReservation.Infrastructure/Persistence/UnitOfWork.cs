using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TicketReservation.Domain.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Infrastructure.Persistence;

internal sealed class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _dbContext;

    public UnitOfWork(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new InvalidReservationStateException("A reserva foi alterada concorrentemente por outra operação.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            if (string.Equals(pgEx.ConstraintName, "ux_reservations_active_seat", StringComparison.Ordinal))
            {
                throw new SeatAlreadyReservedException(Guid.Empty);
            }

            if (string.Equals(pgEx.ConstraintName, "ux_tickets_reservation_id", StringComparison.Ordinal)
                || string.Equals(pgEx.ConstraintName, "ux_tickets_reservation_idempotency", StringComparison.Ordinal))
            {
                throw new InvalidReservationStateException("A reserva já possui um ingresso emitido.");
            }

            throw;
        }
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (_dbContext.Database.CurrentTransaction is not null)
        {
            return await operation(cancellationToken);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            var result = await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
