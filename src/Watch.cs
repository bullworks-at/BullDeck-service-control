using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ServiceControl;

public enum RunState { Unknown, Running, Stopped, Starting, Stopping, NotFound }

/// <summary>Eintrag für die Auswahlliste in den Einstellungen.</summary>
public sealed record Item(string Name, string Display, bool Running);

/// <summary>
/// Fragt Windows-Dienste (Dienststeuerungs-Manager, nur lesen) und laufende Prozesse (wie im Task-Manager) ab.
/// Braucht keine Administratorrechte.
/// </summary>
public static class Watch
{
    public const string Service = "service", Process = "process", Port = "port";

    public static RunState State(string kind, string name)
    {
        if (name.Length == 0) return RunState.Unknown;
        try
        {
            return kind switch
            {
                Service => ServiceState(name),
                Port => ParsePort(name) is int p ? (Listeners().ContainsKey(p) ? RunState.Running : RunState.Stopped) : RunState.Unknown,
                _ => ProcessRunning(name) ? RunState.Running : RunState.Stopped,
            };
        }
        catch (Exception e) { Log.Info($"Zustand von „{name}“: {e.Message}"); return RunState.Unknown; }
    }

    // ------------------------------------------------------------ Prozesse

    /// <summary>„notepad“, „notepad.exe“ und „Notepad.EXE“ meinen denselben Prozess.</summary>
    public static string ProcessName(string name)
    {
        var n = name.Trim().Trim('"');
        n = Path.GetFileName(n);
        return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n;
    }

    public static bool ProcessRunning(string name)
    {
        var ps = System.Diagnostics.Process.GetProcessesByName(ProcessName(name));
        foreach (var p in ps) p.Dispose();
        return ps.Length > 0;
    }

    /// <summary>Alle laufenden Prozesse, je Name einmal, mit Fenstertitel falls vorhanden.</summary>
    public static List<Item> Processes()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in System.Diagnostics.Process.GetProcesses())
        {
            try
            {
                if (p.Id is 0 or 4) continue;   // Leerlauf, System
                string title = "";
                try { title = p.MainWindowTitle; } catch { }
                if (!map.TryGetValue(p.ProcessName, out var t) || (t.Length == 0 && title.Length > 0)) map[p.ProcessName] = title;
            }
            catch { }
            finally { p.Dispose(); }
        }
        return map.Select(kv => new Item(kv.Key, kv.Value.Length > 0 ? $"{kv.Key}.exe – {kv.Value}" : kv.Key + ".exe", true))
                  .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Alle Prozesse dieses Namens beenden (Stopp ohne eigene Befehle).</summary>
    public static int KillProcesses(string name)
    {
        int n = 0;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(ProcessName(name)))
        {
            try { p.CloseMainWindow(); if (!p.WaitForExit(3000)) p.Kill(true); n++; }
            catch (Exception e) { Log.Info($"Prozess {p.Id} beenden: {e.Message}"); }
            finally { p.Dispose(); }
        }
        return n;
    }

    // ------------------------------------------------------------ Ports (wie netstat -ano, ohne Adminrechte)

    /// <summary>„10300“, „:10300“ oder „10300 – python.exe“ → 10300.</summary>
    public static int? ParsePort(string s)
    {
        var t = s.Trim().TrimStart(':');
        int end = 0; while (end < t.Length && char.IsDigit(t[end])) end++;
        return end > 0 && int.TryParse(t[..end], out var p) && p is > 0 and < 65536 ? p : null;
    }

    const int AF_INET = 2, AF_INET6 = 23, TCP_TABLE_OWNER_PID_LISTENER = 3;
    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

    /// <summary>Port → Prozess-IDs aller TCP-Ports, auf denen gerade etwas lauscht (IPv4 und IPv6).</summary>
    public static Dictionary<int, HashSet<int>> Listeners()
    {
        var map = new Dictionary<int, HashSet<int>>();
        if (!OperatingSystem.IsWindows()) return map;
        foreach (var (af, rowSize, portOff, pidOff) in new[] { (AF_INET, 24, 8, 20), (AF_INET6, 56, 20, 52) })
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, af, TCP_TABLE_OWNER_PID_LISTENER, 0);
            if (size <= 0) continue;
            size += 4096;
            var buf = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buf, ref size, false, af, TCP_TABLE_OWNER_PID_LISTENER, 0) != 0) continue;
                int n = Marshal.ReadInt32(buf);
                for (int i = 0; i < n; i++)
                {
                    var row = buf + 4 + i * rowSize;
                    // Port steht in Netzwerk-Byte-Reihenfolge in den unteren 16 Bit
                    uint raw = (uint)Marshal.ReadInt32(row + portOff);
                    int port = (int)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));
                    int pid = Marshal.ReadInt32(row + pidOff);
                    if (!map.TryGetValue(port, out var set)) map[port] = set = new HashSet<int>();
                    set.Add(pid);
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        return map;
    }

    static string NameOf(int pid)
    {
        if (pid is 0) return "System Idle";
        if (pid is 4) return "System";
        try { using var p = System.Diagnostics.Process.GetProcessById(pid); return p.ProcessName + ".exe"; } catch { return $"PID {pid}"; }
    }

    /// <summary>Alle lauschenden Ports mit den zugehörigen Programmen, aufsteigend.</summary>
    public static List<Item> Ports() =>
        Listeners().OrderBy(kv => kv.Key)
            .Select(kv => new Item(kv.Key.ToString(), $"{kv.Key} – {string.Join(", ", kv.Value.Select(NameOf).Distinct())}", true))
            .ToList();

    /// <summary>Prozess-IDs, die gerade auf dem Port lauschen (ohne System).</summary>
    public static List<int> PortOwners(string name) =>
        ParsePort(name) is int p && Listeners().TryGetValue(p, out var set) ? set.Where(x => x > 4).ToList() : [];

    // ------------------------------------------------------------ Dienste (advapi32, nur Abfrage)

    const uint SC_MANAGER_CONNECT = 0x1, SC_MANAGER_ENUMERATE_SERVICE = 0x4, SERVICE_QUERY_STATUS = 0x4;
    const uint SERVICE_WIN32 = 0x30, SERVICE_STATE_ALL = 0x3;
    const int ERROR_SERVICE_DOES_NOT_EXIST = 1060, ERROR_MORE_DATA = 234;

    [StructLayout(LayoutKind.Sequential)]
    struct SERVICE_STATUS { public uint Type, CurrentState, ControlsAccepted, Win32ExitCode, ServiceExitCode, CheckPoint, WaitHint; }

    [StructLayout(LayoutKind.Sequential)]
    struct ENUM_SERVICE_STATUS_PROCESS
    {
        public IntPtr ServiceName, DisplayName;
        public uint Type, CurrentState, ControlsAccepted, Win32ExitCode, ServiceExitCode, CheckPoint, WaitHint, ProcessId, ServiceFlags;
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string? machine, string? db, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr OpenServiceW(IntPtr scm, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool QueryServiceStatus(IntPtr svc, out SERVICE_STATUS status);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CloseServiceHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool EnumServicesStatusExW(IntPtr scm, int infoLevel, uint type, uint state, IntPtr buf, int size,
        out int needed, out int count, ref int resume, string? group);

    public static RunState FromServiceState(uint s) => s switch
    {
        1 => RunState.Stopped, 2 => RunState.Starting, 3 => RunState.Stopping, 4 => RunState.Running,
        5 => RunState.Starting /* Fortsetzen */, 6 => RunState.Stopping /* Anhalten */, 7 => RunState.Stopped /* angehalten */,
        _ => RunState.Unknown,
    };

    static RunState ServiceState(string name)
    {
        if (!OperatingSystem.IsWindows()) return RunState.Unknown;
        var scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) return RunState.Unknown;
        try
        {
            var svc = OpenServiceW(scm, name, SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero)
                return Marshal.GetLastWin32Error() == ERROR_SERVICE_DOES_NOT_EXIST ? RunState.NotFound : RunState.Unknown;
            try { return QueryServiceStatus(svc, out var st) ? FromServiceState(st.CurrentState) : RunState.Unknown; }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    /// <summary>Alle Dienste mit Anzeigename und ob sie gerade laufen.</summary>
    public static List<Item> Services()
    {
        var list = new List<Item>();
        if (!OperatingSystem.IsWindows()) return list;
        var scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT | SC_MANAGER_ENUMERATE_SERVICE);
        if (scm == IntPtr.Zero) return list;
        try
        {
            int resume = 0, size = 256 * 1024;
            while (true)
            {
                var buf = Marshal.AllocHGlobal(size);
                try
                {
                    bool ok = EnumServicesStatusExW(scm, 0, SERVICE_WIN32, SERVICE_STATE_ALL, buf, size, out var needed, out var count, ref resume, null);
                    int err = ok ? 0 : Marshal.GetLastWin32Error();
                    if (!ok && err != ERROR_MORE_DATA) break;
                    int stride = Marshal.SizeOf<ENUM_SERVICE_STATUS_PROCESS>();
                    for (int i = 0; i < count; i++)
                    {
                        var e = Marshal.PtrToStructure<ENUM_SERVICE_STATUS_PROCESS>(buf + i * stride);
                        var n = Marshal.PtrToStringUni(e.ServiceName) ?? "";
                        var d = Marshal.PtrToStringUni(e.DisplayName) ?? n;
                        if (n.Length > 0) list.Add(new Item(n, d == n ? n : $"{d} ({n})", e.CurrentState == 4));
                    }
                    if (ok) break;
                    size = Math.Max(size, needed + 1024);
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }
        finally { CloseServiceHandle(scm); }
        return list.OrderBy(i => i.Display, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
