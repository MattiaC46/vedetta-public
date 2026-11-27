using System;
using System.Collections.Generic;

namespace Vedetta.Contracts.Snapshots;

/// <summary>POST /snapshots: involucro comune a tutti i tipi di snapshot.</summary>
public class SnapshotEnvelope
{
    /// <summary>Uno dei valori di <see cref="SnapshotTypes"/>.</summary>
    public string Type { get; set; } = string.Empty;

    public int SchemaVersion { get; set; }

    public DateTime CollectedAtUtc { get; set; }

    public long DurationMs { get; set; }

    /// <summary>Errori del collettore (testo per l'amministratore). Con un errore bloccante Data è null.</summary>
    public List<string> Errors { get; set; } = new List<string>();

    /// <summary>Dati del tipo indicato (es. <see cref="VolumesSnapshot"/>); null se la raccolta è fallita.</summary>
    public object? Data { get; set; }
}
