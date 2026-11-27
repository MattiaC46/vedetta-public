namespace Vedetta.Contracts.Api;

/// <summary>POST /heartbeat, ogni 60 s.</summary>
public class HeartbeatRequest
{
    public string AgentVersion { get; set; } = string.Empty;

    public long UptimeSeconds { get; set; }

    /// <summary>Elementi in attesa nella coda offline.</summary>
    public int QueueLength { get; set; }

    /// <summary>Versione della configurazione in uso sull'agent (0 se non l'ha ancora scaricata).</summary>
    public int ConfigVersion { get; set; }
}
