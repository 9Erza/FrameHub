# Roadmap

The single plan for FrameHub. Shipped changes are in the [changelog](../CHANGELOG.md); concrete open
tasks are in the [backlog](BACKLOG.md).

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

Processes (one-off changes), Profiles (persistent rules), Session (temporary background suspension)
and Game CPU Assignment (temporary active-game scheduling) stay distinct concepts.

### Open owner decisions

- Final navigation/content map and state terminology (ready, running, unavailable, needs attention,
  restored).
- Whether EA app and Battle.net discovery are release goals (manual add works today).
- `FrameHub.GameData`: adopt or remove.
- Toolkit module (`Module.Toolkit.*` keys are reserved for it): yes or no.
- Private Supporter repository and adoption of a newer pinned public SHA
  ([rules](supporter/EDITION-INTEGRATION.md)).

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
