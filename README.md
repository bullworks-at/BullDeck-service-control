# Service Control für BullDeck

*[English version](README.en.md)*

Ein Plugin im **Stream-Deck-Plugin-Format** für [BullDeck](https://github.com/bullworks-at/bulldeck). Es überwacht einen **Windows-Dienst**, einen **Prozess** (wie im Task-Manager) oder einen **Netzwerk-Port** und zeigt auf der Taste, ob er läuft. Mit einem Druck startest bzw. stoppst du ihn mit deinen eigenen Befehlen.

**Läuft nur unter Windows** (10/11).

## Taste

| Farbe | Bedeutung | Drücken |
|---|---|---|
| **grün** | läuft | führt die **Stopp-Befehle** aus |
| **rot** | gestoppt | führt die **Start-Befehle** aus |
| grau | startet … / stoppt … (nach dem Drücken) | – |
| ohne Hintergrund | noch nicht eingerichtet, nicht gefunden oder unbekannt | – |

## Einrichten

In den Einstellungen der Taste:

- **Überwachen:** Windows-Dienst, Prozess oder Netzwerk-Port. Ein Port ist grün, solange dort ein Programm lauscht – gut für Server (z. B. einen Whisper-Server auf Port 10300), auch wenn sie als Administrator laufen oder nur als `python.exe` erscheinen.
- **Auswählen:** Liste aller laufenden Dienste bzw. Prozesse mit Suche (bei Diensten wahlweise auch gestoppte). Der Name lässt sich auch direkt eintragen.
- **Start- und Stopp-Befehle:** Zeilen wie in einer `.bat`-Datei hineinkopieren oder einfach den Pfad zu einer `.bat` eintragen.
  - Leer bei Diensten: `net start` bzw. `net stop` mit dem Dienstnamen.
  - Leer beim Stoppen eines Prozesses: alle Prozesse dieses Namens werden beendet.
  - Leer beim Stoppen eines Ports: das Programm, das auf dem Port lauscht, wird beendet (läuft es als Administrator, „als Administrator ausführen“ anhaken).
  - Einen Prozess zu starten braucht eigene Befehle.
- **Als Administrator ausführen:** Windows fragt dann bei jedem Drücken nach (UAC). Dienste lassen sich meist nur so starten und stoppen; bei Diensten ist es daher vorausgewählt.

## Datenschutz und Sicherheit

- Das Plugin schickt **nichts ins Internet** und hat keine Telemetrie.
- Zum Überwachen liest es nur den Zustand von Diensten, Prozessen und lauschenden Ports (wie `netstat`, ohne Netzwerkverkehr) – dafür braucht es keine Administratorrechte.
- Befehle laufen nur, wenn du die Taste drückst. Sie stehen in den Einstellungen der Taste und werden für die Ausführung kurz als `.bat` in `%LOCALAPPDATA%\bullworks-at\ServiceControl\run` abgelegt und danach gelöscht.
- Protokoll: `%LOCALAPPDATA%\bullworks-at\ServiceControl\service-control.log` (ohne die Befehle selbst).
- Diagnose: `ServiceControl.exe list dienste`, `… list prozesse` bzw. `… list ports`.

## Bauen

- `pack.ps1` – baut und verpackt als `.streamDeckPlugin` (braucht das .NET 10 SDK).
- `test.bat` – automatische Tests.

## Lizenz

[PolyForm Strict 1.0.0](LICENSE).
