using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Vedetta.Agent.Core.Json;
using Vedetta.Contracts;
using Vedetta.Contracts.Api;
using Vedetta.Contracts.Config;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Core.Transport;

/// <summary>Client dell'API agent (docs/04-api.md): JSON compresso gzip, timeout 30 s.</summary>
public sealed class AgentApiClient : IDisposable
{
    private readonly HttpClient _http;
    private string? _agentId;
    private string? _apiKey;

    /// <param name="serverUrl">Es. https://192.168.1.50</param>
    /// <param name="handler">Gestore HTTP con la validazione del certificato (pinning) già impostata.</param>
    public AgentApiClient(Uri serverUrl, HttpMessageHandler handler, TimeSpan? timeout = null)
    {
        var baseAddress = new Uri(serverUrl.GetLeftPart(UriPartial.Authority) + ApiRoutes.AgentBase + "/");
        _http = new HttpClient(handler, disposeHandler: true)
        {
            BaseAddress = baseAddress,
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
        };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("VedettaAgent", AgentInfo.Version));
    }

    public void SetCredentials(string agentId, string apiKey)
    {
        _agentId = agentId;
        _apiKey = apiKey;
    }

    public Task<ApiResult<EnrollResponse>> EnrollAsync(EnrollRequest request, CancellationToken cancellationToken) =>
        SendAsync<EnrollResponse>(HttpMethod.Post, ApiRoutes.Enroll, AgentJson.SerializeToUtf8(request), authenticated: false, cancellationToken);

    public Task<ApiResult<HeartbeatResponse>> HeartbeatAsync(HeartbeatRequest request, CancellationToken cancellationToken) =>
        SendAsync<HeartbeatResponse>(HttpMethod.Post, ApiRoutes.Heartbeat, AgentJson.SerializeToUtf8(request), authenticated: true, cancellationToken);

    public Task<ApiResult<AgentConfig>> GetConfigAsync(CancellationToken cancellationToken) =>
        SendAsync<AgentConfig>(HttpMethod.Get, ApiRoutes.Config, null, authenticated: true, cancellationToken);

    /// <summary>Invia uno snapshot già serializzato (serve anche alla coda offline).</summary>
    public Task<ApiResult<NoContent>> SendSnapshotAsync(byte[] envelopeJson, CancellationToken cancellationToken) =>
        SendAsync<NoContent>(HttpMethod.Post, ApiRoutes.Snapshots, envelopeJson, authenticated: true, cancellationToken);

    public void Dispose() => _http.Dispose();

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string route, byte[]? jsonBody, bool authenticated, CancellationToken cancellationToken)
        where T : class
    {
        using (var request = new HttpRequestMessage(method, route.TrimStart('/')))
        {
            if (jsonBody != null)
            {
                var content = new ByteArrayContent(Gzip(jsonBody));
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
                content.Headers.ContentEncoding.Add("gzip");
                request.Content = content;
            }

            if (authenticated)
            {
                if (_agentId == null || _apiKey == null)
                {
                    return new ApiResult<T>(ApiOutcome.Reenroll, message: "credenziali assenti");
                }

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
                request.Headers.Add(ApiRoutes.AgentIdHeader, _agentId);
            }

            try
            {
                using (var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false))
                {
                    return await MapAsync<T>(response).ConfigureAwait(false);
                }
            }
            catch (HttpRequestException ex)
            {
                return new ApiResult<T>(ApiOutcome.Transient, message: Describe(ex));
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new ApiResult<T>(ApiOutcome.Transient, message: "nessuna risposta entro il tempo massimo");
            }
        }
    }

    private static async Task<ApiResult<T>> MapAsync<T>(HttpResponseMessage response) where T : class
    {
        var status = (int)response.StatusCode;
        var body = response.Content != null
            ? await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false)
            : new byte[0];

        if (status >= 200 && status < 300)
        {
            if (typeof(T) == typeof(NoContent))
            {
                return new ApiResult<T>(ApiOutcome.Ok, statusCode: status);
            }

            try
            {
                var value = body.Length == 0 ? null : AgentJson.Deserialize<T>(body);
                return value == null
                    ? new ApiResult<T>(ApiOutcome.Transient, message: "risposta vuota", statusCode: status)
                    : new ApiResult<T>(ApiOutcome.Ok, value, statusCode: status);
            }
            catch (JsonException ex)
            {
                return new ApiResult<T>(ApiOutcome.Transient, message: "risposta non valida: " + ex.Message, statusCode: status);
            }
        }

        var error = TryReadError(body);
        var code = error?.Code;
        var message = error?.Message;
        switch (status)
        {
            case 401:
                return new ApiResult<T>(code == ApiErrorCodes.Reenroll ? ApiOutcome.Reenroll : ApiOutcome.Unauthorized, message: message, statusCode: status);
            case 403:
                return new ApiResult<T>(ApiOutcome.Forbidden, message: message, statusCode: status);
            case 409:
                return new ApiResult<T>(code == ApiErrorCodes.Disabled ? ApiOutcome.Disabled : ApiOutcome.NotApproved, message: message, statusCode: status);
            case 413:
                return new ApiResult<T>(ApiOutcome.TooLarge, message: message, statusCode: status);
            case 429:
                return new ApiResult<T>(ApiOutcome.TooManyRequests, message: message, retryAfter: response.Headers.RetryAfter?.Delta, statusCode: status);
        }

        return status >= 500
            ? new ApiResult<T>(ApiOutcome.Transient, message: message, statusCode: status)
            : new ApiResult<T>(ApiOutcome.Rejected, message: message, statusCode: status);
    }

    private static ApiError? TryReadError(byte[] body)
    {
        if (body.Length == 0)
        {
            return null;
        }

        try
        {
            return AgentJson.Deserialize<ApiError>(body);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static byte[] Gzip(byte[] data)
    {
        using (var output = new MemoryStream())
        {
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                gzip.Write(data, 0, data.Length);
            }

            return output.ToArray();
        }
    }

    private static string Describe(Exception ex)
    {
        var message = ex.Message;
        var inner = ex.InnerException;
        while (inner != null)
        {
            message += " → " + inner.Message;
            inner = inner.InnerException;
        }

        return message;
    }
}
