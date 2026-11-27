using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Data;

namespace Vedetta.Server.Alerts;

/// <summary>
/// Apre, aggiorna e chiude gli avvisi di stato (docs/07-avvisi.md): un avviso per regola + endpoint + soggetto,
/// chiuso da solo quando la condizione sparisce. Endpoint silenziati: nessun nuovo avviso.
/// </summary>
public sealed class AlertService(VedettaDbContext db, ILogger<AlertService> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <param name="scope">Regole valutate: gli avvisi aperti di queste regole senza condizione vengono chiusi.</param>
    public async Task<(int Opened, int Resolved)> ApplyAsync(Agent agent, string[] scope, IReadOnlyList<AlertCondition> conditions, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var open = await db.Alerts
            .Where(a => a.AgentId == agent.Id && a.ResolvedAt == null && scope.Contains(a.RuleKey))
            .ToListAsync(cancellationToken);

        var muted = agent.MutedUntil > nowUtc;
        var opened = 0;
        foreach (var condition in conditions)
        {
            var details = condition.Details is null ? null : JsonSerializer.Serialize(condition.Details, Json);
            var existing = open.FirstOrDefault(a => a.RuleKey == condition.RuleKey && a.SubjectKey == condition.SubjectKey);
            if (existing is not null)
            {
                existing.Title = Truncate(condition.Title, 500);
                existing.Details = details;
                continue;
            }

            if (muted)
            {
                continue;
            }

            db.Alerts.Add(new Alert
            {
                RuleKey = condition.RuleKey,
                Severity = condition.Severity,
                AgentId = agent.Id,
                SubjectKey = Truncate(condition.SubjectKey, 255),
                Title = Truncate(condition.Title, 500),
                Details = details,
                OpenedAt = nowUtc,
            });
            opened++;
        }

        var resolved = 0;
        foreach (var alert in open.Where(a => !conditions.Any(c => c.RuleKey == a.RuleKey && c.SubjectKey == a.SubjectKey)))
        {
            alert.ResolvedAt = nowUtc;
            resolved++;
        }

        if (opened + resolved > 0 || db.ChangeTracker.HasChanges())
        {
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                // Valutazione concorrente sullo stesso avviso: la prossima valutazione rimette le cose a posto.
                logger.LogWarning(ex, "Aggiornamento degli avvisi di {Hostname} non riuscito", agent.Hostname);
                db.ChangeTracker.Clear();
                return (0, 0);
            }
        }

        if (opened > 0 || resolved > 0)
        {
            logger.LogInformation("Avvisi di {Hostname}: {Opened} aperti, {Resolved} risolti", agent.Hostname, opened, resolved);
        }

        return (opened, resolved);
    }

    /// <summary>Chiude tutti gli avvisi aperti di un agent (disattivato o in attesa di approvazione).</summary>
    public async Task<int> ResolveAllAsync(Guid agentId, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var open = await db.Alerts.Where(a => a.AgentId == agentId && a.ResolvedAt == null).ToListAsync(cancellationToken);
        foreach (var alert in open)
        {
            alert.ResolvedAt = nowUtc;
        }

        if (open.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return open.Count;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
