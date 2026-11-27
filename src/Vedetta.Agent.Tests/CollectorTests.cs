using System.Net.Sockets;
using Vedetta.Agent.Core.Collectors;
using Vedetta.Agent.Core.Runtime;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Tests;

public class CollectorTests
{
    private static readonly RawDisk SystemDisk = new()
    {
        Number = 0, FriendlyName = "Samsung SSD", BusType = 17, HealthStatus = 0, Size = 500_000_000_000,
    };

    private static readonly RawDisk IscsiDisk = new()
    {
        Number = 2, FriendlyName = "MSFT Virtual HD", BusType = 9, HealthStatus = 0, Size = 2_000_000_000_000,
        OperationalStatus = new[] { 0xD010 }, SerialNumber = "ABC",
    };

    [Fact]
    public void Volumes_are_mapped_to_their_disks_like_the_legacy_script()
    {
        var volumes = new[]
        {
            new RawVolume { Name = @"D:\", Label = "Dati", FileSystem = "NTFS", DeviceId = @"\\?\Volume{bbbb}\", Capacity = 1000, FreeSpace = 100 },
            new RawVolume { Name = @"C:\", Label = "", FileSystem = "NTFS", DeviceId = @"\\?\Volume{aaaa}\", Capacity = 2000, FreeSpace = 1500 },
            new RawVolume { Name = @"\\?\Volume{cccc}\", FileSystem = "NTFS", DeviceId = @"\\?\Volume{cccc}\", Capacity = 500, FreeSpace = 100 },
            new RawVolume { Name = @"E:\", FileSystem = "NTFS", Capacity = 0 },
            new RawVolume { Name = @"C:\ClusterStorage\Volume1\", FileSystem = "CSVFS", Capacity = 5000, FreeSpace = 6000 },
        };
        var partitions = new[]
        {
            new RawPartition { DiskNumber = 0, AccessPaths = new[] { @"C:\", @"\\?\Volume{aaaa}\" } },
            new RawPartition { DiskNumber = 2, AccessPaths = new[] { @"\\?\Volume{bbbb}\" } },
        };

        var result = VolumeBuilder.BuildVolumes(volumes, new[] { SystemDisk, IscsiDisk }, partitions);

        Assert.Equal(new[] { @"C:\", @"C:\ClusterStorage\Volume1\", @"D:\" }, result.Select(v => v.Name));

        var c = result[0];
        Assert.Equal(@"\\?\Volume{aaaa}\", c.Key);
        Assert.Null(c.Label);
        Assert.Equal(0, c.DiskNumber);
        Assert.Equal("NVMe", c.BusType);
        Assert.Equal("Healthy", c.HealthStatus);

        var csv = result[1];
        Assert.True(csv.IsClusterShared);
        Assert.Equal("CSV", csv.BusType);
        Assert.Equal(5000, csv.FreeBytes);
        Assert.Equal(@"C:\ClusterStorage\Volume1\", csv.Key);

        var d = result[2];
        Assert.Equal("Dati", d.Label);
        Assert.Equal("iSCSI", d.BusType);
        Assert.Equal(2, d.DiskNumber);
    }

    [Fact]
    public void Iscsi_disks_list_their_mounted_volumes()
    {
        var partitions = new[]
        {
            new RawPartition { DiskNumber = 2, AccessPaths = new[] { @"F:\", @"\\?\Volume{bbbb}\" } },
            new RawPartition { DiskNumber = 0, AccessPaths = new[] { @"C:\" } },
        };

        var disk = Assert.Single(VolumeBuilder.BuildIscsiDisks(new[] { SystemDisk, IscsiDisk }, partitions));

        Assert.Equal(2, disk.Number);
        Assert.Equal("Online", disk.OperationalStatus);
        Assert.Equal(new[] { @"F:\" }, disk.Volumes);
    }

    [Theory]
    [InlineData(9, "iSCSI")]
    [InlineData(11, "SATA")]
    [InlineData(99, "99")]
    [InlineData(null, null)]
    public void Bus_types_use_the_powershell_names(int? value, string? expected)
    {
        Assert.Equal(expected, StorageNames.BusType(value));
    }

    [Fact]
    public void Schedule_runs_everything_after_reset_and_respects_intervals()
    {
        var schedule = new CollectorSchedule();
        var now = new DateTime(2026, 10, 26, 10, 0, 0, DateTimeKind.Utc);

        Assert.True(schedule.IsDue("volumes", now));
        schedule.MarkRun("volumes", now, 900);
        Assert.False(schedule.IsDue("volumes", now.AddMinutes(14)));
        Assert.True(schedule.IsDue("volumes", now.AddMinutes(15)));

        schedule.Shorten("volumes", now.AddMinutes(1), 60);
        Assert.True(schedule.IsDue("volumes", now.AddMinutes(2)));

        schedule.Reset();
        Assert.True(schedule.IsDue("volumes", now));
    }

    [Fact]
    public void Network_adapters_keep_useful_addresses_with_their_prefix()
    {
        var adapters = new[]
        {
            new RawNetworkAdapter
            {
                ConnectionName = "Ethernet0", Description = "vmxnet3 Ethernet Adapter", MacAddress = "00-50-56-aa-bb-cc",
                IpAddresses = new[] { "fe80::1234:5678:9abc:def0", "192.168.1.20", "fd00::20" },
                IpSubnets = new[] { "64", "255.255.255.0", "64" },
                Gateways = new[] { "192.168.1.1" }, DnsServers = new[] { "192.168.1.10", " ", "192.168.1.10" },
            },
            new RawNetworkAdapter
            {
                Description = "Intel(R) I350", DhcpEnabled = true,
                IpAddresses = new[] { "169.254.10.5", "127.0.0.1" }, IpSubnets = new[] { "255.255.0.0" },
            },
        };

        var result = NetworkBuilder.BuildAdapters(adapters);

        Assert.Equal(new[] { "Ethernet0", "Intel(R) I350" }, result.Select(a => a.Name));
        var lan = result[0];
        Assert.Equal("00:50:56:AA:BB:CC", lan.MacAddress);
        Assert.False(lan.DhcpEnabled);
        Assert.Equal(new[] { "192.168.1.20", "fd00::20" }, lan.Addresses.Select(a => a.Address));
        Assert.Equal(new int?[] { 24, 64 }, lan.Addresses.Select(a => a.PrefixLength));
        Assert.Equal(new[] { "192.168.1.1" }, lan.Gateways);
        Assert.Equal(new[] { "192.168.1.10" }, lan.DnsServers);

        // APIPA resta (DHCP che non risponde), il loopback no; il nome ripiega sulla descrizione.
        var apipa = result[1];
        Assert.True(apipa.DhcpEnabled);
        Assert.Equal("169.254.10.5", Assert.Single(apipa.Addresses).Address);
        Assert.Equal(16, apipa.Addresses[0].PrefixLength);
    }

    [Theory]
    [InlineData("255.255.255.0", AddressFamily.InterNetwork, 24)]
    [InlineData("255.255.255.255", AddressFamily.InterNetwork, 32)]
    [InlineData("0.0.0.0", AddressFamily.InterNetwork, 0)]
    [InlineData("255.255.252.0", AddressFamily.InterNetwork, 22)]
    [InlineData("255.0.255.0", AddressFamily.InterNetwork, null)]
    [InlineData("64", AddressFamily.InterNetworkV6, 64)]
    [InlineData("129", AddressFamily.InterNetworkV6, null)]
    [InlineData("", AddressFamily.InterNetwork, null)]
    public void Prefix_length_comes_from_mask_or_number(string subnet, AddressFamily family, int? expected)
    {
        Assert.Equal(expected, NetworkBuilder.PrefixLength(subnet, family));
    }

    [Fact]
    public void Share_list_skips_administrative_and_system_shares()
    {
        var shares = new[]
        {
            new RawShare { Name = "Dati", Path = @"D:\Dati", Description = "Cartelle condivise", Type = 0 },
            new RawShare { Name = "C$", Path = @"C:\", Description = "Condivisione predefinita", Type = 0x80000000L },
            new RawShare { Name = "ADMIN$", Path = @"C:\Windows", Type = 0x80000000L },
            new RawShare { Name = "IPC$", Type = 0x80000003L },
            new RawShare { Name = "print$", Path = @"C:\Windows\system32\spool\drivers", Type = 0 },
            new RawShare { Name = "Contabilita$", Path = @"E:\Contabilita", Description = " ", Type = 0 },
            new RawShare { Name = "HP-Ufficio", Path = "HP-Ufficio,LocalsplOnly", Type = 1 },
            new RawShare { Name = "COM1", Type = 2 },
        };

        var result = ShareListBuilder.BuildShares(shares);

        Assert.Equal(new[] { "Contabilita$", "Dati", "HP-Ufficio" }, result.Select(s => s.Name));
        Assert.True(result[0].Hidden);
        Assert.Null(result[0].Description);
        Assert.Equal(ShareTypes.Disk, result[1].Type);
        Assert.False(result[1].Hidden);
        Assert.Equal(@"D:\Dati", result[1].Path);
        Assert.Equal(ShareTypes.Printer, result[2].Type);
    }
}
