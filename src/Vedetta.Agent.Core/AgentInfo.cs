namespace Vedetta.Agent.Core;

/// <summary>Informazioni sull'agent inviate al server (es. versione in registrazione).</summary>
public static class AgentInfo
{
    /// <summary>Versione dell'assembly, formato a quattro numeri (es. 0.1.0.0).</summary>
    public static string Version { get; } =
        typeof(AgentInfo).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
}
