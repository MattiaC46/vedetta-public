using System;

namespace Vedetta.Agent.Core.Logging;

/// <summary>Log dell'agent, in italiano, letto dall'amministratore (docs/02-agent.md).</summary>
public interface IAgentLog
{
    void Debug(string message);

    void Info(string message);

    void Warn(string message);

    void Error(string message, Exception? exception = null);
}
