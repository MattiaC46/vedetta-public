using System;
using System.Security.Cryptography;
using System.Text;

namespace Vedetta.Agent.Core.Security;

/// <summary>Pinning della CA radice di Caddy tramite impronta SHA-256 (D-13, D-16).</summary>
public static class CertificatePinning
{
    /// <summary>
    /// Toglie spazi, due punti, trattini e i caratteri invisibili che Windows aggiunge copiando
    /// l'impronta dalla finestra del certificato. Restituisce null se il valore è vuoto.
    /// </summary>
    public static string? Normalize(string? thumbprint)
    {
        if (string.IsNullOrWhiteSpace(thumbprint))
        {
            return null;
        }

        var sb = new StringBuilder(thumbprint!.Length);
        foreach (var c in thumbprint)
        {
            if (Uri.IsHexDigit(c))
            {
                sb.Append(char.ToUpperInvariant(c));
            }
            else if (c == ':' || c == '-' || char.IsWhiteSpace(c) || c == '\u200E' || c == '\u200F' || c == '\uFEFF')
            {
                continue;
            }
            else
            {
                // Carattere estraneo: lo lascio, così IsValidSha256 lo rifiuta invece di ignorarlo.
                sb.Append(c);
            }
        }

        return sb.Length == 0 ? null : sb.ToString();
    }

    public static bool IsValidSha256(string? normalized)
    {
        if (normalized == null || normalized.Length != 64)
        {
            return false;
        }

        foreach (var c in normalized)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    public static string Sha256Hex(byte[] data)
    {
        using (var sha = SHA256.Create())
        {
            var hash = sha.ComputeHash(data);
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash)
            {
                sb.Append(b.ToString("X2"));
            }

            return sb.ToString();
        }
    }

    /// <summary>Confronta l'impronta SHA-256 del certificato (DER) con quella attesa.</summary>
    public static bool Matches(byte[] certificateDer, string? pinned)
    {
        var expected = Normalize(pinned);
        if (expected == null || certificateDer.Length == 0)
        {
            return false;
        }

        return string.Equals(Sha256Hex(certificateDer), expected, StringComparison.Ordinal);
    }
}
