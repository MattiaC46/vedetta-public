using Vedetta.Agent.Core.Logging;

namespace Vedetta.Agent.Tests;

internal sealed class TestLog : IAgentLog
{
    public List<string> Lines { get; } = new();

    public void Debug(string message) => Lines.Add("DBG " + message);

    public void Info(string message) => Lines.Add("INF " + message);

    public void Warn(string message) => Lines.Add("AVV " + message);

    public void Error(string message, Exception? exception = null) => Lines.Add("ERR " + message);
}

internal sealed class TempDirectory : IDisposable
{
    public TempDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vedetta-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
