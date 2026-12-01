using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TicketReservation.Application.UseCases.Reservations;

namespace TicketReservation.Infrastructure.BackgroundServices;

internal sealed partial class ReservationExpirationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ReservationExpirationWorker> _logger;
    private readonly TimeSpan _interval;
    private readonly int _batchSize;

    public ReservationExpirationWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<ReservationExpirationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;

        var intervalSeconds = int.TryParse(configuration["ReservationExpiration:IntervalSeconds"], out var parsedInterval)
            ? parsedInterval
            : 15;
        var batchSize = int.TryParse(configuration["ReservationExpiration:BatchSize"], out var parsedBatch)
            ? parsedBatch
            : 100;
        _interval = TimeSpan.FromSeconds(Math.Max(1, intervalSeconds));
        _batchSize = Math.Max(1, batchSize);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }

                await using var scope = _scopeFactory.CreateAsyncScope();
                var useCase = scope.ServiceProvider.GetRequiredService<ExpireReservationsUseCase>();
                var expiredCount = await useCase.ExecuteAsync(_batchSize, stoppingToken);

                if (expiredCount > 0)
                {
                    LogExpiredReservations(_logger, expiredCount);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogExpirationWorkerError(_logger, ex);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Worker de expiração marcou {ExpiredCount} reserva(s) como Expired.")]
    private static partial void LogExpiredReservations(ILogger logger, int expiredCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Erro ao executar o ciclo do worker de expiração de reservas.")]
    private static partial void LogExpirationWorkerError(ILogger logger, Exception exception);
}
