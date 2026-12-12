# Backlog

Concrete open items. Verify an item against the code before acting on it.

## Manual verification never performed

- Live PresentMon capture, preemption and live FPS in a real game.
- Hardware sensors and lease behavior on real hardware.
- Install, upgrade and uninstall of the built setup on a clean Windows machine.
- Companion pairing, scope denial and reconnect from real devices.
- Tray icon, balloon tip, clicks, exit, restart and the full 8 s shutdown budget.
- Dashboard, Benchmarks, Session and Settings screens after the December 2026 view-model refactors.
- PL/EN text fit at 125–200% system DPI, screen reader, keyboard-only walkthrough.
- DNS diagnostics UI and admin restart on a real system.

## Code and test candidates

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
