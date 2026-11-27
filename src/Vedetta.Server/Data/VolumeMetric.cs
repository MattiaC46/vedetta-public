namespace Vedetta.Server.Data;

/// <summary>Occupazione di un volume in un istante (tabella volume_metrics): base dei grafici storici.</summary>
public class VolumeMetric
{
    public long Id { get; set; }

    public Guid AgentId { get; set; }

    public string VolumeKey { get; set; } = string.Empty;

    public DateTime Ts { get; set; }

    public long TotalBytes { get; set; }

    public long FreeBytes { get; set; }
}
