using Microsoft.AspNetCore.Identity;
using Vedetta.Server.Data;
using Vedetta.Server.Identity;

namespace Vedetta.Server.Services;

public sealed record AdminResult(bool Succeeded, string Message)
{
    public static AdminResult Success(string message) => new(true, message);

    public static AdminResult Fail(string message) => new(false, message);

    public static AdminResult Fail(IdentityResult result) =>
        new(false, string.Join(" ", result.Errors.Select(e => e.Description)));
}

/// <summary>
/// Gestione utenti (solo Admin). Regole: nessuno modifica, blocca o elimina il proprio account da qui
/// e deve sempre restare almeno un amministratore attivo. Ogni operazione va nel registro attività.
/// </summary>
public sealed class UserAdminService(UserManager<ApplicationUser> users, AuditLogger audit)
{
    public async Task<AdminResult> CreateAsync(string userName, string password, string role, string? actorName)
    {
        userName = userName.Trim();
        if (!AppRoles.All.Contains(role))
        {
            return AdminResult.Fail("Ruolo non valido.");
        }

        var user = new ApplicationUser { UserName = userName };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            return AdminResult.Fail(created);
        }

        var added = await users.AddToRoleAsync(user, role);
        if (!added.Succeeded)
        {
            await users.DeleteAsync(user);
            return AdminResult.Fail(added);
        }

        await audit.WriteAsync(AuditActions.UserCreated, actorName, userName, new { role });
        return AdminResult.Success($"Utente {userName} creato ({AppRoles.Describe(role)}).");
    }

    public async Task<AdminResult> ChangeRoleAsync(string userId, string role, string? actorId, string? actorName)
    {
        if (!AppRoles.All.Contains(role))
        {
            return AdminResult.Fail("Ruolo non valido.");
        }

        if (userId == actorId)
        {
            return AdminResult.Fail("Non puoi cambiare il ruolo del tuo account.");
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return AdminResult.Fail("Utente non trovato.");
        }

        var current = await users.GetRolesAsync(user);
        if (current.Count == 1 && current[0] == role)
        {
            return AdminResult.Success("Il ruolo non è cambiato.");
        }

        if (current.Contains(AppRoles.Admin) && role != AppRoles.Admin && await CountOtherActiveAdminsAsync(user.Id) == 0)
        {
            return AdminResult.Fail("È l'ultimo amministratore attivo: crea o sblocca prima un altro amministratore.");
        }

        if (current.Count > 0)
        {
            var removed = await users.RemoveFromRolesAsync(user, current);
            if (!removed.Succeeded)
            {
                return AdminResult.Fail(removed);
            }
        }

        var added = await users.AddToRoleAsync(user, role);
        if (!added.Succeeded)
        {
            return AdminResult.Fail(added);
        }

        // Il ruolo è nel cookie: con il nuovo security stamp l'utente deve rientrare (entro 5 minuti).
        await users.UpdateSecurityStampAsync(user);
        await audit.WriteAsync(AuditActions.UserRoleChanged, actorName, user.UserName, new { from = string.Join(",", current), to = role });
        return AdminResult.Success($"Ruolo cambiato in {AppRoles.Describe(role)}.");
    }

    public async Task<AdminResult> LockAsync(string userId, string? actorId, string? actorName)
    {
        if (userId == actorId)
        {
            return AdminResult.Fail("Non puoi bloccare il tuo account.");
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return AdminResult.Fail("Utente non trovato.");
        }

        if (await users.IsInRoleAsync(user, AppRoles.Admin) && await CountOtherActiveAdminsAsync(user.Id) == 0)
        {
            return AdminResult.Fail("È l'ultimo amministratore attivo: non può essere bloccato.");
        }

        var enabled = await users.SetLockoutEnabledAsync(user, true);
        if (!enabled.Succeeded)
        {
            return AdminResult.Fail(enabled);
        }

        var locked = await users.SetLockoutEndDateAsync(user, UserStatus.AdminLockEnd);
        if (!locked.Succeeded)
        {
            return AdminResult.Fail(locked);
        }

        await users.UpdateSecurityStampAsync(user);
        await audit.WriteAsync(AuditActions.UserLocked, actorName, user.UserName);
        return AdminResult.Success("Utente bloccato. Le sue sessioni aperte terminano entro 5 minuti.");
    }

    public async Task<AdminResult> UnlockAsync(string userId, string? actorName)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return AdminResult.Fail("Utente non trovato.");
        }

        var unlocked = await users.SetLockoutEndDateAsync(user, null);
        if (!unlocked.Succeeded)
        {
            return AdminResult.Fail(unlocked);
        }

        await users.ResetAccessFailedCountAsync(user);
        await audit.WriteAsync(AuditActions.UserUnlocked, actorName, user.UserName);
        return AdminResult.Success("Utente sbloccato.");
    }

    public async Task<AdminResult> ResetPasswordAsync(string userId, string newPassword, string? actorId, string? actorName)
    {
        if (userId == actorId)
        {
            return AdminResult.Fail("La tua password si cambia da \"Il mio account\".");
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return AdminResult.Fail("Utente non trovato.");
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var reset = await users.ResetPasswordAsync(user, token, newPassword);
        if (!reset.Succeeded)
        {
            return AdminResult.Fail(reset);
        }

        await audit.WriteAsync(AuditActions.UserPasswordReset, actorName, user.UserName);
        return AdminResult.Success("Password reimpostata. Comunicala all'utente in modo sicuro.");
    }

    public async Task<AdminResult> ResetTwoFactorAsync(string userId, string? actorId, string? actorName)
    {
        if (userId == actorId)
        {
            return AdminResult.Fail("La tua verifica in due passaggi si gestisce da \"Il mio account\".");
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return AdminResult.Fail("Utente non trovato.");
        }

        var disabled = await users.SetTwoFactorEnabledAsync(user, false);
        if (!disabled.Succeeded)
        {
            return AdminResult.Fail(disabled);
        }

        // Chiave nuova: la vecchia app di autenticazione non vale più.
        var reset = await users.ResetAuthenticatorKeyAsync(user);
        if (!reset.Succeeded)
        {
            return AdminResult.Fail(reset);
        }

        await audit.WriteAsync(AuditActions.UserTwoFactorReset, actorName, user.UserName);
        return AdminResult.Success("Verifica in due passaggi azzerata: l'utente la configura di nuovo al prossimo accesso.");
    }

    public async Task<AdminResult> DeleteAsync(string userId, string? actorId, string? actorName)
    {
        if (userId == actorId)
        {
            return AdminResult.Fail("Non puoi eliminare il tuo account.");
        }

        var user = await users.FindByIdAsync(userId);
        if (user is null)
        {
            return AdminResult.Fail("Utente non trovato.");
        }

        if (await users.IsInRoleAsync(user, AppRoles.Admin) && await CountOtherActiveAdminsAsync(user.Id) == 0)
        {
            return AdminResult.Fail("È l'ultimo amministratore attivo: non può essere eliminato.");
        }

        var userName = user.UserName;
        var deleted = await users.DeleteAsync(user);
        if (!deleted.Succeeded)
        {
            return AdminResult.Fail(deleted);
        }

        await audit.WriteAsync(AuditActions.UserDeleted, actorName, userName);
        return AdminResult.Success($"Utente {userName} eliminato.");
    }

    private async Task<int> CountOtherActiveAdminsAsync(string excludedUserId)
    {
        var admins = await users.GetUsersInRoleAsync(AppRoles.Admin);
        var now = DateTimeOffset.UtcNow;
        return admins.Count(u => u.Id != excludedUserId && !UserStatus.IsLocked(u, now));
    }
}
