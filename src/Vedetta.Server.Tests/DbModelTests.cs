using Microsoft.EntityFrameworkCore;
using Vedetta.Server.Data;

namespace Vedetta.Server.Tests;

/// <summary>Controlla i nomi di tabelle e colonne (docs/05-database.md) senza collegarsi al database.</summary>
public class DbModelTests
{
    private static VedettaDbContext CreateContext() => new VedettaDbContextFactory().CreateDbContext(Array.Empty<string>());

    [Fact]
    public void Audit_log_uses_snake_case_names()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(AuditLogEntry));

        Assert.NotNull(entity);
        Assert.Equal("audit_log", entity!.GetTableName());
        Assert.Equal("user_name", entity.FindProperty(nameof(AuditLogEntry.UserName))!.GetColumnName());
        Assert.Equal("ts", entity.FindProperty(nameof(AuditLogEntry.Ts))!.GetColumnName());
        Assert.Equal("jsonb", entity.FindProperty(nameof(AuditLogEntry.Details))!.GetColumnType());
    }

    [Fact]
    public void Settings_table_has_key_as_primary_key()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(Setting));

        Assert.NotNull(entity);
        Assert.Equal("settings", entity!.GetTableName());
        Assert.Equal("updated_at", entity.FindProperty(nameof(Setting.UpdatedAt))!.GetColumnName());
        Assert.Equal(nameof(Setting.Key), Assert.Single(entity.FindPrimaryKey()!.Properties).Name);
    }

    [Theory]
    [InlineData(typeof(Agent), "agents")]
    [InlineData(typeof(AgentGroup), "agent_groups")]
    [InlineData(typeof(EnrollmentToken), "enrollment_tokens")]
    [InlineData(typeof(SnapshotLatest), "snapshot_latest")]
    [InlineData(typeof(VolumeMetric), "volume_metrics")]
    [InlineData(typeof(Alert), "alerts")]
    public void Phase_one_tables_have_the_documented_names(Type type, string table)
    {
        using var db = CreateContext();

        Assert.Equal(table, db.Model.FindEntityType(type)!.GetTableName());
    }

    [Fact]
    public void Agent_columns_follow_the_documentation()
    {
        using var db = CreateContext();
        var entity = db.Model.FindEntityType(typeof(Agent))!;

        Assert.Equal("api_key_hash", entity.FindProperty(nameof(Agent.ApiKeyHash))!.GetColumnName());
        Assert.Equal("last_seen_at", entity.FindProperty(nameof(Agent.LastSeenAt))!.GetColumnName());
        Assert.Equal("jsonb", entity.FindProperty(nameof(Agent.ConfigOverride))!.GetColumnType());
    }

    [Fact]
    public void Latest_snapshot_key_is_agent_and_type()
    {
        using var db = CreateContext();
        var key = db.Model.FindEntityType(typeof(SnapshotLatest))!.FindPrimaryKey()!;

        Assert.Equal(new[] { nameof(SnapshotLatest.AgentId), nameof(SnapshotLatest.Type) }, key.Properties.Select(p => p.Name));
    }

    [Fact]
    public void Only_one_open_alert_per_rule_agent_and_subject()
    {
        using var db = CreateContext();
        var index = db.Model.FindEntityType(typeof(Alert))!.GetIndexes().Single(i => i.IsUnique);

        Assert.Equal(new[] { nameof(Alert.RuleKey), nameof(Alert.AgentId), nameof(Alert.SubjectKey) }, index.Properties.Select(p => p.Name));
        Assert.Equal("resolved_at IS NULL", index.GetFilter());
    }
}
