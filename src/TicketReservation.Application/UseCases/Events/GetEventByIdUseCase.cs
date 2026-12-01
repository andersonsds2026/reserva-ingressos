using TicketReservation.Application.DTOs.Events;
using TicketReservation.Application.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Events;

public sealed class GetEventByIdUseCase
{
    private readonly IEventRepository _eventRepository;
    private readonly IReservationRepository _reservationRepository;
    private readonly IClock _clock;

    public GetEventByIdUseCase(
        IEventRepository eventRepository,
        IReservationRepository reservationRepository,
        IClock clock)
    {
        _eventRepository = eventRepository;
        _reservationRepository = reservationRepository;
        _clock = clock;
    }

    public async Task<EventResponse> ExecuteAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var @event = await _eventRepository.GetByIdWithSeatsAsync(eventId, cancellationToken)
            ?? throw new NotFoundException($"Evento '{eventId}' não encontrado.");

        var activeReservations = await _reservationRepository.GetActiveByEventIdAsync(@event.Id, cancellationToken);
        var occupiedSeatIds = activeReservations
            .Where(reservation => reservation.IsHoldingSeat(_clock))
            .Select(reservation => reservation.SeatId)
            .ToHashSet();

        return EventResponse.FromEntity(@event, occupiedSeatIds);
    }
}
