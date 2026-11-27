namespace Vedetta.Server.Alerts;

/// <summary>Regole di avviso della fase 1 (docs/07-avvisi.md).</summary>
public static class AlertRules
{
    public const string AgentOffline = "agent.offline";
    public const string AgentOfflineLong = "agent.offline.long";
    public const string VolumeWarning = "volume.warning";
    public const string VolumeCritical = "volume.critical";
    public const string IscsiDisconnected = "iscsi.disconnected";

    /// <summary>Regole valutate dal controllo periodico (AlertEngine).</summary>
    public static readonly string[] OfflineScope = { AgentOffline, AgentOfflineLong };

    /// <summary>Regole valutate all'arrivo di uno snapshot volumes.</summary>
    public static readonly string[] VolumesScope = { VolumeWarning, VolumeCritical, IscsiDisconnected };

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [AgentOffline] = "Agent offline",
        [AgentOfflineLong] = "Agent offline da più di un giorno",
        [VolumeWarning] = "Volume quasi pieno",
        [VolumeCritical] = "Spazio in esaurimento",
        [IscsiDisconnected] = "Target iSCSI non connesso",
    };

    public static string Describe(string ruleKey) =>
        Labels.TryGetValue(ruleKey, out var label) ? label : ruleKey;
}

public static class AlertSeverity
{
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Critical = "critical";

    public static string Describe(string severity) => severity switch
    {
        Critical => "Critico",
        Warning => "Avviso",
        Info => "Informazione",
        _ => severity,
    };

    /// <summary>Ordinamento: prima i critici.</summary>
    public static int Rank(string severity) => severity switch
    {
        Critical => 0,
        Warning => 1,
        _ => 2,
    };
}
