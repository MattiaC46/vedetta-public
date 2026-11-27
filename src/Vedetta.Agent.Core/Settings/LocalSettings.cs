using System;
using System.Collections.Generic;
using Vedetta.Agent.Core.Security;

namespace Vedetta.Agent.Core.Settings;

/// <summary>
/// Configurazione locale letta dal registro (docs/02-agent.md): prima la chiave di policy (GPO),
/// poi HKLM\SOFTWARE\Vedetta\Agent scritta da Install-VedettaAgent.ps1.
/// </summary>
public sealed class LocalSettings
{
    public const string ServerUrlName = "ServerUrl";
    public const string EnrollmentTokenName = "EnrollmentToken";
    public const string CertThumbprintName = "CertThumbprint";
    public const string GroupName = "Group";
    public const string LogLevelName = "LogLevel";

    public static readonly IReadOnlyList<string> ValueNames = new[]
    {
        ServerUrlName, EnrollmentTokenName, CertThumbprintName, GroupName, LogLevelName,
    };

    public string? ServerUrl { get; set; }

    public string? EnrollmentToken { get; set; }

    /// <summary>Impronta SHA-256 normalizzata (64 caratteri esadecimali maiuscoli) o null.</summary>
    public string? CertThumbprint { get; set; }

    public string? Group { get; set; }

    public bool DebugLog { get; set; }

    /// <summary>Unisce i valori: per ciascuno vale il primo non vuoto tra policy e chiave locale.</summary>
    public static LocalSettings Resolve(IReadOnlyDictionary<string, string?> policy, IReadOnlyDictionary<string, string?> local)
    {
        string? Pick(string name)
        {
            if (policy.TryGetValue(name, out var p) && !string.IsNullOrWhiteSpace(p))
            {
                return p!.Trim();
            }

            if (local.TryGetValue(name, out var l) && !string.IsNullOrWhiteSpace(l))
            {
                return l!.Trim();
            }

            return null;
        }

        var url = Pick(ServerUrlName);
        return new LocalSettings
        {
            ServerUrl = url?.TrimEnd('/'),
            EnrollmentToken = Pick(EnrollmentTokenName),
            CertThumbprint = CertificatePinning.Normalize(Pick(CertThumbprintName)),
            Group = Pick(GroupName),
            DebugLog = string.Equals(Pick(LogLevelName), "Debug", StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>Errori bloccanti, in italiano per il log dell'amministratore.</summary>
    public IList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrEmpty(ServerUrl))
        {
            errors.Add("manca il valore ServerUrl (es. https://192.168.1.50)");
        }
        else if (!Uri.TryCreate(ServerUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https")
        {
            errors.Add("ServerUrl deve essere un indirizzo https:// completo, invece è '" + ServerUrl + "'");
        }

        if (CertThumbprint != null && !CertificatePinning.IsValidSha256(CertThumbprint))
        {
            errors.Add("CertThumbprint deve essere l'impronta SHA-256 (64 caratteri esadecimali) della CA radice di Caddy");
        }

        return errors;
    }

    /// <summary>Vero se le due configurazioni puntano a un server diverso (o con un'altra impronta).</summary>
    public bool ConnectionDiffers(LocalSettings other) =>
        !string.Equals(ServerUrl, other.ServerUrl, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(CertThumbprint, other.CertThumbprint, StringComparison.Ordinal);
}
