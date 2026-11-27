using System.Text;

namespace Vedetta.Server.Identity;

/// <summary>Utilità per i codici TOTP e la configurazione dell'app di autenticazione.</summary>
public static class TwoFactorCode
{
    public const string Issuer = "Vedetta";

    /// <summary>Codice a 6 cifre: toglie spazi e trattini che l'utente può aver digitato.</summary>
    public static string NormalizeTotp(string? code) =>
        (code ?? string.Empty).Replace(" ", string.Empty).Replace("-", string.Empty);

    /// <summary>Codice di recupero (formato XXXXX-XXXXX): il trattino resta, gli spazi no.</summary>
    public static string NormalizeRecovery(string? code) =>
        (code ?? string.Empty).Replace(" ", string.Empty).Trim().ToUpperInvariant();

    /// <summary>Chiave condivisa in gruppi di 4 caratteri minuscoli, per l'inserimento a mano.</summary>
    public static string FormatKey(string key)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
        {
            if (builder.Length > 0)
            {
                builder.Append(' ');
            }

            builder.Append(key, i, Math.Min(4, key.Length - i));
        }

        return builder.ToString().ToLowerInvariant();
    }

    /// <summary>URI otpauth:// letto dalle app di autenticazione tramite il codice QR.</summary>
    public static string AuthenticatorUri(string userName, string key) =>
        $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(userName)}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6";
}
