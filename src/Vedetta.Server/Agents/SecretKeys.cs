using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Vedetta.Server.Agents;

/// <summary>Chiavi API e token di registrazione: casuali, salvati solo come SHA-256 (D-05, docs/08-sicurezza.md).</summary>
public static class SecretKeys
{
    /// <summary>Segreto casuale in base64url (32 byte per le chiavi API).</summary>
    public static string Generate(int bytes = 32) =>
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>SHA-256 esadecimale minuscolo (64 caratteri).</summary>
    public static string Hash(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    /// <summary>Confronto a tempo costante con l'hash salvato.</summary>
    public static bool Verify(string secret, string? expectedHash)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(expectedHash))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Hash(secret)),
            Encoding.ASCII.GetBytes(expectedHash));
    }
}
