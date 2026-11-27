using Vedetta.Server.Data;

namespace Vedetta.Server.Agents;

/// <summary>Regole della registrazione degli agent (docs/04-api.md, POST /enroll).</summary>
public static class EnrollmentPolicy
{
    /// <summary>
    /// Stato dopo la registrazione. Agent nuovo: in attesa se l'approvazione è manuale. Agent esistente:
    /// resta com'è, salvo un agent attivo che si registra di nuovo senza che l'amministratore l'abbia
    /// azzerato: MachineGuid e nome non sono segreti, potrebbe essere un'altra macchina che si spaccia per lui.
    /// </summary>
    public static string StatusAfterEnroll(Agent? existing, bool manualApproval)
    {
        if (existing is null)
        {
            return manualApproval ? AgentStatus.Pending : AgentStatus.Active;
        }

        if (manualApproval && existing.Status == AgentStatus.Active && !existing.ReenrollRequested)
        {
            return AgentStatus.Pending;
        }

        return existing.Status;
    }

    /// <summary>Con l'approvazione manuale i gruppi nuovi li crea solo l'amministratore, non chi ha il token.</summary>
    public static bool MayCreateGroup(bool manualApproval) => !manualApproval;
}
