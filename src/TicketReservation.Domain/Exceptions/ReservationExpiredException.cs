namespace TicketReservation.Domain.Exceptions;

public sealed class ReservationExpiredException : DomainException
{
    public Guid ReservationId { get; }

    public ReservationExpiredException(Guid reservationId)
        : base($"A reserva '{reservationId}' expirou e não pode mais ser utilizada.")
    {
        ReservationId = reservationId;
    }
}
