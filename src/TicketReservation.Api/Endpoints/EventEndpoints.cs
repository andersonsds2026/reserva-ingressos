using Microsoft.AspNetCore.Mvc;
using TicketReservation.Application.DTOs.Events;
using TicketReservation.Application.UseCases.Events;

namespace TicketReservation.Api.Endpoints;

internal static class EventEndpoints
{
    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/events")
            .WithTags("Events");

        group.MapPost("/", async (
            [FromBody] CreateEventRequest request,
            CreateEventUseCase useCase,
            CancellationToken cancellationToken) =>
        {
            var response = await useCase.ExecuteAsync(request, cancellationToken);
            return Results.Created($"/api/events/{response.Id}", response);
        })
        .WithName("CreateEvent")
        .Produces<EventResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapGet("/", async (
            ListEventsUseCase useCase,
            CancellationToken cancellationToken) =>
        {
            var response = await useCase.ExecuteAsync(cancellationToken);
            return Results.Ok(response);
        })
        .WithName("ListEvents")
        .Produces<IReadOnlyList<EventResponse>>(StatusCodes.Status200OK);

        group.MapGet("/{id:guid}", async (
            Guid id,
            GetEventByIdUseCase useCase,
            CancellationToken cancellationToken) =>
        {
            var response = await useCase.ExecuteAsync(id, cancellationToken);
            return Results.Ok(response);
        })
        .WithName("GetEventById")
        .Produces<EventResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return endpoints;
    }
}
