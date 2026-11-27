using System.Globalization;
using System.Net;
using System.Text;
using Vedetta.Server.Services;

namespace Vedetta.Server.Components.Shared;

/// <summary>Punto del grafico storico: istante (UTC) e percentuale occupata.</summary>
public readonly record struct ChartPoint(DateTime Ts, double Percent);

/// <summary>
/// SVG del grafico di occupazione di un volume. Costruito in C# (e non in Razor) perché il tag &lt;text&gt;
/// dell'SVG ha un significato speciale nei blocchi di codice Razor. Tutti i testi sono codificati.
/// </summary>
public static class VolumeChartSvg
{
    private const int Width = 720;
    private const int Height = 200;
    private const int Left = 42;
    private const int Right = 10;
    private const int Top = 10;
    private const int Bottom = 26;

    public static string Render(string caption, IReadOnlyList<ChartPoint> points, DateTime from, DateTime to, double warning, double critical, Func<DateTime, string> formatTime)
    {
        var sb = new StringBuilder();
        sb.Append("<svg viewBox=\"0 0 ").Append(Width).Append(' ').Append(Height)
            .Append("\" role=\"img\" aria-label=\"").Append(Encode("Andamento dell'occupazione di " + caption)).Append("\">");

        foreach (var level in new[] { 0, 25, 50, 75, 100 })
        {
            Line(sb, "grid", Y(level));
            sb.Append("<text x=\"").Append(Left - 6).Append("\" y=\"").Append(F(Y(level) + 4))
                .Append("\" text-anchor=\"end\">").Append(level).Append("%</text>");
        }

        Line(sb, "limit-warning", Y(warning));
        Line(sb, "limit-critical", Y(critical));

        if (points.Count >= 2)
        {
            var line = string.Join(" ", points.Select(p => F(X(p.Ts, from, to)) + "," + F(Y(p.Percent))));
            var area = F(X(points[0].Ts, from, to)) + "," + F(Y(0)) + " " + line + " " + F(X(points[^1].Ts, from, to)) + "," + F(Y(0));
            sb.Append("<polygon class=\"area\" points=\"").Append(area).Append("\"/>");
            sb.Append("<polyline class=\"series\" points=\"").Append(line).Append("\"><title>")
                .Append(Encode("Ultimo valore: " + DisplayFormat.Percent(points[^1].Percent))).Append("</title></polyline>");
        }

        sb.Append("<text x=\"").Append(Left).Append("\" y=\"").Append(Height - 6).Append("\" text-anchor=\"start\">")
            .Append(Encode(formatTime(from))).Append("</text>");
        sb.Append("<text x=\"").Append(Width - Right).Append("\" y=\"").Append(Height - 6).Append("\" text-anchor=\"end\">")
            .Append(Encode(formatTime(to))).Append("</text>");
        sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>Riduce la serie a circa maxPoints punti tenendo il valore massimo di ogni intervallo (il più prudente).</summary>
    public static List<ChartPoint> Downsample(IReadOnlyList<ChartPoint> points, int maxPoints)
    {
        if (points.Count <= maxPoints || maxPoints < 2)
        {
            return points.ToList();
        }

        var result = new List<ChartPoint>(maxPoints);
        var bucket = (double)points.Count / maxPoints;
        for (var i = 0; i < maxPoints; i++)
        {
            var start = (int)(i * bucket);
            var end = Math.Min(points.Count, (int)((i + 1) * bucket));
            if (end <= start)
            {
                continue;
            }

            var slice = points.Skip(start).Take(end - start).ToList();
            var max = slice.MaxBy(p => p.Percent);
            result.Add(new ChartPoint(slice[^1].Ts, max.Percent));
        }

        return result;
    }

    private static void Line(StringBuilder sb, string cssClass, double y) =>
        sb.Append("<line class=\"").Append(cssClass).Append("\" x1=\"").Append(Left).Append("\" x2=\"").Append(Width - Right)
            .Append("\" y1=\"").Append(F(y)).Append("\" y2=\"").Append(F(y)).Append("\"/>");

    private static double X(DateTime ts, DateTime from, DateTime to)
    {
        var span = (to - from).TotalSeconds;
        var ratio = span <= 0 ? 0 : Math.Clamp((ts - from).TotalSeconds / span, 0, 1);
        return Left + ratio * (Width - Left - Right);
    }

    private static double Y(double percent) =>
        Top + (100 - Math.Clamp(percent, 0, 100)) / 100 * (Height - Top - Bottom);

    private static string F(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    private static string Encode(string text) => WebUtility.HtmlEncode(text);
}
