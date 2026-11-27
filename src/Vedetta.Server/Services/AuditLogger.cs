using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Data;

namespace Vedetta.Server.Services;

/// <summary>Scrive il registro attività (tabella audit_log). L'IP è quello del client, ricavato dagli header di Caddy.</summary>
public sealed class AuditLogger(VedettaDbContext db, IHttpContextAccessor httpContextAccessor, ILogger<AuditLogger> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <param name="action">Codice da <see cref="AuditActions"/>.</param>
    /// <param name="userName">Chi ha eseguito l'azione; null se sconosciuto.</param>
    /// <param name="target">Oggetto dell'azione (es. utente modificato).</param>
    /// <param name="details">Oggetto serializzato in JSON nella colonna details.</param>
    public async Task WriteAsync(string action, string? userName, string? target = null, object? details = null, CancellationToken cancellationToken = default)
    {
        var entry = new AuditLogEntry
        {
            Ts = DateTime.UtcNow,
            Action = action,
            UserName = Truncate(userName, 256),
            Target = Truncate(target, 256),
            Details = details is null ? null : JsonSerializer.Serialize(details, JsonOptions),
            Ip = GetClientIp(),
        };

        db.AuditLog.Add(entry);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            // Il registro non deve bloccare l'operazione dell'utente: si segnala nel log del server.
            logger.LogError(ex, "Impossibile scrivere nel registro attività l'azione {Action}", action);
            db.Entry(entry).State = EntityState.Detached;
        }
    }

    private string? GetClientIp()
    {
        var ip = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;
        if (ip is null)
        {
            return null;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        return ip.ToString();
    }

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];
}
