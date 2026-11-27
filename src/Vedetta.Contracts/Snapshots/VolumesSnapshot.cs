using System.Collections.Generic;

namespace Vedetta.Contracts.Snapshots;

/// <summary>
/// Volumi e iSCSI (collettore volumes): porting di Get-DatiVolumi e Get-DatiIscsi degli script PowerShell originali.
/// Dimensioni sempre in byte.
/// </summary>
public class VolumesSnapshot
{
    public const int CurrentSchemaVersion = 1;

    public List<VolumeInfo> Volumes { get; set; } = new List<VolumeInfo>();

    public IscsiInfo Iscsi { get; set; } = new IscsiInfo();
}

public class VolumeInfo
{
    /// <summary>Chiave stabile del volume (DeviceID \\?\Volume{GUID}\, oppure il nome): base dello storico.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Nome visibile: lettera (C:\) o punto di montaggio.</summary>
    public string Name { get; set; } = string.Empty;

    public string? Label { get; set; }

    public string? FileSystem { get; set; }

    public long TotalBytes { get; set; }

    public long FreeBytes { get; set; }

    public int? DiskNumber { get; set; }

    public string? DiskName { get; set; }

    /// <summary>Tipo di bus del disco (SATA, NVMe, iSCSI, SAS, RAID, Virtual…).</summary>
    public string? BusType { get; set; }

    /// <summary>Stato di salute del disco (Healthy, Warning, Unhealthy, Unknown).</summary>
    public string? HealthStatus { get; set; }

    /// <summary>Cluster Shared Volume (file system CSVFS).</summary>
    public bool IsClusterShared { get; set; }
}

public class IscsiInfo
{
    /// <summary>Servizio iSCSI Initiator (MSiSCSI) in esecuzione.</summary>
    public bool InitiatorRunning { get; set; }

    public List<IscsiSession> Sessions { get; set; } = new List<IscsiSession>();

    /// <summary>Target rilevati (MSFT_iSCSITarget), collegati e non collegati.</summary>
    public List<IscsiTarget> Targets { get; set; } = new List<IscsiTarget>();

    public List<IscsiDisk> Disks { get; set; } = new List<IscsiDisk>();

    /// <summary>Target esportati da questo server (ruolo iSCSI Target Server).</summary>
    public List<IscsiServerTarget> ServerTargets { get; set; } = new List<IscsiServerTarget>();

    public List<IscsiVirtualDisk> VirtualDisks { get; set; } = new List<IscsiVirtualDisk>();
}

public class IscsiSession
{
    public string TargetNodeAddress { get; set; } = string.Empty;

    /// <summary>Indirizzo:porta del portale.</summary>
    public string? Portal { get; set; }

    public bool IsConnected { get; set; }

    /// <summary>Destinazione preferita: riconnessa a ogni avvio.</summary>
    public bool IsPersistent { get; set; }

    public List<int> DiskNumbers { get; set; } = new List<int>();
}

public class IscsiTarget
{
    public string NodeAddress { get; set; } = string.Empty;

    public bool IsConnected { get; set; }
}

public class IscsiDisk
{
    public int Number { get; set; }

    public string? Name { get; set; }

    public string? SerialNumber { get; set; }

    public long SizeBytes { get; set; }

    public string? OperationalStatus { get; set; }

    public bool IsOffline { get; set; }

    public bool IsReadOnly { get; set; }

    public List<string> Volumes { get; set; } = new List<string>();
}

public class IscsiServerTarget
{
    public string TargetName { get; set; } = string.Empty;

    public string? Status { get; set; }

    public List<string> Initiators { get; set; } = new List<string>();

    public List<string> Luns { get; set; } = new List<string>();

    public bool? ChapEnabled { get; set; }
}

public class IscsiVirtualDisk
{
    public string Path { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string? Status { get; set; }

    public string? Description { get; set; }
}
