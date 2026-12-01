using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Reservations;

public sealed class ExpireReservationsUseCase
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public ExpireReservationsUseCase(
        IReservationRepository reservationRepository,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _reservationRepository = reservationRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<int> ExecuteAsync(int batchSize = 100, CancellationToken cancellationToken = default)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize), "O tamanho do lote deve ser maior que zero.");
        }

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var expiredCandidates = await _reservationRepository.GetExpiredPendingAsync(_clock.UtcNow, batchSize, ct);
            var expiredCount = 0;

            foreach (var reservation in expiredCandidates)
            {
                if (reservation.TryExpire(_clock))
                {
                    expiredCount++;
                }
            }

            if (expiredCount > 0)
            {
                await _unitOfWork.SaveChangesAsync(ct);
            }

            return expiredCount;
        }, cancellationToken);
    }
}
