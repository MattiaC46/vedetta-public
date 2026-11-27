namespace Vedetta.Server.Data;

/// <summary>Token di registrazione degli agent (tabella enrollment_tokens): salvato solo come hash.</summary>
public class EnrollmentToken
{
    public int Id { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public bool Revoked { get; set; }

    public bool IsUsable(DateTime utcNow) => !Revoked && (ExpiresAt is null || ExpiresAt > utcNow);
}
