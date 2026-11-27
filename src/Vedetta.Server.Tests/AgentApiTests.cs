using System.Net;
using System.Net.Http.Json;

namespace Vedetta.Server.Tests;

public class AgentApiTests : IClassFixture<VedettaWebFactory>
{
    private readonly VedettaWebFactory _factory;

    public AgentApiTests(VedettaWebFactory factory)
    {
        _factory = factory;
        _factory.Setup.SetupRequired = false;
    }

    [Fact]
    public async Task Heartbeat_without_api_key_is_rejected_with_json_error()
    {
        using var client = _factory.CreateHttpsClient();

        using var response = await client.PostAsJsonAsync("/api/agent/v1/heartbeat", new { agentVersion = "0.2.0.0" });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("\"message\"", body);
    }

    [Fact]
    public async Task Body_is_not_read_before_the_api_key_is_checked()
    {
        using var client = _factory.CreateHttpsClient();
        // Corpo grande e non valido: senza chiave la risposta è 401, non 400 o 413 (il corpo non viene letto).
        using var content = new ByteArrayContent(new byte[8 * 1024 * 1024]);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        content.Headers.ContentEncoding.Add("gzip");

        using var response = await client.PostAsync("/api/agent/v1/snapshots", content);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Config_with_malformed_agent_id_is_rejected()
    {
        using var client = _factory.CreateHttpsClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/agent/v1/config");
        request.Headers.Add("Authorization", "Bearer chiave");
        request.Headers.Add("X-Agent-Id", "non-un-guid");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/endpoints")]
    [InlineData("/endpoints/7d2c0c5e-2d6e-4b71-9d0e-3f1a2b3c4d5e")]
    [InlineData("/alerts")]
    [InlineData("/admin/enrollment")]
    [InlineData("/admin/groups")]
    [InlineData("/admin/monitoring")]
    public async Task Monitoring_pages_require_login(string path)
    {
        using var client = _factory.CreateHttpsClient();

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/account/login", response.Headers.Location!.OriginalString);
    }
}
