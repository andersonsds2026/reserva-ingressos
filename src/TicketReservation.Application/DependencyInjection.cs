using Microsoft.Extensions.DependencyInjection;
using TicketReservation.Application.UseCases.Events;
using TicketReservation.Application.UseCases.Reservations;

namespace TicketReservation.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<CreateEventUseCase>();
        services.AddScoped<ListEventsUseCase>();
        services.AddScoped<GetEventByIdUseCase>();

        services.AddScoped<CreateReservationUseCase>();
        services.AddScoped<GetReservationByIdUseCase>();
        services.AddScoped<ConfirmReservationUseCase>();
        services.AddScoped<CancelReservationUseCase>();
        services.AddScoped<ExpireReservationsUseCase>();

        return services;
    }
}
