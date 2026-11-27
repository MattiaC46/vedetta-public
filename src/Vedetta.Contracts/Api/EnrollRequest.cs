namespace Vedetta.Contracts.Api;

/// <summary>POST /enroll: registrazione dell'agent con il token generato in dashboard.</summary>
public class EnrollRequest
{
    public string EnrollmentToken { get; set; } = string.Empty;

    public string Hostname { get; set; } = string.Empty;

    public string? Domain { get; set; }

    /// <summary>HKLM\SOFTWARE\Microsoft\Cryptography\MachineGuid: serve a riconoscere la stessa macchina e i cloni.</summary>
    public string? MachineGuid { get; set; }

    public string? ComputerSid { get; set; }

    public string? OsCaption { get; set; }

    public string? OsBuild { get; set; }

    public string AgentVersion { get; set; } = string.Empty;

    /// <summary>Gruppo proposto (valore di registro Group), facoltativo.</summary>
    public string? Group { get; set; }
}
