using Vedetta.Contracts.Snapshots;
using Vedetta.Server.Alerts;

namespace Vedetta.Server.Tests;

public class AlertEvaluatorTests
{
    private static readonly AlertThresholds Defaults = new();
    private const long Gb = 1024L * 1024 * 1024;

    private static VolumeInfo Volume(string name, long totalGb, long freeGb, string? label = null) => new()
    {
        Key = @"\\?\Volume{" + name.TrimEnd(':', '\\') + "}\\",
        Name = name,
        Label = label,
        TotalBytes = totalGb * Gb,
        FreeBytes = freeGb * Gb,
    };

    [Fact]
    public void Volumes_over_thresholds_raise_one_condition_each()
    {
        var snapshot = new VolumesSnapshot
        {
            Volumes =
            {
                Volume(@"C:\", 100, 50),
                Volume(@"D:\", 500, 90, "Dati"),
                Volume(@"E:\", 1000, 50),
                Volume(@"F:\", 0, 0),
            },
        };

        var conditions = AlertEvaluator.EvaluateVolumes(snapshot, Defaults);

        Assert.Equal(2, conditions.Count);
        var d = Assert.Single(conditions, c => c.RuleKey == AlertRules.VolumeWarning);
        Assert.Equal(AlertSeverity.Warning, d.Severity);
        Assert.Equal(@"\\?\Volume{D}\", d.SubjectKey);
        Assert.Contains(@"D:\ (Dati)", d.Title);
        Assert.Contains("82%", d.Title);
        var e = Assert.Single(conditions, c => c.RuleKey == AlertRules.VolumeCritical);
        Assert.Equal(AlertSeverity.Critical, e.Severity);
        Assert.Contains("95%", e.Title);
    }

    [Fact]
    public void Volume_thresholds_are_configurable()
    {
        var snapshot = new VolumesSnapshot { Volumes = { Volume(@"G:\", 100, 4) } };
        var backupVolume = new AlertThresholds { VolumeWarningPercent = 97, VolumeCriticalPercent = 99 };

        Assert.Empty(AlertEvaluator.EvaluateVolumes(snapshot, backupVolume));
        Assert.Equal(AlertRules.VolumeCritical, Assert.Single(AlertEvaluator.EvaluateVolumes(snapshot, Defaults)).RuleKey);
    }

    [Fact]
    public void Offline_rules_are_exclusive()
    {
        var now = new DateTime(2026, 10, 26, 12, 0, 0, DateTimeKind.Utc);
        string Format(DateTime t) => t.ToString("HH:mm");

        Assert.Empty(AlertEvaluator.EvaluateOffline(now.AddMinutes(-14), now.AddDays(-10), now, Defaults, Format));

        var offline = Assert.Single(AlertEvaluator.EvaluateOffline(now.AddMinutes(-20), now.AddDays(-10), now, Defaults, Format));
        Assert.Equal(AlertRules.AgentOffline, offline.RuleKey);
        Assert.Contains("11:40", offline.Title);

        var longOffline = Assert.Single(AlertEvaluator.EvaluateOffline(now.AddHours(-25), now.AddDays(-10), now, Defaults, Format));
        Assert.Equal(AlertRules.AgentOfflineLong, longOffline.RuleKey);
        Assert.Equal(AlertSeverity.Critical, longOffline.Severity);

        // Mai visto: si conta dalla registrazione.
        Assert.Single(AlertEvaluator.EvaluateOffline(null, now.AddMinutes(-30), now, Defaults, Format));
    }

    [Fact]
    public void Persistent_iscsi_session_not_connected_raises_alert()
    {
        var current = new VolumesSnapshot
        {
            Iscsi = new IscsiInfo
            {
                InitiatorRunning = true,
                Sessions = { new IscsiSession { TargetNodeAddress = "iqn.nas:lun1", IsConnected = false, IsPersistent = true } },
                Targets = { new IscsiTarget { NodeAddress = "iqn.nas:altro", IsConnected = false } },
            },
        };

        var condition = Assert.Single(AlertEvaluator.EvaluateIscsi(current, null, Array.Empty<string>()));

        Assert.Equal(AlertRules.IscsiDisconnected, condition.RuleKey);
        Assert.Equal("iqn.nas:lun1", condition.SubjectKey);
    }

    [Fact]
    public void Target_connected_before_and_now_disconnected_raises_alert_until_it_reconnects()
    {
        var before = new VolumesSnapshot
        {
            Iscsi = new IscsiInfo { InitiatorRunning = true, Targets = { new IscsiTarget { NodeAddress = "iqn.nas:lun2", IsConnected = true } } },
        };
        var now = new VolumesSnapshot
        {
            Iscsi = new IscsiInfo { InitiatorRunning = true, Targets = { new IscsiTarget { NodeAddress = "iqn.nas:lun2", IsConnected = false } } },
        };

        Assert.Single(AlertEvaluator.EvaluateIscsi(now, before, Array.Empty<string>()));
        // Snapshot successivo: il precedente è già "non connesso", ma l'avviso aperto lo tiene noto.
        Assert.Single(AlertEvaluator.EvaluateIscsi(now, now, new[] { "iqn.nas:lun2" }));
        Assert.Empty(AlertEvaluator.EvaluateIscsi(before, now, new[] { "iqn.nas:lun2" }));
    }

    [Fact]
    public void Stopped_initiator_keeps_known_targets_disconnected()
    {
        var before = new VolumesSnapshot
        {
            Iscsi = new IscsiInfo { InitiatorRunning = true, Sessions = { new IscsiSession { TargetNodeAddress = "iqn.nas:lun3", IsConnected = true } } },
        };
        var stopped = new VolumesSnapshot { Iscsi = new IscsiInfo { InitiatorRunning = false } };

        var condition = Assert.Single(AlertEvaluator.EvaluateIscsi(stopped, before, Array.Empty<string>()));
        Assert.Equal("iqn.nas:lun3", condition.SubjectKey);
    }

    [Fact]
    public void Thresholds_are_normalized()
    {
        var normalized = new AlertThresholds { VolumeWarningPercent = 95, VolumeCriticalPercent = 50, OfflineMinutes = 0, OfflineLongHours = 0 }.Normalize();

        Assert.Equal(95, normalized.VolumeWarningPercent);
        Assert.Equal(95, normalized.VolumeCriticalPercent);
        Assert.Equal(3, normalized.OfflineMinutes);
        Assert.Equal(1, normalized.OfflineLongHours);
    }
}
