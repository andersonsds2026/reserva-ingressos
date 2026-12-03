using Microsoft.EntityFrameworkCore;
using TicketReservation.Api.Endpoints;
using TicketReservation.Api.Middleware;
using TicketReservation.Application;
using TicketReservation.Infrastructure;
using TicketReservation.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "TicketReservation API";
        document.Info.Version = "v1";
        document.Info.Description =
            "API REST para reserva temporária de assentos com exclusividade transacional no PostgreSQL, expiração em 5 minutos e confirmação idempotente.";
        return Task.CompletedTask;
    });
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

var autoMigrate = !bool.TryParse(app.Configuration["Database:AutoMigrate"], out var parsedAutoMigrate) || parsedAutoMigrate;
if (autoMigrate)
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await dbContext.Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "TicketReservation API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "TicketReservation API — Swagger";
    });
}

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }))
    .WithName("HealthCheck")
    .WithSummary("Verifica a saúde da API")
    .WithDescription("Retorna status 200 OK quando a API está operacional.")
    .WithTags("Health");

app.MapEventEndpoints();
app.MapReservationEndpoints();

await app.RunAsync();

public partial class Program
{
    protected Program()
    {
    }
}
