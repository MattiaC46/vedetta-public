namespace Vedetta.Server.Services;

/// <summary>Codici delle azioni scritte in audit_log (docs/05-database.md) e loro descrizione.</summary>
public static class AuditActions
{
    public const string SetupCompleted = "setup.completed";
    public const string LoginSuccess = "login.success";
    public const string LoginFailed = "login.failed";
    public const string LoginLockedOut = "login.locked";
    public const string LoginTwoFactorFailed = "login.2fa-failed";
    public const string Logout = "logout";
    public const string PasswordChanged = "account.password-changed";
    public const string TwoFactorEnabled = "account.2fa-enabled";
    public const string TwoFactorDisabled = "account.2fa-disabled";
    public const string RecoveryCodesRegenerated = "account.recovery-codes";
    public const string UserCreated = "user.created";
    public const string UserRoleChanged = "user.role-changed";
    public const string UserLocked = "user.locked";
    public const string UserUnlocked = "user.unlocked";
    public const string UserPasswordReset = "user.password-reset";
    public const string UserTwoFactorReset = "user.2fa-reset";
    public const string UserDeleted = "user.deleted";
    public const string SettingChanged = "settings.changed";
    public const string AgentEnrolled = "agent.enrolled";
    public const string AgentApproved = "agent.approved";
    public const string AgentGroupChanged = "agent.group-changed";
    public const string AgentMuted = "agent.muted";
    public const string AgentUnmuted = "agent.unmuted";
    public const string AgentReset = "agent.reset";
    public const string AgentDisabled = "agent.disabled";
    public const string AgentEnabled = "agent.enabled";
    public const string AgentDeleted = "agent.deleted";
    public const string TokenCreated = "token.created";
    public const string TokenRevoked = "token.revoked";
    public const string GroupCreated = "group.created";
    public const string GroupRenamed = "group.renamed";
    public const string GroupDeleted = "group.deleted";
    public const string AlertAcknowledged = "alert.acknowledged";

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [SetupCompleted] = "Configurazione iniziale",
        [LoginSuccess] = "Accesso riuscito",
        [LoginFailed] = "Accesso fallito",
        [LoginLockedOut] = "Accesso con account bloccato",
        [LoginTwoFactorFailed] = "Codice 2FA errato",
        [Logout] = "Uscita",
        [PasswordChanged] = "Password cambiata",
        [TwoFactorEnabled] = "2FA attivata",
        [TwoFactorDisabled] = "2FA disattivata",
        [RecoveryCodesRegenerated] = "Nuovi codici di recupero",
        [UserCreated] = "Utente creato",
        [UserRoleChanged] = "Ruolo cambiato",
        [UserLocked] = "Utente bloccato",
        [UserUnlocked] = "Utente sbloccato",
        [UserPasswordReset] = "Password reimpostata",
        [UserTwoFactorReset] = "2FA azzerata",
        [UserDeleted] = "Utente eliminato",
        [SettingChanged] = "Impostazione modificata",
        [AgentEnrolled] = "Agent registrato",
        [AgentApproved] = "Agent approvato",
        [AgentGroupChanged] = "Gruppo dell'agent cambiato",
        [AgentMuted] = "Endpoint silenziato",
        [AgentUnmuted] = "Avvisi riattivati",
        [AgentReset] = "Identità dell'agent azzerata",
        [AgentDisabled] = "Agent disattivato",
        [AgentEnabled] = "Agent riattivato",
        [AgentDeleted] = "Agent eliminato",
        [TokenCreated] = "Token di registrazione creato",
        [TokenRevoked] = "Token di registrazione revocato",
        [GroupCreated] = "Gruppo creato",
        [GroupRenamed] = "Gruppo rinominato",
        [GroupDeleted] = "Gruppo eliminato",
        [AlertAcknowledged] = "Avviso preso in carico",
    };

    public static string Describe(string action) =>
        Labels.TryGetValue(action, out var label) ? label : action;
}
