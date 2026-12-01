using TicketReservation.Application.DTOs.Reservations;
using TicketReservation.Application.Exceptions;
using TicketReservation.Application.UseCases.Reservations;
using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Enums;
using TicketReservation.Domain.Exceptions;
using TicketReservation.UnitTests.Fakes;

namespace TicketReservation.UnitTests.Application;

public sealed class CreateReservationUseCaseTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ExecuteAsync_AvailableSeat_CreatesPendingReservationInsideTransaction()
    {
        var clock = new FakeClock(BaseTime);
        var eventRepository = new InMemoryEventRepository();
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Show Principal", BaseTime.AddDays(3), ["A1", "A2"], clock);
        await eventRepository.AddAsync(@event);
        var seat = @event.Seats.First();

        var useCase = new CreateReservationUseCase(eventRepository, reservationRepository, unitOfWork, clock);

        var response = await useCase.ExecuteAsync(new CreateReservationRequest(@event.Id, seat.Id, "cliente@exemplo.com"));

        Assert.Equal("Pending", response.Status);
        Assert.Equal(@event.Id, response.EventId);
        Assert.Equal(seat.Id, response.SeatId);
        Assert.Equal(BaseTime.AddMinutes(5), response.ExpiresAt);
        Assert.Equal(1, unitOfWork.TransactionCount);
        Assert.Single(reservationRepository.Reservations);
    }

    [Fact]
    public async Task ExecuteAsync_SeatWithActivePendingReservation_ThrowsSeatAlreadyReservedException()
    {
        var clock = new FakeClock(BaseTime);
        var eventRepository = new InMemoryEventRepository();
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Show Principal", BaseTime.AddDays(3), ["A1"], clock);
        await eventRepository.AddAsync(@event);
        var seat = @event.Seats.Single();

        var useCase = new CreateReservationUseCase(eventRepository, reservationRepository, unitOfWork, clock);
        await useCase.ExecuteAsync(new CreateReservationRequest(@event.Id, seat.Id, "primeiro@exemplo.com"));

        clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));

        await Assert.ThrowsAsync<SeatAlreadyReservedException>(() =>
            useCase.ExecuteAsync(new CreateReservationRequest(@event.Id, seat.Id, "segundo@exemplo.com")));
    }

    [Fact]
    public async Task ExecuteAsync_PreviousPendingReservationExpiredAtFiveMinutes_ExpiresOldAndCreatesNew()
    {
        var clock = new FakeClock(BaseTime);
        var eventRepository = new InMemoryEventRepository();
        var reservationRepository = new InMemoryReservationRepository();
        var unitOfWork = new FakeUnitOfWork();

        var @event = Event.Create("Show Principal", BaseTime.AddDays(3), ["A1"], clock);
        await eventRepository.AddAsync(@event);
        var seat = @event.Seats.Single();

        var useCase = new CreateReservationUseCase(eventRepository, reservationRepository, unitOfWork, clock);
        var first = await useCase.ExecuteAsync(new CreateReservationRequest(@event.Id, seat.Id, "primeiro@exemplo.com"));

        clock.Advance(TimeSpan.FromMinutes(5));

        var second = await useCase.ExecuteAsync(new CreateReservationRequest(@event.Id, seat.Id, "segundo@exemplo.com"));

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("Pending", second.Status);
        Assert.Equal(2, reservationRepository.Reservations.Count);
        Assert.Equal(ReservationStatus.Expired, reservationRepository.Reservations[0].Status);
        Assert.Equal(ReservationStatus.Pending, reservationRepository.Reservations[1].Status);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownEvent_ThrowsNotFoundException()
    {
        var clock = new FakeClock(BaseTime);
        var useCase = new CreateReservationUseCase(
            new InMemoryEventRepository(),
            new InMemoryReservationRepository(),
            new FakeUnitOfWork(),
            clock);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            useCase.ExecuteAsync(new CreateReservationRequest(Guid.NewGuid(), Guid.NewGuid(), "cliente@exemplo.com")));
    }

    [Fact]
    public async Task ExecuteAsync_InvalidEmail_ThrowsValidationException()
    {
        var clock = new FakeClock(BaseTime);
        var useCase = new CreateReservationUseCase(
            new InMemoryEventRepository(),
            new InMemoryReservationRepository(),
            new FakeUnitOfWork(),
            clock);

        await Assert.ThrowsAsync<ValidationException>(() =>
            useCase.ExecuteAsync(new CreateReservationRequest(Guid.NewGuid(), Guid.NewGuid(), "email-invalido")));
    }
}
