# Roadmap

The single plan for FrameHub. Shipped changes are in the [changelog](../CHANGELOG.md).

## Product

FrameHub brings game discovery, session optimization, process controls and performance measurement
into one native Windows application for PC players. Success means users see what is happening, choose
actions deliberately and can recover from a session. The LAN Companion is a separately authenticated
web interface.

Principles: show the real state and explain unavailable data; never invent measurements or artwork;
keep consequential actions deliberate and recovery visible; preserve existing capabilities and native
Windows conventions; stay usable at practical window sizes.

## Current focus

Quality, not features: simplify common journeys, improve maintainability, measure before optimizing,
and finish release readiness. No new module, launcher, system tweak, HUD, cloud service or language
migration. Reduce visible complexity before removing anything; removal or migration needs explicit
owner approval.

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
| Measured optimization | Not started | Needs the baseline |
| Release readiness | Not started | Clean-machine install, upgrade, data preservation, uninstall |

### Open owner decisions

- Final navigation/content map and state terminology (ready, running, unavailable, needs attention,
  restored).
- Whether EA app and Battle.net discovery are release goals (manual add works today).
- System Toolkit module (safe cleanup, shortcuts, repair tools): yes or no. Nothing is implemented.
- Supporter edition: continue or retire the proof of concept. Retiring it also means removing the
  required `supporter-compat` check from branch protection.

## Release blockers: manual verification never performed

- Live PresentMon capture, preemption and live FPS in a real game.
- Hardware sensors and lease behavior on real hardware.
- Install, upgrade and uninstall of the built setup on a clean Windows machine.
- Companion pairing, scope denial and reconnect from real devices.
- Tray icon, balloon tip, clicks, exit, restart and the full 8 s shutdown budget.
- Dashboard, Benchmarks, Session and Settings screens after the December 2026 view-model refactors.
- PL/EN text fit at 125–200% system DPI, screen reader, keyboard-only walkthrough.
- DNS diagnostics UI and admin restart on a real system.

## Open code and test items

Verify an item against the code before acting on it.

| Priority | Item | Note |
|---|---|---|
| P2 | Remaining lambda event subscriptions | Check `HardwareViewModel`, `ProfilesViewModel`, `ShellViewModel`, `MainWindow` for retention |
| P2 | Session preview queries on the coordinator | Extract a query service only if another consumer needs them |
| P2 | Library running-state projection is O(processes × targets) | Index by name/path only if measured |
| P3 | `_isLocallyAwaitingCapture` / `_localTerminalApplied` in `BenchmarkViewModel` | Unsynchronized on the no-`Application` test path |
| P3 | `GamingQuickActionServiceTests` subscription test never disposes | Test hygiene |
| P3 | Benchmark test temp cleanup can hit a transient `raw-frames.json` lock | Shared bounded-retry temp scope if it recurs |
| P3 | Behavior tests for Companion JavaScript | Only syntax is checked today |
| P3 | `DeviceRecordStore` private atomic writer | Converge only without changing failure semantics |
| P3 | Update check has no signature threat model | Read-only `version.txt` check today |
| P3 | Profile apply re-checks identity, then changes affinity and priority by PID | Small PID-reuse window in `OptimizationService.ApplyProfileToPid`; `ProcessService` has identity overloads for priority only |
| P3 | `AsyncRelayCommand` does not catch exceptions | A failing command ends the app; decide whether that is intended |
| P3 | Scope revocation cancels the pending WebSocket receive after the close frame | The close handshake may not complete on the server side |

## Known limitations

- EA app and Battle.net games are not discovered automatically.
- Benchmark analysis does not segment warm-up, pauses or loading screens.
- Windows 10 uses a FrameHub-drawn window border.

## Supporter edition

Proof of concept only: no private repository, extension or payment integration exists. The rules that
bind any future work:

- This MIT repository is the single source of truth for all shared code. FrameHub stays complete and
  free: no paywall, DRM, accounts, license server or feature gating.
- A Supporter edition may only add new modules, kept in a private repository that references this one
  by the pinned commit in `supporter/edition.manifest.json` and never copies it.
- A newer commit is adopted only after `SupporterEditionTests` and the public suites pass against it.
- Private-only code never ships in public artifacts.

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
