using System;
using System.Collections.Generic;
using System.Linq;
using Vedetta.Contracts.Snapshots;

namespace Vedetta.Agent.Core.Collectors;

/// <summary>Condivisione letta da Win32_Share.</summary>
public sealed class RawShare
{
    public string? Name { get; set; }

    public string? Path { get; set; }

    public string? Description { get; set; }

    /// <summary>Win32_Share.Type: 0 disco, 1 stampante, 2 dispositivo, 3 IPC; bit 0x80000000 = amministrativa.</summary>
    public long Type { get; set; }
}

/// <summary>Elenco delle condivisioni del collettore system, senza permessi (docs/02-agent.md, D-18).</summary>
public static class ShareListBuilder
{
    private const long AdminFlag = 0x80000000L;

    /// <summary>Condivisioni create da Windows anche senza flag amministrativo.</summary>
    private static readonly HashSet<string> SystemShares = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "IPC$", "ADMIN$", "print$",
    };

    public static List<ShareInfo> BuildShares(IEnumerable<RawShare> shares)
    {
        var result = new List<ShareInfo>();
        foreach (var raw in shares)
        {
            var name = raw.Name?.Trim();
            if (string.IsNullOrEmpty(name) || (raw.Type & AdminFlag) != 0 || SystemShares.Contains(name!))
            {
                continue;
            }

            string type;
            switch (raw.Type)
            {
                case 0:
                    type = ShareTypes.Disk;
                    break;
                case 1:
                    type = ShareTypes.Printer;
                    break;
                default:
                    continue;
            }

            result.Add(new ShareInfo
            {
                Name = name!,
                Path = Clean(raw.Path),
                Description = Clean(raw.Description),
                Type = type,
                Hidden = name!.EndsWith("$", StringComparison.Ordinal),
            });
        }

        return result.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string? Clean(string? value)
    {
        var text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
