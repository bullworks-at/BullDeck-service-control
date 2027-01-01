# Service Control for BullDeck

*[Deutsche Version](README.md)*

A plugin in **Stream Deck plugin format** for [BullDeck](https://github.com/bullworks-at/bulldeck). It monitors a **Windows service** or a **process** (as shown in Task Manager) and shows on the key whether it is running. One press starts or stops it using your own commands.

**Windows only** (10/11).

## Key

| Colour | Meaning | Press |
|---|---|---|
| **green** | running | runs the **stop commands** |
| **red** | stopped | runs the **start commands** |
| grey | starting … / stopping … (after a press) | – |
| no background | not set up yet, not found or unknown | – |

## Setup

In the key's settings:

- **Monitor:** Windows service or process.
- **Select:** list of all running services or processes with search (for services optionally stopped ones too). You can also type the name directly.
- **Start and stop commands:** paste lines as in a `.bat` file, or just enter the path to a `.bat`.
  - Empty for services: `net start` / `net stop` with the service name.
  - Empty when stopping a process: all processes with that name are ended.
  - Starting a process needs your own commands.
- **Run as administrator:** Windows asks on every press (UAC). Services can usually only be started and stopped this way, so it is preselected for services.

## Privacy and security

- The plugin sends **nothing to the internet** and has no telemetry.
- For monitoring it only reads the state of services and processes – no administrator rights needed.
- Commands only run when you press the key. They are stored in the key's settings and, for running, briefly written as a `.bat` to `%LOCALAPPDATA%\bullworks-at\ServiceControl\run` and deleted afterwards.
- Log: `%LOCALAPPDATA%\bullworks-at\ServiceControl\service-control.log` (without the commands themselves).
- Diagnostics: `ServiceControl.exe list dienste` or `ServiceControl.exe list prozesse`.

## Building

- `pack.ps1` – builds and packs as `.streamDeckPlugin` (needs the .NET 10 SDK).
- `test.bat` – automated tests.

## License

[PolyForm Strict 1.0.0](LICENSE).
