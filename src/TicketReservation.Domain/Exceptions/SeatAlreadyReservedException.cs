namespace TicketReservation.Domain.Exceptions;

public sealed class SeatAlreadyReservedException : DomainException
{
    public Guid SeatId { get; }

    public SeatAlreadyReservedException(Guid seatId)
        : base($"O assento '{seatId}' já possui uma reserva ativa.")
    {
        SeatId = seatId;
    }
}
