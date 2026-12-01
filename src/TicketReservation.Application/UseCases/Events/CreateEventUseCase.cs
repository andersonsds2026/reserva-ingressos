using TicketReservation.Application.DTOs.Events;
using TicketReservation.Application.Exceptions;
using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Events;

public sealed class CreateEventUseCase
{
    private readonly IEventRepository _eventRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public CreateEventUseCase(
        IEventRepository eventRepository,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _eventRepository = eventRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<EventResponse> ExecuteAsync(
        CreateEventRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.SeatCodes is null || request.SeatCodes.Count == 0)
        {
            throw new ValidationException("O evento deve possuir pelo menos um assento.");
        }

        Event @event;
        try
        {
            @event = Event.Create(request.Name, request.Date, request.SeatCodes, _clock);
        }
        catch (InvalidReservationStateException ex)
        {
            throw new ValidationException(ex.Message);
        }

        await _eventRepository.AddAsync(@event, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return EventResponse.FromEntity(@event);
    }
}
