using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TicketReservation.Application.Exceptions;
using TicketReservation.Domain.Exceptions;

namespace TicketReservation.Api.Middleware;

internal sealed partial class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, detail) = exception switch
        {
            ValidationException ex => (StatusCodes.Status400BadRequest, "Requisição inválida", ex.Message),
            BadHttpRequestException ex => (StatusCodes.Status400BadRequest, "Requisição inválida", ex.Message),
            NotFoundException ex => (StatusCodes.Status404NotFound, "Recurso não encontrado", ex.Message),
            SeatAlreadyReservedException ex => (StatusCodes.Status409Conflict, "Assento já reservado", ex.Message),
            ReservationExpiredException ex => (StatusCodes.Status409Conflict, "Reserva expirada", ex.Message),
            InvalidReservationStateException ex => (StatusCodes.Status409Conflict, "Estado inválido da reserva", ex.Message),
            DomainException ex => (StatusCodes.Status409Conflict, "Conflito de regra de negócio", ex.Message),
            _ => (StatusCodes.Status500InternalServerError, "Erro interno do servidor", "Ocorreu um erro inesperado ao processar a requisição.")
        };

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            LogUnhandledException(_logger, exception, httpContext.Request.Path);
        }

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);

        return true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Erro não tratado ao processar a requisição em {Path}.")]
    private static partial void LogUnhandledException(ILogger logger, Exception exception, string path);
}
