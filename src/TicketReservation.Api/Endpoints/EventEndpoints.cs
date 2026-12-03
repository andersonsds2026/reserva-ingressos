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
        .WithSummary("Cria um novo evento com seus assentos")
        .WithDescription("Cria um evento com a lista de códigos de assentos disponíveis para reserva.")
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
        .WithSummary("Lista todos os eventos")
        .WithDescription("Retorna todos os eventos cadastrados e o resumo de seus assentos.")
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
        .WithSummary("Consulta um evento por ID")
        .WithDescription("Retorna os detalhes do evento e o status atual de cada assento.")
        .Produces<EventResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound);

        return endpoints;
    }
}
