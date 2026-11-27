namespace Vedetta.Server.Data;

/// <summary>Gruppo di endpoint (es. "Server", "Client Sede Torino"), tabella agent_groups.</summary>
public class AgentGroup
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Override della configurazione dei collettori per il gruppo (jsonb, facoltativo).</summary>
    public string? ConfigOverride { get; set; }
}
