using TicketReservation.Application.DTOs.Reservations;
using TicketReservation.Application.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Reservations;

public sealed class GetReservationByIdUseCase
{
    private readonly IReservationRepository _reservationRepository;
    private readonly IClock _clock;

    public GetReservationByIdUseCase(IReservationRepository reservationRepository, IClock clock)
    {
        _reservationRepository = reservationRepository;
        _clock = clock;
    }

    public async Task<ReservationResponse> ExecuteAsync(
        Guid reservationId,
        CancellationToken cancellationToken = default)
    {
        var reservation = await _reservationRepository.GetByIdWithTicketAsync(reservationId, cancellationToken)
            ?? throw new NotFoundException($"Reserva '{reservationId}' não encontrada.");

        return ReservationResponse.FromEntity(reservation, _clock);
    }
}
