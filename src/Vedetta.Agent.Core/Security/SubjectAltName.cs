using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace Vedetta.Agent.Core.Security;

/// <summary>
/// Lettura degli indirizzi IP dell'estensione Subject Alternative Name (OID 2.5.29.17).
/// Serve perché il certificato di Caddy è emesso per l'IP del server (D-13): se Windows segnala
/// un nome non corrispondente, l'agent controlla da sé che l'IP sia tra quelli del certificato.
/// </summary>
public static class SubjectAltName
{
    public const string Oid = "2.5.29.17";

    /// <summary>Indirizzi IP (tag [7]) presenti nel valore DER dell'estensione.</summary>
    public static IList<IPAddress> GetIpAddresses(byte[] extensionValue)
    {
        var result = new List<IPAddress>();
        if (extensionValue == null || extensionValue.Length < 2 || extensionValue[0] != 0x30)
        {
            return result;
        }

        var pos = 1;
        var length = ReadLength(extensionValue, ref pos);
        if (length < 0)
        {
            return result;
        }

        var end = Math.Min(extensionValue.Length, pos + length);
        while (pos < end)
        {
            var tag = extensionValue[pos++];
            var itemLength = ReadLength(extensionValue, ref pos);
            if (itemLength < 0 || pos + itemLength > end)
            {
                break;
            }

            if (tag == 0x87 && (itemLength == 4 || itemLength == 16))
            {
                var bytes = new byte[itemLength];
                Array.Copy(extensionValue, pos, bytes, 0, itemLength);
                result.Add(new IPAddress(bytes));
            }

            pos += itemLength;
        }

        return result;
    }

    /// <summary>Vero se host è un indirizzo IP presente nel SAN.</summary>
    public static bool ContainsIp(byte[] extensionValue, string host)
    {
        if (!IPAddress.TryParse(host.Trim('[', ']'), out var ip))
        {
            return false;
        }

        return GetIpAddresses(extensionValue).Any(a => a.Equals(ip));
    }

    private static int ReadLength(byte[] data, ref int pos)
    {
        if (pos >= data.Length)
        {
            return -1;
        }

        int first = data[pos++];
        if (first < 0x80)
        {
            return first;
        }

        var count = first & 0x7F;
        if (count == 0 || count > 3 || pos + count > data.Length)
        {
            return -1;
        }

        var value = 0;
        for (var i = 0; i < count; i++)
        {
            value = (value << 8) | data[pos++];
        }

        return value;
    }
}
