using System;
using System.Collections.Generic;
using Microsoft.Win32;
using Vedetta.Agent.Core.Settings;

namespace Vedetta.Agent.Config;

/// <summary>Legge la configurazione locale dal registro, vista a 64 bit (docs/02-agent.md).</summary>
internal sealed class RegistrySettingsReader
{
    public const string PolicyKey = @"SOFTWARE\Policies\Vedetta\Agent";
    public const string LocalKey = @"SOFTWARE\Vedetta\Agent";

    public LocalSettings Read() =>
        LocalSettings.Resolve(ReadKey(PolicyKey), ReadKey(LocalKey));

    private static Dictionary<string, string?> ReadKey(string path)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(path);
            if (key == null)
            {
                return values;
            }

            foreach (var name in LocalSettings.ValueNames)
            {
                values[name] = key.GetValue(name) as string;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is System.IO.IOException)
        {
            // Chiave non leggibile: come se non ci fosse.
        }

        return values;
    }
}
