namespace Vedetta.Server.Security;

/// <summary>Nomi delle politiche del rate limiter (configurate in Program.cs).</summary>
public static class RateLimitPolicies
{
    /// <summary>Pagine di accesso: 10 invii al minuto per IP.</summary>
    public const string Login = "login";

    /// <summary>Registrazione degli agent (POST /api/agent/v1/enroll): 10 richieste al minuto per IP.</summary>
    public const string Enroll = "enroll";

    /// <summary>Altre chiamate degli agent: 600 richieste al minuto per IP (un agent ne fa al massimo circa 250 svuotando la coda).</summary>
    public const string Agent = "agent";
}
