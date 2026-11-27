namespace Vedetta.Agent.Core.Runtime;

/// <summary>Dati della macchina inviati in registrazione (docs/02-agent.md, identità della macchina).</summary>
public interface IHostIdentity
{
    string Hostname { get; }

    string? Domain { get; }

    string? MachineGuid { get; }

    string? ComputerSid { get; }

    string? OsCaption { get; }

    string? OsBuild { get; }

    long GetUptimeSeconds();
}
