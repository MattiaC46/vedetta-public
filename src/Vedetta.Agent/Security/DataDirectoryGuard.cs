using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Vedetta.Agent.Security;

/// <summary>
/// Protezione di C:\ProgramData\Vedetta prima di scriverci (docs/08-sicurezza.md). In ProgramData un utente
/// qualsiasi può creare cartelle: se la cartella fosse sua, o contenesse junction, il servizio (SYSTEM)
/// scriverebbe e cancellerebbe file dove decide lui, e potrebbe leggere state.json con la chiave API.
/// </summary>
internal static class DataDirectoryGuard
{
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    /// <summary>Crea o controlla la cartella dati e le sottocartelle; eccezione se non è sicura.</summary>
    public static void Secure(string path, params string[] subdirectories)
    {
        if (!Directory.Exists(path))
        {
            // Creata direttamente con le ACL finali: nessun istante in cui altri possano scriverci.
            Directory.CreateDirectory(path, CreateSecurity());
        }
        else
        {
            var info = new DirectoryInfo(path);
            if (IsReparsePoint(info.Attributes))
            {
                throw Unsafe(path, "è un collegamento (junction)");
            }

            var owner = info.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
            if (owner is not SecurityIdentifier sid || !IsTrusted(sid))
            {
                throw Unsafe(path, "ha un proprietario non attendibile (" + owner + ")");
            }

            // Il proprietario è affidabile: si riallinea l'accesso (es. se icacls dell'installazione fosse fallito).
            info.SetAccessControl(CreateSecurity());
        }

        // Dopo le ACL nessun altro può aggiungere elementi: si controlla cosa c'è già.
        CheckNoReparsePoints(path);
        foreach (var name in subdirectories)
        {
            Directory.CreateDirectory(Path.Combine(path, name));
        }
    }

    private static void CheckNoReparsePoints(string directory)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            var attributes = File.GetAttributes(entry);
            if (IsReparsePoint(attributes))
            {
                throw Unsafe(directory, "contiene un collegamento (" + Path.GetFileName(entry) + ")");
            }

            if ((attributes & FileAttributes.Directory) != 0)
            {
                CheckNoReparsePoints(entry);
            }
        }
    }

    private static DirectorySecurity CreateSecurity()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in new[] { LocalSystem, Administrators })
        {
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow));
        }

        return security;
    }

    private static bool IsTrusted(SecurityIdentifier sid) => sid == LocalSystem || sid == Administrators;

    private static bool IsReparsePoint(FileAttributes attributes) => (attributes & FileAttributes.ReparsePoint) != 0;

    private static InvalidOperationException Unsafe(string path, string reason) =>
        new(path + " " + reason + ": l'agent non parte. Rieseguire Install-VedettaAgent.ps1, che la mette da parte e la ricrea.");
}
