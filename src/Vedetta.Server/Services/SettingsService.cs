using Microsoft.Extensions.Caching.Memory;
using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Data;

namespace Vedetta.Server.Services;

/// <summary>Impostazioni modificabili dalla dashboard (tabella settings). Per ora solo la 2FA obbligatoria.</summary>
public sealed class SettingsService(VedettaDbContext db, IMemoryCache cache)
{
    public const string RequireTwoFactorKey = "security.require2fa";

    private const string RequireTwoFactorCacheKey = "settings:" + RequireTwoFactorKey;

    /// <summary>Letta a ogni pagina dal middleware della 2FA: tenuta in cache per un minuto.</summary>
    public async Task<bool> GetRequireTwoFactorAsync(CancellationToken cancellationToken = default)
    {
        return await cache.GetOrCreateAsync(RequireTwoFactorCacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            var setting = await db.Settings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Key == RequireTwoFactorKey, cancellationToken);
            return setting is not null && setting.Value.Trim() == "true";
        });
    }

    public async Task SetRequireTwoFactorAsync(bool value, string? userName, CancellationToken cancellationToken = default)
    {
        var setting = await db.Settings.FirstOrDefaultAsync(s => s.Key == RequireTwoFactorKey, cancellationToken);
        if (setting is null)
        {
            setting = new Setting { Key = RequireTwoFactorKey };
            db.Settings.Add(setting);
        }

        setting.Value = value ? "true" : "false";
        setting.UpdatedAt = DateTime.UtcNow;
        setting.UpdatedBy = userName;
        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(RequireTwoFactorCacheKey);
    }
}
