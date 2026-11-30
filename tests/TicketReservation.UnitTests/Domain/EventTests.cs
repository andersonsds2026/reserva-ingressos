using TicketReservation.Domain.Entities;
using TicketReservation.Domain.Exceptions;
using TicketReservation.UnitTests.Fakes;

namespace TicketReservation.UnitTests.Domain;

public sealed class EventTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_WithValidData_NormalizesSeatCodesAndCreatesSeats()
    {
        var clock = new FakeClock(BaseTime);

        var @event = Event.Create("Show de Rock", BaseTime.AddDays(10), ["a1", " b2 ", "C3"], clock);

        Assert.NotEqual(Guid.Empty, @event.Id);
        Assert.Equal("Show de Rock", @event.Name);
        Assert.Equal(3, @event.Seats.Count);
        Assert.Equal(["A1", "B2", "C3"], @event.Seats.Select(s => s.Code).ToArray());
        Assert.All(@event.Seats, seat => Assert.Equal(@event.Id, seat.EventId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithEmptyName_ThrowsInvalidReservationStateException(string invalidName)
    {
        var clock = new FakeClock(BaseTime);

        Assert.Throws<InvalidReservationStateException>(() =>
            Event.Create(invalidName, BaseTime.AddDays(1), ["A1"], clock));
    }

    [Fact]
    public void Create_WithPastOrCurrentDate_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);

        Assert.Throws<InvalidReservationStateException>(() =>
            Event.Create("Evento Passado", BaseTime, ["A1"], clock));
    }

    [Fact]
    public void Create_WithNoSeats_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);

        Assert.Throws<InvalidReservationStateException>(() =>
            Event.Create("Evento Sem Assentos", BaseTime.AddDays(1), [], clock));
    }

    [Fact]
    public void Create_WithDuplicateSeatCodes_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);

        Assert.Throws<InvalidReservationStateException>(() =>
            Event.Create("Evento Duplicado", BaseTime.AddDays(1), ["A1", "a1"], clock));
    }

    [Fact]
    public void EnsureAcceptingReservations_WhenEventDateReached_ThrowsInvalidReservationStateException()
    {
        var clock = new FakeClock(BaseTime);
        var @event = Event.Create("Show", BaseTime.AddHours(2), ["A1"], clock);

        clock.Advance(TimeSpan.FromHours(2));

        Assert.Throws<InvalidReservationStateException>(() => @event.EnsureAcceptingReservations(clock));
    }
}
