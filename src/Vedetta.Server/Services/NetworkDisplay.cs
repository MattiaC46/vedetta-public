using Vedetta.Contracts.Snapshots;

namespace Vedetta.Server.Services;

/// <summary>Indirizzi IP e percorsi delle condivisioni per la dashboard (fase 3, D-18).</summary>
public static class NetworkDisplay
{
    /// <summary>Lo snapshot system contiene schede di rete e condivisioni solo dalla versione 2.</summary>
    public const int NetworkSchemaVersion = 2;

    /// <summary>IPv4 di tutte le schede, nell'ordine ricevuto (APIPA compresi: segnalano un problema di DHCP).</summary>
    public static List<string> Ipv4Addresses(SystemSnapshot? snapshot) =>
        snapshot is null
            ? new List<string>()
            : snapshot.NetworkAdapters.SelectMany(a => a.Addresses).Select(a => a.Address).Where(IsIpv4).Distinct().ToList();

    /// <summary>Primo IPv4 della scheda con gateway predefinito, altrimenti il primo IPv4; APIPA esclusi.</summary>
    public static string? PrimaryIpv4(SystemSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return null;
        }

        static IEnumerable<string> Usable(NetworkAdapterInfo adapter) =>
            adapter.Addresses.Select(a => a.Address).Where(a => IsIpv4(a) && !a.StartsWith("169.254.", StringComparison.Ordinal));

        return snapshot.NetworkAdapters.Where(a => a.Gateways.Count > 0).SelectMany(Usable).FirstOrDefault()
            ?? snapshot.NetworkAdapters.SelectMany(Usable).FirstOrDefault();
    }

    /// <summary>192.168.1.20/24 (senza prefisso se sconosciuto).</summary>
    public static string Address(IpAddressInfo address) =>
        address.PrefixLength is int prefix ? $"{address.Address}/{prefix}" : address.Address;

    public static string UncPath(string host, string shareName) => $@"\\{host}\{shareName}";

    public static string ShareTypeLabel(string type) => type switch
    {
        ShareTypes.Disk => "Cartella",
        ShareTypes.Printer => "Stampante",
        _ => type,
    };

    private static bool IsIpv4(string address) => !address.Contains(':');
}
