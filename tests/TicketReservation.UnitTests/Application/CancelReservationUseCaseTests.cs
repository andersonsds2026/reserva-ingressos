using TicketReservation.Application.Exceptions;
using TicketReservation.Application.UseCases.Reservations;
using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Exceptions;
using TicketReservation.UnitTests.Fakes;

namespace TicketReservation.UnitTests.Application;

public sealed class CancelReservationUseCaseTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExecuteAsync_PendingReservation_CancelsAndPersists()
    {
        var clock = new FakeClock(BaseTime);
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var reservation = Reservation.Create(@event, @event.Seats.Single(), "cliente@exemplo.com", clock);
        await reservationRepository.AddAsync(reservation);

        clock.Advance(TimeSpan.FromMinutes(2));

        var useCase = new CancelReservationUseCase(reservationRepository, unitOfWork, clock);
        var response = await useCase.ExecuteAsync(reservation.Id);

        Assert.Equal("Cancelled", response.Status);
        Assert.Equal(clock.UtcNow, response.CancelledAt);
        Assert.Equal(ReservationStatus.Cancelled, reservation.Status);
        Assert.Equal(1, unitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task ExecuteAsync_ExpiredReservation_MarksExpiredAndThrowsReservationExpiredException()
    {
        var clock = new FakeClock(BaseTime);
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1"], clock);
        var reservation = Reservation.Create(@event, @event.Seats.Single(), "cliente@exemplo.com", clock);
        await reservationRepository.AddAsync(reservation);

        clock.Advance(TimeSpan.FromMinutes(5));

        var useCase = new CancelReservationUseCase(reservationRepository, unitOfWork, clock);

        await Assert.ThrowsAsync<ReservationExpiredException>(() =>
            useCase.ExecuteAsync(reservation.Id));

        Assert.Equal(ReservationStatus.Expired, reservation.Status);
        Assert.Equal(1, unitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownReservation_ThrowsNotFoundException()
    {
        var clock = new FakeClock(BaseTime);
        var useCase = new CancelReservationUseCase(
            new InMemoryReservationRepository(),
            new FakeUnitOfWork(),
            clock);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            useCase.ExecuteAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ExpireReservationsUseCase_ExpiresOnlyPendingPastDeadline()
    {
        var clock = new FakeClock(BaseTime);
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Festival", BaseTime.AddDays(5), ["A1", "A2"], clock);
        var seats = @event.Seats.ToList();
        var r1 = Reservation.Create(@event, seats[0], "primeiro@exemplo.com", clock);
        await reservationRepository.AddAsync(r1);

        clock.Advance(TimeSpan.FromMinutes(3));
        var r2 = Reservation.Create(@event, seats[1], "segundo@exemplo.com", clock);
        await reservationRepository.AddAsync(r2);

        clock.Advance(TimeSpan.FromMinutes(2)); // r1 atingiu 5min, r2 está em 2min

        var expireUseCase = new ExpireReservationsUseCase(reservationRepository, unitOfWork, clock);
        var expiredCount = await expireUseCase.ExecuteAsync();

        Assert.Equal(1, expiredCount);
        Assert.Equal(ReservationStatus.Expired, r1.Status);
        Assert.Equal(ReservationStatus.Pending, r2.Status);
    }
}
