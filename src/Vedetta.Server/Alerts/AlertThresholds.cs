namespace Vedetta.Server.Alerts;

/// <summary>Soglie modificabili in dashboard (impostazione alerts.thresholds), predefinite come docs/07-avvisi.md.</summary>
public sealed class AlertThresholds
{
    public double VolumeWarningPercent { get; set; } = 80;

    public double VolumeCriticalPercent { get; set; } = 90;

    public int OfflineMinutes { get; set; } = 15;

    public int OfflineLongHours { get; set; } = 24;

    /// <summary>Valori sensati: critica ≥ avviso, intervalli positivi.</summary>
    public AlertThresholds Normalize()
    {
        var warning = Math.Clamp(VolumeWarningPercent, 1, 100);
        return new AlertThresholds
        {
            VolumeWarningPercent = warning,
            VolumeCriticalPercent = Math.Clamp(VolumeCriticalPercent, warning, 100),
            OfflineMinutes = Math.Clamp(OfflineMinutes, 3, 24 * 60),
            OfflineLongHours = Math.Clamp(OfflineLongHours, 1, 24 * 30),
        };
    }
}
