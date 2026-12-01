using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Exceptions;
using TicketReservation.UnitTests.Fakes;

namespace TicketReservation.UnitTests.Domain;

public sealed class ReservationTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_ValidSeatAndFutureEvent_CreatesPendingReservationForFiveMinutes()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();

        var reservation = Reservation.Create(@event, seat, "Cliente@Exemplo.com", clock);

        Assert.Equal(ReservationStatus.Pending, reservation.Status);
        Assert.Equal("cliente@exemplo.com", reservation.CustomerEmail);
        Assert.Equal(BaseTime, reservation.CreatedAt);
        Assert.Equal(BaseTime.AddMinutes(5), reservation.ExpiresAt);
        Assert.True(reservation.IsHoldingSeat(clock));
        Assert.False(reservation.IsExpired(clock));
    }

    [Fact]
    public void Confirm_AtFourMinutesFiftyNineSeconds_ConfirmsReservationAndIssuesTicket()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();
        var reservation = Reservation.Create(@event, seat, "comprador@exemplo.com", clock);

        // Avança o relógio de teste exatamente para 4min59s (sem esperar tempo real)
        clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));

        var ticket = reservation.Confirm("idem-key-001", clock);

        Assert.Equal(ReservationStatus.Confirmed, reservation.Status);
        Assert.Equal(clock.UtcNow, reservation.ConfirmedAt);
        Assert.NotNull(ticket);
        Assert.Equal(reservation.Id, ticket.ReservationId);
        Assert.Equal(@event.Id, ticket.EventId);
        Assert.Equal(seat.Id, ticket.SeatId);
        Assert.Equal("idem-key-001", ticket.IdempotencyKey);
        Assert.StartsWith("TKT-", ticket.Code);
        Assert.True(reservation.IsHoldingSeat(clock));
    }

    [Fact]
    public void Confirm_AtExactFiveMinutes_ExpiresReservationAndAllowsSeatToBeReservedAgain()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();
        var firstReservation = Reservation.Create(@event, seat, "primeiro@exemplo.com", clock);

        // Avança o relógio de teste para exatos 5min00s
        clock.Advance(TimeSpan.FromMinutes(5));

        Assert.True(firstReservation.IsExpired(clock));
        Assert.False(firstReservation.IsHoldingSeat(clock));

        Assert.Throws<ReservationExpiredException>(() =>
            firstReservation.Confirm("idem-key-expirada", clock));

        Assert.Equal(ReservationStatus.Expired, firstReservation.Status);
        Assert.Null(firstReservation.Ticket);

        // Como a primeira expirou aos 5min, o assento pode ser reservado novamente
        var secondReservation = Reservation.Create(@event, seat, "segundo@exemplo.com", clock);
        Assert.Equal(ReservationStatus.Pending, secondReservation.Status);
        Assert.Equal(seat.Id, secondReservation.SeatId);
        Assert.True(secondReservation.IsHoldingSeat(clock));
    }

    [Fact]
    public void Confirm_TwiceWithSameIdempotencyKey_ReturnsSameTicketWithoutReissuing()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();
        var reservation = Reservation.Create(@event, seat, "cliente@exemplo.com", clock);

        clock.Advance(TimeSpan.FromMinutes(1));
        var firstTicket = reservation.Confirm("chave-unica-123", clock);

        // Mesmo após passar o tempo de expiração inicial, o reenvio idempotente retorna o mesmo ingresso
        clock.Advance(TimeSpan.FromMinutes(10));
        var secondTicket = reservation.Confirm("chave-unica-123", clock);

        Assert.Same(firstTicket, secondTicket);
        Assert.Equal(firstTicket.Id, secondTicket.Id);
        Assert.Equal(firstTicket.Code, secondTicket.Code);
    }

    [Fact]
    public void Confirm_AlreadyConfirmedWithDifferentIdempotencyKey_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();
        var reservation = Reservation.Create(@event, seat, "cliente@exemplo.com", clock);

        reservation.Confirm("chave-1", clock);

        Assert.Throws<InvalidReservationStateException>(() =>
            reservation.Confirm("chave-2", clock));
    }

    [Fact]
    public void Cancel_PendingReservationBeforeExpiration_MarksCancelledAndReleasesSeat()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();
        var reservation = Reservation.Create(@event, seat, "cliente@exemplo.com", clock);

        clock.Advance(TimeSpan.FromMinutes(2));
        reservation.Cancel(clock);

        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);
        Assert.Equal(clock.UtcNow, reservation.CancelledAt);
        Assert.False(reservation.IsHoldingSeat(clock));
    }

    [Fact]
    public void Confirm_CancelledReservation_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();
        var reservation = Reservation.Create(@event, seat, "cliente@exemplo.com", clock);

        reservation.Cancel(clock);

        Assert.Throws<InvalidReservationStateException>(() =>
            reservation.Confirm("chave-cancelada", clock));
    }

    [Fact]
    public void TryExpire_ReturnsFalseBeforeFiveMinutesAndTrueAtFiveMinutes()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var seat = @event.Seats.Single();
        var reservation = Reservation.Create(@event, seat, "cliente@exemplo.com", clock);

        clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
        Assert.False(reservation.TryExpire(clock));
        Assert.Equal(ReservationStatus.Pending, reservation.Status);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(reservation.TryExpire(clock));
        Assert.Equal(ReservationStatus.Expired, reservation.Status);

        // Segunda chamada não deve alterar novamente
        Assert.False(reservation.TryExpire(clock));
    }

    [Fact]
    public void Create_SeatFromAnotherEvent_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);
        var eventA = Event.Create("Evento A", BaseTime.AddDays(5), ["A1"], clock);
        var eventB = Event.Create("Evento B", BaseTime.AddDays(5), ["B1"], clock);

        Assert.Throws<InvalidReservationStateException>(() =>
            Reservation.Create(eventA, eventB.Seats.Single(), "cliente@exemplo.com", clock));
    }

    [Theory]
    [InlineData("")]
    [InlineData("email-invalido")]
    public void Create_InvalidEmail_ThrowsInvalidReservationStateException(string email)
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);

        Assert.Throws<InvalidReservationStateException>(() =>
            Reservation.Create(@event, @event.Seats.Single(), email, clock));
    }

    [Fact]
    public void DomainAssembly_HasNoReferenceToAspNetCoreOrEntityFrameworkCore()
    {
        var referencedAssemblies = typeof(Reservation).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(referencedAssemblies, name =>
            name.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referencedAssemblies, name =>
            name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
    }
}
