using System;
using System.Collections.Generic;

namespace Vedetta.Agent.Core.Runtime;

/// <summary>Quando deve girare ogni collettore. Dopo un Reset tutti partono subito (avvio, approvazione).</summary>
public sealed class CollectorSchedule
{
    private readonly Dictionary<string, DateTime> _next = new Dictionary<string, DateTime>(StringComparer.Ordinal);

    public bool IsDue(string type, DateTime utcNow) =>
        !_next.TryGetValue(type, out var next) || utcNow >= next;

    public void MarkRun(string type, DateTime utcNow, int intervalSeconds) =>
        _next[type] = utcNow.AddSeconds(intervalSeconds);

    /// <summary>Un intervallo più corto ricevuto con la nuova configurazione vale subito.</summary>
    public void Shorten(string type, DateTime utcNow, int intervalSeconds)
    {
        if (_next.TryGetValue(type, out var next) && next > utcNow.AddSeconds(intervalSeconds))
        {
            _next[type] = utcNow.AddSeconds(intervalSeconds);
        }
    }

    public void Reset() => _next.Clear();
}
