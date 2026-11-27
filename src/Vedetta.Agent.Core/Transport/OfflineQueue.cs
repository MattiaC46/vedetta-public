using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Vedetta.Agent.Core.Logging;

namespace Vedetta.Agent.Core.Transport;

/// <summary>
/// Coda offline su disco (C:\ProgramData\Vedetta\Queue): ogni invio fallito diventa un file JSON.
/// Oltre il limite (200 MB) si scartano prima gli snapshot vecchi di un tipo che ne ha altri più recenti,
/// poi i file più vecchi (docs/02-agent.md).
/// </summary>
public sealed class OfflineQueue
{
    public const long DefaultMaxBytes = 200L * 1024 * 1024;

    private static int _sequence;
    private readonly string _directory;
    private readonly long _maxBytes;
    private readonly IAgentLog _log;
    private readonly Func<DateTime> _utcNow;

    public OfflineQueue(string directory, IAgentLog log, long maxBytes = DefaultMaxBytes, Func<DateTime>? utcNow = null)
    {
        _directory = directory;
        _log = log;
        _maxBytes = maxBytes;
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        Directory.CreateDirectory(_directory);
    }

    public int Count => Directory.GetFiles(_directory, "*.json").Length;

    /// <param name="kind">Per ora solo "snapshot" (in fase 3 anche "events").</param>
    /// <param name="type">Tipo di snapshot, senza trattini.</param>
    public void Enqueue(string kind, string type, byte[] json)
    {
        var sequence = (Interlocked.Increment(ref _sequence) & 0x7FFFFFFF) % 10000;
        var name = _utcNow().ToString("yyyyMMddHHmmssfff") + "-" + sequence.ToString("D4") + "-" + kind + "-" + type + ".json";
        File.WriteAllBytes(Path.Combine(_directory, name), json);
        EnforceLimit();
    }

    /// <summary>Elementi più vecchi per primi.</summary>
    public IReadOnlyList<QueueItem> Peek(int max) =>
        List().Take(max).ToList();

    public byte[] Read(QueueItem item) => File.ReadAllBytes(item.Path);

    public void Remove(QueueItem item)
    {
        try
        {
            File.Delete(item.Path);
        }
        catch (IOException ex)
        {
            _log.Warn("Impossibile eliminare dalla coda " + item.Path + ": " + ex.Message);
        }
    }

    private List<QueueItem> List() =>
        Directory.GetFiles(_directory, "*.json")
            .Select(QueueItem.FromPath)
            .Where(i => i != null)
            .Select(i => i!)
            .OrderBy(i => i.FileName, StringComparer.Ordinal)
            .ToList();

    private void EnforceLimit()
    {
        var items = List();
        var total = items.Sum(i => i.Size);
        var dropped = 0;
        while (total > _maxBytes && items.Count > 0)
        {
            // Snapshot più vecchio di un tipo che ha anche un elemento più recente: conta solo l'ultimo.
            var victim = items
                .Where(i => i.Kind == "snapshot")
                .GroupBy(i => i.Type)
                .Where(g => g.Count() > 1)
                .Select(g => g.First())
                .OrderBy(i => i.FileName, StringComparer.Ordinal)
                .FirstOrDefault() ?? items[0];

            Remove(victim);
            items.Remove(victim);
            total -= victim.Size;
            dropped++;
        }

        if (dropped > 0)
        {
            _log.Warn("Coda offline oltre il limite di " + (_maxBytes / (1024 * 1024)) + " MB: scartati " + dropped + " elementi vecchi");
        }
    }
}

public sealed class QueueItem
{
    private QueueItem(string path, string fileName, string kind, string type, long size)
    {
        Path = path;
        FileName = fileName;
        Kind = kind;
        Type = type;
        Size = size;
    }

    public string Path { get; }

    public string FileName { get; }

    public string Kind { get; }

    public string Type { get; }

    public long Size { get; }

    internal static QueueItem? FromPath(string path)
    {
        var fileName = System.IO.Path.GetFileName(path);
        var parts = System.IO.Path.GetFileNameWithoutExtension(path).Split('-');
        if (parts.Length != 4)
        {
            return null;
        }

        long size;
        try
        {
            size = new FileInfo(path).Length;
        }
        catch (IOException)
        {
            return null;
        }

        return new QueueItem(path, fileName, parts[2], parts[3], size);
    }
}
