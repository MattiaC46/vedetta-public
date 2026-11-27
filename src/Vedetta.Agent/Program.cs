using System;
using System.ServiceProcess;
using System.Threading;
using Vedetta.Agent.Core;
using Vedetta.Agent.Service;

namespace Vedetta.Agent;

internal static class Program
{
    /// <summary>
    /// Senza argomenti parte come servizio Windows (VedettaAgent).
    /// --console: stessa logica in una finestra, utile per le prove (Ctrl+C per fermare).
    /// --version: stampa la versione.
    /// </summary>
    private static int Main(string[] args)
    {
        var mode = args.Length > 0 ? args[0].ToLowerInvariant() : string.Empty;
        if (mode == "--version")
        {
            Console.WriteLine(AgentInfo.Version);
            return 0;
        }

        if (mode == "--console")
        {
            return RunConsole();
        }

        ServiceBase.Run(new AgentService());
        return 0;
    }

    private static int RunConsole()
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        try
        {
            new AgentHost(echoToConsole: true).RunAsync(cancellation.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Errore: " + ex.Message);
            return 1;
        }

        return 0;
    }
}
