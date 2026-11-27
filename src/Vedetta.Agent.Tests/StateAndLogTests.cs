using Vedetta.Agent.Core.Logging;
using Vedetta.Agent.Core.State;
using Vedetta.Contracts.Config;

namespace Vedetta.Agent.Tests;

public class StateAndLogTests
{
    [Fact]
    public void State_is_saved_and_loaded()
    {
        using var dir = new TempDirectory();
        var store = new StateStore(Path.Combine(dir.Path, "state.json"), new TestLog());

        store.Save(new AgentState { AgentId = "a1", ProtectedApiKey = "cifrata", Approved = true, Config = new AgentConfig { ConfigVersion = 5 } });
        store.Save(new AgentState { AgentId = "a2", ProtectedApiKey = "cifrata", Approved = true, Config = new AgentConfig { ConfigVersion = 6 } });
        var loaded = store.Load();

        Assert.Equal("a2", loaded.AgentId);
        Assert.True(loaded.HasIdentity);
        Assert.Equal(6, loaded.Config!.ConfigVersion);
        Assert.Contains("\"agentId\"", File.ReadAllText(Path.Combine(dir.Path, "state.json")));
    }

    [Fact]
    public void Corrupted_state_starts_over()
    {
        using var dir = new TempDirectory();
        var file = Path.Combine(dir.Path, "state.json");
        File.WriteAllText(file, "{non json");
        var log = new TestLog();

        var state = new StateStore(file, log).Load();

        Assert.False(state.HasIdentity);
        Assert.Contains(log.Lines, l => l.StartsWith("ERR"));
    }

    [Fact]
    public void Clearing_the_identity_forgets_key_and_config()
    {
        var state = new AgentState { AgentId = "a", ProtectedApiKey = "k", Approved = true, EnrolledServerUrl = "https://x", Config = new AgentConfig() };

        state.ClearIdentity();

        Assert.False(state.HasIdentity);
        Assert.False(state.Approved);
        Assert.Null(state.Config);
        Assert.Null(state.EnrolledServerUrl);
    }

    [Fact]
    public void Log_writes_daily_files_and_removes_old_ones()
    {
        using var dir = new TempDirectory();
        var old = Path.Combine(dir.Path, "agent-20260901.log");
        var recent = Path.Combine(dir.Path, "agent-20261020.log");
        File.WriteAllText(old, "vecchio");
        File.WriteAllText(recent, "recente");
        var now = new DateTime(2026, 10, 26, 9, 30, 0);
        var log = new FileLog(dir.Path, debugEnabled: false, retentionDays: 14, localNow: () => now);

        log.Info("Avvio");
        log.Debug("non scritto");

        var today = Path.Combine(dir.Path, "agent-20261026.log");
        var text = File.ReadAllText(today);
        Assert.Contains("[INF] Avvio", text);
        Assert.DoesNotContain("non scritto", text);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }
}
