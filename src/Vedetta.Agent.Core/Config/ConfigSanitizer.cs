using System;
using Vedetta.Contracts.Config;

namespace Vedetta.Agent.Core.Config;

/// <summary>
/// Validazione della configurazione remota con limiti (docs/08-sicurezza.md): un valore fuori
/// scala o mancante non può far girare i collettori di continuo né fermarli per sempre.
/// </summary>
public static class ConfigSanitizer
{
    public const int MinIntervalSeconds = 60;
    public const int MaxIntervalSeconds = 7 * 24 * 3600;
    public const int DefaultTimeoutSeconds = 300;
    public const int MaxTimeoutSeconds = 1800;

    public static AgentConfig Sanitize(AgentConfig? config)
    {
        var defaults = new CollectorsConfig();
        var collectors = config?.Collectors;
        return new AgentConfig
        {
            ConfigVersion = config?.ConfigVersion ?? 0,
            Collectors = new CollectorsConfig
            {
                System = Clamp(collectors?.System, defaults.System),
                Volumes = Clamp(collectors?.Volumes, defaults.Volumes),
            },
        };
    }

    private static CollectorSettings Clamp(CollectorSettings? value, CollectorSettings fallback)
    {
        var source = value ?? fallback;
        var interval = source.IntervalSeconds <= 0 ? fallback.IntervalSeconds : source.IntervalSeconds;
        var timeout = source.TimeoutSeconds <= 0 ? DefaultTimeoutSeconds : source.TimeoutSeconds;
        return new CollectorSettings
        {
            Enabled = source.Enabled,
            IntervalSeconds = Math.Max(MinIntervalSeconds, Math.Min(MaxIntervalSeconds, interval)),
            TimeoutSeconds = Math.Max(30, Math.Min(MaxTimeoutSeconds, timeout)),
        };
    }

    /// <summary>Impostazioni del collettore indicato, o null se il tipo non è configurabile.</summary>
    public static CollectorSettings? For(AgentConfig config, string type)
    {
        switch (type)
        {
            case Vedetta.Contracts.Snapshots.SnapshotTypes.System:
                return config.Collectors.System;
            case Vedetta.Contracts.Snapshots.SnapshotTypes.Volumes:
                return config.Collectors.Volumes;
            default:
                return null;
        }
    }
}
