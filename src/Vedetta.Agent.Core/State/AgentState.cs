using Vedetta.Contracts.Config;

namespace Vedetta.Agent.Core.State;

/// <summary>Contenuto di C:\ProgramData\Vedetta\state.json.</summary>
public sealed class AgentState
{
    public string? AgentId { get; set; }

    /// <summary>Chiave API cifrata con DPAPI (ambito macchina), mai in chiaro su disco.</summary>
    public string? ProtectedApiKey { get; set; }

    /// <summary>ServerUrl al momento della registrazione: se cambia, l'agent si registra di nuovo.</summary>
    public string? EnrolledServerUrl { get; set; }

    public bool Approved { get; set; }

    /// <summary>Ultima configurazione ricevuta (già validata).</summary>
    public AgentConfig? Config { get; set; }

    public bool HasIdentity => !string.IsNullOrEmpty(AgentId) && !string.IsNullOrEmpty(ProtectedApiKey);

    public void ClearIdentity()
    {
        AgentId = null;
        ProtectedApiKey = null;
        EnrolledServerUrl = null;
        Approved = false;
        Config = null;
    }
}
