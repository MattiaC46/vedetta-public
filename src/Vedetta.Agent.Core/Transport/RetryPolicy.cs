using System;

namespace Vedetta.Agent.Core.Transport;

/// <summary>Attesa crescente tra i tentativi falliti: 5 s, 30 s, 2 min, poi 10 min (docs/02-agent.md).</summary>
public static class RetryPolicy
{
    private static readonly TimeSpan[] Delays =
    {
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
    };

    /// <param name="consecutiveFailures">Numero di fallimenti consecutivi (1 = primo fallimento).</param>
    public static TimeSpan GetDelay(int consecutiveFailures)
    {
        var index = Math.Max(0, Math.Min(consecutiveFailures - 1, Delays.Length - 1));
        return Delays[index];
    }
}
