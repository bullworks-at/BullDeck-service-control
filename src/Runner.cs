using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace ServiceControl;

/// <summary>
/// Führt die Start- bzw. Stopp-Befehle aus: mehrere Zeilen wie in einer .bat-Datei oder der Pfad zu einer .bat.
/// Die Zeilen kommen in eine vorübergehende .bat im Datenordner, die unsichtbar mit cmd läuft –
/// wahlweise als Administrator (Windows fragt dann per UAC).
/// </summary>
public static class Runner
{
    public static string Dir = Path.Combine(Path.GetTempPath(), "ServiceControl");

    /// <summary>Was ausgeführt wird, wenn keine eigenen Befehle eingetragen sind (null = nichts).</summary>
    public static string? DefaultScript(string kind, string name, bool start)
    {
        if (name.Length == 0) return null;
        if (kind == Watch.Service) return $"net {(start ? "start" : "stop")} \"{name.Replace("\"", "")}\"";
        return null;   // Prozess: Start braucht eigene Befehle, Stopp beendet den Prozess direkt
    }

    /// <summary>Ein Pfad zu einer .bat/.cmd allein in der Zeile wird mit „call“ aufgerufen, damit er ganz durchläuft.</summary>
    public static string BuildBatch(string script)
    {
        var sb = new StringBuilder("@echo off\r\nchcp 65001 >nul\r\n");
        foreach (var raw in script.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0) continue;
            var bare = line.Trim().Trim('"');
            var t = line.Trim();
            bool onlyPath = (t == bare || t == $"\"{bare}\"") && !t.StartsWith("call ", StringComparison.OrdinalIgnoreCase);
            if (onlyPath && (bare.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) || bare.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)))
                line = $"call \"{bare}\"";
            sb.Append(line).Append("\r\n");
        }
        return sb.ToString();
    }

    /// <summary>Startet die Befehle im Hintergrund; <paramref name="done"/> bekommt den Exit-Code (oder null bei Abbruch/Fehler).</summary>
    public static void Run(string script, bool elevated, string what, Action<int?>? done = null)
    {
        _ = Task.Run(() =>
        {
            string? file = null;
            try
            {
                Directory.CreateDirectory(Dir);
                file = Path.Combine(Dir, $"{Guid.NewGuid():N}.bat");
                // UTF-8 ohne BOM – mit chcp 65001 klappen auch Umlaute in Pfaden
                File.WriteAllText(file, BuildBatch(script), new UTF8Encoding(false));
                var psi = elevated
                    ? new ProcessStartInfo("cmd.exe", $"/c \"\"{file}\"\"") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }
                    : new ProcessStartInfo("cmd.exe", $"/c \"\"{file}\"\"") { UseShellExecute = false, CreateNoWindow = true };
                psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                using var p = Process.Start(psi);
                if (p == null) { done?.Invoke(null); return; }
                if (!p.WaitForExit(TimeSpan.FromMinutes(5))) { Log.Info($"{what}: läuft nach 5 Minuten noch – nicht mehr abgewartet"); done?.Invoke(null); return; }
                Log.Info($"{what}: beendet mit Code {p.ExitCode}");
                done?.Invoke(p.ExitCode);
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223) { Log.Info($"{what}: Administratorrechte abgelehnt"); done?.Invoke(null); }
            catch (Exception e) { Log.Error($"{what}: {e.Message}"); done?.Invoke(null); }
            finally { try { if (file != null) File.Delete(file); } catch { } }
        });
    }
}
