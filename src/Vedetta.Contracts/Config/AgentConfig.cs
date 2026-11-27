namespace Vedetta.Contracts.Config;

/// <summary>
/// GET /config: configurazione remota dell'agent. Contiene solo intervalli e flag, mai comandi
/// (docs/08-sicurezza.md). In fase 1 solo i collettori system e volumes.
/// </summary>
public class AgentConfig
{
    public int ConfigVersion { get; set; }

    public CollectorsConfig Collectors { get; set; } = new CollectorsConfig();
}

public class CollectorsConfig
{
    public CollectorSettings System { get; set; } = new CollectorSettings { Enabled = true, IntervalSeconds = 86400 };

    public CollectorSettings Volumes { get; set; } = new CollectorSettings { Enabled = true, IntervalSeconds = 900 };
}

public class CollectorSettings
{
    public bool Enabled { get; set; } = true;

    public int IntervalSeconds { get; set; }

    /// <summary>Tempo massimo di una raccolta; 0 = valore predefinito dell'agent.</summary>
    public int TimeoutSeconds { get; set; }
}
