using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace TicketReservation.IntegrationTests.Documentation;

public sealed class SwaggerDocumentationTests : IClassFixture<SwaggerDocumentationTests.SwaggerApiFactory>
{
    private readonly SwaggerApiFactory _factory;

    public SwaggerDocumentationTests(SwaggerApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetOpenApiDocument_InDevelopment_ReturnsDocumentWithApiMetadataAndPaths()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(content);

        var title = document.RootElement
            .GetProperty("info")
            .GetProperty("title")
            .GetString();

        Assert.Equal("TicketReservation API", title);

        var paths = document.RootElement.GetProperty("paths");
        Assert.True(paths.TryGetProperty("/health", out _));
        Assert.True(paths.TryGetProperty("/api/events", out _));
        Assert.True(paths.TryGetProperty("/api/events/{id}", out _));
        Assert.True(paths.TryGetProperty("/api/reservations", out _));
        Assert.True(paths.TryGetProperty("/api/reservations/{id}", out _));
        Assert.True(paths.TryGetProperty("/api/reservations/{id}/confirm", out _));
        Assert.True(paths.TryGetProperty("/api/reservations/{id}/cancel", out _));
    }

    [Fact]
    public async Task GetSwaggerUi_InDevelopment_ReturnsHtmlAndScriptPointingToOpenApiSpec()
    {
        using var client = _factory.CreateClient();

        using var htmlResponse = await client.GetAsync(new Uri("/swagger/index.html", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, htmlResponse.StatusCode);

        var html = await htmlResponse.Content.ReadAsStringAsync();
        Assert.Contains("TicketReservation API", html, StringComparison.Ordinal);
        Assert.Contains("swagger-ui", html, StringComparison.Ordinal);

        using var scriptResponse = await client.GetAsync(new Uri("/swagger/index.js", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, scriptResponse.StatusCode);

        var script = await scriptResponse.Content.ReadAsStringAsync();
        Assert.Contains("/openapi/v1.json", script, StringComparison.Ordinal);
    }

    public sealed class SwaggerApiFactory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Database:AutoMigrate", "false");
            builder.UseSetting("ReservationExpiration:Enabled", "false");
        }
    }
}
