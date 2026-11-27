namespace Vedetta.Server.Identity;

/// <summary>Ruoli della dashboard (D-10).</summary>
public static class AppRoles
{
    /// <summary>Accesso completo, comprese le Impostazioni.</summary>
    public const string Admin = "Admin";

    /// <summary>Sola lettura, nessun accesso alle Impostazioni.</summary>
    public const string Viewer = "Viewer";

    public static readonly IReadOnlyList<string> All = new[] { Admin, Viewer };

    /// <summary>Nome del ruolo mostrato nell'interfaccia.</summary>
    public static string Describe(string? role) => role switch
    {
        Admin => "Amministratore",
        Viewer => "Sola lettura",
        null or "" => "Nessuno",
        _ => role,
    };
}
