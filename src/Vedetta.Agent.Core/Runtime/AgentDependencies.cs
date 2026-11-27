using System;
using System.Collections.Generic;
using Vedetta.Agent.Core.Collectors;
using Vedetta.Agent.Core.Logging;
using Vedetta.Agent.Core.Settings;
using Vedetta.Agent.Core.State;
using Vedetta.Agent.Core.Transport;

namespace Vedetta.Agent.Core.Runtime;

/// <summary>Dipendenze del ciclo dell'agent: le implementazioni Windows stanno in Vedetta.Agent.</summary>
public sealed class AgentDependencies
{
    public AgentDependencies(
        IAgentLog log,
        Func<LocalSettings> readSettings,
        IHostIdentity host,
        StateStore stateStore,
        ISecretProtector protector,
        OfflineQueue queue,
        Func<LocalSettings, AgentApiClient> createClient,
        IReadOnlyList<ICollector> collectors)
    {
        Log = log;
        ReadSettings = readSettings;
        Host = host;
        StateStore = stateStore;
        Protector = protector;
        Queue = queue;
        CreateClient = createClient;
        Collectors = collectors;
    }

    public IAgentLog Log { get; }

    public Func<LocalSettings> ReadSettings { get; }

    public IHostIdentity Host { get; }

    public StateStore StateStore { get; }

    public ISecretProtector Protector { get; }

    public OfflineQueue Queue { get; }

    /// <summary>Crea il client HTTP (con pinning). Può lanciare eccezioni, es. radice non scaricabile.</summary>
    public Func<LocalSettings, AgentApiClient> CreateClient { get; }

    public IReadOnlyList<ICollector> Collectors { get; }

    public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    /// <summary>Attesa tra due giri del ciclo principale.</summary>
    public TimeSpan Tick { get; set; } = TimeSpan.FromSeconds(5);
}
