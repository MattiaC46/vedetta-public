using Vedetta.Server.Agents;

namespace Vedetta.Server.Tests;

public class AgentDownloadTests
{
    [Fact]
    public void Install_script_is_embedded_byte_for_byte()
    {
        using var stream = typeof(AgentDownloadEndpoints).Assembly
            .GetManifestResourceStream(AgentDownloadEndpoints.InstallScriptResource);
        Assert.NotNull(stream);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);

        var expected = File.ReadAllBytes(Path.Combine(FindRepositoryRoot(), "deploy", "agent", "Install-VedettaAgent.ps1"));

        Assert.Equal(expected, copy.ToArray());
    }

    private static string FindRepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Vedetta.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Radice del repository non trovata.");
    }
}
