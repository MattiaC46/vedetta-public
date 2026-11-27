using System.Collections.Generic;
using System.Linq;

namespace Vedetta.Agent.Core.Collectors;

/// <summary>Traduzione dei valori numerici delle classi WMI di archiviazione (MSFT_Disk) nei nomi usati da PowerShell.</summary>
public static class StorageNames
{
    private static readonly Dictionary<int, string> BusTypes = new Dictionary<int, string>
    {
        [0] = "Unknown", [1] = "SCSI", [2] = "ATAPI", [3] = "ATA", [4] = "1394", [5] = "SSA",
        [6] = "Fibre Channel", [7] = "USB", [8] = "RAID", [9] = "iSCSI", [10] = "SAS", [11] = "SATA",
        [12] = "SD", [13] = "MMC", [14] = "Virtual", [15] = "File Backed Virtual", [16] = "Storage Spaces",
        [17] = "NVMe", [18] = "SCM", [19] = "UFS",
    };

    private static readonly Dictionary<int, string> HealthStatuses = new Dictionary<int, string>
    {
        [0] = "Healthy", [1] = "Warning", [2] = "Unhealthy", [5] = "Unknown",
    };

    private static readonly Dictionary<int, string> OperationalStatuses = new Dictionary<int, string>
    {
        [0] = "Unknown", [1] = "Other", [2] = "OK", [3] = "Degraded", [4] = "Stressed", [5] = "Predictive Failure",
        [6] = "Error", [7] = "Non-Recoverable Error", [8] = "Starting", [9] = "Stopping", [10] = "Stopped",
        [11] = "In Service", [12] = "No Contact", [13] = "Lost Communication", [14] = "Aborted", [15] = "Dormant",
        [16] = "Supporting Entity in Error", [17] = "Completed", [18] = "Power Mode",
        [0xD010] = "Online", [0xD011] = "Not Ready", [0xD012] = "No Media", [0xD013] = "Offline", [0xD014] = "Failed",
    };

    public const int IscsiBusType = 9;

    public static string? BusType(int? value) => Lookup(BusTypes, value);

    public static string? HealthStatus(int? value) => Lookup(HealthStatuses, value);

    public static string? OperationalStatus(int[]? values)
    {
        if (values == null || values.Length == 0)
        {
            return null;
        }

        return string.Join(", ", values.Select(v => Lookup(OperationalStatuses, v)));
    }

    private static string? Lookup(Dictionary<int, string> map, int? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        return map.TryGetValue(value.Value, out var name) ? name : value.Value.ToString();
    }
}
