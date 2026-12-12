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

## Pull requests waiting for a manual check

Check in this order; each PR states the steps.

1. [#89](https://github.com/9Erza/FrameHub/pull/89): restore on Exit and Restart. The owner accepted that a session
   survives neither; the real-system check remains. Until it merges, exiting with an active session
   leaves processes suspended.
2. [#91](https://github.com/9Erza/FrameHub/pull/91): the graphics card is shown on a PC with two GPUs.
3. [#98](https://github.com/9Erza/FrameHub/pull/98): uninstall removes the startup task and Run value.
4. [#102](https://github.com/9Erza/FrameHub/pull/102): Esc closes the dialogs and About has a close button.

## Open code and test items

Verify an item against the code before acting on it.

| Priority | Item | Note |
|---|---|---|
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
