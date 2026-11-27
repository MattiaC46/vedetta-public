namespace Vedetta.Server.Data;

/// <summary>Ultimo snapshot di ogni tipo per ogni agent (tabella snapshot_latest, PK agent_id + type).</summary>
public class SnapshotLatest
{
    public Guid AgentId { get; set; }

    public string Type { get; set; } = string.Empty;

    public int SchemaVersion { get; set; }

    public DateTime CollectedAt { get; set; }

    public DateTime ReceivedAt { get; set; }

    /// <summary>Dati JSON (jsonb). Se l'ultima raccolta è fallita restano quelli della raccolta precedente.</summary>
    public string? Data { get; set; }

    /// <summary>Errori dell'ultima raccolta, array JSON (jsonb).</summary>
    public string? Errors { get; set; }
}
