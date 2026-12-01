using Microsoft.EntityFrameworkCore;
using TicketReservation.Api.Endpoints;
using TicketReservation.Api.Middleware;
using TicketReservation.Application;
using TicketReservation.Infrastructure;
using TicketReservation.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi();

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
}

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }))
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
