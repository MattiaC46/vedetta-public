namespace Vedetta.Server.Data;

/// <summary>Endpoint con l'agent installato (tabella agents, docs/05-database.md).</summary>
public class Agent
{
    public Guid Id { get; set; }

    public string Hostname { get; set; } = string.Empty;

    public string? Domain { get; set; }

    public string? MachineGuid { get; set; }

    public string? ComputerSid { get; set; }

    public int? GroupId { get; set; }

    public AgentGroup? Group { get; set; }

    public string? OsCaption { get; set; }

    public string? OsBuild { get; set; }

    public string? AgentVersion { get; set; }

    public DateTime EnrolledAt { get; set; }

    public DateTime? LastSeenAt { get; set; }

    /// <summary>Valori di <see cref="AgentStatus"/>.</summary>
    public string Status { get; set; } = AgentStatus.Pending;

    /// <summary>SHA-256 della chiave API (esadecimale): la chiave in chiaro non viene mai salvata.</summary>
    public string ApiKeyHash { get; set; } = string.Empty;

    /// <summary>Override della configurazione dei collettori per questo agent (jsonb, facoltativo).</summary>
    public string? ConfigOverride { get; set; }

    /// <summary>Endpoint silenziato (manutenzione): nessun nuovo avviso fino a questa data.</summary>
    public DateTime? MutedUntil { get; set; }

    /// <summary>Identità azzerata dall'amministratore: alla prossima chiamata l'agent riceve 401 reenroll.</summary>
    public bool ReenrollRequested { get; set; }

    public long? UptimeSeconds { get; set; }

    public int? QueueLength { get; set; }

    /// <summary>Versione della configurazione che l'agent dice di usare.</summary>
    public int? ConfigVersion { get; set; }

    public string? LastIp { get; set; }
}

public static class AgentStatus
{
    public const string Pending = "pending";
    public const string Active = "active";
    public const string Disabled = "disabled";

    public static string Describe(string status) => status switch
    {
        Pending => "In attesa di approvazione",
        Active => "Attivo",
        Disabled => "Disattivato",
        _ => status,
    };
}
