using System;
using System.Collections.Generic;

namespace Vedetta.Contracts.Snapshots;

/// <summary>
/// Inventario della macchina (collettore system, docs/02-agent.md).
/// Versione 2 (D-18): aggiunge schede di rete ed elenco delle condivisioni; con la versione 1 i due elenchi restano vuoti.
/// </summary>
public class SystemSnapshot
{
    public const int CurrentSchemaVersion = 2;

    public string Hostname { get; set; } = string.Empty;

    public string? Domain { get; set; }

    /// <summary>Win32_ComputerSystem.DomainRole: 0-1 workstation, 2-3 server, 4-5 domain controller.</summary>
    public int? DomainRole { get; set; }

    public string? Manufacturer { get; set; }

    public string? Model { get; set; }

    public string? SerialNumber { get; set; }

    public long? TotalMemoryBytes { get; set; }

    public string? OsCaption { get; set; }

    public string? OsVersion { get; set; }

    /// <summary>Build completa con UBR, es. 20348.2849.</summary>
    public string? OsBuild { get; set; }

    public DateTime? InstallDateUtc { get; set; }

    public DateTime? LastBootUtc { get; set; }

    public string? CpuModel { get; set; }

    public int? CpuSockets { get; set; }

    public int? CpuCores { get; set; }

    public int? CpuThreads { get; set; }

    /// <summary>Valori di <see cref="SystemRoles"/>.</summary>
    public List<string> Roles { get; set; } = new List<string>();

    public string AgentVersion { get; set; } = string.Empty;

    /// <summary>Schede di rete attive (Win32_NetworkAdapterConfiguration con IPEnabled). Dalla versione 2.</summary>
    public List<NetworkAdapterInfo> NetworkAdapters { get; set; } = new List<NetworkAdapterInfo>();

    /// <summary>Condivisioni non amministrative (Win32_Share), senza permessi. Dalla versione 2.</summary>
    public List<ShareInfo> Shares { get; set; } = new List<ShareInfo>();
}

public class NetworkAdapterInfo
{
    /// <summary>Nome della connessione (NetConnectionID, es. "Ethernet0"); se manca, la descrizione.</summary>
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Formato 00:50:56:AA:BB:CC.</summary>
    public string? MacAddress { get; set; }

    public bool DhcpEnabled { get; set; }

    /// <summary>IPv4 e IPv6, esclusi loopback e link-local IPv6.</summary>
    public List<IpAddressInfo> Addresses { get; set; } = new List<IpAddressInfo>();

    public List<string> Gateways { get; set; } = new List<string>();

    public List<string> DnsServers { get; set; } = new List<string>();
}

public class IpAddressInfo
{
    public string Address { get; set; } = string.Empty;

    /// <summary>Lunghezza del prefisso (24 per 255.255.255.0); null se Windows non la riporta.</summary>
    public int? PrefixLength { get; set; }
}

public class ShareInfo
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Percorso locale (es. D:\Dati); per le stampanti il nome della coda.</summary>
    public string? Path { get; set; }

    public string? Description { get; set; }

    /// <summary>Valori di <see cref="ShareTypes"/>.</summary>
    public string Type { get; set; } = ShareTypes.Disk;

    /// <summary>Nome che termina con $: non compare nell'elenco di rete.</summary>
    public bool Hidden { get; set; }
}

public static class ShareTypes
{
    public const string Disk = "disk";
    public const string Printer = "printer";
}

public static class SystemRoles
{
    public const string DomainController = "domainController";
    public const string HyperV = "hyperV";
    public const string FileServer = "fileServer";
    public const string IscsiTarget = "iscsiTarget";
}
