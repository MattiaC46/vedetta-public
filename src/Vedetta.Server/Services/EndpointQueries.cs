using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vedetta.Contracts.Snapshots;
using Vedetta.Server.Agents;
using Vedetta.Server.Alerts;
using Vedetta.Server.Data;

namespace Vedetta.Server.Services;

/// <summary>Riga dell'elenco endpoint e della Panoramica.</summary>
public sealed class EndpointRow
{
    public required Agent Agent { get; init; }

    public string? GroupName { get; init; }

    /// <summary>Heartbeat ricevuto entro la soglia di agent.offline.</summary>
    public bool IsOnline { get; init; }

    public VolumeInfo? FullestVolume { get; init; }

    /// <summary>IPv4 dallo snapshot system (vuoto con agent della fase 1 o senza inventario).</summary>
    public List<string> IpAddresses { get; init; } = new();

    public double FullestPercent { get; init; }

    public int OpenAlerts { get; init; }

    public string? WorstSeverity { get; init; }

    /// <summary>Stesso MachineGuid di un altro endpoint: probabile VM clonata senza sysprep.</summary>
    public bool IsDuplicate { get; init; }

    /// <summary>Versione dell'agent più vecchia della più recente in uso.</summary>
    public bool IsOutdated { get; init; }

    public string StatusLabel => Agent.Status switch
    {
        AgentStatus.Pending => "In attesa",
        AgentStatus.Disabled => "Disattivato",
        _ => IsOnline ? "Online" : "Offline",
    };

    public string StatusClass => Agent.Status switch
    {
        AgentStatus.Pending => "tag-wait",
        AgentStatus.Disabled => "tag-plain",
        _ => IsOnline ? "tag-ok" : "tag-alert",
    };
}

/// <summary>Volume con l'endpoint a cui appartiene (Panoramica: volumi più pieni).</summary>
public sealed record EndpointVolume(Agent Agent, VolumeInfo Volume, double Percent);

/// <summary>Letture per le pagine della dashboard. Con al massimo qualche decina di endpoint si calcola tutto in memoria.</summary>
public sealed class EndpointQueries(VedettaDbContext db, MonitoringSettings settings)
{
    public async Task<(List<EndpointRow> Rows, List<EndpointVolume> Volumes)> LoadAsync(CancellationToken cancellationToken = default)
    {
        var thresholds = await settings.GetThresholdsAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var agents = await db.Agents.AsNoTracking().Include(a => a.Group).ToListAsync(cancellationToken);
        var volumeRows = await db.LatestSnapshots.AsNoTracking()
            .Where(s => s.Type == SnapshotTypes.Volumes && s.Data != null)
            .Select(s => new { s.AgentId, s.Data })
            .ToListAsync(cancellationToken);
        var systemRows = await db.LatestSnapshots.AsNoTracking()
            .Where(s => s.Type == SnapshotTypes.System && s.Data != null)
            .Select(s => new { s.AgentId, s.Data })
            .ToListAsync(cancellationToken);
        var alertCounts = await db.Alerts.AsNoTracking()
            .Where(a => a.ResolvedAt == null && a.AgentId != null)
            .Select(a => new { a.AgentId, a.Severity })
            .ToListAsync(cancellationToken);

        var volumesByAgent = new Dictionary<Guid, List<VolumeInfo>>();
        foreach (var row in volumeRows)
        {
            var snapshot = ParseVolumes(row.Data);
            if (snapshot is not null)
            {
                volumesByAgent[row.AgentId] = snapshot.Volumes;
            }
        }

        var ipsByAgent = systemRows.ToDictionary(r => r.AgentId, r => NetworkDisplay.Ipv4Addresses(ParseSystem(r.Data)));

        var duplicates = agents
            .Where(a => !string.IsNullOrEmpty(a.MachineGuid))
            .GroupBy(a => a.MachineGuid!, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .SelectMany(g => g.Select(a => a.Id))
            .ToHashSet();
        var newest = agents.Select(a => ParseVersion(a.AgentVersion)).Where(v => v is not null).Max();

        var rows = new List<EndpointRow>();
        var allVolumes = new List<EndpointVolume>();
        foreach (var agent in agents.OrderBy(a => a.Hostname, StringComparer.OrdinalIgnoreCase))
        {
            var volumes = volumesByAgent.GetValueOrDefault(agent.Id) ?? new List<VolumeInfo>();
            var fullest = volumes
                .Where(v => v.TotalBytes > 0)
                .Select(v => (Volume: v, Percent: DisplayFormat.UsedPercent(v.TotalBytes, v.FreeBytes)))
                .OrderByDescending(x => x.Percent)
                .FirstOrDefault();
            if (agent.Status == AgentStatus.Active)
            {
                allVolumes.AddRange(volumes.Where(v => v.TotalBytes > 0)
                    .Select(v => new EndpointVolume(agent, v, DisplayFormat.UsedPercent(v.TotalBytes, v.FreeBytes))));
            }

            var agentAlerts = alertCounts.Where(a => a.AgentId == agent.Id).ToList();
            var version = ParseVersion(agent.AgentVersion);
            rows.Add(new EndpointRow
            {
                Agent = agent,
                GroupName = agent.Group?.Name,
                IsOnline = agent.LastSeenAt is DateTime seen && now - seen < TimeSpan.FromMinutes(thresholds.OfflineMinutes),
                FullestVolume = fullest.Volume,
                FullestPercent = fullest.Volume is null ? 0 : fullest.Percent,
                IpAddresses = ipsByAgent.GetValueOrDefault(agent.Id) ?? new List<string>(),
                OpenAlerts = agentAlerts.Count,
                WorstSeverity = agentAlerts.OrderBy(a => AlertSeverity.Rank(a.Severity)).Select(a => a.Severity).FirstOrDefault(),
                IsDuplicate = duplicates.Contains(agent.Id),
                IsOutdated = version is not null && newest is not null && version < newest,
            });
        }

        return (rows, allVolumes.OrderByDescending(v => v.Percent).ToList());
    }

    public static VolumesSnapshot? ParseVolumes(string? json) => Parse<VolumesSnapshot>(json);

    public static SystemSnapshot? ParseSystem(string? json) => Parse<SystemSnapshot>(json);

    public static List<string> ParseErrors(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new List<string>();
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, SnapshotIngestService.Json) ?? new List<string>();
        }
        catch (JsonException)
        {
            return new List<string>();
        }
    }

    public static Version? ParseVersion(string? value) =>
        Version.TryParse(value, out var version) ? version : null;

    private static T? Parse<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, SnapshotIngestService.Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
