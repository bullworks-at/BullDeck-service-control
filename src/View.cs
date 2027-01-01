using System.Globalization;
using System.Security;
using System.Text;

namespace ServiceControl;

/// <summary>Was eine Taste zeigt: Hintergrund (null = keiner), Name oben, Zustand darunter.</summary>
public sealed record KeyView(string? Bg, string Caption, string Value, string Sub = "");

public static class View
{
    public const string Green = "#2E7D32", Red = "#B3261E", Busy = "#5C6470";

    /// <param name="pending">nach einem Tastendruck: true = startet, false = stoppt, null = nichts läuft</param>
    public static KeyView For(string kind, string name, string title, RunState state, bool? pending)
    {
        var caption = title.Length > 0 ? title : name.Length > 0 ? (kind == Watch.Process ? Watch.ProcessName(name) : name) : "Service Control";
        if (name.Length == 0) return new KeyView(null, caption, "einrichten", kind == Watch.Process ? "Prozess wählen" : "Dienst wählen");
        // Läuft schon das Gewünschte, ist der Tastendruck erledigt
        if (pending == true && state != RunState.Running || state == RunState.Starting) return new KeyView(Busy, caption, "startet …");
        if (pending == false && state != RunState.Stopped || state == RunState.Stopping) return new KeyView(Busy, caption, "stoppt …");
        return state switch
        {
            RunState.Running  => new KeyView(Green, caption, "läuft"),
            RunState.Stopped  => new KeyView(Red, caption, "gestoppt"),
            RunState.NotFound => new KeyView(null, caption, "nicht gefunden", "Dienst fehlt"),
            _                 => new KeyView(null, caption, "?", "unbekannt"),
        };
    }

    /// <summary>Soll ein Tastendruck starten (true), stoppen (false) oder nichts tun (null)?</summary>
    public static bool? ActionFor(RunState state) => state switch
    {
        RunState.Running => false,
        RunState.Stopped => true,
        _ => null,
    };
}

/// <summary>Tastenbilder als SVG (144 × 144).</summary>
public static class KeyImages
{
    public static string Svg(KeyView v)
    {
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' width='144' height='144' viewBox='0 0 144 144'>");
        if (v.Bg != null) sb.Append("<rect width='144' height='144' fill='").Append(v.Bg).Append("'/>");
        var fg = "#FFFFFF"; var muted = v.Bg != null ? "#FFFFFF" : "#9AA0A8";
        // Name oben, bei Bedarf auf zwei Zeilen
        var cap = v.Caption;
        if (cap.Length > 12 && cap.LastIndexOfAny([' ', '-', '_', '.'], Math.Min(cap.Length - 1, 12)) is int cut and > 2)
        {
            sb.Append(Text(Fit(cap[..cut], 12), 72, 32, 19, fg, "600"));
            sb.Append(Text(Fit(cap[(cut + 1)..], 12), 72, 54, 19, fg, "600"));
        }
        else sb.Append(Text(Fit(cap, 12), 72, 40, 20, fg, "600"));
        var val = Fit(v.Value, 12);
        sb.Append(Text(val, 72, 94, val.Length <= 6 ? 30 : val.Length <= 9 ? 24 : 19, fg, "700"));
        if (v.Sub.Length > 0) sb.Append(Text(Fit(v.Sub, 16), 72, 122, 15, muted, "600"));
        return sb.Append("</svg>").ToString();
    }

    static string Fit(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    static string Text(string s, float x, float y, float size, string fill, string weight) =>
        $"<text x='{F(x)}' y='{F(y)}' font-family='Segoe UI, Arial, sans-serif' font-size='{F(size)}' font-weight='{weight}' fill='{fill}' text-anchor='middle'>{SecurityElement.Escape(s)}</text>";

    static string F(float f) => f.ToString("0.#", CultureInfo.InvariantCulture);

    public static string DataUrl(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
}
