using System;

namespace Vedetta.Contracts.Api;

public class HeartbeatResponse
{
    public DateTime ServerTimeUtc { get; set; }

    /// <summary>Se diversa da quella dell'agent, l'agent chiama GET /config.</summary>
    public int ConfigVersion { get; set; }

    /// <summary>Stato dell'approvazione: quando diventa true l'agent avvia i collettori.</summary>
    public bool Approved { get; set; }
}
