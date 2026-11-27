namespace Vedetta.Server.Data;

/// <summary>Riga del registro attività (tabella audit_log, docs/05-database.md).</summary>
public class AuditLogEntry
{
    public long Id { get; set; }

    /// <summary>Istante dell'azione, sempre in UTC.</summary>
    public DateTime Ts { get; set; }

    /// <summary>Utente che ha eseguito l'azione; null per azioni di sistema o login con utente inesistente.</summary>
    public string? UserName { get; set; }

    /// <summary>Codice dell'azione, es. "login.success".</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>Oggetto dell'azione, es. nome utente modificato.</summary>
    public string? Target { get; set; }

    /// <summary>Dettagli in JSON (colonna jsonb).</summary>
    public string? Details { get; set; }

    /// <summary>Indirizzo IP del client.</summary>
    public string? Ip { get; set; }
}
