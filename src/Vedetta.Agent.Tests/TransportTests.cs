using System.IO.Compression;
using System.Net;
using System.Text;
using Vedetta.Agent.Core.Json;
using Vedetta.Agent.Core.Transport;
using Vedetta.Contracts.Api;

namespace Vedetta.Agent.Tests;

public class TransportTests
{
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 30)]
    [InlineData(3, 120)]
    [InlineData(4, 600)]
    [InlineData(50, 600)]
    [InlineData(0, 5)]
    public void Retry_delays_grow_up_to_ten_minutes(int failures, int expectedSeconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), RetryPolicy.GetDelay(failures));
    }

    [Fact]
    public async Task Heartbeat_is_sent_gzipped_with_credentials()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "{\"serverTimeUtc\":\"2026-10-26T10:00:00Z\",\"configVersion\":7,\"approved\":true}");
        using var client = new AgentApiClient(new Uri("https://192.168.1.50"), handler);
        client.SetCredentials("agent-1", "chiave");

        var result = await client.HeartbeatAsync(new HeartbeatRequest { AgentVersion = "0.2.0.0", ConfigVersion = 3 }, CancellationToken.None);

        Assert.Equal(ApiOutcome.Ok, result.Outcome);
        Assert.Equal(7, result.Value!.ConfigVersion);
        Assert.True(result.Value.Approved);

        var request = handler.LastRequest!;
        Assert.Equal("https://192.168.1.50/api/agent/v1/heartbeat", request.RequestUri!.ToString());
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal("chiave", request.Headers.Authorization.Parameter);
        Assert.Equal("agent-1", request.Headers.GetValues("X-Agent-Id").Single());
        Assert.Contains("gzip", handler.LastContentEncoding);
        Assert.Contains("\"configVersion\":3", handler.LastBody);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{\"code\":\"reenroll\"}", ApiOutcome.Reenroll)]
    [InlineData(HttpStatusCode.Unauthorized, "", ApiOutcome.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, "", ApiOutcome.Forbidden)]
    [InlineData(HttpStatusCode.Conflict, "{\"code\":\"notApproved\"}", ApiOutcome.NotApproved)]
    [InlineData(HttpStatusCode.Conflict, "{\"code\":\"disabled\"}", ApiOutcome.Disabled)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "", ApiOutcome.TooLarge)]
    [InlineData(HttpStatusCode.TooManyRequests, "", ApiOutcome.TooManyRequests)]
    [InlineData(HttpStatusCode.BadRequest, "{\"code\":\"invalidSnapshot\"}", ApiOutcome.Rejected)]
    [InlineData(HttpStatusCode.BadGateway, "", ApiOutcome.Transient)]
    [InlineData(HttpStatusCode.Accepted, "", ApiOutcome.Ok)]
    public async Task Status_codes_are_mapped_to_agent_behaviour(HttpStatusCode status, string body, ApiOutcome expected)
    {
        using var client = new AgentApiClient(new Uri("https://192.168.1.50"), new FakeHandler(status, body));
        client.SetCredentials("agent-1", "chiave");

        var result = await client.SendSnapshotAsync(Encoding.UTF8.GetBytes("{}"), CancellationToken.None);

        Assert.Equal(expected, result.Outcome);
    }

    [Fact]
    public async Task Network_errors_are_transient()
    {
        using var client = new AgentApiClient(new Uri("https://192.168.1.50"), new FakeHandler(new HttpRequestException("connessione rifiutata")));

        var result = await client.EnrollAsync(new EnrollRequest { EnrollmentToken = "t", Hostname = "PC01" }, CancellationToken.None);

        Assert.Equal(ApiOutcome.Transient, result.Outcome);
        Assert.Contains("connessione rifiutata", result.Message);
    }

    [Fact]
    public async Task Authenticated_calls_without_credentials_ask_for_enrollment()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, "{}");
        using var client = new AgentApiClient(new Uri("https://192.168.1.50"), handler);

        var result = await client.GetConfigAsync(CancellationToken.None);

        Assert.Equal(ApiOutcome.Reenroll, result.Outcome);
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public void Offline_queue_keeps_order_and_drops_old_snapshots_of_the_same_type_first()
    {
        using var dir = new TempDirectory();
        var clock = new DateTime(2026, 10, 26, 10, 0, 0, DateTimeKind.Utc);
        var queue = new OfflineQueue(dir.Path, new TestLog(), maxBytes: 250, utcNow: () => clock = clock.AddSeconds(1));

        queue.Enqueue("snapshot", "volumes", new byte[100]);
        queue.Enqueue("snapshot", "system", new byte[100]);
        Assert.Equal(2, queue.Count);

        queue.Enqueue("snapshot", "volumes", new byte[100]);

        var items = queue.Peek(10);
        Assert.Equal(2, items.Count);
        Assert.Equal("system", items[0].Type);
        Assert.Equal("volumes", items[1].Type);

        queue.Remove(items[0]);
        Assert.Equal(1, queue.Count);
        Assert.Equal(100, queue.Read(items[1]).Length);
    }

    [Fact]
    public void Offline_queue_drops_the_oldest_item_when_types_are_all_different()
    {
        using var dir = new TempDirectory();
        var clock = new DateTime(2026, 10, 26, 10, 0, 0, DateTimeKind.Utc);
        var log = new TestLog();
        var queue = new OfflineQueue(dir.Path, log, maxBytes: 150, utcNow: () => clock = clock.AddSeconds(1));

        queue.Enqueue("snapshot", "system", new byte[100]);
        queue.Enqueue("snapshot", "volumes", new byte[100]);

        var item = Assert.Single(queue.Peek(10));
        Assert.Equal("volumes", item.Type);
        Assert.Contains(log.Lines, l => l.Contains("scartati 1"));
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        private readonly Exception? _exception;

        public FakeHandler(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        public FakeHandler(Exception exception)
        {
            _exception = exception;
            _body = string.Empty;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        public string LastBody { get; private set; } = string.Empty;

        public string LastContentEncoding { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_exception is not null)
            {
                throw _exception;
            }

            LastRequest = request;
            if (request.Content is not null)
            {
                LastContentEncoding = string.Join(",", request.Content.Headers.ContentEncoding);
                await using var compressed = await request.Content.ReadAsStreamAsync(cancellationToken);
                await using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip, Encoding.UTF8);
                LastBody = await reader.ReadToEndAsync(cancellationToken);
            }

            return new HttpResponseMessage(_status) { Content = new StringContent(_body, Encoding.UTF8, "application/json") };
        }
    }
}
