namespace Vedetta.Server.Data;

/// <summary>Avviso (tabella alerts, docs/07-avvisi.md). Uno solo aperto per regola + endpoint + soggetto.</summary>
public class Alert
{
    public long Id { get; set; }

    public string RuleKey { get; set; } = string.Empty;

    /// <summary>info, warning, critical.</summary>
    public string Severity { get; set; } = string.Empty;

    public Guid? AgentId { get; set; }

    /// <summary>Soggetto dell'avviso (es. chiave del volume, IQN del target); stringa vuota se unico.</summary>
    public string SubjectKey { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    /// <summary>Dettagli JSON (jsonb).</summary>
    public string? Details { get; set; }

    public DateTime OpenedAt { get; set; }

    public DateTime? AcknowledgedAt { get; set; }

    public string? AcknowledgedBy { get; set; }

    public DateTime? ResolvedAt { get; set; }

    /// <summary>Ultima mail inviata (usato quando arrivano le notifiche SMTP).</summary>
    public DateTime? LastNotifiedAt { get; set; }

    public string? Note { get; set; }
}
