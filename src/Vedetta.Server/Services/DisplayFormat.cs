using System.Globalization;

namespace Vedetta.Server.Services;

/// <summary>Formattazione per interfaccia e messaggi: byte in GB/TB, percentuali, durate (CONTRIBUTING.md).</summary>
public static class DisplayFormat
{
    private const double Kb = 1024;
    private const double Mb = Kb * 1024;
    private const double Gb = Mb * 1024;
    private const double Tb = Gb * 1024;

    private static readonly CultureInfo Italian = CultureInfo.GetCultureInfo("it-IT");

    public static string Bytes(long bytes)
    {
        if (bytes <= 0)
        {
            return "0";
        }

        if (bytes >= Tb)
        {
            return (bytes / Tb).ToString("N2", Italian) + " TB";
        }

        if (bytes >= Gb)
        {
            return (bytes / Gb).ToString("N1", Italian) + " GB";
        }

        return bytes >= Mb
            ? (bytes / Mb).ToString("N0", Italian) + " MB"
            : (bytes / Kb).ToString("N0", Italian) + " KB";
    }

    public static string Percent(double value) => value.ToString("0.#", Italian) + "%";

    /// <summary>Percentuale occupata di un volume (0 se la dimensione è sconosciuta).</summary>
    public static double UsedPercent(long totalBytes, long freeBytes) =>
        totalBytes <= 0 ? 0 : Math.Round((totalBytes - Math.Clamp(freeBytes, 0, totalBytes)) * 100.0 / totalBytes, 1);

    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            span = TimeSpan.Zero;
        }

        if (span.TotalDays >= 1)
        {
            return $"{(int)span.TotalDays} g {span.Hours} h";
        }

        if (span.TotalHours >= 1)
        {
            return $"{(int)span.TotalHours} h {span.Minutes} min";
        }

        return span.TotalMinutes >= 1 ? $"{(int)span.TotalMinutes} min" : "meno di un minuto";
    }
}
