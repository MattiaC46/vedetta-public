namespace Vedetta.Contracts.Api;

public class EnrollResponse
{
    public string AgentId { get; set; } = string.Empty;

    /// <summary>Chiave API personale: il server ne conserva solo l'hash.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>false con l'approvazione manuale attiva: finché non viene approvato l'agent invia solo heartbeat.</summary>
    public bool Approved { get; set; }
}
