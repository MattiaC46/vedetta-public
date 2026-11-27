using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Vedetta.Agent.Core;
using Vedetta.Agent.Core.Collectors;
using Vedetta.Agent.Platform;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Collectors;

/// <summary>Collettore system: inventario della macchina (docs/02-agent.md).</summary>
internal sealed class SystemCollector : ICollector
{
    public string Type => SnapshotTypes.System;

    public int SchemaVersion => SystemSnapshot.CurrentSchemaVersion;

    public bool IsApplicable() => true;

    public object Collect(CollectorContext context, CancellationToken cancellationToken)
    {
        var snapshot = new SystemSnapshot
        {
            Hostname = Environment.MachineName,
            AgentVersion = AgentInfo.Version,
        };

        Try(context, "Win32_ComputerSystem", () =>
        {
            var cs = Wmi.First(Wmi.Cimv2, "SELECT Manufacturer, Model, Domain, DomainRole, PartOfDomain, TotalPhysicalMemory FROM Win32_ComputerSystem");
            if (cs == null)
            {
                return;
            }

            snapshot.Manufacturer = cs.GetString("Manufacturer");
            snapshot.Model = cs.GetString("Model");
            snapshot.Domain = cs.GetBool("PartOfDomain") == true ? cs.GetString("Domain") : null;
            snapshot.DomainRole = cs.GetInt32("DomainRole");
            snapshot.TotalMemoryBytes = cs.GetInt64("TotalPhysicalMemory");
        });
        cancellationToken.ThrowIfCancellationRequested();

        Try(context, "Win32_BIOS", () =>
        {
            snapshot.SerialNumber = Wmi.First(Wmi.Cimv2, "SELECT SerialNumber FROM Win32_BIOS")?.GetString("SerialNumber");
        });

        Try(context, "Win32_OperatingSystem", () =>
        {
            var os = Wmi.First(Wmi.Cimv2, "SELECT Caption, Version, BuildNumber, InstallDate, LastBootUpTime FROM Win32_OperatingSystem");
            if (os == null)
            {
                return;
            }

            snapshot.OsCaption = os.GetString("Caption");
            snapshot.OsVersion = os.GetString("Version");
            snapshot.OsBuild = WindowsHostIdentity.FullBuild(os.GetString("BuildNumber"));
            snapshot.InstallDateUtc = os.GetDateTimeUtc("InstallDate");
            snapshot.LastBootUtc = os.GetDateTimeUtc("LastBootUpTime");
        });
        cancellationToken.ThrowIfCancellationRequested();

        Try(context, "Win32_Processor", () =>
        {
            var cpus = Wmi.Query(Wmi.Cimv2, "SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
            if (cpus.Count == 0)
            {
                return;
            }

            snapshot.CpuModel = cpus[0].GetString("Name");
            snapshot.CpuSockets = cpus.Count;
            snapshot.CpuCores = cpus.Sum(c => c.GetInt32("NumberOfCores") ?? 0);
            snapshot.CpuThreads = cpus.Sum(c => c.GetInt32("NumberOfLogicalProcessors") ?? 0);
        });

        // Ruoli: domain controller, Hyper-V, file server (condivisioni disco non nascoste), iSCSI Target.
        if (snapshot.DomainRole >= 4)
        {
            snapshot.Roles.Add(SystemRoles.DomainController);
        }

        if (WindowsServices.Exists("vmms"))
        {
            snapshot.Roles.Add(SystemRoles.HyperV);
        }

        if (WindowsServices.Exists("WinTarget"))
        {
            snapshot.Roles.Add(SystemRoles.IscsiTarget);
        }

        cancellationToken.ThrowIfCancellationRequested();
        Try(context, "Win32_Share", () =>
        {
            var shares = Wmi.Query(Wmi.Cimv2, "SELECT Name, Path, Description, Type FROM Win32_Share");
            if (shares.Any(s => s.GetInt64("Type") == 0 && !(s.GetString("Name") ?? "$").EndsWith("$", StringComparison.Ordinal)))
            {
                snapshot.Roles.Add(SystemRoles.FileServer);
            }

            snapshot.Shares = ShareListBuilder.BuildShares(shares.Select(s => new RawShare
            {
                Name = s.GetString("Name"),
                Path = s.GetString("Path"),
                Description = s.GetString("Description"),
                Type = s.GetInt64("Type") ?? -1,
            }));
        });

        cancellationToken.ThrowIfCancellationRequested();
        Try(context, "Win32_NetworkAdapterConfiguration", () =>
        {
            snapshot.NetworkAdapters = NetworkBuilder.BuildAdapters(ReadNetworkAdapters());
        });

        return snapshot;
    }

    private static List<RawNetworkAdapter> ReadNetworkAdapters()
    {
        // Il nome della connessione ("Ethernet0") sta in Win32_NetworkAdapter, collegata tramite Index.
        var names = new Dictionary<long, string>();
        foreach (var adapter in Wmi.Query(Wmi.Cimv2, "SELECT Index, NetConnectionID FROM Win32_NetworkAdapter"))
        {
            var index = adapter.GetInt64("Index");
            var name = adapter.GetString("NetConnectionID");
            if (index.HasValue && name != null)
            {
                names[index.Value] = name;
            }
        }

        return Wmi.Query(
                Wmi.Cimv2,
                "SELECT Index, Description, MACAddress, DHCPEnabled, IPAddress, IPSubnet, DefaultIPGateway, DNSServerSearchOrder " +
                "FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE")
            .Select(c => new RawNetworkAdapter
            {
                ConnectionName = c.GetInt64("Index") is long index && names.TryGetValue(index, out var name) ? name : null,
                Description = c.GetString("Description"),
                MacAddress = c.GetString("MACAddress"),
                DhcpEnabled = c.GetBool("DHCPEnabled") == true,
                IpAddresses = c.GetStringArray("IPAddress"),
                IpSubnets = c.GetStringArray("IPSubnet"),
                Gateways = c.GetStringArray("DefaultIPGateway"),
                DnsServers = c.GetStringArray("DNSServerSearchOrder"),
            })
            .ToList();
    }

    private static void Try(CollectorContext context, string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            context.AddError(what + ": " + ex.Message);
        }
    }
}
