using System.Net.Mail;
using TicketReservation.Application.DTOs.Reservations;
using TicketReservation.Application.Exceptions;
using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Application.UseCases.Reservations;

public sealed class CreateReservationUseCase
{
    private readonly IEventRepository _eventRepository;
    private readonly IReservationRepository _reservationRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public CreateReservationUseCase(
        IEventRepository eventRepository,
        IReservationRepository reservationRepository,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _eventRepository = eventRepository;
        _reservationRepository = reservationRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public async Task<ReservationResponse> ExecuteAsync(
        CreateReservationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ValidateRequest(request);

        return await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var @event = await _eventRepository.GetByIdWithSeatsAsync(request.EventId, ct)
                ?? throw new NotFoundException($"Evento '{request.EventId}' não encontrado.");

            var seat = await _eventRepository.LockSeatForUpdateAsync(request.SeatId, ct);
            if (seat is null || seat.EventId != @event.Id)
            {
                throw new NotFoundException($"Assento '{request.SeatId}' não encontrado para o evento '{request.EventId}'.");
            }

            var existingActive = await _reservationRepository.GetActiveBySeatIdAsync(seat.Id, ct);
            if (existingActive is not null)
            {
                if (existingActive.TryExpire(_clock))
                {
                    // Persiste a expiração antes de inserir a nova reserva para liberar o índice parcial único no PostgreSQL
                    await _unitOfWork.SaveChangesAsync(ct);
                }
                else
                {
                    throw new SeatAlreadyReservedException(seat.Id);
                }
            }

            var reservation = Reservation.Create(@event, seat, request.CustomerEmail, _clock);
            await _reservationRepository.AddAsync(reservation, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return ReservationResponse.FromEntity(reservation, _clock);
        }, cancellationToken);
    }

    private static void ValidateRequest(CreateReservationRequest request)
    {
        if (request.EventId == Guid.Empty)
        {
            throw new ValidationException("O identificador do evento é obrigatório.");
        }

        if (request.SeatId == Guid.Empty)
        {
            throw new ValidationException("O identificador do assento é obrigatório.");
        }

        if (string.IsNullOrWhiteSpace(request.CustomerEmail))
        {
            throw new ValidationException("O e-mail do cliente é obrigatório.");
        }

        var trimmed = request.CustomerEmail.Trim();
        try
        {
            var address = new MailAddress(trimmed);
            if (!string.Equals(address.Address, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException("O e-mail do cliente possui formato inválido.");
            }
        }
        catch (FormatException)
        {
            throw new ValidationException("O e-mail do cliente possui formato inválido.");
        }
    }
}
