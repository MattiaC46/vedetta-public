using System.IO.Compression;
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

    [Fact]
    public void Package_zip_contains_script_and_agent_folder()
    {
        var root = Directory.CreateTempSubdirectory("vedetta-package-").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Agent"));
            File.WriteAllText(Path.Combine(root, "Install-VedettaAgent.ps1"), "# script");
            File.WriteAllText(Path.Combine(root, "Agent", "Vedetta.Agent.exe"), "exe");
            File.WriteAllText(Path.Combine(root, "Agent", "version.txt"), "0.2.0+abc1234\r\n");
            var package = new AgentPackage(root);

            Assert.True(package.IsAvailable);
            Assert.Equal("0.2.0+abc1234", package.Version);
            Assert.Equal("vedetta-agent-0.2.0-abc1234.zip", package.FileName);

            using var zip = new ZipArchive(new MemoryStream(package.GetZip()));
            Assert.Equal(
                new[] { "Agent/Vedetta.Agent.exe", "Agent/version.txt", "Install-VedettaAgent.ps1" },
                zip.Entries.Select(e => e.FullName).ToArray());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Package_is_unavailable_without_agent_folder()
    {
        var package = new AgentPackage(Path.Combine(Path.GetTempPath(), "vedetta-assente-" + Guid.NewGuid().ToString("N")));

        Assert.False(package.IsAvailable);
        Assert.Throws<InvalidOperationException>(() => package.GetZip());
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
