using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vedetta.Contracts.Config;

namespace Vedetta.Server.Agents;

/// <summary>
/// Configurazione effettiva di un agent: globale → gruppo → agent (docs/04-api.md). La versione è un'impronta
/// del contenuto, così cambia da sola quando cambia una qualunque delle tre parti.
/// </summary>
public static class AgentConfigBuilder
{
    public const int MinIntervalSeconds = 60;
    public const int MaxIntervalSeconds = 7 * 24 * 3600;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static AgentConfig Build(CollectorsConfig global, string? groupOverride, string? agentOverride)
    {
        var merged = JsonSerializer.SerializeToNode(global, Json) as JsonObject ?? new JsonObject();
        Merge(merged, Parse(groupOverride));
        Merge(merged, Parse(agentOverride));

        CollectorsConfig collectors;
        try
        {
            collectors = merged.Deserialize<CollectorsConfig>(Json) ?? new CollectorsConfig();
        }
        catch (JsonException)
        {
            collectors = global;
        }

        var config = new AgentConfig { Collectors = Normalize(collectors) };
        config.ConfigVersion = ComputeVersion(config);
        return config;
    }

    /// <summary>Limiti anche lato server, oltre a quelli dell'agent (docs/08-sicurezza.md).</summary>
    public static CollectorsConfig Normalize(CollectorsConfig collectors)
    {
        var defaults = new CollectorsConfig();
        return new CollectorsConfig
        {
            System = Clamp(collectors.System ?? defaults.System),
            Volumes = Clamp(collectors.Volumes ?? defaults.Volumes),
        };
    }

    public static int ComputeVersion(AgentConfig config)
    {
        var copy = new AgentConfig { ConfigVersion = 0, Collectors = config.Collectors };
        var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(copy, Json));
        var version = BitConverter.ToInt32(hash, 0) & 0x7FFFFFFF;
        return version == 0 ? 1 : version;
    }

    private static CollectorSettings Clamp(CollectorSettings settings) => new()
    {
        Enabled = settings.Enabled,
        IntervalSeconds = Math.Clamp(settings.IntervalSeconds, MinIntervalSeconds, MaxIntervalSeconds),
        TimeoutSeconds = Math.Clamp(settings.TimeoutSeconds, 0, 1800),
    };

    private static JsonObject? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Unione ricorsiva: gli oggetti si fondono, gli altri valori dell'override sostituiscono.</summary>
    public static void Merge(JsonObject target, JsonObject? overlay)
    {
        if (overlay is null)
        {
            return;
        }

        foreach (var (name, value) in overlay.ToList())
        {
            var key = target.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) ?? name;
            if (value is JsonObject overlayObject && target[key] is JsonObject targetObject)
            {
                Merge(targetObject, overlayObject);
            }
            else
            {
                target[key] = value?.DeepClone();
            }
        }
    }
}
