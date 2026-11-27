using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Agents;
using Vedetta.Server.Alerts;
using Vedetta.Server.Data;

namespace Vedetta.Server.Services;

/// <summary>
/// Azioni di amministrazione su endpoint, gruppi, token di registrazione e avvisi (docs/03-server.md,
/// gestione endpoint). Solo Admin; ogni azione va nel registro attività.
/// </summary>
public sealed class EndpointAdminService(VedettaDbContext db, AuditLogger audit, AlertService alerts)
{
    public async Task<AdminResult> ApproveAsync(Guid agentId, string? actor)
    {
        var agent = await db.Agents.FindAsync(agentId);
        if (agent is null)
        {
            return AdminResult.Fail("Endpoint non trovato.");
        }

        if (agent.Status != AgentStatus.Pending)
        {
            return AdminResult.Fail("L'endpoint non è in attesa di approvazione.");
        }

        agent.Status = AgentStatus.Active;
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.AgentApproved, actor, agent.Hostname, new { agentId });
        return AdminResult.Success($"{agent.Hostname} approvato: inizierà a inviare i dati entro un minuto.");
    }

    public async Task<AdminResult> SetGroupAsync(Guid agentId, int? groupId, string? actor)
    {
        var agent = await db.Agents.Include(a => a.Group).FirstOrDefaultAsync(a => a.Id == agentId);
        if (agent is null)
        {
            return AdminResult.Fail("Endpoint non trovato.");
        }

        AgentGroup? group = null;
        if (groupId is int id)
        {
            group = await db.AgentGroups.FindAsync(id);
            if (group is null)
            {
                return AdminResult.Fail("Gruppo non trovato.");
            }
        }

        var previous = agent.Group?.Name;
        agent.GroupId = group?.Id;
        agent.Group = group;
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.AgentGroupChanged, actor, agent.Hostname, new { from = previous, to = group?.Name });
        return AdminResult.Success(group is null ? "Endpoint tolto dal gruppo." : $"Endpoint spostato nel gruppo {group.Name}.");
    }

    /// <param name="untilUtc">null = riattiva gli avvisi.</param>
    public async Task<AdminResult> MuteAsync(Guid agentId, DateTime? untilUtc, string? actor, string? untilText)
    {
        var agent = await db.Agents.FindAsync(agentId);
        if (agent is null)
        {
            return AdminResult.Fail("Endpoint non trovato.");
        }

        if (untilUtc is not null && untilUtc <= DateTime.UtcNow)
        {
            return AdminResult.Fail("Indica una data futura.");
        }

        agent.MutedUntil = untilUtc;
        await db.SaveChangesAsync();
        if (untilUtc is null)
        {
            await audit.WriteAsync(AuditActions.AgentUnmuted, actor, agent.Hostname);
            return AdminResult.Success("Avvisi riattivati.");
        }

        await audit.WriteAsync(AuditActions.AgentMuted, actor, agent.Hostname, new { untilUtc });
        return AdminResult.Success($"Endpoint silenziato fino al {untilText}: nessun nuovo avviso fino ad allora.");
    }

    public async Task<AdminResult> ResetIdentityAsync(Guid agentId, string? actor)
    {
        var agent = await db.Agents.FindAsync(agentId);
        if (agent is null)
        {
            return AdminResult.Fail("Endpoint non trovato.");
        }

        agent.ReenrollRequested = true;
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.AgentReset, actor, agent.Hostname, new { agentId });
        return AdminResult.Success("Identità azzerata: al prossimo contatto l'agent si registra di nuovo con il token (che deve essere ancora valido).");
    }

    public async Task<AdminResult> SetEnabledAsync(Guid agentId, bool enabled, string? actor)
    {
        var agent = await db.Agents.FindAsync(agentId);
        if (agent is null)
        {
            return AdminResult.Fail("Endpoint non trovato.");
        }

        if (enabled)
        {
            if (agent.Status != AgentStatus.Disabled)
            {
                return AdminResult.Fail("L'endpoint non è disattivato.");
            }

            agent.Status = AgentStatus.Active;
            await db.SaveChangesAsync();
            await audit.WriteAsync(AuditActions.AgentEnabled, actor, agent.Hostname);
            return AdminResult.Success("Endpoint riattivato.");
        }

        agent.Status = AgentStatus.Disabled;
        await db.SaveChangesAsync();
        await alerts.ResolveAllAsync(agent.Id, DateTime.UtcNow);
        await audit.WriteAsync(AuditActions.AgentDisabled, actor, agent.Hostname);
        return AdminResult.Success("Endpoint disattivato: i suoi dati vengono rifiutati e i suoi avvisi sono stati chiusi.");
    }

    /// <summary>Elimina l'endpoint con snapshot, storico dei volumi e avvisi (cancellazione a cascata).</summary>
    public async Task<AdminResult> DeleteAsync(Guid agentId, string? actor)
    {
        var agent = await db.Agents.FindAsync(agentId);
        if (agent is null)
        {
            return AdminResult.Fail("Endpoint non trovato.");
        }

        db.Agents.Remove(agent);
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.AgentDeleted, actor, agent.Hostname, new { agentId });
        return AdminResult.Success($"Endpoint {agent.Hostname} eliminato con i suoi dati.");
    }

    /// <returns>Il token in chiaro, da mostrare una sola volta.</returns>
    public async Task<(AdminResult Result, string? Token)> CreateTokenAsync(string description, int validDays, string? actor)
    {
        description = description.Trim();
        if (description.Length == 0)
        {
            return (AdminResult.Fail("Inserisci una descrizione."), null);
        }

        var token = SecretKeys.Generate(24);
        var now = DateTime.UtcNow;
        var entity = new EnrollmentToken
        {
            TokenHash = SecretKeys.Hash(token),
            Description = description.Length > 200 ? description[..200] : description,
            CreatedAt = now,
            ExpiresAt = validDays > 0 ? now.AddDays(validDays) : null,
        };
        db.EnrollmentTokens.Add(entity);
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.TokenCreated, actor, entity.Description, new { validDays });
        return (AdminResult.Success("Token creato. Copialo adesso: non verrà più mostrato."), token);
    }

    public async Task<AdminResult> RevokeTokenAsync(int tokenId, string? actor)
    {
        var token = await db.EnrollmentTokens.FindAsync(tokenId);
        if (token is null)
        {
            return AdminResult.Fail("Token non trovato.");
        }

        token.Revoked = true;
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.TokenRevoked, actor, token.Description);
        return AdminResult.Success("Token revocato: non permette più nuove registrazioni (gli agent già registrati continuano a funzionare).");
    }

    public async Task<AdminResult> CreateGroupAsync(string name, string? actor)
    {
        name = name.Trim();
        if (name.Length is 0 or > 100)
        {
            return AdminResult.Fail("Il nome del gruppo deve avere da 1 a 100 caratteri.");
        }

        var lower = name.ToLower();
        if (await db.AgentGroups.AnyAsync(g => g.Name.ToLower() == lower))
        {
            return AdminResult.Fail("Esiste già un gruppo con questo nome.");
        }

        db.AgentGroups.Add(new AgentGroup { Name = name });
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.GroupCreated, actor, name);
        return AdminResult.Success($"Gruppo {name} creato.");
    }

    public async Task<AdminResult> RenameGroupAsync(int groupId, string name, string? actor)
    {
        name = name.Trim();
        if (name.Length is 0 or > 100)
        {
            return AdminResult.Fail("Il nome del gruppo deve avere da 1 a 100 caratteri.");
        }

        var group = await db.AgentGroups.FindAsync(groupId);
        if (group is null)
        {
            return AdminResult.Fail("Gruppo non trovato.");
        }

        var lower = name.ToLower();
        if (await db.AgentGroups.AnyAsync(g => g.Id != groupId && g.Name.ToLower() == lower))
        {
            return AdminResult.Fail("Esiste già un gruppo con questo nome.");
        }

        var previous = group.Name;
        group.Name = name;
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.GroupRenamed, actor, name, new { from = previous });
        return AdminResult.Success($"Gruppo rinominato in {name}.");
    }

    public async Task<AdminResult> DeleteGroupAsync(int groupId, string? actor)
    {
        var group = await db.AgentGroups.FindAsync(groupId);
        if (group is null)
        {
            return AdminResult.Fail("Gruppo non trovato.");
        }

        // Gli endpoint del gruppo restano, senza gruppo.
        foreach (var agent in await db.Agents.Where(a => a.GroupId == groupId).ToListAsync())
        {
            agent.GroupId = null;
        }

        db.AgentGroups.Remove(group);
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.GroupDeleted, actor, group.Name);
        return AdminResult.Success($"Gruppo {group.Name} eliminato.");
    }

    public async Task<AdminResult> AcknowledgeAlertAsync(long alertId, string? actor)
    {
        var alert = await db.Alerts.FindAsync(alertId);
        if (alert is null || alert.ResolvedAt is not null)
        {
            return AdminResult.Fail("Avviso non trovato o già risolto.");
        }

        if (alert.AcknowledgedAt is not null)
        {
            return AdminResult.Success("Avviso già preso in carico.");
        }

        alert.AcknowledgedAt = DateTime.UtcNow;
        alert.AcknowledgedBy = actor;
        await db.SaveChangesAsync();
        await audit.WriteAsync(AuditActions.AlertAcknowledged, actor, alert.Title, new { alertId, rule = alert.RuleKey });
        return AdminResult.Success("Avviso preso in carico.");
    }
}
