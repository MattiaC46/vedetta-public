namespace Vedetta.Contracts;

/// <summary>Percorsi dell'API agent ↔ server (docs/04-api.md).</summary>
public static class ApiRoutes
{
    /// <summary>Prefisso comune di tutti gli endpoint usati dall'agent.</summary>
    public const string AgentBase = "/api/agent/v1";

    public const string Enroll = "/enroll";
    public const string Heartbeat = "/heartbeat";
    public const string Config = "/config";
    public const string Snapshots = "/snapshots";

    /// <summary>Intestazione con l'identificativo dell'agent (tutte le chiamate tranne enroll).</summary>
    public const string AgentIdHeader = "X-Agent-Id";

    /// <summary>
    /// Certificato radice della CA interna di Caddy, servito da Caddy stesso (D-16).
    /// L'agent lo accetta solo se l'impronta SHA-256 coincide con CertThumbprint.
    /// </summary>
    public const string RootCertificate = "/vedetta-root.crt";
}
