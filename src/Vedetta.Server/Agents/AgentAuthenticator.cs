using Microsoft.EntityFrameworkCore;
using Vedetta.Contracts;
using Vedetta.Contracts.Api;
using Vedetta.Server.Data;

namespace Vedetta.Server.Agents;

/// <summary>
/// Autenticazione delle chiamate dell'agent: Authorization: Bearer &lt;apiKey&gt; + X-Agent-Id (docs/04-api.md).
/// Non usa i cookie della dashboard: le API agent restano separate dall'autenticazione degli utenti.
/// </summary>
public static class AgentAuthenticator
{
    public static async Task<(Agent? Agent, IResult? Failure)> AuthenticateAsync(HttpContext context, VedettaDbContext db, CancellationToken cancellationToken)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return (null, Unauthorized(null, "Chiave API mancante."));
        }

        var apiKey = authorization["Bearer ".Length..].Trim();
        if (apiKey.Length == 0 || !Guid.TryParse(context.Request.Headers[ApiRoutes.AgentIdHeader].ToString(), out var agentId))
        {
            return (null, Unauthorized(null, "Credenziali dell'agent non valide."));
        }

        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == agentId, cancellationToken);
        if (agent is null)
        {
            // Agent eliminato dalla dashboard: con il token di registrazione può tornare.
            return (null, Unauthorized(ApiErrorCodes.Reenroll, "Agent sconosciuto: registrarsi di nuovo."));
        }

        if (!SecretKeys.Verify(apiKey, agent.ApiKeyHash))
        {
            return (null, Unauthorized(null, "Chiave API non valida."));
        }

        if (agent.ReenrollRequested)
        {
            return (null, Unauthorized(ApiErrorCodes.Reenroll, "Identità azzerata dall'amministratore: registrarsi di nuovo."));
        }

        return (agent, null);
    }

    public static IResult Error(int statusCode, string? code, string message) =>
        Results.Json(new ApiError { Code = code, Message = message }, statusCode: statusCode);

    private static IResult Unauthorized(string? code, string message) =>
        Error(StatusCodes.Status401Unauthorized, code, message);

    /// <summary>IP del client (Caddy inoltra X-Forwarded-For).</summary>
    public static string? ClientIp(HttpContext context)
    {
        var ip = context.Connection.RemoteIpAddress;
        if (ip is null)
        {
            return null;
        }

        return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
    }
}
