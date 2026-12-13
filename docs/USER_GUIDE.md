# FrameHub User Guide

[Polski](USER_GUIDE.pl.md)

## Installing or upgrading (v1.1.1)

Download `FrameHub-Setup-1.1.1.exe` from the **Assets** section of the **v1.1.1** [GitHub Releases](https://github.com/9Erza/FrameHub/releases) page. Do not use the automatically generated source ZIP as an installer. The installer requires Windows 10/11 x64 and administrator permission.

The installer offers **Intel PresentMon 2.5.1** as a checked-by-default optional component. When selected, Setup reuses a verified v2.5.1 shared service/API installation or installs the embedded MSI silently (`/qn /norestart`); a newer or unverified shared installation is never downgraded automatically. When deselected, Setup installs nothing, repairs nothing and never starts `msiexec` for PresentMon — an already installed PresentMon is left untouched and may still be used. PresentMon is a shared prerequisite and may remain installed after FrameHub is removed. Without PresentMon the application runs normally, while live FPS preview and benchmark capture report the missing dependency with its cause instead of failing.

For an existing FrameHub Inno Setup installation (including 1.0.0), **close FrameHub and run the new installer without uninstalling the old version**. The historical Inno Setup `AppId` and previous directory are reused. The user's configuration, profiles and library are kept separately under `%APPDATA%\FrameHub`; benchmark history is under `%LOCALAPPDATA%\FrameHub\Benchmarks`. The first-run wizard does not reappear for existing installations. On upgrade from 1.0.0 the PresentMon step defaults to selected (1.0.0 had no such choice); on later upgrades the previous selection is pre-selected. A backup of personal settings is recommended before a major version upgrade.

The application only checks for updates and directs you to GitHub; it does not download or execute the installer automatically.

---

## First-run setup (v1.1.1)

On a fresh installation (or after full data erase) FrameHub shows a three-step wizard: welcome and language, the optional features (Hardware monitoring, Companion, Live FPS, Start with Windows) and a summary. Optional modules default OFF for a light footprint; core process/CPU control, profiles and the profile watcher stay always on and are not toggleable here. The wizard works on a draft saved only on Finish/Skip, so closing it cannot corrupt settings; an interrupted first run resumes the wizard on next launch.

Upgrades never show the wizard. You can reopen it any time from **Settings → Application data & reset → First-run setup**. Keyboard flow is predictable: focus starts on the visible primary action, Enter activates Finish on the summary, Esc activates Skip. Disabling Companion in the wizard also disables Live FPS, since Live FPS requires Companion.

---

On first launch, scan the **Library**. Add custom folders or a manual executable if a launcher scan misses a game. Select an item to save its CPU profile; **Save** persists a rule, while **Optimize/Apply** attempts to change currently running matching processes. The session bar under every page shows the chosen game and has one action: **Launch and optimize**, or **Restore** while a session runs.

Use **Session Optimization** to choose what background processes may be suspended while gaming, preview the candidate list, and run an automatic or manual session. FrameHub records suspended processes and restores them safely upon session completion or recovery; it does not terminate them. Exiting or restarting FrameHub restores an active session first; minimizing to the tray keeps it running. If the restore fails, FrameHub does not restart, asks before exiting and keeps the recovery journal. If FrameHub was closed abnormally, it cannot tell whether a process is still suspended and asks you to close the listed processes yourself.

**Processes & CPU** provides direct control over running processes, allowing immediate assignment of CPU Sets, Processor Affinity, or process priority. **Profiles** manages persistent rules applied automatically by the profile watcher.

For CS2, close the game before scanning, editing, or restoring config. FrameHub creates backups and will not silently choose among ambiguous Steam userdata accounts. Hardware Monitor is opt-in; sensors run only while needed. Settings includes tray, language, logs, startup, Companion pairing, and optional elevation. Data and logs are stored under `%APPDATA%\FrameHub`.

When CS2 config is detected in exactly one Steam userdata folder, FrameHub uses it automatically. If several valid folders exist, choose the numeric Steam userdata ID in the CS2 detail view. Until then, FrameHub blocks editable config reads and all CS2 write actions. New backups are kept separate for each resolved userdata path. Restoring a backup first copies the files it replaces to `%APPDATA%\FrameHub\Backups\CS2\before-restore`, so they can be recovered by hand.

---

## Screens

- **Dashboard:** the chosen game and what launching it would suspend, a game switcher, profile and
  benchmark engine status, the newest benchmark, CPU load and recent activity.
- **Library:** covers or a table, filters, per-game CPU settings and CS2 configuration.
- **Session:** configure → preview → start → restore; Restore stays reachable.
- **Benchmarks:** names the specific cause when capture is blocked; history and comparison with
  CSV/Markdown export.
- **Processes / Profiles:** one-off changes and persistent rules; Riot and benchmark-active processes
  are skipped.
- **Hardware Monitor:** off, on or unavailable; sensors run only while enabled and needed.
- **Logs:** severity filter, search and the details of the selected entry.
- **Settings → Companion & Network:** also a read-only DNS diagnostics panel that changes nothing.
- **Settings → Application data & reset:** restore default settings (library, profiles, benchmark
  history and paired devices are kept) or erase FrameHub data after typing `RESET`. Erase is blocked
  during a benchmark, session or recovery.

Change the language (EN/PL) in **Settings**. Export files always use invariant formatting and UTC.

---

## LAN Companion & Game CPU Assignment

1. In Desktop FrameHub, navigate to **Settings > Companion & Network**. Ensure Companion is enabled.
2. Open the pairing modal to display the LAN address and pairing QR code.
3. On your mobile device (connected to the same local Wi-Fi/LAN), scan the QR code or open the displayed URL in your mobile browser.
4. Complete the one-time pairing to establish a secure session token.
5. In the Companion web interface:
   - **Telemetry**: View real-time CPU, GPU, RAM, and live PresentMon telemetry streamed over WebSocket.
     Live FPS preview is a separate opt-in (**Settings > Companion & Network > Live FPS monitoring**,
     default OFF): the continuous PresentMon loop runs only while Companion is enabled **and**
     Live FPS is enabled. Disabling Companion switches Live FPS off as well. One-demand benchmark
     capture works regardless of this switch.
   - **Library & Quick Actions**: Browse detected games and launch them remotely.
   - **Game CPU Assignment**: When a game is active, temporarily adjust CPU core scheduling using topology presets (All Cores, Physical Only, Clear) or custom CPU Sets.
   - **Session Optimization**: Monitor and control background app suspension.
   - **Benchmarks**: Monitor active benchmark progress or trigger remote capture.
6. The Companion adapts to the screen: on wide desktop browser windows it shows a side navigation rail with multi-column content grids; on phones it behaves as a mobile app shell — the bottom navigation stays fixed while content scrolls, it works in mobile Safari/Chrome, and it can be added to your home screen with the FrameHub icon. The running product version is shown in **Settings > About** (and in the footer).

---

## Update Checks

With **Settings > Check for updates at startup** enabled, FrameHub checks for a new release once per application run — but only after the main window is actually shown to you. It never interrupts silent tray/minimized startup, stays silent when you are up to date or offline, and shows a FrameHub-styled dialog with a direct link to the release page when a new version is available. A notification appears only when the matching GitHub Release is actually published and carries the expected `FrameHub-Setup-X.Y.Z.exe` installer asset — a newer version number without a ready release never triggers the dialog. **Settings > Check now** performs a manual check at any time and uses the same dialog; no installers are downloaded or executed automatically.

---

## Benchmarks

1. Add or scan the game in **Game Library**.
2. Start the game.
3. Open **Benchmarks**, or select the game and press **Benchmark** in its Library detail.
4. Select 30, 60, 120 seconds or a custom 10–600 second duration, plus an optional countdown.
5. Start the test, return focus to the game, and reproduce the intended scene/workload.
6. Review Average FPS, 1% Low, 0.1% Low, P95/P99 frame time, environment metadata (OS, CPU, GPU driver, RAM, display), quality warnings and the frame-time graph.
7. Repeat under the same game, graphics, scene and system conditions.
8. Use **Compare** for two completed sessions of that game. Their frame times share one chart; each
   line ends when its recording ends.

The global benchmark hotkey is unassigned and disabled by default. Configure it under **Settings > Benchmark hotkey** by selecting **Change / record shortcut**, then pressing a supported modifier combination (or F8–F12). The same shortcut starts and stops capture while FrameHub is focused, minimized, in the tray, or while the game has focus. A hotkey start is immediate; the normal Start button still uses the configured countdown, and the saved countdown is not changed. FrameHub implements this with the Windows `RegisterHotKey` API and does not install a keyboard hook.

The hotkey uses the selected running library game. If none is selected, FrameHub proceeds only when exactly one benchmarkable library game is running. When multiple games make the target ambiguous, it logs the event and asks you to select the game in FrameHub instead of guessing.

Average FPS describes throughput; 1%/0.1% Low and high frame-time percentiles help expose intermittent stutter and pacing problems. They do not identify the cause by themselves. Capture records the current CPU profile, Session Optimization state, and system environment metadata, but never changes game processes directly. **History** lists saved sessions, can open their folder, and can permanently delete one validated session.

Data remains under `%LOCALAPPDATA%\FrameHub\Benchmarks`; settings and logs remain under `%APPDATA%\FrameHub`. No benchmark data is uploaded. If the benchmark engine is unavailable, the Benchmarks view names the specific cause (no game selected/running, missing PresentMon service, no permission, or hotkey unset) instead of a generic reinstall hint. The installer offers the pinned PresentMon prerequisite as a checked-by-default optional component — keep it selected unless you manage PresentMon yourself, and reinstall it only when the engine panel reports the service itself missing. FrameHub itself does not inject into games or read game memory; compatibility with a particular game or anti-cheat may vary.
