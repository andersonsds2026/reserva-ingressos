using TicketReservation.Application.DTOs.Events;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Events;

public sealed class ListEventsUseCase
{
    private readonly IEventRepository _eventRepository;
    private readonly IReservationRepository _reservationRepository;
    private readonly IClock _clock;

    public ListEventsUseCase(
        IEventRepository eventRepository,
        IReservationRepository reservationRepository,
        IClock clock)
    {
        _eventRepository = eventRepository;
        _reservationRepository = reservationRepository;
        _clock = clock;
    }

    public async Task<IReadOnlyList<EventResponse>> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var events = await _eventRepository.ListAsync(cancellationToken);
        var responses = new List<EventResponse>(events.Count);

        foreach (var @event in events)
        {
            var activeReservations = await _reservationRepository.GetActiveByEventIdAsync(@event.Id, cancellationToken);
            var occupiedSeatIds = activeReservations
                .Where(reservation => reservation.IsHoldingSeat(_clock))
                .Select(reservation => reservation.SeatId)
                .ToHashSet();

            responses.Add(EventResponse.FromEntity(@event, occupiedSeatIds));
        }

        return responses;
    }
}
