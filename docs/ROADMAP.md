# Roadmap

The single plan for FrameHub. Shipped changes are in the [changelog](../CHANGELOG.md).

## Product

FrameHub brings game discovery, session optimization, process controls and performance measurement
into one native Windows application for PC players. Success means users see what is happening, choose
actions deliberately and can recover from a session. The LAN Companion is a separately authenticated
web interface.

FrameHub is one complete, free, MIT-licensed application: no paid edition, paywall, DRM, accounts,
license server or feature gating. Supporting the project is voluntary.

Principles: show the real state and explain unavailable data; never invent measurements or artwork;
keep consequential actions deliberate and recovery visible; preserve existing capabilities and native
Windows conventions; stay usable at practical window sizes.

## Current focus

The accepted desktop redesign (below), delivered in stages. It stays on
WPF and .NET 10 and keeps every existing capability and all saved data. No new module, launcher, system
tweak, HUD, cloud service or language migration. Reduce visible complexity before removing anything;
removal or migration needs explicit owner approval.

Common jobs the interface must make clear:

1. Find or add a game and see whether it is ready.
2. Start a game or prepare a safe optimization session.
3. Understand what FrameHub will change and restore it.
4. Capture and compare a benchmark.

| Phase | Status | Remaining |
|---|---|---|
| Current baseline (performance, user tasks) | Partial | Re-measure the current release; observe users |
| Navigation and Dashboard | In progress | Primary/Advanced grouping and 3-step first run are implemented; usability test with five users (target: four complete core tasks unaided) |
| Library and Session workflows | Not started | Shorter Session flow: choose, review affected processes, confirm; Restore always reachable |
| Advanced tools and Companion clarity | Not started | State target, effect, persistence and reversal next to each action |
| Presentation maintainability | In progress | See [CODEHEALTH.md](CODEHEALTH.md) |
| Measured optimization | In progress | Synthetic timings on a development machine: Library running-state projection 1.2 ms for 2,000 items against 350 processes (no index needed); raw capture files are streamed. History listing takes about 0.26 s at 1,000 sessions and is read on every Companion history request |
| Release readiness | Not started | Clean-machine install, upgrade, data preservation, uninstall |

### Open owner decisions

- Final navigation/content map and state terminology (ready, running, unavailable, needs attention,
  restored).
- Whether EA app and Battle.net discovery are release goals (manual add works today).
- System Toolkit module (safe cleanup, shortcuts, repair tools): yes or no. Nothing is implemented.

## Release blockers: manual verification never performed

- Live PresentMon capture, preemption and live FPS in a real game.
- Hardware sensors and lease behavior on real hardware.
- Install, upgrade and uninstall of the built setup on a clean Windows machine.
- Companion pairing, scope denial and reconnect from real devices.
- Tray icon, balloon tip, clicks, exit, restart and the full 8 s shutdown budget.
- Dashboard, Benchmarks, Session and Settings screens after the December 2026 view-model refactors.
- PL/EN text fit at 125–200% system DPI, screen reader, keyboard-only walkthrough.
- DNS diagnostics UI and admin restart on a real system.

## Resume here

The owner approved the redesign plan and authorised merging each stage once review and required checks
pass, without a manual check per pull request. No release or tag without the owner's approval. Do not
run FrameHub on the owner's system, touch processes or real user data, or install software.

### State on 2026-12-13 (stage 7 in validation)

| Stage | State |
|---|---|
| Earlier fixes (PRs 89, 91, 98, 102, 106, 107) | Merged |
| 0–4 | Merged (PRs 108–112) |
| 5 Library: grid, table, game panel | Merged (PRs 113–115) |
| 6 CPU core map | Control merged with PR 115, used by Library only; Processes and Profiles still to move |
| 7 Dashboard | Implementation in review; visual validation open |
| 8–12 | Not started |

- Dashboard work is on `feat/redesign-dashboard`, fast-forwarded to `origin/main` (`a372fb1`, PR 115).
  Branch subsequent stages from the updated `origin/main`.
- The Steam artwork lookup now shares one typed cover/banner selection. See [CodeHealth](CODEHEALTH.md).

### To finish stage 7

1. Compare the populated Dashboard, active session (05), and game without a completed benchmark
   (11), including the compact layout. The active hero uses the smaller height from mockup 05 and
   hides the game picker. High contrast replaces the banner overlay with a solid surface.
2. The CPU cost of streaming a long capture for the chart still needs measurement. The new condensed
   fonts affect the other pages, which need a visual check as each stage is finished.
3. Rerun the required checks for any follow-up edits and merge when review and CI pass.

### Remaining stages

Numbers are mockup exports. One branch and pull request per stage.

| Stage | Mockups | Notes |
|---|---|---|
| 8 Benchmarks | 15–18 | Overlaid comparison charts; `FrametimeChart` already draws the millisecond scale |
| 9 Session, Processes, Profiles | 04, 06, 07, 19, 20, 39b | Reuse `CpuCoreMap` with `CpuCoreMapViewModel` (finishes stage 6); keep recovery reachable |
| 10 Hardware | 21, 22 | Show collected clocks, power, hot spot, core temperatures; missing reads "—" |
| 11 Settings, Logs, wizard, dialogs | 12, 23–36 | One dialog style replacing system message boxes: Cancel focused for irreversible actions, red only for delete, amber for overwrite |
| 12 Accessibility, DPI, performance | 40–42 | Also compare 09, 10, 13, 14 (Library without covers, empty, CS2 tabs; never compared); remove unused styles, color aliases and `CurrentSubtitle`; user guide, release notes, final summary to the owner |

### Design source and decisions

- Mockups: `C:\FrameHubDesign\FrameHub.pen` (read with the Pencil MCP only); PNG exports, numbered as
  above, in `C:\FrameHubDesign\Export`. Frame `QGDmK` (export 42) states the design rules. The design
  system in code is `FrameHub.App/Themes` (`Colors`, `Typography`, `Controls`); there is no separate
  design document.
- WPF files Barlow Condensed under `Barlow`: display and metric styles also need
  `FontStretch="Condensed"`. A margin on a `TabItem` clips its header; space it inside the template.
- Owners: the session bar holds the chosen game, the session coordinator builds suspend rules,
  `ProfileService.FindLinked` resolves a game's profile, `GameIconCache` holds all art (32 MB).
- Offscreen renders: `LedgerPrototypeRenders` writes to `%TEMP%\FrameHub-Shell-Screens`. To show games,
  seed synthetic library and benchmark data in that test temporarily (it then fails only on the shot
  count, 40 instead of 20) and restore the file.

### Testing beside an installed FrameHub

Before starting a test build beside an installed FrameHub, point `FRAMEHUB_DATA_DIR` and
`FRAMEHUB_LOCAL_DATA_DIR` to a temporary folder and put `{"OnboardingCompletedVersion":1}` in its
`settings.json`. Otherwise finishing or skipping the first-run wizard removes the installed app's
autostart, which the data folder does not isolate.

## Merged without a complete manual check

Not tested by anyone; treat as unverified until the owner reports a result.

| Change | Still to check |
|---|---|
| Restore on Exit and Restart | Hiding to the tray keeps the session, both restarts, the priority restore, recovery after FrameHub is killed |
| Graphics card on a PC with two GPUs | The whole check |
| Uninstall removes the startup task and Run value | The whole check, in a VM or Windows Sandbox |
| Session game list, Dashboard session status, suspend failure log | The whole check |
| Redesign stages | Appearance and behaviour on a real window; only offscreen renders of synthetic data were reviewed |

## Desktop redesign (A+)

Accepted by the owner on 2026-12-13. Source: the owner's design file `FrameHub.pen` (kept outside the
repository), 43 screens. Kept from it: colors, Barlow and Barlow Condensed, side navigation, cover and
table Library, the new CPU core map and one global session bar. Also accepted: covers, table view,
average FPS and last capture date, the latest frametime chart on the Dashboard, overlaid comparison
charts and contextual repair actions. The LAN Companion web frontend is not part of it.

Rules for every stage:

- One pull request, the app fully working after it. No new package, service, timer or animation.
- Business logic and state keep their owners; views change first, view models only where a stage says so.
- EN/PL parity, keyboard access, screen reader names, high contrast, 880×460 and 125–200% DPI.
  Smallest text 12 px; layouts reflow or scroll, type never shrinks.
- Tests that pin XAML are moved to the new structure with the same guarantee; the PR names each one.
- CodeScene gates and CI as usual. Visual acceptance is the owner's (`UI NOT VERIFIED` until then).

| Stage | Scope | Reuses | Main risk |
|---|---|---|---|
| 0 | Measurement procedure in [DEVELOPMENT.md](DEVELOPMENT.md); no baseline has been measured | — | Without a baseline, "no slower" cannot be shown |
| 1 | Bundled Barlow fonts (OFL), color and type tokens, control styles, high contrast | `Themes/*.xaml` keys | Wider text clips PL/EN; small-size rendering in WPF |
| 2 | Window chrome, navigation rail (wide and collapsed), page header | `MainWindow`, `ShellViewModel` | Keyboard focus and window geometry regressions |
| 3 | Global session bar with all states, "Launch and optimize"; Dashboard start/restore moves into it | `SessionOptimizationCoordinator`, `GamingQuickActionService`, `BenchmarkCaptureCoordinator` state | A second session state; restore is refused during a capture and must say so |
| 4 | Game art: local launcher covers, large EXE icon, then initials; async, bounded cache | `GameIconCache`, Library scanners | Local cover layout verified for none but Steam; the current icon call returns 32 px only; memory |
| 5 | Library: cover grid, then table with average FPS and last capture, then game inspector (three PRs) | `LibraryViewModel`, `BenchmarkStorageService` | WPF has no virtualizing wrap panel; history reading must stay off the UI thread |
| 6 | One CPU core map control for Library, Processes and Profiles | Existing topology and selection models | Wrong P/E/SMT grouping on other CPUs; affinity meaning must not change |
| 7 | Dashboard: compact hero during a session, latest frametime chart, empty states | `DashboardViewModel`, `FrametimeChart`, `BenchmarkStorageService` | Loading raw frames on activation; downsample |
| 8 | Benchmarks: capture, history, comparison with overlaid charts | `BenchmarkViewModel`, `FrametimeChart` | Aligning captures of different length |
| 9 | Session Optimization, Processes, Profiles layouts | Their view models | Dense tables; recovery must stay reachable |
| 10 | Hardware monitor, showing already collected clocks, power, hot spot and core temperatures | `HardwareMonitorService`, `HardwareViewModel` | Missing sensors must read "—", never zero |
| 11 | Settings, Logs, first-run wizard, one dialog style, contextual repair actions | `ModernDialogService`, existing commands | Replacing system message boxes changes modal flow |
| 12 | Accessibility, DPI and performance pass against the baseline; user guide and release notes | — | Needs real hardware and the owner's eyes |

`SessionBarViewModel` presents the bar. It owns only the selected game and its own busy state; session
lifecycle and arbitration stay where they are.

No external artwork service, API key or account. Launchers without a usable local cover show the EXE
icon. Mockup images are never shipped as game art.

## Open code and test items

Verify an item against the code before acting on it.

| Priority | Item | Note |
|---|---|---|
| P2 | One Discord process sometimes fails to suspend | Not reproduced. The reason is now logged; read it at the next occurrence |
| P2 | Automation seems delayed after restarting FrameHub | Not confirmed. The first detection runs 3 s after startup; time it on the next build |
| P2 | Session preview queries on the coordinator | Extract a query service only if another consumer needs them |
| P3 | Page refresh continues while FrameHub is hidden in the tray | Processes and Hardware keep polling; measure the cost before changing it |
| P3 | An exception from a session or detection command ends the app | It is only logged; decide between staying open with a message and exiting |
| P3 | A paired device name has no length limit | Bound it at pairing |
| P3 | Live telemetry reads at most 256 frames per 250 ms | Above about 1,000 FPS the live values lag |
| P3 | A session journal whose two copies are both unreadable counts as no session | Keep a copy and tell the user |
| P3 | The setup is not code-signed | Owner decision; Windows SmartScreen warns on download |
| P3 | Benchmark test temp cleanup can hit a transient `raw-frames.json` lock | Shared bounded-retry temp scope if it recurs |

## Known limitations

- EA app and Battle.net games are not discovered automatically.
- Benchmark analysis does not segment warm-up, pauses or loading screens.
- Windows 10 uses a FrameHub-drawn window border.

## Riot Games boundaries

- Discovery reads only official Riot-created Start Menu shortcuts; launch executes the shortcut
  itself with no FrameHub arguments.
- Riot processes are never mutated; Session and Gaming Mode affect other processes only.
- Riot games are excluded from capture, live PresentMon and the Companion active game.
- Teamfight Tactics is not discovered (its process identity collides with League of Legends).
- FrameHub is not Riot-approved; a Riot-integrated product may require Riot developer review.

## Deferred, not to be started without approval

HUD/overlay, WinUI 3 or Rust migration, light theme, auto-updater or update backend, public
server/VPS, DNS mutation (requires proven rollback), benchmark trends, per-game Session rules,
PresentMon upgrade beyond the pinned 2.5.1 (requires ABI validation), generic "FPS boost" tweaks,
additional launcher discovery without a confirmed need.
