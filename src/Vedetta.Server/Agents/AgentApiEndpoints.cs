using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vedetta.Contracts;
using Vedetta.Contracts.Api;
using Vedetta.Contracts.Snapshots;
using Vedetta.Server.Data;
using Vedetta.Server.Security;
using Vedetta.Server.Services;

namespace Vedetta.Server.Agents;

/// <summary>API agent ↔ server, /api/agent/v1 (docs/04-api.md).</summary>
public static class AgentApiEndpoints
{
    /// <summary>Dimensione massima del corpo di una richiesta, misurata dopo la decompressione (docs/04-api.md).</summary>
    public const long MaxBodyBytes = 4 * 1024 * 1024;

    public static IEndpointRouteBuilder MapAgentApi(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup(ApiRoutes.AgentBase);
        api.MapPost(ApiRoutes.Enroll, EnrollAsync).RequireRateLimiting(RateLimitPolicies.Enroll);
        api.MapPost(ApiRoutes.Heartbeat, HeartbeatAsync).RequireRateLimiting(RateLimitPolicies.Agent);
        api.MapGet(ApiRoutes.Config, GetConfigAsync).RequireRateLimiting(RateLimitPolicies.Agent);
        api.MapPost(ApiRoutes.Snapshots, PostSnapshotAsync).RequireRateLimiting(RateLimitPolicies.Agent);
        return endpoints;
    }

    /// <summary>
    /// Legge il corpo JSON solo quando serve: heartbeat e snapshot lo leggono dopo aver verificato la chiave API,
    /// così chi non ha credenziali non fa lavorare il server sulla decompressione e sul JSON.
    /// </summary>
    private static async Task<(T? Body, IResult? Failure)> ReadBodyAsync<T>(HttpContext context, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            var body = await context.Request.ReadFromJsonAsync<T>(cancellationToken);
            return body is null
                ? (null, AgentAuthenticator.Error(StatusCodes.Status400BadRequest, null, "Corpo della richiesta mancante."))
                : (body, null);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (null, AgentAuthenticator.Error(StatusCodes.Status413PayloadTooLarge, null, $"Richiesta oltre {MaxBodyBytes / (1024 * 1024)} MB."));
        }
        catch (BadHttpRequestException ex)
        {
            return (null, AgentAuthenticator.Error(ex.StatusCode, null, "Richiesta non valida: " + ex.Message));
        }
        catch (JsonException ex)
        {
            return (null, AgentAuthenticator.Error(StatusCodes.Status400BadRequest, null, "JSON non valido: " + ex.Message));
        }
        catch (InvalidOperationException) when (!context.Request.HasJsonContentType())
        {
            return (null, AgentAuthenticator.Error(StatusCodes.Status415UnsupportedMediaType, null, "Serve Content-Type: application/json."));
        }
        catch (InvalidDataException ex)
        {
            // gzip non valido.
            return (null, AgentAuthenticator.Error(StatusCodes.Status400BadRequest, null, "Corpo compresso non valido: " + ex.Message));
        }
    }

    private static async Task<IResult> EnrollAsync(
        HttpContext context,
        VedettaDbContext db,
        MonitoringSettings settings,
        AuditLogger audit,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var (request, invalid) = await ReadBodyAsync<EnrollRequest>(context, cancellationToken);
        if (request is null)
        {
            return invalid!;
        }

        var logger = loggerFactory.CreateLogger("Vedetta.Server.Agents.Enroll");
        var ip = AgentAuthenticator.ClientIp(context);
        var hostname = Truncate(request.Hostname?.Trim(), 255);
        if (string.IsNullOrEmpty(hostname))
        {
            return AgentAuthenticator.Error(StatusCodes.Status400BadRequest, null, "Nome host mancante.");
        }

        var now = DateTime.UtcNow;
        var tokenHash = string.IsNullOrWhiteSpace(request.EnrollmentToken) ? string.Empty : SecretKeys.Hash(request.EnrollmentToken.Trim());
        var token = tokenHash.Length == 0 ? null : await db.EnrollmentTokens.FirstOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);
        if (token is null || !token.IsUsable(now))
        {
            logger.LogWarning("Registrazione rifiutata per {Hostname} da {Ip}: token non valido, scaduto o revocato", hostname, ip);
            return AgentAuthenticator.Error(StatusCodes.Status403Forbidden, null, "Token di registrazione non valido, scaduto o revocato.");
        }

        var machineGuid = Truncate(request.MachineGuid?.Trim(), 64);
        Agent? agent = null;
        if (!string.IsNullOrEmpty(machineGuid))
        {
            // Stessa macchina (MachineGuid + nome): si riusa la riga e lo storico. I cloni con nome diverso restano separati.
            var lower = hostname.ToLower();
            agent = await db.Agents.FirstOrDefaultAsync(a => a.MachineGuid == machineGuid && a.Hostname.ToLower() == lower, cancellationToken);
        }

        var manualApproval = await settings.GetManualApprovalAsync(cancellationToken);
        var isNew = agent is null;
        var status = EnrollmentPolicy.StatusAfterEnroll(agent, manualApproval);
        if (agent is null)
        {
            agent = new Agent { Id = Guid.NewGuid(), EnrolledAt = now };
            db.Agents.Add(agent);
        }
        else if (status != agent.Status)
        {
            logger.LogWarning("Agent {Hostname} già attivo registrato di nuovo da {Ip}: torna in attesa di approvazione", hostname, ip);
        }

        agent.Status = status;

        var apiKey = SecretKeys.Generate();
        agent.ApiKeyHash = SecretKeys.Hash(apiKey);
        agent.ReenrollRequested = false;
        agent.Hostname = hostname;
        agent.Domain = Truncate(request.Domain?.Trim(), 255);
        agent.MachineGuid = machineGuid;
        agent.ComputerSid = Truncate(request.ComputerSid?.Trim(), 128);
        agent.OsCaption = Truncate(request.OsCaption?.Trim(), 255) ?? agent.OsCaption;
        agent.OsBuild = Truncate(request.OsBuild?.Trim(), 64) ?? agent.OsBuild;
        agent.AgentVersion = Truncate(request.AgentVersion?.Trim(), 32);
        agent.LastSeenAt = now;
        agent.LastIp = ip;

        var groupName = Truncate(request.Group?.Trim(), 100);
        if (agent.GroupId is null && !string.IsNullOrEmpty(groupName))
        {
            var lowerGroup = groupName.ToLower();
            var group = await db.AgentGroups.FirstOrDefaultAsync(g => g.Name.ToLower() == lowerGroup, cancellationToken);
            if (group is null && EnrollmentPolicy.MayCreateGroup(manualApproval))
            {
                group = new AgentGroup { Name = groupName };
                db.AgentGroups.Add(group);
            }

            agent.Group = group;
        }

        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(AuditActions.AgentEnrolled, null, hostname, new
        {
            agentId = agent.Id,
            token = token.Description,
            status = agent.Status,
            reused = !isNew,
            group = groupName,
        }, cancellationToken);
        logger.LogInformation("Agent {Hostname} registrato da {Ip} ({Status})", hostname, ip, agent.Status);

        return Results.Ok(new EnrollResponse
        {
            AgentId = agent.Id.ToString(),
            ApiKey = apiKey,
            Approved = agent.Status == AgentStatus.Active,
        });
    }

    private static async Task<IResult> HeartbeatAsync(
        HttpContext context,
        VedettaDbContext db,
        MonitoringSettings settings,
        CancellationToken cancellationToken)
    {
        var (agent, failure) = await AgentAuthenticator.AuthenticateAsync(context, db, cancellationToken);
        if (agent is null)
        {
            return failure!;
        }

        var (request, invalid) = await ReadBodyAsync<HeartbeatRequest>(context, cancellationToken);
        if (request is null)
        {
            return invalid!;
        }

        var now = DateTime.UtcNow;
        agent.LastSeenAt = now;
        agent.AgentVersion = Truncate(request.AgentVersion?.Trim(), 32) ?? agent.AgentVersion;
        agent.UptimeSeconds = Math.Max(0, request.UptimeSeconds);
        agent.QueueLength = Math.Max(0, request.QueueLength);
        agent.ConfigVersion = request.ConfigVersion;
        agent.LastIp = AgentAuthenticator.ClientIp(context);
        await db.SaveChangesAsync(cancellationToken);

        var config = await settings.GetEffectiveConfigAsync(agent, cancellationToken);
        return Results.Ok(new HeartbeatResponse
        {
            ServerTimeUtc = now,
            ConfigVersion = config.ConfigVersion,
            Approved = agent.Status == AgentStatus.Active,
        });
    }

    private static async Task<IResult> GetConfigAsync(
        HttpContext context,
        VedettaDbContext db,
        MonitoringSettings settings,
        CancellationToken cancellationToken)
    {
        var (agent, failure) = await AgentAuthenticator.AuthenticateAsync(context, db, cancellationToken);
        if (agent is null)
        {
            return failure!;
        }

        return Results.Ok(await settings.GetEffectiveConfigAsync(agent, cancellationToken));
    }

    private static async Task<IResult> PostSnapshotAsync(
        HttpContext context,
        VedettaDbContext db,
        SnapshotIngestService ingest,
        CancellationToken cancellationToken)
    {
        var (agent, failure) = await AgentAuthenticator.AuthenticateAsync(context, db, cancellationToken);
        if (agent is null)
        {
            return failure!;
        }

        if (agent.Status == AgentStatus.Pending)
        {
            return AgentAuthenticator.Error(StatusCodes.Status409Conflict, ApiErrorCodes.NotApproved, "Agent in attesa di approvazione.");
        }

        if (agent.Status == AgentStatus.Disabled)
        {
            return AgentAuthenticator.Error(StatusCodes.Status409Conflict, ApiErrorCodes.Disabled, "Agent disattivato.");
        }

        var (envelope, invalid) = await ReadBodyAsync<SnapshotEnvelope>(context, cancellationToken);
        if (envelope is null)
        {
            return invalid!;
        }

        var now = DateTime.UtcNow;
        agent.LastSeenAt = now;
        var problem = await ingest.IngestAsync(agent, envelope, now, cancellationToken);
        if (problem is not null)
        {
            return AgentAuthenticator.Error(StatusCodes.Status400BadRequest, ApiErrorCodes.InvalidSnapshot, problem);
        }

        return Results.Accepted();
    }

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Length <= max ? value : value[..max];
    }
}
