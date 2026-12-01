using TicketReservation.Application.DTOs.Reservations;
using TicketReservation.Application.Exceptions;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Reservations;

public sealed class ConfirmReservationUseCase
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public ConfirmReservationUseCase(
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
        string? idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new ValidationException("O cabeçalho 'Idempotency-Key' é obrigatório para confirmar a reserva.");
        }

        var normalizedKey = idempotencyKey.Trim();

        var (response, expired) = await _unitOfWork.ExecuteInTransactionAsync<(ReservationResponse? Response, bool Expired)>(async ct =>
        {
            var reservation = await _reservationRepository.GetByIdWithTicketForUpdateAsync(reservationId, ct)
                ?? throw new NotFoundException($"Reserva '{reservationId}' não encontrada.");

            if (reservation.Status == ReservationStatus.Confirmed && reservation.Ticket is not null)
            {
                if (string.Equals(reservation.Ticket.IdempotencyKey, normalizedKey, StringComparison.Ordinal))
                {
                    return (ReservationResponse.FromEntity(reservation, _clock), false);
                }

                throw new InvalidReservationStateException("A reserva já foi confirmada anteriormente com outra chave de idempotência.");
            }

            if (reservation.Status == ReservationStatus.Pending && reservation.TryExpire(_clock))
            {
                await _unitOfWork.SaveChangesAsync(ct);
                return (null, true);
            }

            var ticket = reservation.Confirm(normalizedKey, _clock);
            await _reservationRepository.AddTicketAsync(ticket, ct);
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
