using System.Globalization;

namespace Vedetta.Server.Services;

/// <summary>Conversione UTC ↔ fuso di visualizzazione (Vedetta:TimeZone, predefinito Europe/Rome).</summary>
public sealed class TimeDisplay
{
    private readonly TimeZoneInfo _zone;

    public TimeDisplay(IConfiguration configuration, ILogger<TimeDisplay> logger)
    {
        var id = configuration["Vedetta:TimeZone"];
        if (string.IsNullOrWhiteSpace(id))
        {
            id = "Europe/Rome";
        }

        try
        {
            _zone = TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            logger.LogWarning("Fuso orario {TimeZone} non trovato: le date sono mostrate in UTC", id);
            _zone = TimeZoneInfo.Utc;
        }
    }

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    public string Format(DateTime utc) =>
        ToLocal(utc).ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Data e ora senza secondi, per tabelle e titoli degli avvisi.</summary>
    public string FormatMinutes(DateTime utc) =>
        ToLocal(utc).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    public string FormatDate(DateTime utc) =>
        ToLocal(utc).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Data "aaaa-mm-gg" (input type=date) → mezzanotte locale di quel giorno, in UTC.</summary>
    public bool TryParseLocalDate(string? value, out DateTime startUtc)
    {
        startUtc = default;
        if (!DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return false;
        }

        startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified), _zone);
        return true;
    }

    /// <summary>Oggi nel fuso di visualizzazione, formato "aaaa-mm-gg" (valore per input type=date).</summary>
    public string TodayIso(DateTime utcNow) =>
        ToLocal(utcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
