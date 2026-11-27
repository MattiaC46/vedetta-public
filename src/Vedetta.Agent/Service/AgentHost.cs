using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Vedetta.Agent.Collectors;
using Vedetta.Agent.Config;
using Vedetta.Agent.Platform;
using Vedetta.Agent.Security;
using Vedetta.Agent.Transport;
using Vedetta.Agent.Core.Collectors;
using Vedetta.Agent.Core.Logging;
using Vedetta.Agent.Core.Runtime;
using Vedetta.Agent.Core.State;
using Vedetta.Agent.Core.Transport;

namespace Vedetta.Agent.Service;

/// <summary>Composizione dell'agent: percorsi di docs/02-agent.md e implementazioni Windows.</summary>
internal sealed class AgentHost
{
    private readonly bool _echoToConsole;

    public AgentHost(bool echoToConsole)
    {
        _echoToConsole = echoToConsole;
    }

    public static string DataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Vedetta");

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var logs = Path.Combine(DataDirectory, "Logs");
        var queueDirectory = Path.Combine(DataDirectory, "Queue");
        // Prima di qualsiasi scrittura: se la cartella non è sicura l'agent non parte (eccezione al servizio).
        DataDirectoryGuard.Secure(DataDirectory, "Logs", "Queue");

        var settingsReader = new RegistrySettingsReader();
        var initial = settingsReader.Read();
        var log = new FileLog(logs, initial.DebugLog, echo: _echoToConsole ? Console.WriteLine : (Action<string>?)null);

        // TLS 1.2 esplicito su .NET Framework (docs/02-agent.md).
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

        try
        {
            var host = WindowsHostIdentity.Create(log);
            var dependencies = new AgentDependencies(
                log,
                () =>
                {
                    var current = settingsReader.Read();
                    log.DebugEnabled = current.DebugLog;
                    return current;
                },
                host,
                new StateStore(Path.Combine(DataDirectory, "state.json"), log),
                new DpapiProtector(),
                new OfflineQueue(queueDirectory, log),
                settings => new AgentApiClient(new Uri(settings.ServerUrl!), PinnedHandlerFactory.Create(settings, DataDirectory, log)),
                new ICollector[] { new SystemCollector(), new VolumesCollector() });

            await new AgentRunner(dependencies).RunAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            log.Error("Errore fatale all'avvio dell'agent", ex);
            throw;
        }
    }
}
