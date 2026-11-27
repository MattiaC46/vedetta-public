using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Vedetta.Server.Data;

public class VedettaDbContext : IdentityDbContext<ApplicationUser>
{
    public VedettaDbContext(DbContextOptions<VedettaDbContext> options)
        : base(options)
    {
    }

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<Setting> Settings => Set<Setting>();

    public DbSet<Agent> Agents => Set<Agent>();

    public DbSet<AgentGroup> AgentGroups => Set<AgentGroup>();

    public DbSet<EnrollmentToken> EnrollmentTokens => Set<EnrollmentToken>();

    public DbSet<SnapshotLatest> LatestSnapshots => Set<SnapshotLatest>();

    public DbSet<VolumeMetric> VolumeMetrics => Set<VolumeMetric>();

    public DbSet<Alert> Alerts => Set<Alert>();

    /// <summary>Configurazione comune a runtime e strumenti EF: Npgsql + nomi snake_case.</summary>
    public static void Configure(DbContextOptionsBuilder options, string connectionString)
    {
        options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<AuditLogEntry>(e =>
        {
            e.ToTable("audit_log");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(100);
            e.Property(x => x.UserName).HasMaxLength(256);
            e.Property(x => x.Target).HasMaxLength(256);
            e.Property(x => x.Ip).HasMaxLength(64);
            e.Property(x => x.Details).HasColumnType("jsonb");
            e.HasIndex(x => x.Ts);
        });

        builder.Entity<Setting>(e =>
        {
            e.ToTable("settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.Value).HasColumnType("jsonb");
            e.Property(x => x.UpdatedBy).HasMaxLength(256);
        });

        builder.Entity<AgentGroup>(e =>
        {
            e.ToTable("agent_groups");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.ConfigOverride).HasColumnType("jsonb");
            e.HasIndex(x => x.Name).IsUnique();
        });

        builder.Entity<Agent>(e =>
        {
            e.ToTable("agents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Hostname).HasMaxLength(255);
            e.Property(x => x.Domain).HasMaxLength(255);
            e.Property(x => x.MachineGuid).HasMaxLength(64);
            e.Property(x => x.ComputerSid).HasMaxLength(128);
            e.Property(x => x.OsCaption).HasMaxLength(255);
            e.Property(x => x.OsBuild).HasMaxLength(64);
            e.Property(x => x.AgentVersion).HasMaxLength(32);
            e.Property(x => x.Status).HasMaxLength(16);
            e.Property(x => x.ApiKeyHash).HasMaxLength(64);
            e.Property(x => x.ConfigOverride).HasColumnType("jsonb");
            e.Property(x => x.LastIp).HasMaxLength(64);
            e.HasIndex(x => x.LastSeenAt);
            e.HasIndex(x => x.MachineGuid);
            e.HasOne(x => x.Group).WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<EnrollmentToken>(e =>
        {
            e.ToTable("enrollment_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.Description).HasMaxLength(200);
            e.HasIndex(x => x.TokenHash).IsUnique();
        });

        builder.Entity<SnapshotLatest>(e =>
        {
            e.ToTable("snapshot_latest");
            e.HasKey(x => new { x.AgentId, x.Type });
            e.Property(x => x.Type).HasMaxLength(32);
            e.Property(x => x.Data).HasColumnType("jsonb");
            e.Property(x => x.Errors).HasColumnType("jsonb");
            e.HasOne<Agent>().WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<VolumeMetric>(e =>
        {
            e.ToTable("volume_metrics");
            e.HasKey(x => x.Id);
            e.Property(x => x.VolumeKey).HasMaxLength(255);
            e.HasIndex(x => new { x.AgentId, x.VolumeKey, x.Ts });
            e.HasIndex(x => x.Ts);
            e.HasOne<Agent>().WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Alert>(e =>
        {
            e.ToTable("alerts");
            e.HasKey(x => x.Id);
            e.Property(x => x.RuleKey).HasMaxLength(64);
            e.Property(x => x.Severity).HasMaxLength(16);
            e.Property(x => x.SubjectKey).HasMaxLength(255);
            e.Property(x => x.Title).HasMaxLength(500);
            e.Property(x => x.Details).HasColumnType("jsonb");
            e.Property(x => x.AcknowledgedBy).HasMaxLength(256);
            e.Property(x => x.Note).HasMaxLength(2000);
            e.HasIndex(x => x.OpenedAt);
            // Un solo avviso aperto per regola + endpoint + soggetto (docs/07-avvisi.md).
            e.HasIndex(x => new { x.RuleKey, x.AgentId, x.SubjectKey })
                .IsUnique()
                .HasFilter("resolved_at IS NULL");
            e.HasOne<Agent>().WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
