using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Vedetta.Server.Agents;

/// <summary>
/// Pacchetto dell'agent compilato nell'immagine Docker (cartella agent-package: Install-VedettaAgent.ps1 e Agent\),
/// scaricabile come zip dalla dashboard. Fuori dall'immagine (sviluppo, test) la cartella non c'è e il download non è disponibile.
/// </summary>
public sealed partial class AgentPackage
{
    public const string ConfigKey = "Vedetta:AgentPackagePath";

    private readonly string _root;
    private readonly Lazy<string?> _version;
    private readonly Lazy<byte[]> _zip;

    public AgentPackage(IConfiguration configuration)
        : this(configuration[ConfigKey] is { Length: > 0 } path ? path : Path.Combine(AppContext.BaseDirectory, "agent-package"))
    {
    }

    public AgentPackage(string root)
    {
        _root = root;
        _version = new Lazy<string?>(ReadVersion);
        _zip = new Lazy<byte[]>(BuildZip);
    }

    /// <summary>Contenuto di Agent\version.txt, null se il pacchetto manca o è incompleto.</summary>
    public string? Version => _version.Value;

    public bool IsAvailable => Version is not null;

    /// <summary>Nome dello zip, come quello di scripts/pacchetto-agent.sh: vedetta-agent-0.2.0-abc1234.zip.</summary>
    public string FileName => "vedetta-agent-" + UnsafeFileNameChars().Replace((Version ?? "0").Replace('+', '-'), "_") + ".zip";

    /// <summary>Zip creato alla prima richiesta e poi tenuto in memoria (il pacchetto non cambia finché gira l'immagine).</summary>
    public byte[] GetZip() =>
        IsAvailable ? _zip.Value : throw new InvalidOperationException("Pacchetto dell'agent non disponibile.");

    private string? ReadVersion()
    {
        var agentDir = Path.Combine(_root, "Agent");
        var versionFile = Path.Combine(agentDir, "version.txt");
        if (!File.Exists(Path.Combine(_root, "Install-VedettaAgent.ps1"))
            || !File.Exists(Path.Combine(agentDir, "Vedetta.Agent.exe"))
            || !File.Exists(versionFile))
        {
            return null;
        }

        var version = File.ReadLines(versionFile).FirstOrDefault()?.Trim();
        return string.IsNullOrEmpty(version) ? null : version;
    }

    private byte[] BuildZip()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var files = Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
                .Select(file => (file, entry: Path.GetRelativePath(_root, file).Replace(Path.DirectorySeparatorChar, '/')))
                .OrderBy(f => f.entry, StringComparer.Ordinal);
            foreach (var (file, entry) in files)
            {
                zip.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
            }
        }

        return buffer.ToArray();
    }

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex UnsafeFileNameChars();
}
