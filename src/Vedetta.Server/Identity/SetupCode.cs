using System.Security.Cryptography;
using System.Text;

namespace Vedetta.Server.Identity;

/// <summary>Codice monouso richiesto da /setup, scritto nel log del server all'avvio.</summary>
public static class SetupCode
{
    // Niente 0/O e 1/I: si legge dal log e si ricopia a mano.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public const int Length = 12;

    public static string Generate() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>Toglie spazi e trattini e porta in maiuscolo.</summary>
    public static string Normalize(string? value) =>
        value is null
            ? string.Empty
            : new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>Gruppi di 4 caratteri separati da trattini, es. ABCD-EFGH-JKLM.</summary>
    public static string Format(string code)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < code.Length; i += 4)
        {
            if (builder.Length > 0)
            {
                builder.Append('-');
            }

            builder.Append(code, i, Math.Min(4, code.Length - i));
        }

        return builder.ToString();
    }

    /// <summary>Confronto a tempo costante tra il codice inserito e quello atteso.</summary>
    public static bool Matches(string? input, string expected)
    {
        var actualBytes = Encoding.UTF8.GetBytes(Normalize(input));
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }
}
