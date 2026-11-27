using System;
using System.IO;
using System.Text;
using System.Text.Json;
using Vedetta.Agent.Core.Json;
using Vedetta.Agent.Core.Logging;

namespace Vedetta.Agent.Core.State;

/// <summary>Lettura e scrittura di state.json; la scrittura passa da un file temporaneo per non lasciarlo a metà.</summary>
public sealed class StateStore
{
    private readonly string _path;
    private readonly IAgentLog _log;

    public StateStore(string path, IAgentLog log)
    {
        _path = path;
        _log = log;
    }

    public AgentState Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return new AgentState();
            }

            var state = AgentJson.Deserialize<AgentState>(File.ReadAllText(_path, Encoding.UTF8));
            return state ?? new AgentState();
        }
        catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
        {
            _log.Error("Impossibile leggere " + _path + ": riparto senza stato (l'agent si registrerà di nuovo)", ex);
            return new AgentState();
        }
    }

    public void Save(AgentState state)
    {
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory!);
        }

        var temp = _path + ".tmp";
        File.WriteAllBytes(temp, AgentJson.SerializeToUtf8(state));
        if (File.Exists(_path))
        {
            File.Replace(temp, _path, null);
        }
        else
        {
            File.Move(temp, _path);
        }
    }
}
