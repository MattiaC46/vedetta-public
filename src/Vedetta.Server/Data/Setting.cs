namespace Vedetta.Server.Data;

/// <summary>Impostazione modificabile dalla dashboard (tabella settings, docs/05-database.md).</summary>
public class Setting
{
    public string Key { get; set; } = string.Empty;

    /// <summary>Valore in JSON (colonna jsonb).</summary>
    public string Value { get; set; } = "null";

    /// <summary>Ultima modifica, sempre in UTC.</summary>
    public DateTime UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}
