# Changelog

## [1.2.0] - 2026-12-13

Redesign, Performance & Reliability Update. Release notes (English and Polish): [FrameHub v1.2.0](docs/RELEASE_NOTES_1.2.0.md). Installer: `FrameHub-Setup-1.2.0.exe` in **Assets** on [GitHub Releases](https://github.com/9Erza/FrameHub/releases); upgrades keep the installer identity and all user data.

### Fixed

- The button that closes a game's details in the Library was blank and did nothing.
- Exiting or restarting FrameHub restores an active optimization session and temporary CPU overrides.
  Before, the suspended processes stayed frozen and the next run could not resume them. A failed
  restore is shown, blocks the restart and asks before exiting.
- The LAN Companion ignores ASP.NET environment settings on the PC, which could add listeners or
  return internal error details.
- A Stop arriving just as a benchmark finished no longer leaves FrameHub refusing every optimization.
- A temporary CPU selection and stopping a background app can no longer reach a different process that
  took over the same process ID.
- Session Optimization lists games added to the Library after startup.
- The Dashboard no longer reports "No active session" while a session is running.
- A process that cannot be suspended is now named in the log together with the reason.
- CS2 config files are written without a byte order mark, which could break the first `autoexec.cfg`
  command.
- Restoring a CS2 backup first keeps the files it replaces, under `Backups\CS2\before-restore`.
- Damaged settings, profiles, library or session settings are restored from their backup copy.
- A capture without display timing no longer reports every frame as not displayed.
- Esc closes FrameHub's dialogs, and About has a close button.
- Headlines and large figures use the condensed Barlow faces that were already bundled but never drawn.
- The Hardware monitor shows the graphics card, not the integrated GPU.
- Uninstalling removes the startup entries FrameHub created.
- A stopped capture stays cancelled, and leaving the Processes page stops its auto-refresh.
- Restoring the priority of an ended game no longer races another change.
- The latest CS2 backup preset offers the backed-up values.
- Revoked and busy Companion telemetry connections close cleanly.

### Changed

- New look, part of the desktop redesign: graphite surfaces with one ember accent, the bundled
  Barlow typeface and consistent controls. No text is smaller than 12 px.
- Navigation is one flat list with Settings at the bottom. The project links moved to the About
  window.
- A session bar under every page shows the chosen game and the session state and has the one action:
  launch and optimize, or restore. It replaces the Dashboard quick start and the status lines in the
  navigation.
- Games show the cover your Steam client already stores, otherwise the large icon of the game, otherwise
  initials. Nothing is downloaded.
- The Library is a grid of covers with filter chips that count their games. Selecting a game opens its
  settings beside the grid, or over it in a narrow window.
- The Library also has a table view with each game's CPU profile, status, average FPS and date of the
  last benchmark. The chosen view is remembered.
- Long benchmark captures use far less memory when saved and opened.
- About and Settings no longer announce a future Supporter edition. FrameHub stays complete and free,
  and voluntary support through Buy Me a Coffee stays.
- The Library's game panel is redesigned: launch, benchmark and optimize on top, the CPU, CS2
  graphics and CS2 config tabs below, and a core map that shows performance cores with their threads
  and efficiency cores separately. Clicking a core's name selects the whole core.
- The Dashboard is redesigned around the chosen game: its Steam banner, CPU profile and what launching
  would suspend, a quick switcher, the newest benchmark with its frametime line, CPU load and recent
  activity. During a session it lists what each rule holds suspended.
- Frametime charts show a millisecond scale, and Compare draws both captures on one chart.
- One CPU core map is shared by the Library, Processes and Profiles. In Processes the list and the
  inspector stay side by side from 1100 px.
- The Hardware monitor shows each processor and graphics card by name with its load, clock, power and
  temperatures, and numbers core temperatures by core.
- The setup wizard, the session bar states and every confirmation share the new layout. Erasing all
  data asks for `RESET` in its own window.
- Failed launches, an unavailable or failed benchmark, several copies of a game, conflicting profiles,
  an incomplete restore and a damaged paired device list are shown as banners with the next action.
- The activity log has a details pane. Settings offers the log level, the DNS servers to compare, the
  paired devices with their permissions and an About button.
- The CS2 graphics tab switches between Steam accounts; the autoexec editor numbers its lines, marks
  unsaved changes and offers a radar scale.
- High contrast has its own design: cyan accent, a filled selected menu item and bordered panels.
- The corners of the FrameHub logo and application icon are orange to match the new look.

### Removed

- Unreferenced code, resources and localization strings, the developer benchmark harness, the unused GameData concept and the Supporter edition proof of concept.

## [1.1.1] - 2026-11-22

Release notes (English and Polish): [FrameHub v1.1.1](docs/RELEASE_NOTES_1.1.1.md). Installer: `FrameHub-Setup-1.1.1.exe` in **Assets** on [GitHub Releases](https://github.com/9Erza/FrameHub/releases); upgrades keep the installer identity and all user data.

### Fixed

- Dashboard System overview metrics stack title, value and description (titles were clipped in 1280 px windows).
- The sidebar profile-monitor line updates when profiles change.
- Top CPU preview leaves out FrameHub's own process.
- The product version is read from FrameHub.Core (version.txt) instead of the entry assembly.

## [1.1.0] - 2026-11-22

Release notes (English and Polish): [FrameHub v1.1.0](docs/RELEASE_NOTES_1.1.0.md). Installer: `FrameHub-Setup-1.1.0.exe` in **Assets** on [GitHub Releases](https://github.com/9Erza/FrameHub/releases). Upgrades keep the installer identity (`AppId A073F5F3-E7D0-45C7-A233-8A98B033385B`) and installation folder and preserve settings, Library, profiles, benchmark history and paired devices.

### Added

- GOG and Ubisoft Connect game discovery (read-only registry); Ubisoft games launch through `uplay://launch/<id>/0`, Epic games through the Epic Games Launcher protocol.
- erza.studio link in the sidebar footer and About dialog.
- Opt-in `LiveShellCapture` developer tool (real off-screen window captures and navigation timings).

### Fixed

- Elevated startup task registered with Task Scheduler priority 7 (below normal), inherited by FrameHub and games it launched; new tasks use 4, old tasks are reported for repair, FrameHub restores its own priority to Normal.
- CPU Sets were intersected with a stale restricted affinity mask; affinity is widened before CPU Sets are applied.
- Profiles re-apply when a game resets its own affinity/CPU Sets/priority; cached profiles skip the module-walk identity check; locked profile cache.
- Unreal Engine games are tracked by their `-Shipping` process; rescans repair stale executable paths; path heuristics judge only the install subfolder and skip anti-cheat bootstrappers; Steam roots normalized (no double scan) and in-progress downloads skipped; Epic engines, plug-ins, DLC and incomplete installs skipped.
- Shell launches no longer leak process handles or report handed-off protocol launches as failed.
- Library scans run off the UI thread; scanner diagnostics go to the log.
- Contradictory and repeated states across Dashboard, Session, Library, Benchmarks and Hardware; ready count no longer counts missing executables.
- Test relying on default CS2/League paths not existing; environment-dependent startup-activity test.

### Changed

- Executable paths are read with `QueryFullProcessImageName` (query-limited handle, never for Riot processes), falling back to `MainModule`.
- Sidebar labels equal page titles; game CPU settings live in the Library.
- Windows 11 window frame drawn by DWM (1 px theme border, rounded corners); Windows 10 keeps a WPF border.
- Library, Session Optimization and Settings views are kept between visits (7–20 ms instead of 100–130 ms); game icons load asynchronously.
- `version.txt` is `1.1.0`; manifest and Companion version placeholders follow.

## [1.0.1] - 2026-11-02

Cumulative release on top of the published 1.0.0 installer: `FrameHub-Setup-1.0.1.exe` in **Assets** on [GitHub Releases](https://github.com/9Erza/FrameHub/releases). Upgrades keep the historical installer identity (`AppId A073F5F3-E7D0-45C7-A233-8A98B033385B`), reuse the previous installation directory, preserve settings/profiles/library/benchmark history/paired devices, do not re-run the first-run wizard for existing installations, and never force PresentMon on users who deselected it.

### Added

- Six-step first-run setup wizard (welcome/language, Hardware monitoring, Companion, Live FPS, Start with Windows, summary) for fresh installs and interrupted onboardings; upgrades are stamped complete silently with all settings preserved. Draft-only persistence (saved on Finish/Skip), light OFF-by-default optional modules, always-on core process/CPU control and profile watcher, reopenable any time from Settings.
- Explicit Live FPS opt-in (`LiveTelemetryEnabled`, default OFF): the 250 ms native PresentMon loop runs only while Companion is enabled and Live FPS is enabled; one-demand benchmark capture is independent; disabling Companion coerces Live FPS off.
- Application data & reset workspace (seventh settings category): restore defaults keeping library/profiles/history/pairings; full `RESET`-armed wipe of FrameHub-owned data only, blocked during benchmark/session/recovery activity, leftover startup entry warns without failing the wipe, restart into the wizard.
- Optional PresentMon install step (checked by default): deselecting installs/repairs nothing and never starts `msiexec` for PresentMon; verified v2.5.1 shared service/API reused, otherwise embedded MSI installs silently (`/qn /norestart`); newer/unverified shared installs never downgraded; PresentMon never removed with FrameHub.
- Honest update notifications: notify only when the matching GitHub Release tag is published (non-draft, non-prerelease) and carries the expected `FrameHub-Setup-X.Y.Z.exe` asset; inconclusive verification surfaces an honest error instead of a false update; no downloads or executions.

### Fixed

- First-run keyboard flow (initial focus on the visible Next/Finish action, Enter on the summary, summary reflecting earlier choices, Esc/Skip light configuration).
- Window management W1 (FH-100-001/002/003/005/007/015/016): `WM_GETMINMAXINFO` work-area clamp for maximized windows, dark Library scan menu, bounded virtualized game lists, session workflow guide, library filter preservation.
- Desktop usability and localization refinements W2.
- Full-wipe status split: startup residue warns without failing data deletion or blocking the wizard restart.
- View-model retention and unbounded caches (shared 96-entry LRU icon cache, 200-entry Companion blob-URL cache with revocation, lifecycle detach on disposal).
- Startup registration reconciliation (Registry / elevated scheduled task / conflict / broken evaluated against real state, UAC-cancel feedback).

### Changed

- `version.txt` is now `1.0.1`; every user-visible surface reports 1.0.1 from this single source (WPF, Companion, installer file name, About, API status, benchmark metadata).
- Benchmark capture/analyzer engine unchanged (presentation-only virtualization and icon-cache work on top).
- Windows application manifest declares 1.0.1.0; Companion static version placeholders and asset cache-busting declare 1.0.1.

History of earlier releases is preserved below unchanged.

## [1.0.0] - 2026-10-28

Release notes (English and Polish): [FrameHub v1.0.0](docs/RELEASE_NOTES_1.0.0.md). Official Windows installer: `FrameHub-Setup-1.0.0.exe` on the [GitHub Releases page](https://github.com/9Erza/FrameHub/releases) once the asset is published.

### Functionality and reliability (October 2026)

- Added a **read-only DNS diagnostics panel** in Settings > Companion & Network: adapter/DHCP/static DNS information, resolver command previews and IPv4/IPv6/DoH latency comparison. It deliberately does not apply DNS changes.
- Added deterministic **CSV/Markdown benchmark comparison export**, including environment-difference context; improved owned save dialogs and error reporting.
- Improved **Processes & CPU** search, sorting, rule visibility and identity revalidation, plus **Profiles & Rules** conflict/validation feedback, enable toggles and persistence fixes.
- Improved Session Optimization recovery and process-resume checks; fixed UI-dispatcher synchronization, cancellation/disposal races and serialized process refresh/benchmark comparison rebuilds.
- Added **cooperative application restart** with approved arguments, bounded shutdown and feedback for success/timeouts/refused elevation, including logging continuity across restart.
- Added optional storage sensors and a **read-only timer-resolution display** to Hardware Monitor; clarified OFF/ON/UNAVAILABLE states.
- Added log severity filters, search, bounded display and clear confirmation; expanded localized error, status, empty and permission states.
- Improved Library scanning/filtering/ready-state feedback and Companion pairing/telemetry state handling. Existing core engines, benchmark math and safety boundaries were retained.

### Visual design and UX

- Major Desktop UI/UX overhaul (**Ember Signal**): new grouped navigation rail, Dashboard with actionable metrics and process preview, guided Session Optimization and benchmark flow, refreshed Processes/Profiles/Hardware/Settings, consistent EN/PL language behavior.
- New coherent **Frame Core** branding throughout the Windows application and Companion browser UI.
- Companion experience expanded to wide desktop browsers without sacrificing the fixed-navigation mobile layout; safer pairing, telemetry and navigation states.
- Existing Game Library, per-game CPU rules, reversible Session Optimization, active-game CPU Assignment, CS2 safety workflows and local benchmarking remain available.

### Added

- Official Frame Core visual identity: the approved dark-graphite/amber mark now ships in `FrameHub.App/Assets` (EXE icon, window, taskbar, tray, installer, shortcuts) and across the Companion web UI (header logo, favicon, Apple touch icon, graphite theme color).
- Companion desktop web composition: side navigation rail, wide-screen content grids and a centered settings workspace on viewports >= 1024 px, alongside the mobile app shell (fixed header, single scroll region, bottom navigation, safe-area support).
- Companion Settings/About now shows the running product version (live from `/api/v1/status`), with project and support links; the footer and desktop rail carry the same version.
- `ProductVersionTests`: single-source-of-truth coverage pinning `version.txt` to `1.0.0` and to the shipped assembly metadata.

### Changed

- Every user-visible surface reports **1.0.0** from the single `version.txt` source (WPF, Companion, installer file name, About, API status, current docs).
- Companion theme rebuilt on Frame Core tokens (`Colors.xaml` graphite/amber/ivory/steel); amber is reserved for primary actions and the active state.
- Companion hardening: hardware-off state renders the disabled notice with an enable action instead of empty tiles; pairing placeholders are localized; the language switch re-renders dynamic regions; the pair button gates on a non-empty token; live regions and skip-link/keyboard focus covered.

### Fixed

- Final polish: Companion pairing failures are localized in EN/PL, mobile RAM/VRAM units stay with their values, and narrow-phone header density is improved.
- Companion navigation exposes `aria-current` semantics; skip link meets the 44 px touch-target baseline and JavaScript asset URLs use versioned cache-busting.
- Windows EXE metadata now uses `FrameHub` instead of `FrameHub.App`; benchmark capture uses the same central product version as the rest of the application.

- Stale Polish strings surviving a desktop-language sync (e.g. benchmark history empty-state) are re-rendered after the switch.
- Hardware telemetry section no longer shows placeholder tiles before the first state arrives.

### Distribution and upgrades

- Distributed as a single Windows 10/11 x64 Inno Setup executable; Intel PresentMon Shared Service/API v2.5.1 is bundled for benchmarking and is installed or reused as appropriate.
- The installer keeps the historical FrameHub `AppId` (`A073F5F3-E7D0-45C7-A233-8A98B033385B`) from the previous installer family (0.4.0; originally recovered from 0.3.1). Existing Inno Setup installations can be upgraded in place without first uninstalling.
- User preferences, profiles and library files remain in `%APPDATA%\FrameHub`; benchmark history remains in `%LOCALAPPDATA%\FrameHub\Benchmarks`. Back up user settings before major upgrades.
- The desktop update checker notifies and opens the official release page; it does not silently download or execute installers. GitHub-generated source ZIP files are not the Windows installer.
- No bundled cloud account, cloud telemetry or automatic upload of benchmark recordings. Compatibility with individual games/anti-cheat environments is not guaranteed.

History of earlier releases is preserved below unchanged.

## [0.7.1] - 2026-08-18

### Changed

- Reworked the Companion mobile layout into a true app shell: fixed header, one vertical scrolling content region, and a layout-anchored bottom navigation that stays visible and tappable while scrolling.
- Improved iOS Safari viewport handling (`100dvh`, `viewport-fit=cover`, safe-area insets) so the shell stays stable when the browser toolbar expands or collapses and the navigation never sits under the home indicator.
- Introduced compact mobile spacing and density on phone viewports and contained all accidental horizontal overflow to the app shell.
- Replaced emoji navigation icons with consistent inline SVG application icons inheriting the active/inactive nav colors.
- Simplified the user-facing Companion footer to plain product copy.
- Added FrameHub browser identity to Companion: favicon, Apple touch icon and theme color derived from the official FrameHub logo.
- Improved the desktop update notification: the automatic check now runs once per process, only when the main window is actually presented (never during tray/minimized startup), silent when up to date or offline, and available updates are shown in a FrameHub-styled dialog shared with the manual "Check now" flow.
- Polished the desktop system tray context menu with FrameHub dark styling, version header, direct navigation submenu ("Go to" / "Przejdź do"), and complete EN/PL localization.
- Improved system tray click handling: single left click immediately restores and brings FrameHub to the foreground while remembering whether the window was previously Normal or Maximized.

### Fixed

- Steam-discovered games are launched through Steam rather than directly through their executable, preserving the expected Steam launch context.
- Tray restore now reliably brings FrameHub to the foreground with one left click.
- Custom window controls no longer retain stale focus/highlight state after tray restoration.
- Bottom navigation moving or disappearing while scrolling on mobile devices.
- Companion footer being hidden behind the mobile navigation and reachable only through rubber-band overscroll.
- Unintended page-wide horizontal scrolling/dragging of the Companion shell.
- Update popup appearing at inappropriate startup timing (silent tray or minimized starts).
- Potential indefinite hang on tray exit by implementing single-flight graceful shutdown with bounded cancellation deadlines for background services, Kestrel, and active benchmarks.
- Inconsistent window state restoration when opening from the system tray.

## [0.7.0] - 2026-08-18

- Added the LAN Companion Server (ASP.NET Core / Kestrel) and mobile web UI with cryptographically secure pairing, QR code connection, opaque session tokens, and granular permission scopes (`read:library`, `write:library-launch`, `read:telemetry`, `read:benchmarks`, `write:benchmarks`, `read:session-optimization`, `write:session-optimization`, `read:optimization-cpu`, `write:optimization-cpu`, `read:background-apps`, `write:background-apps`).
- Added real-time hardware telemetry streaming via WebSocket with automatic reconnection and fallback, accompanied by lease-controlled background hardware monitoring and automated sensor shutdown.
- Added Game CPU Assignment (`Przydział CPU dla gry` / `Game CPU Assignment`): active-game temporary CPU scheduling override (Processor Affinity and CPU Sets) with topology presets (All Cores, Physical Only, Clear) and hardware-aware CPU Sets recommendations.
- Added Gaming Quick Actions / Gaming Mode on Dashboard: one-click unified launch combining trusted Library game startup, shared launch cooldown arbitration, and Session Optimization lifecycle management.
- Added Benchmark Environment Metadata v1: one-shot, best-effort environment context capture (OS build, CPU model, GPU name and driver version, system RAM, primary display resolution and refresh rate, FrameHub version) stored alongside benchmark captures, surfaced in Desktop benchmark details, and compared across sessions.
- Added trusted Background App Control in Companion for explicitly opted-in library background tools with process identity revalidation and benchmark preemption arbitration.
- Added conservative Riot Games management (League of Legends, VALORANT): passive Start Menu shortcut discovery, official shortcut launching, and strict non-mutation / non-benchmark exclusion for Riot game, client, and Vanguard processes.
- Added Missing Executable handling across Desktop and Companion with safe disabled action states and user-facing status indicators.
- Added client-side game icon caching via IndexedDB in Companion web interface with official branding and refined UI polish.
- Completed comprehensive Runtime Resource & Overhead Audit: confirmed bounded idle resource consumption, flat long-duration idle stability, and lease-controlled hardware monitor shutdown.
- Redesigned and polished desktop navigation ("Games & Optimization" / "Gry i optymalizacja"), Quick Start cards, ComboBox display styling, and dual-language Polish/English localization.

## [0.6.0] - 2026-08-09

- Added production benchmarking through the PresentMon Shared Service/API with exact-PID capture, automatic running-game detection from Game Library, asynchronous cancellation, readiness reporting and diagnostics.
- Added the WPF Capture, History and same-game Compare workflow with local session management, benchmark context, quality warnings and a spike-preserving frame-time graph.
- Added Average FPS, median FPS, 1% Low, 0.1% Low, frame-time percentile reporting and comparison deltas backed by FrameHub's existing analyzer semantics.
- Added the configurable Windows global benchmark Start/Stop hotkey without keyboard hooks.
- Added schema-v1 history discovery compatible with developer-harness sessions, corrupt-session isolation, safe deletion, Dashboard and Game Library integration, and English/Polish localization.
- Bundled the pinned official PresentMon v2.5.1 MSI inside the single FrameHub installer, with hash verification, prerequisite repair/reuse checks, licensing and third-party notices.
- Redesigned the application shell and feature pages with a denser dark-slate visual system, consistent shared controls and simplified Segoe UI typography.

## [0.5.0] - 2026-08-09

- Completed the major FrameHub UI/UX overhaul.
- Improved Session Optimization reliability and recovery.
- Hardened Windows startup configuration and verification.
- Added path-aware process profile matching.
- Improved Hardware Monitor lifecycle and background polling.
- Added deterministic CS2 Steam userdata selection and account-scoped backups.
- Added collision-safe CS2 backup naming.
- Improved game-library filtering.
- Added Polish and English documentation.
- Added CI and expanded regression coverage.
- Added Inno Setup packaging with direct upgrade support from FrameHub 0.4.x.
