using Microsoft.AspNetCore.Identity;

namespace Vedetta.Server.Identity;

/// <summary>Messaggi di errore di ASP.NET Core Identity in italiano (mostrati nella dashboard).</summary>
public sealed class ItalianIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() =>
        Error(nameof(DefaultError), "Si è verificato un errore imprevisto.");

    public override IdentityError ConcurrencyFailure() =>
        Error(nameof(ConcurrencyFailure), "L'utente è stato modificato da qualcun altro nel frattempo: ricarica la pagina e riprova.");

    public override IdentityError PasswordMismatch() =>
        Error(nameof(PasswordMismatch), "Password non corretta.");

    public override IdentityError InvalidToken() =>
        Error(nameof(InvalidToken), "Codice non valido o scaduto.");

    public override IdentityError InvalidUserName(string? userName) =>
        Error(nameof(InvalidUserName), $"Il nome utente '{userName}' non è valido: usa solo lettere senza accenti, cifre e i caratteri - . _ @ +");

    public override IdentityError DuplicateUserName(string userName) =>
        Error(nameof(DuplicateUserName), $"Il nome utente '{userName}' è già in uso.");

    public override IdentityError UserLockoutNotEnabled() =>
        Error(nameof(UserLockoutNotEnabled), "Il blocco non è abilitato per questo utente.");

    public override IdentityError UserAlreadyInRole(string role) =>
        Error(nameof(UserAlreadyInRole), $"L'utente ha già il ruolo {role}.");

    public override IdentityError UserNotInRole(string role) =>
        Error(nameof(UserNotInRole), $"L'utente non ha il ruolo {role}.");

    public override IdentityError PasswordTooShort(int length) =>
        Error(nameof(PasswordTooShort), $"La password deve contenere almeno {length} caratteri.");

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        Error(nameof(PasswordRequiresUniqueChars), $"La password deve contenere almeno {uniqueChars} caratteri diversi.");

    public override IdentityError RecoveryCodeRedemptionFailed() =>
        Error(nameof(RecoveryCodeRedemptionFailed), "Codice di recupero non valido.");

    private static IdentityError Error(string code, string description) => new() { Code = code, Description = description };
}
