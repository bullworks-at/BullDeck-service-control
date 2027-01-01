using System.Globalization;
using System.Security;
using System.Text;

namespace ServiceControl;

/// <summary>Was eine Taste zeigt: Hintergrund (null = keiner), Name oben, Zustand darunter.</summary>
public sealed record KeyView(string? Bg, string Caption, string Value, string Sub = "", string Label = "", string LabelColor = "#FFFFFF");

public static class View
{
    public const string Green = "#2E7D32", Red = "#B3261E", Busy = "#5C6470";

    /// <param name="pending">nach einem Tastendruck: true = startet, false = stoppt, null = nichts läuft</param>
    public static KeyView For(string kind, string name, string title, RunState state, bool? pending, string titleColor = "#FFFFFF")
    {
        var v = ForInner(kind, name, title, state, pending);
        return title.Trim().Length > 0 && v.Value.Length == 0 ? v with { Label = title, LabelColor = titleColor } : v;
    }

    static KeyView ForInner(string kind, string name, string title, RunState state, bool? pending)
    {
        // Eigener Anzeigetext ersetzt den Namen (wird wie bei normalen BullDeck-Tasten groß und mittig gezeichnet)
        var caption = title.Trim().Length > 0 ? "" : name.Length == 0 ? "Service Control" : kind switch
        {
            Watch.Process => Watch.ProcessName(name),
            Watch.Port => Watch.ParsePort(name) is int p ? $"Port {p}" : name,
            _ => name,
        };
        if (name.Length == 0) return new KeyView(null, caption, "einrichten", kind switch { Watch.Process => "Prozess wählen", Watch.Port => "Port wählen", _ => "Dienst wählen" });
        // Läuft schon das Gewünschte, ist der Tastendruck erledigt
        if (pending == true && state != RunState.Running || state == RunState.Starting) return new KeyView(Busy, caption, "");
        if (pending == false && state != RunState.Stopped || state == RunState.Stopping) return new KeyView(Busy, caption, "");
        return state switch
        {
            RunState.Running  => new KeyView(Green, caption, ""),
            RunState.Stopped  => new KeyView(Red, caption, ""),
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
        if (v.Label.Length > 0) { sb.Append(Label(v.Label, v.LabelColor)); return sb.Append("</svg>").ToString(); }
        if (v.Value.Length == 0 && cap.Length == 0) return sb.Append("</svg>").ToString();
        if (v.Value.Length == 0) { sb.Append(Label(cap, "#FFFFFF")); return sb.Append("</svg>").ToString(); }   // nur Farbe und Name
        if (cap.Length > 12 && cap.LastIndexOfAny([' ', '-', '_', '.'], Math.Min(cap.Length - 1, 12)) is int cut and > 2)
        {
            sb.Append(Text(Fit(cap[..cut], 12), 72, 32, 19, fg, "600"));
            sb.Append(Text(Fit(cap[(cut + 1)..], 12), 72, 54, 19, fg, "600"));
        }
        else if (cap.Length > 0) sb.Append(Text(Fit(cap, 12), 72, 40, 20, fg, "600"));
        var val = Fit(v.Value, 12);
        sb.Append(Text(val, 72, 94, val.Length <= 6 ? 30 : val.Length <= 9 ? 24 : 19, fg, "700"));
        if (v.Sub.Length > 0) sb.Append(Text(Fit(v.Sub, 16), 72, 122, 15, muted, "600"));
        return sb.Append("</svg>").ToString();
    }

    /// <summary>
    /// Anzeigetext wie bei normalen BullDeck-Tasten: fett, mittig, Zeilenumbrüche (Shift+Enter) bleiben,
    /// lange Zeilen werden an Leerzeichen umbrochen, die Schrift wird kleiner, bis alles passt.
    /// </summary>
    public static List<string> WrapLabel(string label, float size, float width = 136)
    {
        var lines = new List<string>();
        int maxChars = Math.Max(1, (int)(width / (size * 0.58f)));
        foreach (var raw in label.Replace("\r\n", "\n").Split('\n'))
        {
            var cur = "";
            foreach (var w in raw.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (cur.Length == 0) cur = w;
                else if (cur.Length + 1 + w.Length <= maxChars) cur += " " + w;
                else { lines.Add(cur); cur = w; }
            }
            lines.Add(cur);
        }
        return lines;
    }

    static string Label(string label, string color)
    {
        float size = 144 / 5f;   // wie BullDeck bei Tasten ohne Icon
        List<string> lines;
        while (true)
        {
            lines = WrapLabel(label, size);
            int longest = lines.Max(l => l.Length);
            if ((longest * size * 0.58f <= 136 && lines.Count * size * 1.15f <= 136) || size <= 12) break;
            size -= 1;
        }
        var sb = new StringBuilder();
        float lh = size * 1.15f, top = 72 - lh * lines.Count / 2 + size * 0.82f;
        var fill = System.Text.RegularExpressions.Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$") ? color : "#FFFFFF";
        for (int i = 0; i < lines.Count; i++) sb.Append(Text(lines[i], 72, top + i * lh, size, fill, "700"));
        return sb.ToString();
    }

    static string Fit(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";

    static string Text(string s, float x, float y, float size, string fill, string weight) =>
        $"<text x='{F(x)}' y='{F(y)}' font-family='Segoe UI, Arial, sans-serif' font-size='{F(size)}' font-weight='{weight}' fill='{fill}' text-anchor='middle'>{SecurityElement.Escape(s)}</text>";

    static string F(float f) => f.ToString("0.#", CultureInfo.InvariantCulture);

    public static string DataUrl(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
}
