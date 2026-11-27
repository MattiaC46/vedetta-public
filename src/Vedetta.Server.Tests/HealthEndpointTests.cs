using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Vedetta.Server.Tests;

public class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory)
    {
        // Nei test non c'è PostgreSQL: niente migrazioni all'avvio.
        _factory = factory.WithWebHostBuilder(b => b.UseSetting("Vedetta:MigrateOnStartup", "false"));
    }

    [Fact]
    public async Task Health_returns_ok()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
