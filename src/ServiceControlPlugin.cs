using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace ServiceControl;

/// <summary>
/// Plugin im Stream-Deck/OpenDeck-Format für BullDeck: überwacht einen Windows-Dienst oder einen Prozess
/// (wie im Task-Manager). Taste grün = läuft, rot = gestoppt. Drücken führt bei Grün die Stopp-, bei Rot die
/// Start-Befehle aus (Zeilen wie in einer .bat-Datei, wahlweise als Administrator).
///
/// Start: ServiceControl.exe -port P -pluginUUID U -registerEvent registerPlugin -info {...}
///        ServiceControl.exe list [dienste|prozesse|ports]   (Diagnose)
/// </summary>
public static class ServiceControlPlugin
{
    public const string ToggleUuid = "com.github.bullworks-at.servicecontrol.toggle";
    static readonly TimeSpan PendingMax = TimeSpan.FromSeconds(45);

    sealed class Ctx
    {
        public JsonObject Settings = new();
        public string Title = "", TitleColor = "#FFFFFF", Image = "";
        public bool? Pending; public long PendingUntil;
    }

    static readonly Dictionary<string, Ctx> Contexts = new();
    static readonly object Lock = new();
    static ClientWebSocket? _ws;
    static readonly SemaphoreSlim SendLock = new(1, 1);
    static Timer? _tick;

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "list")
        {
            var what = args.Length > 1 ? args[1].ToLowerInvariant() : "";
            foreach (var i in what.StartsWith("po") ? Watch.Ports() : what.StartsWith("p") ? Watch.Processes() : Watch.Services()) Console.WriteLine($"{(i.Running ? "läuft   " : "gestoppt")}  {i.Display}");
            return 0;
        }

        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bullworks-at", "ServiceControl");
        Log.ToFile(Path.Combine(dataDir, "service-control.log"));
        Runner.Dir = Path.Combine(dataDir, "run");

        string Arg(string n) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new ArgumentException($"{n} fehlt"); }
        var port = int.Parse(Arg("-port"));
        var uuid = Arg("-pluginUUID");
        var reg = Arg("-registerEvent");

        _ws = new ClientWebSocket();
        _ws.ConnectAsync(new Uri($"ws://127.0.0.1:{port}"), default).GetAwaiter().GetResult();
        Send(new JsonObject { ["event"] = reg, ["uuid"] = uuid });
        Log.Info("Service-Control-Plugin verbunden");

        _tick = new Timer(_ => UpdateAll(), null, 1500, 1500);

        var buf = new byte[1 << 16];
        while (_ws.State == WebSocketState.Open)
        {
            var ms = new MemoryStream();
            WebSocketReceiveResult r;
            try
            {
                do { r = _ws.ReceiveAsync(buf, default).GetAwaiter().GetResult(); ms.Write(buf, 0, r.Count); }
                while (!r.EndOfMessage && r.MessageType != WebSocketMessageType.Close);
            }
            catch (WebSocketException) { break; }
            if (r.MessageType == WebSocketMessageType.Close) break;
            try { Handle(JsonNode.Parse(Encoding.UTF8.GetString(ms.ToArray()))!.AsObject()); }
            catch (Exception e) { Log.Error("Nachricht: " + e.Message); }
        }
        return 0;
    }

    static void Send(JsonObject m)
    {
        var ws = _ws;
        if (ws?.State != WebSocketState.Open) return;
        SendLock.Wait();
        try { ws.SendAsync(Encoding.UTF8.GetBytes(m.ToJsonString()), WebSocketMessageType.Text, true, default).GetAwaiter().GetResult(); }
        catch (Exception) { }
        finally { SendLock.Release(); }
    }

    static void Handle(JsonObject m)
    {
        var ev = (string?)m["event"]; var ctx = (string?)m["context"];
        var settings = m["payload"]?["settings"] as JsonObject;
        switch (ev)
        {
            case "willAppear":
                if ((string?)m["action"] != ToggleUuid) return;
                lock (Lock) Contexts[ctx!] = new Ctx { Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject() };
                UpdateKey(ctx!);
                break;
            case "willDisappear":
                lock (Lock) Contexts.Remove(ctx!);
                break;
            case "didReceiveSettings":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var c)) { c.Settings = (JsonObject?)settings?.DeepClone() ?? new JsonObject(); c.Pending = null; }
                UpdateKey(ctx!);
                break;
            case "titleParametersDidChange":
                lock (Lock) if (Contexts.TryGetValue(ctx!, out var tc))
                {
                    tc.Title = (string?)m["payload"]?["title"] ?? "";
                    tc.TitleColor = (string?)m["payload"]?["titleParameters"]?["titleColor"] ?? "#FFFFFF";
                }
                UpdateKey(ctx!);
                break;
            case "keyDown":
                KeyDown(ctx!);
                break;
            case "sendToPlugin":
                if (m["payload"] is JsonObject p && (string?)p["cmd"] == "list") SendList(ctx!, Str(p, "kind"));
                break;
        }
    }

    static void SendList(string ctx, string kind)
    {
        _ = Task.Run(() =>
        {
            var items = kind switch { Watch.Process => Watch.Processes(), Watch.Port => Watch.Ports(), _ => Watch.Services() };
            var arr = new JsonArray();
            foreach (var i in items) arr.Add(new JsonObject { ["name"] = i.Name, ["display"] = i.Display, ["running"] = i.Running });
            Send(new JsonObject
            {
                ["event"] = "sendToPropertyInspector", ["context"] = ctx, ["action"] = ToggleUuid,
                ["payload"] = new JsonObject { ["type"] = "list", ["kind"] = kind, ["items"] = arr },
            });
        });
    }

    // ------------------------------------------------------------ Tasten

    static (string kind, string name) Target(JsonObject s)
    {
        var k = Str(s, "kind");
        return (k is Watch.Process or Watch.Port ? k : Watch.Service, Str(s, "name"));
    }

    static void KeyDown(string ctx)
    {
        JsonObject s; lock (Lock) { if (!Contexts.TryGetValue(ctx, out var c)) return; if (c.Pending != null) return; s = c.Settings; }
        var (kind, name) = Target(s);
        if (name.Length == 0) return;
        var state = Watch.State(kind, name);
        if (View.ActionFor(state) is not bool start) return;

        var script = Str(s, start ? "start" : "stop", trim: false);
        if (script.Trim().Length == 0) script = Runner.DefaultScript(kind, name, start) ?? "";
        // Port ohne Stopp-Befehle: die Programme beenden, die auf dem Port lauschen
        if (script.Trim().Length == 0 && !start && kind == Watch.Port && Watch.PortOwners(name) is { Count: > 0 } pids)
            script = "taskkill /F" + string.Concat(pids.Select(p => $" /PID {p}"));
        var admin = s["admin"] is JsonValue av && av.TryGetValue<bool>(out var a) ? a : kind == Watch.Service;
        var what = $"{(start ? "Start" : "Stopp")} {name}";

        lock (Lock) if (Contexts.TryGetValue(ctx, out var c)) { c.Pending = start; c.PendingUntil = Environment.TickCount64 + (long)PendingMax.TotalMilliseconds; }
        UpdateKey(ctx);

        if (script.Trim().Length > 0)
        {
            Log.Info($"{what}{(admin ? " (als Administrator)" : "")}");
            Runner.Run(script, admin, what, code => { if (code == null) ClearPending(ctx); });
        }
        else if (!start && kind == Watch.Process)
        {
            Log.Info($"{what}: Prozess beenden");
            _ = Task.Run(() => { if (Watch.KillProcesses(name) == 0) ClearPending(ctx); });
        }
        else
        {
            Log.Info($"{what}: keine Start-Befehle eingetragen");
            ClearPending(ctx);
        }
    }

    static void ClearPending(string ctx)
    {
        lock (Lock) if (Contexts.TryGetValue(ctx, out var c)) c.Pending = null;
        UpdateKey(ctx);
    }

    static void UpdateAll()
    {
        List<string> all; lock (Lock) all = Contexts.Keys.ToList();
        foreach (var c in all) UpdateKey(c);
    }

    static void UpdateKey(string ctx)
    {
        JsonObject s; string title, titleColor; bool? pending;
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var k)) return;
            if (k.Pending != null && Environment.TickCount64 > k.PendingUntil) k.Pending = null;   // aufgegeben
            s = k.Settings; title = k.Title; titleColor = k.TitleColor; pending = k.Pending;
        }
        var (kind, name) = Target(s);
        var state = Watch.State(kind, name);
        // Erreicht: Wartezustand beenden
        if (pending == true && state == RunState.Running || pending == false && state == RunState.Stopped) { pending = null; lock (Lock) if (Contexts.TryGetValue(ctx, out var k)) k.Pending = null; }
        var img = KeyImages.DataUrl(KeyImages.Svg(View.For(kind, name, title, state, pending, titleColor)));
        lock (Lock)
        {
            if (!Contexts.TryGetValue(ctx, out var k) || k.Image == img) return;
            k.Image = img;
        }
        Send(new JsonObject { ["event"] = "setImage", ["context"] = ctx, ["payload"] = new JsonObject { ["image"] = img, ["target"] = 0 } });
    }

    static string Str(JsonObject? o, string k, bool trim = true) =>
        o?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? (trim ? s.Trim() : s) : "";
}
