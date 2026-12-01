using TicketReservation.Application.DTOs.Reservations;
using TicketReservation.Application.Exceptions;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Reservations;

public sealed class CancelReservationUseCase
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public CancelReservationUseCase(
        IReservationRepository reservationRepository,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _reservationRepository = reservationRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<ReservationResponse> ExecuteAsync(
        Guid reservationId,
        CancellationToken cancellationToken = default)
    {
        var (response, expired) = await _unitOfWork.ExecuteInTransactionAsync<(ReservationResponse? Response, bool Expired)>(async ct =>
        {
            var reservation = await _reservationRepository.GetByIdWithTicketForUpdateAsync(reservationId, ct)
                ?? throw new NotFoundException($"Reserva '{reservationId}' não encontrada.");

            if (reservation.Status == ReservationStatus.Pending && reservation.TryExpire(_clock))
            {
                await _unitOfWork.SaveChangesAsync(ct);
                return (null, true);
            }

            reservation.Cancel(_clock);
            await _unitOfWork.SaveChangesAsync(ct);

            return (ReservationResponse.FromEntity(reservation, _clock), false);
        }, cancellationToken);

        if (expired)
        {
            throw new ReservationExpiredException(reservationId);
        }

        return response!;
    }
}
