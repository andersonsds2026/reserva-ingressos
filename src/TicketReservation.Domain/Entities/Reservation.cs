using System.Net.Mail;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Exceptions;
using TicketReservation.Domain.Interfaces;

namespace TicketReservation.Domain.Entities;

public sealed class Reservation
{
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromMinutes(5);

    public Guid Id { get; private set; }
    public Guid EventId { get; private set; }
    public Guid SeatId { get; private set; }
    public string CustomerEmail { get; private set; } = string.Empty;
    public ReservationStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public Ticket? Ticket { get; private set; }

    private Reservation()
    {
    }

    public static Reservation Create(
        Event @event,
        Seat seat,
        string customerEmail,
        IClock clock)
    {
        ArgumentNullException.ThrowIfNull(@event);
        ArgumentNullException.ThrowIfNull(seat);
        ArgumentNullException.ThrowIfNull(clock);

        if (seat.EventId != @event.Id)
        {
            throw new InvalidReservationStateException("O assento informado não pertence ao evento selecionado.");
        }

        @event.EnsureAcceptingReservations(clock);

        var normalizedEmail = ValidateEmail(customerEmail);
        var now = clock.UtcNow.ToUniversalTime();

        return new Reservation
        {
            Id = Guid.NewGuid(),
            EventId = @event.Id,
            SeatId = seat.Id,
            CustomerEmail = normalizedEmail,
            Status = ReservationStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now.Add(DefaultDuration)
        };
    }

    /// <summary>
    /// Uma reserva pendente é considerada expirada quando o relógio atinge ou ultrapassa ExpiresAt (ex.: aos exatos 5 minutos).
    /// </summary>
    public bool IsExpired(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        return Status == ReservationStatus.Expired
            || (Status == ReservationStatus.Pending && clock.UtcNow >= ExpiresAt);
    }

    /// <summary>
    /// Indica se esta reserva ainda bloqueia o assento contra novas reservas.
    /// </summary>
    public bool IsHoldingSeat(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        return Status == ReservationStatus.Confirmed
            || (Status == ReservationStatus.Pending && !IsExpired(clock));
    }

    /// <summary>
    /// Confirma uma reserva pendente dentro do prazo de 5 minutos e emite o ingresso.
    /// Reenvios com a mesma chave de idempotência retornam o mesmo ingresso sem duplicar a emissão.
    /// </summary>
    public Ticket Confirm(string idempotencyKey, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new InvalidReservationStateException("A chave de idempotência é obrigatória para confirmar a reserva.");
        }

        var normalizedKey = idempotencyKey.Trim();

        if (Status == ReservationStatus.Confirmed && Ticket is not null)
        {
            if (string.Equals(Ticket.IdempotencyKey, normalizedKey, StringComparison.Ordinal))
            {
                return Ticket;
            }

            throw new InvalidReservationStateException("A reserva já foi confirmada anteriormente com outra chave de idempotência.");
        }

        if (Status == ReservationStatus.Cancelled)
        {
            throw new InvalidReservationStateException("Não é possível confirmar uma reserva cancelada.");
        }

        if (Status == ReservationStatus.Expired)
        {
            throw new ReservationExpiredException(Id);
        }

        if (IsExpired(clock))
        {
            Status = ReservationStatus.Expired;
            throw new ReservationExpiredException(Id);
        }

        var now = clock.UtcNow.ToUniversalTime();
        Status = ReservationStatus.Confirmed;
        ConfirmedAt = now;
        Ticket = Ticket.Issue(this, normalizedKey, now);

        return Ticket;
    }

    public void Cancel(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (Status == ReservationStatus.Pending && IsExpired(clock))
        {
            Status = ReservationStatus.Expired;
            throw new ReservationExpiredException(Id);
        }

        if (Status != ReservationStatus.Pending)
        {
            throw new InvalidReservationStateException($"Não é possível cancelar uma reserva no status '{Status}'.");
        }

        Status = ReservationStatus.Cancelled;
        CancelledAt = clock.UtcNow.ToUniversalTime();
    }

    public bool TryExpire(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);

        if (Status != ReservationStatus.Pending || clock.UtcNow < ExpiresAt)
        {
            return false;
        }

        Status = ReservationStatus.Expired;
        return true;
    }

    private static string ValidateEmail(string customerEmail)
    {
        if (string.IsNullOrWhiteSpace(customerEmail))
        {
            throw new InvalidReservationStateException("O e-mail do cliente é obrigatório.");
        }

        var trimmed = customerEmail.Trim();

        try
        {
            var address = new MailAddress(trimmed);
            if (!string.Equals(address.Address, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidReservationStateException("O e-mail do cliente possui formato inválido.");
            }

            return trimmed.ToLowerInvariant();
        }
        catch (FormatException)
        {
            throw new InvalidReservationStateException("O e-mail do cliente possui formato inválido.");
        }
    }
}
