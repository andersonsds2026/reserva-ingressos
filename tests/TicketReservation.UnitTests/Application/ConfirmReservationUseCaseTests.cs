using TicketReservation.Application.Exceptions;
using TicketReservation.Application.UseCases.Reservations;
using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Exceptions;
using TicketReservation.UnitTests.Fakes;

namespace TicketReservation.UnitTests.Application;

public sealed class ConfirmReservationUseCaseTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExecuteAsync_AtFourMinutesFiftyNineSeconds_ConfirmsAndIssuesSingleTicket()
    {
        var clock = new FakeClock(BaseTime);
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var reservation = Reservation.Create(@event, @event.Seats.Single(), "cliente@exemplo.com", clock);
        await reservationRepository.AddAsync(reservation);

        clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));

        var useCase = new ConfirmReservationUseCase(reservationRepository, unitOfWork, clock);
        var response = await useCase.ExecuteAsync(reservation.Id, "idem-key-1");

        Assert.Equal("Confirmed", response.Status);
        Assert.NotNull(response.Ticket);
        Assert.Equal("idem-key-1", response.Ticket.IdempotencyKey);
        Assert.Single(reservationRepository.Tickets);
    }

    [Fact]
    public async Task ExecuteAsync_SameIdempotencyKeyTwice_ReturnsSameTicketAndEmitsOnce()
    {
        var clock = new FakeClock(BaseTime);
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var reservation = Reservation.Create(@event, @event.Seats.Single(), "cliente@exemplo.com", clock);
        await reservationRepository.AddAsync(reservation);

        var useCase = new ConfirmReservationUseCase(reservationRepository, unitOfWork, clock);

        var first = await useCase.ExecuteAsync(reservation.Id, "idem-key-repetida");
        clock.Advance(TimeSpan.FromMinutes(10));
        var second = await useCase.ExecuteAsync(reservation.Id, "idem-key-repetida");

        Assert.NotNull(first.Ticket);
        Assert.NotNull(second.Ticket);
        Assert.Equal(first.Ticket.Id, second.Ticket.Id);
        Assert.Equal(first.Ticket.Code, second.Ticket.Code);
        Assert.Single(reservationRepository.Tickets);
    }

    [Fact]
    public async Task ExecuteAsync_DifferentIdempotencyKeyAfterConfirmed_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var reservation = Reservation.Create(@event, @event.Seats.Single(), "cliente@exemplo.com", clock);
        await reservationRepository.AddAsync(reservation);

        var useCase = new ConfirmReservationUseCase(reservationRepository, unitOfWork, clock);
        await useCase.ExecuteAsync(reservation.Id, "chave-original");

        await Assert.ThrowsAsync<InvalidReservationStateException>(() =>
            useCase.ExecuteAsync(reservation.Id, "chave-diferente"));
    }

    [Fact]
    public async Task ExecuteAsync_AtExactFiveMinutes_MarksExpiredAndThrowsReservationExpiredException()
    {
        var clock = new FakeClock(BaseTime);
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var reservation = Reservation.Create(@event, @event.Seats.Single(), "cliente@exemplo.com", clock);
        await reservationRepository.AddAsync(reservation);

        clock.Advance(TimeSpan.FromMinutes(5));

        var useCase = new ConfirmReservationUseCase(reservationRepository, unitOfWork, clock);

        await Assert.ThrowsAsync<ReservationExpiredException>(() =>
            useCase.ExecuteAsync(reservation.Id, "idem-key-expirada"));

        Assert.Equal(ReservationStatus.Expired, reservation.Status);
        Assert.Empty(reservationRepository.Tickets);
        Assert.Equal(1, unitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task ExecuteAsync_MissingIdempotencyKey_ThrowsValidationException()
    {
        var clock = new FakeClock(BaseTime);
        var useCase = new ConfirmReservationUseCase(
            new InMemoryReservationRepository(),
            new FakeUnitOfWork(),
            clock);

        await Assert.ThrowsAsync<ValidationException>(() =>
            useCase.ExecuteAsync(Guid.NewGuid(), "   "));
    }
}
