# Service Control (BullDeck-Plugin)

Überwacht einen Windows-Dienst oder einen Prozess (wie im Task-Manager). Kennung `com.github.bullworks-at.servicecontrol`, Aktion `.toggle`. Allgemeine Regeln: siehe `..\..\CLAUDE.md`.

## Funktion

- Auswahl in den Einstellungen: Dienst oder Prozess, Liste aller laufenden (Dienste optional auch gestoppte), Suche.
- Taste: **grün** = läuft, **rot** = gestoppt, grau „startet …/stoppt …“ nach dem Drücken (max. 45 s), ohne Hintergrund bei „nicht gefunden“ oder unbekannt. Abgleich alle 1,5 s.
- Drücken: bei Grün Stopp-, bei Rot Start-Befehle. Befehle = Zeilen wie in einer .bat oder Pfad zu einer .bat (wird mit `call` aufgerufen); laufen unsichtbar über eine vorübergehende .bat im Datenordner, optional als Administrator (UAC, Standard bei Diensten).
- Leere Befehle: Dienst → `net start/stop "Name"`; Prozess-Stopp → alle Prozesse des Namens beenden (erst Fenster schließen, nach 3 s hart); Prozess-Start ohne Befehle tut nichts.
- Überwachen braucht keine Adminrechte (Dienststeuerungs-Manager nur lesend, `Process.GetProcessesByName`).

## Aufbau

- `src/Watch.cs` – Zustand und Listen (advapi32 per P/Invoke, kein NuGet-Paket); `src/Runner.cs` – Befehle ausführen; `src/View.cs` – Tastenanzeige (`View`, `KeyImages`); `src/ServiceControlPlugin.cs` – Protokoll.
- Tests: `tests/ServiceControl.Tests` (`test.bat`). Diagnose: `ServiceControl.exe list [dienste|prozesse]`. Protokoll: `%LOCALAPPDATA%\bullworks-at\ServiceControl\service-control.log`.
- Bauen: `pack.ps1`. `release.yml` liegt im Repo-Wurzelordner und gehört nach `.github\workflows\`.
