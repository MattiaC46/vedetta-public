using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Vedetta.Contracts.Snapshots;
using Vedetta.Server.Alerts;
using Vedetta.Server.Data;
using Vedetta.Server.Services;

namespace Vedetta.Server.Agents;

/// <summary>
/// Elaborazione degli snapshot in ingresso (docs/03-server.md): validazione, snapshot_latest, volume_metrics,
/// valutazione degli avvisi dei volumi. In fase 1 i tipi gestiti sono system e volumes.
/// </summary>
public sealed class SnapshotIngestService(
    VedettaDbContext db,
    MonitoringSettings settings,
    AlertService alerts,
    ILogger<SnapshotIngestService> logger)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Volumi registrati in volume_metrics per ogni snapshot (docs/04-api.md).</summary>
    public const int MaxVolumesPerSnapshot = 256;

    /// <summary>Versioni di schema accettate per tipo (il server accetta almeno la versione precedente).</summary>
    public static readonly IReadOnlyDictionary<string, int[]> SupportedVersions = new Dictionary<string, int[]>
    {
        // system: la versione 1 (agent della fase 1) non ha schede di rete né condivisioni.
        [SnapshotTypes.System] = new[] { 1, SystemSnapshot.CurrentSchemaVersion },
        [SnapshotTypes.Volumes] = new[] { VolumesSnapshot.CurrentSchemaVersion },
    };

    /// <returns>null se accettato, altrimenti il motivo del rifiuto.</returns>
    public async Task<string?> IngestAsync(Agent agent, SnapshotEnvelope envelope, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        var type = envelope.Type ?? string.Empty;
        if (!SupportedVersions.TryGetValue(type, out var versions))
        {
            return $"Tipo di snapshot non gestito: '{type}'.";
        }

        if (!versions.Contains(envelope.SchemaVersion))
        {
            return $"Versione {envelope.SchemaVersion} dello snapshot '{type}' non gestita.";
        }

        var collectedAt = NormalizeTime(envelope.CollectedAtUtc, nowUtc);
        var errors = (envelope.Errors ?? new List<string>()).Take(50).Select(e => e.Length > 1000 ? e[..1000] : e).ToList();

        object? data;
        try
        {
            data = type switch
            {
                SnapshotTypes.System => Parse<SystemSnapshot>(envelope.Data),
                SnapshotTypes.Volumes => Parse<VolumesSnapshot>(envelope.Data),
                _ => null,
            };
        }
        catch (JsonException ex)
        {
            return "Dati dello snapshot non validi: " + ex.Message;
        }

        var row = await db.LatestSnapshots.FindAsync(new object[] { agent.Id, type }, cancellationToken);
        VolumesSnapshot? previousVolumes = null;
        if (row is null)
        {
            row = new SnapshotLatest { AgentId = agent.Id, Type = type };
            db.LatestSnapshots.Add(row);
        }
        else if (type == SnapshotTypes.Volumes && data is not null && row.Data is not null)
        {
            previousVolumes = TryParse<VolumesSnapshot>(row.Data);
        }

        row.SchemaVersion = envelope.SchemaVersion;
        row.CollectedAt = collectedAt;
        row.ReceivedAt = nowUtc;
        row.Errors = JsonSerializer.Serialize(errors, Json);
        if (data is not null)
        {
            // Raccolta fallita (data null): restano i dati precedenti, si aggiornano solo gli errori.
            row.Data = JsonSerializer.Serialize(data, data.GetType(), Json);
        }

        switch (data)
        {
            case SystemSnapshot system:
                ApplySystem(agent, system);
                break;
            case VolumesSnapshot volumes:
                // Tetto alle righe per snapshot: un agent non deve poter riempire volume_metrics con un solo invio.
                foreach (var volume in volumes.Volumes.Where(v => !string.IsNullOrEmpty(v.Key) && v.TotalBytes > 0).Take(MaxVolumesPerSnapshot))
                {
                    db.VolumeMetrics.Add(new VolumeMetric
                    {
                        AgentId = agent.Id,
                        VolumeKey = volume.Key.Length > 255 ? volume.Key[..255] : volume.Key,
                        Ts = collectedAt,
                        TotalBytes = volume.TotalBytes,
                        FreeBytes = Math.Clamp(volume.FreeBytes, 0, volume.TotalBytes),
                    });
                }

                break;
        }

        await db.SaveChangesAsync(cancellationToken);

        if (data is VolumesSnapshot current)
        {
            await EvaluateVolumeAlertsAsync(agent, current, previousVolumes, nowUtc, cancellationToken);
        }

        return null;
    }

    private async Task EvaluateVolumeAlertsAsync(Agent agent, VolumesSnapshot current, VolumesSnapshot? previous, DateTime nowUtc, CancellationToken cancellationToken)
    {
        try
        {
            var thresholds = await settings.GetThresholdsAsync(cancellationToken);
            var openIscsi = await db.Alerts
                .Where(a => a.AgentId == agent.Id && a.ResolvedAt == null && a.RuleKey == AlertRules.IscsiDisconnected)
                .Select(a => a.SubjectKey)
                .ToListAsync(cancellationToken);

            var conditions = AlertEvaluator.EvaluateVolumes(current, thresholds);
            conditions.AddRange(AlertEvaluator.EvaluateIscsi(current, previous, openIscsi));
            await alerts.ApplyAsync(agent, AlertRules.VolumesScope, conditions, nowUtc, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // I dati sono già salvati: un errore negli avvisi non deve far rimandare lo snapshot all'agent.
            logger.LogError(ex, "Valutazione degli avvisi dei volumi di {Hostname} non riuscita", agent.Hostname);
        }
    }

    private static void ApplySystem(Agent agent, SystemSnapshot system)
    {
        if (!string.IsNullOrWhiteSpace(system.OsCaption))
        {
            agent.OsCaption = Truncate(system.OsCaption, 255);
        }

        if (!string.IsNullOrWhiteSpace(system.OsBuild))
        {
            agent.OsBuild = Truncate(system.OsBuild, 64);
        }

        if (!string.IsNullOrWhiteSpace(system.Domain))
        {
            agent.Domain = Truncate(system.Domain, 255);
        }

        if (!string.IsNullOrWhiteSpace(system.Hostname))
        {
            agent.Hostname = Truncate(system.Hostname, 255);
        }
    }

    private static T? Parse<T>(object? data) where T : class
    {
        if (data is JsonElement element && element.ValueKind == JsonValueKind.Object)
        {
            return element.Deserialize<T>(Json);
        }

        return null;
    }

    private static T? TryParse<T>(string json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Data di raccolta in UTC; se manca o è nel futuro (orologio dell'endpoint sbagliato) vale l'ora di arrivo.</summary>
    public static DateTime NormalizeTime(DateTime value, DateTime nowUtc)
    {
        if (value == default)
        {
            return nowUtc;
        }

        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
        };

        return utc > nowUtc.AddMinutes(10) ? nowUtc : utc;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
