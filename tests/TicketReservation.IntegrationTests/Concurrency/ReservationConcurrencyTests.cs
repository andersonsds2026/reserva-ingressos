using System.Net;
using System.Net.Http.Json;
using Npgsql;
using TicketReservation.Application.DTOs.Events;
using TicketReservation.Application.DTOs.Reservations;
using TicketReservation.IntegrationTests.Infrastructure;

namespace TicketReservation.IntegrationTests.Concurrency;

public sealed class ReservationConcurrencyTests : IClassFixture<ReservationApiFactory>
{
    private readonly ReservationApiFactory _factory;

    public ReservationConcurrencyTests(ReservationApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CreateReservation_100ConcurrentClientsSameSeat_CreatesExactlyOneAndReturns99Conflicts()
    {
        await _factory.ResetDatabaseAsync();
        using var client = _factory.CreateClient();

        var createEventResponse = await client.PostAsJsonAsync(
            "/api/events",
            new CreateEventRequest("Show Concorrido", _factory.Clock.UtcNow.AddDays(10), ["A1"]));

        Assert.Equal(HttpStatusCode.Created, createEventResponse.StatusCode);
        var createdEvent = await createEventResponse.Content.ReadFromJsonAsync<EventResponse>();
        Assert.NotNull(createdEvent);
        var seatId = createdEvent.Seats.Single().Id;

        const int totalClients = 100;
        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(1, totalClients)
            .Select(async index =>
            {
                await startGate.Task;
                using var concurrentClient = _factory.CreateClient();
                var payload = new CreateReservationRequest(createdEvent.Id, seatId, $"cliente{index}@exemplo.com");
                return await concurrentClient.PostAsJsonAsync("/api/reservations", payload);
            })
            .ToArray();

        startGate.SetResult();
        var responses = await Task.WhenAll(tasks);

        try
        {
            var createdCount = responses.Count(r => r.StatusCode == HttpStatusCode.Created);
            var conflictCount = responses.Count(r => r.StatusCode == HttpStatusCode.Conflict);

            Assert.Equal(1, createdCount);
            Assert.Equal(99, conflictCount);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        // Auditoria direta no PostgreSQL conforme ADR-0001
        await using var connection = new NpgsqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            """
            SELECT COUNT(*)
            FROM reservations
            WHERE seat_id = @seatId
              AND status IN ('Pending', 'Confirmed');
            """,
            connection);
        command.Parameters.AddWithValue("seatId", seatId);

        var activeReservationsInDb = Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(1L, activeReservationsInDb);
    }

    [Fact]
    public async Task ConfirmReservation_SameIdempotencyKeyTwice_ReturnsSameTicketAndPersistsSingleEmission()
    {
        await _factory.ResetDatabaseAsync();
        using var client = _factory.CreateClient();

        var createdEvent = await CreateEventAsync(client, "Festival Idempotente", ["B1"]);
        var seatId = createdEvent.Seats.Single().Id;

        var reserveResponse = await client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatId, "comprador@exemplo.com"));
        Assert.Equal(HttpStatusCode.Created, reserveResponse.StatusCode);
        var reservation = await reserveResponse.Content.ReadFromJsonAsync<ReservationResponse>();
        Assert.NotNull(reservation);

        const string idempotencyKey = "idem-confirm-postgres-001";

        using var firstRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/reservations/{reservation.Id}/confirm");
        firstRequest.Headers.Add("Idempotency-Key", idempotencyKey);
        using var firstConfirm = await client.SendAsync(firstRequest);

        using var secondRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/reservations/{reservation.Id}/confirm");
        secondRequest.Headers.Add("Idempotency-Key", idempotencyKey);
        using var secondConfirm = await client.SendAsync(secondRequest);

        Assert.Equal(HttpStatusCode.OK, firstConfirm.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondConfirm.StatusCode);

        var firstBody = await firstConfirm.Content.ReadFromJsonAsync<ReservationResponse>();
        var secondBody = await secondConfirm.Content.ReadFromJsonAsync<ReservationResponse>();

        Assert.NotNull(firstBody?.Ticket);
        Assert.NotNull(secondBody?.Ticket);
        Assert.Equal(firstBody.Ticket.Id, secondBody.Ticket.Id);
        Assert.Equal(firstBody.Ticket.Code, secondBody.Ticket.Code);

        // Chave diferente na mesma reserva já confirmada deve retornar 409 Conflict
        using var conflictRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/reservations/{reservation.Id}/confirm");
        conflictRequest.Headers.Add("Idempotency-Key", "outra-chave-invalida");
        using var conflictResponse = await client.SendAsync(conflictRequest);
        Assert.Equal(HttpStatusCode.Conflict, conflictResponse.StatusCode);

        // Auditoria direta no PostgreSQL: exatamente 1 ingresso emitido
        await using var connection = new NpgsqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM tickets WHERE reservation_id = @reservationId;",
            connection);
        command.Parameters.AddWithValue("reservationId", reservation.Id);

        var ticketCountInDb = Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(1L, ticketCountInDb);
    }

    [Fact]
    public async Task ConfirmReservation_AtFourMinutesFiftyNineVsFiveMinutes_EnforcesExactDeadlineInPostgres()
    {
        await _factory.ResetDatabaseAsync();
        using var client = _factory.CreateClient();

        var createdEvent = await CreateEventAsync(client, "Evento Fronteira 5min", ["A1", "A2"]);
        var seatA1 = createdEvent.Seats.Single(s => s.Code == "A1");
        var seatA2 = createdEvent.Seats.Single(s => s.Code == "A2");

        // Assento A1: reserva e confirma em 4min59s -> sucesso
        var r1Response = await client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatA1.Id, "rapido@exemplo.com"));
        var r1 = await r1Response.Content.ReadFromJsonAsync<ReservationResponse>();
        Assert.NotNull(r1);

        // Assento A2: reserva para testar expiração exata aos 5min00s
        var r2Response = await client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatA2.Id, "atrasado@exemplo.com"));
        var r2 = await r2Response.Content.ReadFromJsonAsync<ReservationResponse>();
        Assert.NotNull(r2);

        _factory.Clock.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));

        using var confirmR1Request = new HttpRequestMessage(HttpMethod.Post, $"/api/reservations/{r1.Id}/confirm");
        confirmR1Request.Headers.Add("Idempotency-Key", "key-4m59s");
        using var confirmR1 = await client.SendAsync(confirmR1Request);
        Assert.Equal(HttpStatusCode.OK, confirmR1.StatusCode);

        // Avança mais 1 segundo -> exatamente 5min00s
        _factory.Clock.Advance(TimeSpan.FromSeconds(1));

        using var confirmR2Request = new HttpRequestMessage(HttpMethod.Post, $"/api/reservations/{r2.Id}/confirm");
        confirmR2Request.Headers.Add("Idempotency-Key", "key-5m00s");
        using var confirmR2 = await client.SendAsync(confirmR2Request);
        Assert.Equal(HttpStatusCode.Conflict, confirmR2.StatusCode);

        // Assento A2 ficou livre e pode ser reservado por outro cliente
        using var r2Retry = await client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatA2.Id, "novo@exemplo.com"));
        Assert.Equal(HttpStatusCode.Created, r2Retry.StatusCode);
    }

    [Fact]
    public async Task CancelReservation_PendingReservation_ReleasesSeatForNextCustomer()
    {
        await _factory.ResetDatabaseAsync();
        using var client = _factory.CreateClient();

        var createdEvent = await CreateEventAsync(client, "Evento Cancelamento", ["C1"]);
        var seatId = createdEvent.Seats.Single().Id;

        var firstResponse = await client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatId, "primeiro@exemplo.com"));
        var first = await firstResponse.Content.ReadFromJsonAsync<ReservationResponse>();
        Assert.NotNull(first);

        using var cancelResponse = await client.PostAsync($"/api/reservations/{first.Id}/cancel", content: null);
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);

        using var secondResponse = await client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatId, "segundo@exemplo.com"));
        Assert.Equal(HttpStatusCode.Created, secondResponse.StatusCode);
    }

    [Fact]
    public async Task CreateReservation_ConcurrentWithConfirmAtExpirationBoundary_DoesNotOverwriteConfirmedReservation()
    {
        await _factory.ResetDatabaseAsync();
        using var client = _factory.CreateClient();

        var createdEvent = await CreateEventAsync(client, "Evento Corrida Fronteira", ["D1"]);
        var seatId = createdEvent.Seats.Single().Id;

        using var firstResponse = await client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatId, "primeiro@exemplo.com"));
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);
        var firstReservation = await firstResponse.Content.ReadFromJsonAsync<ReservationResponse>();
        Assert.NotNull(firstReservation);

        // Simula uma confirmação iniciada aos 4min59s que já travou a reserva e atualizou para Confirmed, ainda sem commit
        var confirmedAt = _factory.Clock.UtcNow.AddMinutes(4).AddSeconds(59);
        await using var confirmConnection = new NpgsqlConnection(_factory.ConnectionString);
        await confirmConnection.OpenAsync();
        await using var confirmTransaction = await confirmConnection.BeginTransactionAsync();

        await using (var lockCommand = new NpgsqlCommand(
            "SELECT id FROM reservations WHERE id = @reservationId FOR UPDATE;",
            confirmConnection,
            confirmTransaction))
        {
            lockCommand.Parameters.AddWithValue("reservationId", firstReservation.Id);
            await lockCommand.ExecuteScalarAsync();
        }

        await using (var confirmCommand = new NpgsqlCommand(
            """
            UPDATE reservations
            SET status = 'Confirmed', confirmed_at = @confirmedAt
            WHERE id = @reservationId;
            """,
            confirmConnection,
            confirmTransaction))
        {
            confirmCommand.Parameters.AddWithValue("reservationId", firstReservation.Id);
            confirmCommand.Parameters.AddWithValue("confirmedAt", confirmedAt);
            var updatedRows = await confirmCommand.ExecuteNonQueryAsync();
            Assert.Equal(1, updatedRows);
        }

        // Avança o relógio para exatos 5min00s antes de iniciar a tentativa concorrente de nova reserva
        _factory.Clock.Advance(TimeSpan.FromMinutes(5));

        var secondReservationTask = client.PostAsJsonAsync(
            "/api/reservations",
            new CreateReservationRequest(createdEvent.Id, seatId, "segundo@exemplo.com"));

        // Aguarda deterministicamente a transação da nova reserva ficar bloqueada aguardando o lock da linha da reserva
        await WaitForLockWaiterAsync(secondReservationTask);

        await confirmTransaction.CommitAsync();

        using var secondResponse = await secondReservationTask;
        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);

        // Auditoria direta no PostgreSQL: reserva original permanece Confirmed e não houve segunda reserva
        await using var auditConnection = new NpgsqlConnection(_factory.ConnectionString);
        await auditConnection.OpenAsync();

        await using var statusCommand = new NpgsqlCommand(
            "SELECT status FROM reservations WHERE id = @reservationId;",
            auditConnection);
        statusCommand.Parameters.AddWithValue("reservationId", firstReservation.Id);
        var persistedStatus = Convert.ToString(await statusCommand.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal("Confirmed", persistedStatus);

        await using var countCommand = new NpgsqlCommand(
            "SELECT COUNT(*) FROM reservations WHERE seat_id = @seatId;",
            auditConnection);
        countCommand.Parameters.AddWithValue("seatId", seatId);
        var totalReservations = Convert.ToInt64(await countCommand.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(1L, totalReservations);
    }

    private async Task WaitForLockWaiterAsync(Task concurrentTask)
    {
        await using var connection = new NpgsqlConnection(_factory.ConnectionString);
        await connection.OpenAsync();

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (stopwatch.Elapsed < TimeSpan.FromSeconds(5))
        {
            if (concurrentTask.IsCompleted)
            {
                Assert.Fail("A requisição concorrente terminou antes de aguardar o lock da linha da reserva.");
            }

            await using var command = new NpgsqlCommand(
                """
                SELECT COUNT(*)
                FROM pg_stat_activity
                WHERE datname = current_database()
                  AND wait_event_type = 'Lock'
                  AND state = 'active';
                """,
                connection);

            var waitingCount = Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            if (waitingCount > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.Fail("A requisição concorrente de criação de reserva não entrou em espera de lock no tempo esperado.");
    }

    private async Task<EventResponse> CreateEventAsync(HttpClient client, string name, IReadOnlyList<string> seatCodes)
    {
        var response = await client.PostAsJsonAsync(
            "/api/events",
            new CreateEventRequest(name, _factory.Clock.UtcNow.AddDays(10), seatCodes));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<EventResponse>();
        Assert.NotNull(created);
        return created;
    }
}
