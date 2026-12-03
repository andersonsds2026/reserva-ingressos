using Microsoft.AspNetCore.Mvc;
using TicketReservation.Application.DTOs.Reservations;
using TicketReservation.Application.UseCases.Reservations;

namespace TicketReservation.Api.Endpoints;

internal static class ReservationEndpoints
{
    public static IEndpointRouteBuilder MapReservationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/reservations")
            .WithTags("Reservations");

        group.MapPost("/", async (
            [FromBody] CreateReservationRequest request,
            CreateReservationUseCase useCase,
            CancellationToken cancellationToken) =>
        {
            var response = await useCase.ExecuteAsync(request, cancellationToken);
            return Results.Created($"/api/reservations/{response.Id}", response);
        })
        .WithName("CreateReservation")
        .WithSummary("Cria uma reserva temporária de assento")
        .WithDescription("Reserva um assento livre por exatamente 5 minutos dentro de uma transação exclusiva no PostgreSQL.")
        .Produces<ReservationResponse>(StatusCodes.Status201Created)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapGet("/{id:guid}", async (
            Guid id,
            GetReservationByIdUseCase useCase,
            CancellationToken cancellationToken) =>
        {
            var response = await useCase.ExecuteAsync(id, cancellationToken);
            return Results.Ok(response);
        })
        .WithName("GetReservationById")
        .WithSummary("Consulta uma reserva por ID")
        .WithDescription("Retorna o estado atual da reserva e o ingresso emitido, caso já tenha sido confirmada.")
        .Produces<ReservationResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/confirm", async (
            Guid id,
            [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            ConfirmReservationUseCase useCase,
            CancellationToken cancellationToken) =>
        {
            var response = await useCase.ExecuteAsync(id, idempotencyKey, cancellationToken);
            return Results.Ok(response);
        })
        .WithName("ConfirmReservation")
        .WithSummary("Confirma uma reserva e emite o ingresso")
        .WithDescription("Confirma a reserva dentro do prazo de 5 minutos usando o cabeçalho obrigatório Idempotency-Key para garantir emissão única.")
        .Produces<ReservationResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/cancel", async (
            Guid id,
            CancelReservationUseCase useCase,
            CancellationToken cancellationToken) =>
        {
            var response = await useCase.ExecuteAsync(id, cancellationToken);
            return Results.Ok(response);
        })
        .WithName("CancelReservation")
        .WithSummary("Cancela uma reserva pendente")
        .WithDescription("Cancela uma reserva ainda pendente e libera imediatamente o assento para novas reservas.")
        .Produces<ReservationResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict);

        return endpoints;
    }
}
