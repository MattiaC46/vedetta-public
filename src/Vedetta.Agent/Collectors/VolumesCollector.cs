using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Vedetta.Agent.Core.Collectors;
using Vedetta.Agent.Platform;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Collectors;

/// <summary>
/// Collettore volumes: porting di Get-DatiVolumi e Get-DatiIscsi (script PowerShell originali)
/// con WMI al posto dei cmdlet (D-04). Il mapping volumi/dischi è in VolumeBuilder (testato).
/// </summary>
internal sealed class VolumesCollector : ICollector
{
    public string Type => SnapshotTypes.Volumes;

    public int SchemaVersion => VolumesSnapshot.CurrentSchemaVersion;

    public bool IsApplicable() => true;

    public object Collect(CollectorContext context, CancellationToken cancellationToken)
    {
        var disks = Try(context, "Dischi (MSFT_Disk)", ReadDisks) ?? new List<RawDisk>();
        var partitions = Try(context, "Partizioni (MSFT_Partition)", ReadPartitions) ?? new List<RawPartition>();
        cancellationToken.ThrowIfCancellationRequested();

        // Senza l'elenco dei volumi lo snapshot non ha senso: l'errore fa fallire la raccolta.
        var volumes = Wmi.Query(Wmi.Cimv2, "SELECT Name, Label, FileSystem, Capacity, FreeSpace, DeviceID FROM Win32_Volume WHERE DriveType = 3")
            .Select(v => new RawVolume
            {
                Name = v.GetString("Name"),
                Label = v.GetString("Label"),
                FileSystem = v.GetString("FileSystem"),
                DeviceId = v.GetString("DeviceID"),
                Capacity = v.GetInt64("Capacity") ?? 0,
                FreeSpace = v.GetInt64("FreeSpace") ?? 0,
            })
            .ToList();

        var snapshot = new VolumesSnapshot
        {
            Volumes = VolumeBuilder.BuildVolumes(volumes, disks, partitions),
            Iscsi = new IscsiInfo { Disks = VolumeBuilder.BuildIscsiDisks(disks, partitions) },
        };

        cancellationToken.ThrowIfCancellationRequested();
        CollectInitiator(snapshot.Iscsi, context);
        CollectTargetServer(snapshot.Iscsi, context);
        return snapshot;
    }

    private static List<RawDisk> ReadDisks() =>
        Wmi.Query(Wmi.Storage, "SELECT Number, FriendlyName, BusType, HealthStatus, OperationalStatus, SerialNumber, Size, IsOffline, IsReadOnly FROM MSFT_Disk")
            .Select(d => new RawDisk
            {
                Number = d.GetInt32("Number") ?? -1,
                FriendlyName = d.GetString("FriendlyName"),
                BusType = d.GetInt32("BusType"),
                HealthStatus = d.GetInt32("HealthStatus"),
                OperationalStatus = d.GetInt32Array("OperationalStatus"),
                SerialNumber = d.GetString("SerialNumber"),
                Size = d.GetInt64("Size") ?? 0,
                IsOffline = d.GetBool("IsOffline") ?? false,
                IsReadOnly = d.GetBool("IsReadOnly") ?? false,
            })
            .ToList();

    private static List<RawPartition> ReadPartitions() =>
        Wmi.Query(Wmi.Storage, "SELECT DiskNumber, AccessPaths FROM MSFT_Partition")
            .Select(p => new RawPartition
            {
                DiskNumber = p.GetInt32("DiskNumber") ?? -1,
                AccessPaths = p.GetStringArray("AccessPaths"),
            })
            .ToList();

    /// <summary>Sessioni e target dell'iSCSI Initiator, solo se il servizio MSiSCSI è avviato (come lo script).</summary>
    private static void CollectInitiator(IscsiInfo iscsi, CollectorContext context)
    {
        iscsi.InitiatorRunning = WindowsServices.IsRunning("MSiSCSI");
        if (!iscsi.InitiatorRunning)
        {
            return;
        }

        var sessions = Try(context, "Sessioni iSCSI (MSFT_iSCSISession)",
            () => Wmi.Query(Wmi.Storage, "SELECT * FROM MSFT_iSCSISession")) ?? new List<WmiRecord>();
        foreach (var record in sessions)
        {
            var session = new IscsiSession
            {
                TargetNodeAddress = record.GetString("TargetNodeAddress") ?? string.Empty,
                IsConnected = record.GetBool("IsConnected") ?? false,
                IsPersistent = record.GetBool("IsPersistent") ?? false,
            };

            if (record.Path != null)
            {
                var path = record.Path;
                var connection = Try(context, "Connessione iSCSI di " + session.TargetNodeAddress,
                    () => Wmi.Query(Wmi.Storage, "ASSOCIATORS OF {" + path + "} WHERE ResultClass = MSFT_iSCSIConnection").FirstOrDefault());
                if (connection != null)
                {
                    var address = connection.GetString("TargetAddress");
                    var port = connection.GetInt32("TargetPortNumber");
                    session.Portal = address == null ? null : address + (port.HasValue ? ":" + port.Value.ToString(CultureInfo.InvariantCulture) : string.Empty);
                }

                var sessionDisks = Try(context, "Dischi della sessione iSCSI " + session.TargetNodeAddress,
                    () => Wmi.Query(Wmi.Storage, "ASSOCIATORS OF {" + path + "} WHERE ResultClass = MSFT_Disk"));
                if (sessionDisks != null)
                {
                    session.DiskNumbers = sessionDisks
                        .Select(d => d.GetInt32("Number"))
                        .Where(n => n.HasValue)
                        .Select(n => n!.Value)
                        .OrderBy(n => n)
                        .ToList();
                }
            }

            iscsi.Sessions.Add(session);
        }

        var targets = Try(context, "Target iSCSI (MSFT_iSCSITarget)",
            () => Wmi.Query(Wmi.Storage, "SELECT NodeAddress, IsConnected FROM MSFT_iSCSITarget")) ?? new List<WmiRecord>();
        iscsi.Targets = targets
            .Select(t => new IscsiTarget
            {
                NodeAddress = t.GetString("NodeAddress") ?? string.Empty,
                IsConnected = t.GetBool("IsConnected") ?? false,
            })
            .Where(t => t.NodeAddress.Length > 0)
            .OrderBy(t => t.NodeAddress, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Ruolo iSCSI Target Server (servizio WinTarget): target esportati e dischi virtuali, dalle classi WMI
    /// WT_Host, WT_LUNMapping e WT_Disk di root\wmi. Da verificare su un server con il ruolo installato.
    /// </summary>
    private static void CollectTargetServer(IscsiInfo iscsi, CollectorContext context)
    {
        if (!WindowsServices.Exists("WinTarget"))
        {
            return;
        }

        var disks = Try(context, "Dischi virtuali iSCSI (WT_Disk)", () => Wmi.Query(Wmi.Wmi32, "SELECT * FROM WT_Disk")) ?? new List<WmiRecord>();
        var pathById = new Dictionary<long, string>();
        foreach (var disk in disks)
        {
            var path = disk.GetString("DevicePath") ?? string.Empty;
            var id = disk.GetInt64("WTD");
            if (id.HasValue)
            {
                pathById[id.Value] = path;
            }

            iscsi.VirtualDisks.Add(new IscsiVirtualDisk
            {
                Path = path,
                // WT_Disk.Size è espresso in MB.
                SizeBytes = (disk.GetInt64("Size") ?? 0) * 1024L * 1024L,
                Status = disk.GetString("Status"),
                Description = disk.GetString("Description"),
            });
        }

        var mappings = Try(context, "LUN iSCSI (WT_LUNMapping)", () => Wmi.Query(Wmi.Wmi32, "SELECT * FROM WT_LUNMapping")) ?? new List<WmiRecord>();
        var hosts = Try(context, "Target iSCSI esportati (WT_Host)", () => Wmi.Query(Wmi.Wmi32, "SELECT * FROM WT_Host")) ?? new List<WmiRecord>();
        foreach (var host in hosts)
        {
            var name = host.GetString("HostName") ?? string.Empty;
            var target = new IscsiServerTarget
            {
                TargetName = host.GetString("TargetIQN") ?? name,
                Status = host.GetString("Status"),
                ChapEnabled = host.GetBool("EnableCHAP"),
            };

            foreach (var mapping in mappings.Where(m => string.Equals(m.GetString("HostName"), name, StringComparison.OrdinalIgnoreCase)))
            {
                var wtd = mapping.GetInt64("WTD");
                var path = wtd.HasValue && pathById.TryGetValue(wtd.Value, out var p) ? p : "disco " + wtd;
                target.Luns.Add("LUN " + mapping.GetString("LUN") + ": " + path);
            }

            iscsi.ServerTargets.Add(target);
        }
    }

    private static T? Try<T>(CollectorContext context, string what, Func<T> read) where T : class
    {
        try
        {
            return read();
        }
        catch (Exception ex)
        {
            context.AddError(what + ": " + ex.Message);
            return null;
        }
    }
}
