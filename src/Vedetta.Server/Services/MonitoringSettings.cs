using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Vedetta.Contracts.Config;
using Vedetta.Server.Agents;
using Vedetta.Server.Alerts;
using Vedetta.Server.Data;

namespace Vedetta.Server.Services;

/// <summary>
/// Impostazioni di monitoraggio nella tabella settings: approvazione manuale degli agent, soglie degli avvisi,
/// configurazione globale dei collettori. Lette spesso dalle API: in cache per un minuto.
/// </summary>
public sealed class MonitoringSettings(VedettaDbContext db, IMemoryCache cache)
{
    public const string ManualApprovalKey = "agents.manualApproval";
    public const string ThresholdsKey = "alerts.thresholds";
    public const string CollectorsKey = "agents.collectors";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<bool> GetManualApprovalAsync(CancellationToken cancellationToken = default) =>
        (await GetAsync<bool?>(ManualApprovalKey, cancellationToken)) ?? true;

    public Task SetManualApprovalAsync(bool value, string? userName, CancellationToken cancellationToken = default) =>
        SetAsync(ManualApprovalKey, value, userName, cancellationToken);

    public async Task<AlertThresholds> GetThresholdsAsync(CancellationToken cancellationToken = default) =>
        ((await GetAsync<AlertThresholds>(ThresholdsKey, cancellationToken)) ?? new AlertThresholds()).Normalize();

    public Task SetThresholdsAsync(AlertThresholds value, string? userName, CancellationToken cancellationToken = default) =>
        SetAsync(ThresholdsKey, value.Normalize(), userName, cancellationToken);

    public async Task<CollectorsConfig> GetCollectorsAsync(CancellationToken cancellationToken = default) =>
        AgentConfigBuilder.Normalize((await GetAsync<CollectorsConfig>(CollectorsKey, cancellationToken)) ?? new CollectorsConfig());

    public Task SetCollectorsAsync(CollectorsConfig value, string? userName, CancellationToken cancellationToken = default) =>
        SetAsync(CollectorsKey, AgentConfigBuilder.Normalize(value), userName, cancellationToken);

    /// <summary>Configurazione effettiva dell'agent (globale → gruppo → agent).</summary>
    public async Task<AgentConfig> GetEffectiveConfigAsync(Agent agent, CancellationToken cancellationToken = default)
    {
        var global = await GetCollectorsAsync(cancellationToken);
        string? groupOverride = null;
        if (agent.GroupId is int groupId)
        {
            groupOverride = await db.AgentGroups.AsNoTracking()
                .Where(g => g.Id == groupId)
                .Select(g => g.ConfigOverride)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return AgentConfigBuilder.Build(global, groupOverride, agent.ConfigOverride);
    }

    private async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken)
    {
        var json = await cache.GetOrCreateAsync("settings:" + key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            return await db.Settings.AsNoTracking()
                .Where(s => s.Key == key)
                .Select(s => s.Value)
                .FirstOrDefaultAsync(cancellationToken);
        });

        if (string.IsNullOrWhiteSpace(json))
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, Json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private async Task SetAsync<T>(string key, T value, string? userName, CancellationToken cancellationToken)
    {
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);
        if (setting is null)
        {
            setting = new Setting { Key = key };
            db.Settings.Add(setting);
        }

        setting.Value = JsonSerializer.Serialize(value, Json);
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedBy = userName;
        await db.SaveChangesAsync(cancellationToken);
        cache.Remove("settings:" + key);
    }
}
