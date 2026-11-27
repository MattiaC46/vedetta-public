namespace Vedetta.Agent.Core.State;

/// <summary>Cifratura della chiave API su disco (DPAPI nell'agent Windows).</summary>
public interface ISecretProtector
{
    string Protect(string plainText);

    string Unprotect(string protectedText);
}
