<div align="center">

<img src="FrameHub.App/Assets/FrameHubLogo.png" alt="FrameHub logo" width="220" />

# FrameHub

**Windows gaming and performance control without black-box tweaks.**

Game library, per-game CPU profiles, session optimization, local frame-time benchmarking,
LAN Companion server, CS2 configuration and hardware monitoring in one desktop application.

[**English**](README.md) · [Polski](README.pl.md)

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)
[![CI](https://github.com/9Erza/FrameHub/actions/workflows/ci.yml/badge.svg)](https://github.com/9Erza/FrameHub/actions/workflows/ci.yml)
[![License](https://img.shields.io/badge/license-MIT-2EA44F?style=flat-square)](LICENSE)
![Release](https://img.shields.io/badge/release-v1.2.0-FF5B36?style=flat-square)

</div>

<div align="center">

### [⬇ Download FrameHub-Setup-1.2.0.exe](https://github.com/9Erza/FrameHub/releases/download/v1.2.0/FrameHub-Setup-1.2.0.exe)

[**Website**](https://erza.studio/framehub/) · [Release notes](https://github.com/9Erza/FrameHub/releases/tag/v1.2.0) · [Changelog](CHANGELOG.md)

<a href="docs/screenshots/dashboard-en.webp"><img src="docs/screenshots/dashboard-en.webp" alt="FrameHub dashboard with the Counter-Strike 2 banner, the latest benchmark and the session bar" width="100%"></a>

</div>

---

## What's new in 1.2.0

- **A completely redesigned desktop app** with one clear visual language.
- **Game covers and a new Dashboard** built around the game you play.
- **A new CPU core map** showing cores and their threads, shared across the app.
- **A global session bar:** launch and optimize, or restore, from any page.
- **Better benchmarks:** history and two captures on one chart.
- **Stability and safety fixes**, including restoring a session before FrameHub exits.
- **Leaner code and lower resource use**, such as streaming long benchmark captures to disk.

## Screenshots

<table>
<tr>
<td width="50%" valign="top"><a href="docs/screenshots/library-en.webp"><img src="docs/screenshots/library-en.webp" alt="Your games with the covers Steam already stores, as a grid or a table."></a><br><sub><b>Library</b> — Your games with the covers Steam already stores, as a grid or a table.</sub></td>
<td width="50%" valign="top"><a href="docs/screenshots/library-cpu-en.webp"><img src="docs/screenshots/library-cpu-en.webp" alt="Pick the cores and threads a game may use."></a><br><sub><b>CPU core map</b> — Pick the cores and threads a game may use.</sub></td>
</tr>
<tr>
<td width="50%" valign="top"><a href="docs/screenshots/session-en.webp"><img src="docs/screenshots/session-en.webp" alt="See exactly what would be suspended before you start."></a><br><sub><b>Session Optimization</b> — See exactly what would be suspended before you start.</sub></td>
<td width="50%" valign="top"><a href="docs/screenshots/benchmarks-en.webp"><img src="docs/screenshots/benchmarks-en.webp" alt="Frame-time capture with FPS lows, percentiles and a chart."></a><br><sub><b>Benchmarks</b> — Frame-time capture with FPS lows, percentiles and a chart.</sub></td>
</tr>
</table>

Screens are from the released 1.2.0 application. The full gallery, including processes, profiles and hardware monitoring, is on [erza.studio/framehub](https://erza.studio/framehub/).

---

## Download, install and upgrade

1. Open the [official GitHub Releases page](https://github.com/9Erza/FrameHub/releases). Open the latest release (v1.2.0), expand **Assets** and download **`FrameHub-Setup-1.2.0.exe`**. The GitHub-generated source-code ZIP is **not** the Windows installer.
2. Run the installer on **Windows 10/11 x64** and approve the administrator prompt. The single installer bundles the pinned Intel PresentMon 2.5.1 prerequisite used by benchmarks.
3. **Upgrading from an earlier Inno Setup installation:** run the new installer normally; do not uninstall first. FrameHub retains the installation identity (`AppId`) used since 0.4.0 and recovered from 0.3.1, and Inno Setup reuses the previous installation directory. Your settings and library are stored separately under `%APPDATA%\FrameHub`; benchmarks are stored under `%LOCALAPPDATA%\FrameHub\Benchmarks`.

Close the running FrameHub application before upgrading; the installer may ask to close it. For a major upgrade, backing up your user settings first is recommended. The release page provides the canonical installer; there is no in-app automatic installer execution.

---

## What is FrameHub?

**FrameHub** is an open-source Windows utility focused on explicit, reversible and user-controlled gaming optimization.

Instead of applying hidden system tweaks or generic "FPS boost" packs, FrameHub gives you direct control over:

- what gets changed,
- when it is applied,
- which processes are affected,
- and what should be restored afterwards.

The project currently focuses on:

- **per-game CPU and process profiles,**
- **temporary background-process optimization while gaming,**
- **active-game CPU scheduling control (CPU Sets & Affinity),**
- **LAN Companion server for mobile device monitoring and control,**
- **local per-frame benchmarking, history and same-game comparison with environment metadata,**
- **safe Counter-Strike 2 configuration workflows,**
- **optional local hardware monitoring and diagnostics.**

---

## Modules

| Module | What it does |
| --- | --- |
| **Games & Optimization** | Scan Steam, Epic and custom folders, add executables manually, launch games, and configure CPU optimization settings for specific games. |
| **Session Optimization** | Temporarily suspend selected background applications while a configured game session is active, then restore them safely. |
| **Game CPU Assignment** | Temporarily assign active-game CPU cores (Affinity / CPU Sets) with topology presets (All, Physical Only, Clear). |
| **Companion Server** | Local LAN web server enabling real-time mobile hardware telemetry, benchmark control, and library launching with secure pairing. |
| **Benchmarks** | Detect running library games, capture exact-process frame timing with environment metadata, graph frame times, retain local history and compare same-game sessions. |
| **Processes & CPU** | Inspect a running process and immediately apply CPU Sets, Processor Affinity or process priority. |
| **Profiles & Rules** | Save process settings and let the profile watcher apply them automatically when a matching executable starts. |
| **Hardware Monitor** | Opt-in local CPU, GPU and RAM telemetry with lease-controlled sensor lifecycle. |
| **Logs & Settings** | Diagnostics, language, tray behavior, logging, Companion pairing, and Windows startup configuration. |

### Benchmarks

Frame-time capture uses the Intel PresentMon Shared Service/API. The pinned PresentMon 2.5.1 MSI is
part of the FrameHub installer; it is a shared MIT-licensed prerequisite and may stay installed after
FrameHub is removed ([third-party notices](docs/THIRD-PARTY-NOTICES.md)). Raw data stays on this
machine under `%LOCALAPPDATA%\FrameHub\Benchmarks`.

---

## Safety and transparency

FrameHub is deliberately conservative about optimization.

FrameHub does **not**:

- inject DLLs into games,
- modify game memory,
- install a kernel driver,
- bypass anti-cheat systems,
- silently apply undocumented Windows tweaks,
- use generic "one-click FPS boost" packs,
- mutate or benchmark Riot game/client/Vanguard processes,
- silently write to an ambiguous CS2 Steam account.

CPU and process changes are explicit and user-controlled.

Session Optimization records processes suspended during a session so they can be restored afterwards.

CS2 configuration changes are text-based and protected by backups and runtime safety checks.

Hardware sensors are initialized only after you explicitly enable monitoring.

> [!WARNING]
> No third-party utility can guarantee compatibility with every game, anti-cheat platform or hardware configuration.  
> Review the settings you apply and test changes on your own system.

---

## Development, support and compatibility

### Development transparency

FrameHub is an independent hobby project developed and maintained by a single author in spare time. Because it is not backed by a company or a dedicated engineering team, available development time is naturally limited.

Development is structured around automated testing, focused code review and conservative technical decisions. Modern tooling, including AI-assisted development and research tools, is used throughout the workflow to assist with implementation, testing, targeted code reviews, documentation and technical research. Architectural direction, feature scope, safety boundaries and release decisions remain entirely maintainer-directed.

### Support, warranty and anti-cheat compatibility

- **Maintenance and issue reports**: Bug reports and security-sensitive disclosures are welcome via GitHub issues and private maintainer contact (see [Security Policy](SECURITY.md)). The maintainer intends to investigate and address meaningful bugs and security issues as time permits, but no response times, SLAs, fix deadlines or continuous release schedules can be guaranteed.
- **License and warranty**: FrameHub is distributed under the terms of the [MIT License](LICENSE) on an "AS IS" basis, without warranties of any kind. The [LICENSE](LICENSE) file contains the authoritative legal terms.
- **Anti-cheat philosophy and non-invasiveness**: FrameHub is designed with a deliberately conservative approach toward gaming environments and anti-cheat platforms. The project actively avoids invasive mechanisms, including DLL injection, reading or modifying game memory, kernel-mode drivers, debugger attachment, anti-cheat circumvention, undocumented game hooks and intentional security bypasses.
- **Research and risk assessment**: Potential features interacting with games, system processes or telemetry are evaluated against official documentation, primary technical sources and manual research, supplemented by cross-checking across independent AI-assisted research tools. If a proposed approach introduces meaningful uncertainty, unnecessary invasiveness or an unclear anti-cheat interaction, the design choice is to reject or omit the feature rather than accept unnecessary risk.
- **Handling newly identified risks**: If credible evidence indicates that an existing feature introduces an unexpected compatibility or security risk, the maintainer's policy is to restrict, disable or remove the functionality until it can be safely addressed.
- **No formal vendor certification**: FrameHub is an independent hobby project and has no formal partnerships, endorsements or certifications from game publishers or anti-cheat vendors. Because games, operating system updates, graphics drivers and anti-cheat heuristics evolve continuously—and many anti-cheat internals are intentionally undocumented—no third-party utility can promise permanent or complete compatibility. Users should review configured settings and test them on their own systems.

---

## Quick start

1. Open **Game Library**.
2. Scan Steam, Epic or your custom folders, or add a game manually.
3. Select a game and configure a CPU profile or use **Launch and optimize** in the session bar.
4. Configure **Session Optimization** if you want FrameHub to temporarily suspend selected background applications while gaming.
5. Use **Processes & CPU** when you want direct control over an already running process.
6. Pair your mobile device under **Settings > Companion** for remote LAN monitoring and control.
7. Enable **Hardware Monitor** only when you want local telemetry.

For detailed usage instructions, see the [User Guide](docs/USER_GUIDE.md).

---

## Build from source

Requires Windows 10/11, the .NET 10 SDK and Git.

```powershell
dotnet build .\FrameHub.slnx
dotnet test .\FrameHub.slnx
dotnet run --project .\FrameHub.App\FrameHub.App.csproj
```

The installer (needs Inno Setup 6) is built with `installer\Build-Installer.ps1`. See
[development](docs/DEVELOPMENT.md).

---

## Application data

FrameHub stores application data under:

```text
%APPDATA%\FrameHub
```

This includes:

- settings,
- game library data,
- saved profiles,
- companion device pairings,
- application logs,
- Session Optimization recovery data,
- application-managed backups.

---

## Documentation

- **[User Guide](docs/USER_GUIDE.md)**  
  Detailed usage instructions.

- **[Polish User Guide](docs/USER_GUIDE.pl.md)**
  Polish user guide.

- **[Architecture](docs/ARCHITECTURE.md)**  
  Current architecture and major service boundaries.

- **[Roadmap](docs/ROADMAP.md)**  
  Implemented, planned and experimental work.

- **[Changelog](CHANGELOG.md)**  
  Current release notes and release history.

- **[Contributing](CONTRIBUTING.md)**  
  Development and contribution guidelines.

- **[Security Policy](SECURITY.md)**  
  Information about reporting security-sensitive issues.

---

## Project & support

### Author

[**9Erza on GitHub**](https://github.com/9Erza)

### Website

[**DobryPC.pl**](https://dobrypc.pl)

### Support development

[**☕ Buy Me a Coffee**](https://buymeacoffee.com/9erza)

### Repository

[**github.com/9Erza/FrameHub**](https://github.com/9Erza/FrameHub)

If FrameHub is useful to you, **starring the repository** or supporting development helps the project grow.

---

## License

FrameHub is licensed under the [MIT License](LICENSE).
