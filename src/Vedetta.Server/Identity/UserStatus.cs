using Vedetta.Server.Data;
using Vedetta.Server.Services;

namespace Vedetta.Server.Identity;

/// <summary>Stato di blocco di un utente, per l'interfaccia.</summary>
public static class UserStatus
{
    /// <summary>Fine blocco usata quando un amministratore blocca un utente a tempo indeterminato.</summary>
    public static readonly DateTimeOffset AdminLockEnd = new(9999, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static bool IsLocked(ApplicationUser user, DateTimeOffset now) =>
        user.LockoutEnd.HasValue && user.LockoutEnd.Value > now;

    public static bool IsLockedByAdmin(ApplicationUser user) =>
        user.LockoutEnd.HasValue && user.LockoutEnd.Value >= AdminLockEnd;

    public static string Describe(ApplicationUser user, TimeDisplay time)
    {
        if (!IsLocked(user, DateTimeOffset.UtcNow))
        {
            return "Attivo";
        }

        if (IsLockedByAdmin(user))
        {
            return "Bloccato da un amministratore";
        }

        return "Bloccato fino alle " + time.Format(user.LockoutEnd!.Value.UtcDateTime);
    }
}
