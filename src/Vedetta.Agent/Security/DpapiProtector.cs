using System;
using System.Security.Cryptography;
using System.Text;
using Vedetta.Agent.Core.State;

namespace Vedetta.Agent.Security;

/// <summary>Cifratura DPAPI con ambito macchina della chiave API in state.json (docs/08-sicurezza.md).</summary>
internal sealed class DpapiProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Vedetta.Agent.ApiKey");

    public string Protect(string plainText)
    {
        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), Entropy, DataProtectionScope.LocalMachine);
        return Convert.ToBase64String(data);
    }

    public string Unprotect(string protectedText)
    {
        var data = ProtectedData.Unprotect(Convert.FromBase64String(protectedText), Entropy, DataProtectionScope.LocalMachine);
        return Encoding.UTF8.GetString(data);
    }
}
