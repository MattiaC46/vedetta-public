using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Vedetta.Agent.Core.Logging;

/// <summary>
/// Log su file giornaliero agent-AAAAMMGG.log con conservazione di 14 giorni (docs/02-agent.md).
/// Orari locali, perché il file lo legge l'amministratore sulla macchina.
/// </summary>
public sealed class FileLog : IAgentLog
{
    private readonly object _lock = new object();
    private readonly string _directory;
    private readonly int _retentionDays;
    private readonly Func<DateTime> _now;
    private readonly Action<string>? _echo;
    private DateTime _lastCleanupDay = DateTime.MinValue;

    public FileLog(string directory, bool debugEnabled, int retentionDays = 14, Func<DateTime>? localNow = null, Action<string>? echo = null)
    {
        _directory = directory;
        DebugEnabled = debugEnabled;
        _retentionDays = retentionDays;
        _now = localNow ?? (() => DateTime.Now);
        _echo = echo;
    }

    public bool DebugEnabled { get; set; }

    public void Debug(string message)
    {
        if (DebugEnabled)
        {
            Write("DBG", message, null);
        }
    }

    public void Info(string message) => Write("INF", message, null);

    public void Warn(string message) => Write("AVV", message, null);

    public void Error(string message, Exception? exception = null) => Write("ERR", message, exception);

    public string CurrentFile => Path.Combine(_directory, FileName(_now()));

    private static string FileName(DateTime day) => "agent-" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log";

    private void Write(string level, string message, Exception? exception)
    {
        var now = _now();
        var line = now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " [" + level + "] " + message;
        if (exception != null)
        {
            line += " | " + exception.GetType().Name + ": " + exception.Message;
            if (DebugEnabled)
            {
                line += Environment.NewLine + exception;
            }
        }

        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(_directory);
                File.AppendAllText(Path.Combine(_directory, FileName(now)), line + Environment.NewLine, Encoding.UTF8);
                if (now.Date != _lastCleanupDay)
                {
                    _lastCleanupDay = now.Date;
                    Cleanup(now.Date);
                }
            }
            catch (IOException)
            {
                // Il log non deve mai fermare l'agent.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        _echo?.Invoke(line);
    }

    private void Cleanup(DateTime today)
    {
        var limit = today.AddDays(-_retentionDays);
        foreach (var file in Directory.GetFiles(_directory, "agent-*.log"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (name.Length != 14)
            {
                continue;
            }

            if (DateTime.TryParseExact(name.Substring(6), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                && day < limit)
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
    }
}
