using System.Collections.Generic;
using System.Threading;

namespace Vedetta.Agent.Core.Collectors;

/// <summary>
/// Un collettore (docs/02-agent.md): legge dati della macchina e li restituisce; non esegue
/// mai comandi ricevuti dal server.
/// </summary>
public interface ICollector
{
    /// <summary>Tipo di snapshot (SnapshotTypes).</summary>
    string Type { get; }

    int SchemaVersion { get; }

    /// <summary>Falso se sulla macchina il collettore non ha senso (es. Hyper-V senza il ruolo).</summary>
    bool IsApplicable();

    /// <summary>Raccoglie i dati. Gli errori non bloccanti vanno in context.Errors; un'eccezione = raccolta fallita.</summary>
    object Collect(CollectorContext context, CancellationToken cancellationToken);
}

public sealed class CollectorContext
{
    private readonly object _lock = new object();
    private readonly List<string> _errors = new List<string>();

    public void AddError(string message)
    {
        lock (_lock)
        {
            _errors.Add(message);
        }
    }

    public List<string> GetErrors()
    {
        lock (_lock)
        {
            return new List<string>(_errors);
        }
    }
}
