using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Core.Collectors;

/// <summary>Scheda letta da Win32_NetworkAdapterConfiguration (IPEnabled = true), con il nome da Win32_NetworkAdapter.</summary>
public sealed class RawNetworkAdapter
{
    /// <summary>NetConnectionID di Win32_NetworkAdapter con lo stesso Index.</summary>
    public string? ConnectionName { get; set; }

    public string? Description { get; set; }

    public string? MacAddress { get; set; }

    public bool DhcpEnabled { get; set; }

    public string[] IpAddresses { get; set; } = new string[0];

    /// <summary>Parallelo a IpAddresses: maschera per IPv4 (255.255.255.0), lunghezza del prefisso per IPv6 ("64").</summary>
    public string[] IpSubnets { get; set; } = new string[0];

    public string[] Gateways { get; set; } = new string[0];

    public string[] DnsServers { get; set; } = new string[0];
}

/// <summary>Schede di rete del collettore system (docs/02-agent.md, D-18).</summary>
public static class NetworkBuilder
{
    public static List<NetworkAdapterInfo> BuildAdapters(IEnumerable<RawNetworkAdapter> adapters)
    {
        var result = new List<NetworkAdapterInfo>();
        foreach (var raw in adapters)
        {
            var addresses = new List<IpAddressInfo>();
            var ips = raw.IpAddresses ?? new string[0];
            var subnets = raw.IpSubnets ?? new string[0];
            for (var i = 0; i < ips.Length; i++)
            {
                if (!IPAddress.TryParse(ips[i]?.Trim() ?? string.Empty, out var ip) || IsExcluded(ip))
                {
                    continue;
                }

                addresses.Add(new IpAddressInfo
                {
                    Address = ip.ToString(),
                    PrefixLength = i < subnets.Length ? PrefixLength(subnets[i], ip.AddressFamily) : null,
                });
            }

            var name = Clean(raw.ConnectionName) ?? Clean(raw.Description);
            if (name == null && addresses.Count == 0)
            {
                continue;
            }

            result.Add(new NetworkAdapterInfo
            {
                Name = name ?? string.Empty,
                Description = Clean(raw.Description),
                MacAddress = NormalizeMac(raw.MacAddress),
                DhcpEnabled = raw.DhcpEnabled,
                // IPv4 prima di IPv6, come ipconfig.
                Addresses = addresses.OrderBy(a => a.Address.Contains(':') ? 1 : 0).ToList(),
                Gateways = CleanList(raw.Gateways),
                DnsServers = CleanList(raw.DnsServers),
            });
        }

        return result.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Loopback e link-local IPv6 (fe80::/10) non servono a raggiungere la macchina; APIPA resta perché segnala un DHCP muto.</summary>
    public static bool IsExcluded(IPAddress ip) =>
        IPAddress.IsLoopback(ip) || (ip.AddressFamily == AddressFamily.InterNetworkV6 && ip.IsIPv6LinkLocal);

    /// <summary>Maschera IPv4 (255.255.255.0 → 24) o lunghezza già numerica (IPv6); null se non valida.</summary>
    public static int? PrefixLength(string? subnet, AddressFamily family)
    {
        var text = subnet?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var max = family == AddressFamily.InterNetworkV6 ? 128 : 32;
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var length))
        {
            return length <= max ? length : (int?)null;
        }

        if (family != AddressFamily.InterNetwork || !IPAddress.TryParse(text, out var mask) || mask.AddressFamily != AddressFamily.InterNetwork)
        {
            return null;
        }

        var bytes = mask.GetAddressBytes();
        var bits = ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
        var count = 0;
        while (count < 32 && (bits & (0x80000000u >> count)) != 0)
        {
            count++;
        }

        // Maschera non contigua (es. 255.0.255.0): non è un prefisso.
        var expected = count == 0 ? 0u : 0xFFFFFFFFu << (32 - count);
        return bits == expected ? count : (int?)null;
    }

    /// <summary>MAC nel formato 00:50:56:AA:BB:CC (WMI usa già i due punti, altre fonti i trattini).</summary>
    public static string? NormalizeMac(string? mac)
    {
        var hex = new string((mac ?? string.Empty).Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (hex.Length != 12)
        {
            return Clean(mac);
        }

        return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    private static List<string> CleanList(string[]? values) =>
        (values ?? new string[0]).Select(Clean).Where(v => v != null).Select(v => v!).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private static string? Clean(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
