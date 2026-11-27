using System;

namespace Vedetta.Agent.Core.Security;

/// <summary>Conversione PEM → DER del certificato radice scaricato da Caddy.</summary>
public static class PemCertificate
{
    private const string Begin = "-----BEGIN CERTIFICATE-----";
    private const string End = "-----END CERTIFICATE-----";

    /// <summary>Primo certificato del testo PEM, in DER; null se il testo non è valido.</summary>
    public static byte[]? ToDer(string? pem)
    {
        if (string.IsNullOrEmpty(pem))
        {
            return null;
        }

        var start = pem!.IndexOf(Begin, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        start += Begin.Length;
        var end = pem.IndexOf(End, start, StringComparison.Ordinal);
        if (end < 0)
        {
            return null;
        }

        var base64 = pem.Substring(start, end - start)
            .Replace("\r", string.Empty)
            .Replace("\n", string.Empty)
            .Replace(" ", string.Empty)
            .Replace("\t", string.Empty);
        try
        {
            var der = Convert.FromBase64String(base64);
            return der.Length == 0 ? null : der;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
