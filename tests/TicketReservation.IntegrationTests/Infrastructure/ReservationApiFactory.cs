using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TicketReservation.Domain.Interfaces;
using TicketReservation.Infrastructure.Persistence;

namespace TicketReservation.IntegrationTests.Infrastructure;

public sealed class AdjustableClock : IClock
{
    private long _utcTicks;

    public AdjustableClock(DateTimeOffset initialTime)
    {
        _utcTicks = initialTime.ToUniversalTime().Ticks;
    }

    public DateTimeOffset UtcNow => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

    public void Set(DateTimeOffset time) => Interlocked.Exchange(ref _utcTicks, time.ToUniversalTime().Ticks);

    public void Advance(TimeSpan delta) => Interlocked.Add(ref _utcTicks, delta.Ticks);
}

public sealed class ReservationApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string DefaultTestConnectionString =
        "Host=localhost;Port=5432;Database=ticket_reservation_test;Username=postgres;Password=postgres";

    public string ConnectionString { get; } =
        Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION_STRING")
        ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
        ?? DefaultTestConnectionString;

    public AdjustableClock Clock { get; } = new(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("Database:AutoMigrate", "true");
        builder.UseSetting("ReservationExpiration:Enabled", "false");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IClock>();
            services.AddSingleton<IClock>(Clock);
        });
    }

    public async Task InitializeAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.EnsureCreatedAsync();
        await ResetDatabaseAsync();
    }

    public async Task ResetDatabaseAsync()
    {
        Clock.Set(new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero));
        await using var scope = Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.ExecuteSqlRawAsync("TRUNCATE TABLE tickets, reservations, seats, events CASCADE;");
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
    }
}
