using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TicketReservation.Domain.Interfaces;
using TicketReservation.Infrastructure.BackgroundServices;
using TicketReservation.Infrastructure.Persistence;
using TicketReservation.Infrastructure.Persistence.Repositories;
using TicketReservation.Infrastructure.Time;

namespace TicketReservation.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("A connection string 'DefaultConnection' não foi configurada.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName)));

        services.TryAddSingleton<IClock, SystemClock>();
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IReservationRepository, ReservationRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        var workerEnabled = !bool.TryParse(configuration["ReservationExpiration:Enabled"], out var parsedEnabled) || parsedEnabled;
        if (workerEnabled)
        {
            services.AddHostedService<ReservationExpirationWorker>();
        }

        return services;
    }
}
