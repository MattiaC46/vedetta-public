using Vedetta.Contracts.Snapshots;
using Vedetta.Server.Services;

namespace Vedetta.Server.Alerts;

/// <summary>Calcolo delle condizioni di avviso, senza database (testato in Vedetta.Server.Tests).</summary>
public static class AlertEvaluator
{
    /// <summary>volume.warning (≥ 80%) e volume.critical (≥ 90%): per ogni volume al massimo una delle due.</summary>
    public static List<AlertCondition> EvaluateVolumes(VolumesSnapshot snapshot, AlertThresholds thresholds)
    {
        var result = new List<AlertCondition>();
        foreach (var volume in snapshot.Volumes.Where(v => v.TotalBytes > 0 && !string.IsNullOrEmpty(v.Key)))
        {
            var percent = DisplayFormat.UsedPercent(volume.TotalBytes, volume.FreeBytes);
            string rule, severity;
            if (percent >= thresholds.VolumeCriticalPercent)
            {
                (rule, severity) = (AlertRules.VolumeCritical, AlertSeverity.Critical);
            }
            else if (percent >= thresholds.VolumeWarningPercent)
            {
                (rule, severity) = (AlertRules.VolumeWarning, AlertSeverity.Warning);
            }
            else
            {
                continue;
            }

            var name = volume.Name + (string.IsNullOrEmpty(volume.Label) ? string.Empty : $" ({volume.Label})");
            result.Add(new AlertCondition(
                rule,
                severity,
                volume.Key,
                $"Volume {name} al {DisplayFormat.Percent(percent)} - liberi {DisplayFormat.Bytes(volume.FreeBytes)} su {DisplayFormat.Bytes(volume.TotalBytes)}",
                new { volume = volume.Name, label = volume.Label, totalBytes = volume.TotalBytes, freeBytes = volume.FreeBytes, percent }));
        }

        return result;
    }

    /// <summary>
    /// iscsi.disconnected: target "noto" (destinazione preferita, oppure connesso nello snapshot precedente,
    /// oppure con l'avviso già aperto) che ora non è connesso. Se il servizio iSCSI Initiator è fermo, valgono
    /// come non connessi anche i target noti che non compaiono più.
    /// </summary>
    public static List<AlertCondition> EvaluateIscsi(VolumesSnapshot current, VolumesSnapshot? previous, IReadOnlyCollection<string> openSubjects)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        var iscsi = current.Iscsi ?? new IscsiInfo();
        var connected = new HashSet<string>(ConnectedTargets(iscsi), comparer);
        var previouslyConnected = new HashSet<string>(previous?.Iscsi is null ? Enumerable.Empty<string>() : ConnectedTargets(previous.Iscsi), comparer);
        var persistent = new HashSet<string>(iscsi.Sessions.Where(s => s.IsPersistent).Select(s => s.TargetNodeAddress), comparer);
        var open = new HashSet<string>(openSubjects, comparer);

        var candidates = new HashSet<string>(
            iscsi.Sessions.Select(s => s.TargetNodeAddress).Concat(iscsi.Targets.Select(t => t.NodeAddress)),
            comparer);
        if (!iscsi.InitiatorRunning)
        {
            candidates.UnionWith(previouslyConnected);
            candidates.UnionWith(open);
        }

        var result = new List<AlertCondition>();
        foreach (var target in candidates.Where(t => !string.IsNullOrEmpty(t)).OrderBy(t => t, comparer))
        {
            if (connected.Contains(target))
            {
                continue;
            }

            if (!persistent.Contains(target) && !previouslyConnected.Contains(target) && !open.Contains(target))
            {
                continue;
            }

            var reason = iscsi.InitiatorRunning ? "sessione non connessa" : "servizio iSCSI Initiator (MSiSCSI) non avviato";
            result.Add(new AlertCondition(
                AlertRules.IscsiDisconnected,
                AlertSeverity.Critical,
                target,
                $"Target iSCSI non connesso: {target}",
                new { target, reason }));
        }

        return result;
    }

    /// <summary>agent.offline dopo 15 minuti senza heartbeat, agent.offline.long dopo 24 ore (una sola delle due).</summary>
    public static List<AlertCondition> EvaluateOffline(DateTime? lastSeenUtc, DateTime enrolledAtUtc, DateTime nowUtc, AlertThresholds thresholds, Func<DateTime, string> formatTime)
    {
        var reference = lastSeenUtc ?? enrolledAtUtc;
        var silence = nowUtc - reference;
        if (silence >= TimeSpan.FromHours(thresholds.OfflineLongHours))
        {
            return new List<AlertCondition>
            {
                new(AlertRules.AgentOfflineLong, AlertSeverity.Critical, string.Empty,
                    $"Nessun contatto dall'agent dal {formatTime(reference)}", new { lastSeenUtc = reference }),
            };
        }

        if (silence >= TimeSpan.FromMinutes(thresholds.OfflineMinutes))
        {
            return new List<AlertCondition>
            {
                new(AlertRules.AgentOffline, AlertSeverity.Warning, string.Empty,
                    $"Nessun contatto dall'agent dal {formatTime(reference)}", new { lastSeenUtc = reference }),
            };
        }

        return new List<AlertCondition>();
    }

    private static IEnumerable<string> ConnectedTargets(IscsiInfo iscsi) =>
        iscsi.Sessions.Where(s => s.IsConnected).Select(s => s.TargetNodeAddress)
            .Concat(iscsi.Targets.Where(t => t.IsConnected).Select(t => t.NodeAddress));
}
