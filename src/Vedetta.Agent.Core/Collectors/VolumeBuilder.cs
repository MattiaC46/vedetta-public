using System;
using System.Collections.Generic;
using System.Linq;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Core.Collectors;

/// <summary>Volume letto da Win32_Volume (DriveType = 3).</summary>
public sealed class RawVolume
{
    public string? Name { get; set; }

    public string? Label { get; set; }

    public string? FileSystem { get; set; }

    public string? DeviceId { get; set; }

    public long Capacity { get; set; }

    public long FreeSpace { get; set; }
}

/// <summary>Disco letto da MSFT_Disk.</summary>
public sealed class RawDisk
{
    public int Number { get; set; }

    public string? FriendlyName { get; set; }

    public int? BusType { get; set; }

    public int? HealthStatus { get; set; }

    public int[]? OperationalStatus { get; set; }

    public string? SerialNumber { get; set; }

    public long Size { get; set; }

    public bool IsOffline { get; set; }

    public bool IsReadOnly { get; set; }
}

/// <summary>Partizione letta da MSFT_Partition: collega i percorsi di accesso al disco.</summary>
public sealed class RawPartition
{
    public int DiskNumber { get; set; }

    public string[] AccessPaths { get; set; } = new string[0];
}

/// <summary>
/// Porting di Get-DatiVolumi (script PowerShell originali): volumi con capacità, esclusi quelli senza
/// lettera né punto di montaggio, collegati al disco fisico tramite i percorsi di accesso delle partizioni.
/// </summary>
public static class VolumeBuilder
{
    public static List<VolumeInfo> BuildVolumes(IEnumerable<RawVolume> volumes, IEnumerable<RawDisk> disks, IEnumerable<RawPartition> partitions)
    {
        var diskByNumber = new Dictionary<int, RawDisk>();
        foreach (var disk in disks)
        {
            diskByNumber[disk.Number] = disk;
        }

        var diskByPath = new Dictionary<string, RawDisk>(StringComparer.OrdinalIgnoreCase);
        foreach (var partition in partitions)
        {
            if (!diskByNumber.TryGetValue(partition.DiskNumber, out var disk))
            {
                continue;
            }

            foreach (var path in partition.AccessPaths ?? new string[0])
            {
                if (!string.IsNullOrEmpty(path))
                {
                    diskByPath[NormalizePath(path)] = disk;
                }
            }
        }

        var result = new List<VolumeInfo>();
        foreach (var volume in volumes
            .Where(v => !string.IsNullOrEmpty(v.Name) && !v.Name!.StartsWith(@"\\?\", StringComparison.Ordinal) && v.Capacity > 0)
            .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (!diskByPath.TryGetValue(NormalizePath(volume.Name), out var disk) && !string.IsNullOrEmpty(volume.DeviceId))
            {
                diskByPath.TryGetValue(NormalizePath(volume.DeviceId), out disk);
            }

            var isCsv = string.Equals(volume.FileSystem, "CSVFS", StringComparison.OrdinalIgnoreCase);
            result.Add(new VolumeInfo
            {
                Key = string.IsNullOrEmpty(volume.DeviceId) ? volume.Name! : volume.DeviceId!,
                Name = volume.Name!,
                Label = string.IsNullOrEmpty(volume.Label) ? null : volume.Label,
                FileSystem = volume.FileSystem,
                TotalBytes = volume.Capacity,
                FreeBytes = Math.Max(0, Math.Min(volume.FreeSpace, volume.Capacity)),
                DiskNumber = disk?.Number,
                DiskName = disk?.FriendlyName,
                BusType = disk != null ? StorageNames.BusType(disk.BusType) : (isCsv ? "CSV" : null),
                HealthStatus = disk != null ? StorageNames.HealthStatus(disk.HealthStatus) : null,
                IsClusterShared = isCsv,
            });
        }

        return result;
    }

    /// <summary>Dischi con bus iSCSI e i volumi che contengono (parte di Get-DatiIscsi).</summary>
    public static List<IscsiDisk> BuildIscsiDisks(IEnumerable<RawDisk> disks, IEnumerable<RawPartition> partitions)
    {
        var partitionList = partitions.ToList();
        return disks
            .Where(d => d.BusType == StorageNames.IscsiBusType)
            .OrderBy(d => d.Number)
            .Select(d => new IscsiDisk
            {
                Number = d.Number,
                Name = d.FriendlyName,
                SerialNumber = d.SerialNumber,
                SizeBytes = d.Size,
                OperationalStatus = StorageNames.OperationalStatus(d.OperationalStatus),
                IsOffline = d.IsOffline,
                IsReadOnly = d.IsReadOnly,
                Volumes = partitionList
                    .Where(p => p.DiskNumber == d.Number)
                    .SelectMany(p => p.AccessPaths ?? new string[0])
                    .Where(p => !string.IsNullOrEmpty(p) && !p.StartsWith(@"\\?\", StringComparison.Ordinal))
                    .ToList(),
            })
            .ToList();
    }

    public static string NormalizePath(string? path) =>
        (path ?? string.Empty).TrimEnd('\\').ToUpperInvariant();
}
