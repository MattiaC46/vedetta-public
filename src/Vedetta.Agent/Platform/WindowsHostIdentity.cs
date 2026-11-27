using System;
using Microsoft.Win32;
using Vedetta.Agent.Core.Logging;
using Vedetta.Agent.Core.Runtime;

namespace Vedetta.Agent.Platform;

/// <summary>Identità della macchina letta una volta all'avvio (docs/02-agent.md).</summary>
internal sealed class WindowsHostIdentity : IHostIdentity
{
    private DateTime? _lastBootUtc;

    private WindowsHostIdentity()
    {
        Hostname = Environment.MachineName;
    }

    public string Hostname { get; private set; }

    public string? Domain { get; private set; }

    public string? MachineGuid { get; private set; }

    public string? ComputerSid { get; private set; }

    public string? OsCaption { get; private set; }

    public string? OsBuild { get; private set; }

    public long GetUptimeSeconds() =>
        _lastBootUtc.HasValue ? Math.Max(0, (long)(DateTime.UtcNow - _lastBootUtc.Value).TotalSeconds) : 0;

    public static WindowsHostIdentity Create(IAgentLog log)
    {
        var identity = new WindowsHostIdentity();

        try
        {
            var cs = Wmi.First(Wmi.Cimv2, "SELECT Domain, PartOfDomain FROM Win32_ComputerSystem");
            if (cs != null && cs.GetBool("PartOfDomain") == true)
            {
                identity.Domain = cs.GetString("Domain");
            }
        }
        catch (Exception ex)
        {
            log.Warn("Lettura del dominio non riuscita: " + ex.Message);
        }

        try
        {
            var os = Wmi.First(Wmi.Cimv2, "SELECT Caption, BuildNumber, LastBootUpTime FROM Win32_OperatingSystem");
            if (os != null)
            {
                identity.OsCaption = os.GetString("Caption");
                identity.OsBuild = FullBuild(os.GetString("BuildNumber"));
                identity._lastBootUtc = os.GetDateTimeUtc("LastBootUpTime");
            }
        }
        catch (Exception ex)
        {
            log.Warn("Lettura del sistema operativo non riuscita: " + ex.Message);
        }

        identity.MachineGuid = ReadMachineGuid(log);
        identity.ComputerSid = ReadComputerSid(log);
        return identity;
    }

    /// <summary>Build completa con UBR (es. 20348.2849) da HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion.</summary>
    public static string? FullBuild(string? buildNumber)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var build = key?.GetValue("CurrentBuildNumber") as string ?? buildNumber;
            var ubr = key?.GetValue("UBR");
            return ubr is int value && build != null ? build + "." + value : build;
        }
        catch (Exception)
        {
            return buildNumber;
        }
    }

    private static string? ReadMachineGuid(IAgentLog log)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            return key?.GetValue("MachineGuid") as string;
        }
        catch (Exception ex)
        {
            log.Warn("Lettura di MachineGuid non riuscita: " + ex.Message);
            return null;
        }
    }

    /// <summary>SID della macchina: quello dell'account Administrator locale (RID 500) senza il RID. Facoltativo.</summary>
    private static string? ReadComputerSid(IAgentLog log)
    {
        try
        {
            var account = Wmi.First(Wmi.Cimv2, "SELECT SID FROM Win32_UserAccount WHERE LocalAccount = TRUE AND SID LIKE 'S-1-5-21-%-500'");
            var sid = account?.GetString("SID");
            return sid != null && sid.EndsWith("-500", StringComparison.Ordinal) ? sid.Substring(0, sid.Length - 4) : null;
        }
        catch (Exception ex)
        {
            log.Debug("SID della macchina non disponibile: " + ex.Message);
            return null;
        }
    }
}
