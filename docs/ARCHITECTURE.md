# FrameHub architecture

Ownership rules, the sole-owner table and safety invariants are in [AGENTS.md](../AGENTS.md). This
document records how the parts fit together and what the code alone does not tell you. Benchmark
details are in [BENCHMARKING.md](BENCHMARKING.md).

## Projects and layers

- `FrameHub.Core`: domain models, Windows/native services, process observation and mutation, Library
  persistence and scanning, Session primitives, hardware monitoring, benchmark capture, analysis and
  storage.
- `FrameHub.App`: WPF presentation, localization, application composition, authoritative Session
  coordination, and adapters exposing existing behavior to Companion.
- `FrameHub.Companion`: ASP.NET Core HTTP/WebSocket host, authentication, scopes, rate limits, DTO
  contracts and the static vanilla JavaScript UI.
- `FrameHub.Tests`, `FrameHub.Companion.Tests`: Core/Desktop and Companion regression suites.

## Runtime composition

`ShellViewModel` creates one `AppRuntimeService`. It loads settings, profiles and CPU topology,
composes process observation, benchmarking, Active Game, live telemetry, Session, Library, Background
Apps and the Companion adapters, then starts only configured or required work.

Shutdown has one end-to-end budget (`MainWindow` → `ShellViewModel.ShutdownAsync` →
`AppRuntimeService.ShutdownAsync`, 8 s); a timeout surfaces an error instead of a blind kill. Tray
restart starts a verified successor process (whitelisted `--tray` / `--minimized` only), then runs
the same graceful shutdown.

Exit and restart first restore the session this run started and any temporary active-game CPU or
priority override; the next run could not prove it owns those changes. This happens before the
window commits to closing (`SessionCloseGate`), and new sessions are refused meanwhile. When the
restore fails the journal is kept, a restart is refused and an exit needs the user's consent; the
teardown then does not retry, so the journal stays as the failed attempt left it. A
Windows logoff skips the dialog and only the teardown runs. Hiding to the tray changes nothing. A
journal loaded from an earlier run (crash) is never restored without the user.

## Process observation and mutation

- Non-destructive consumers call `ProcessObservationSnapshotProvider.GetSnapshotAsync`. A snapshot is
  reused for 250 ms; an expired one starts a single enumeration that concurrent callers await. The
  provider owns no timer. A snapshot never authorizes a mutation.
- `ProcessScannerService` owns every process projection. The Processes page CPU sampler stays
  separate and singular because CPU deltas and working set need live handles.
- `ProcessService` applies priority, affinity and CPU Sets. Applying CPU Sets first widens a
  restricted hard-affinity mask back to the system mask: CPU Sets are intersected with affinity, so
  a stale mask would silently override the selection.
- `OptimizationService` applies profiles. It caches applied signatures by PID and start time; a
  cached process is re-validated and re-applied only when a read-only drift check shows that it
  changed its own scheduling. Unreadable state never counts as drift.
- Background App Stop freshly targets by name, captures PID/start/name/path, then the terminator
  reacquires by PID and checks every field before close or kill.
- `ProcessSuspendService` reads live identity before suspend/resume and fails closed. Critical,
  protected and anti-cheat processes are excluded.
- `RiotGameProcesses` is the single list of protected Riot names.

## Session flow

Desktop and Companion both call `SessionOptimizationCoordinator`, whose query path loads settings and
Library games, projects rules, filters groups and builds previews. Start obtains benchmark
arbitration, writes recovery intent (`SessionStateService`) before any native mutation and delegates
suspend/resume to `ProcessSuspendService`. Restore stays conservative on ambiguous identity or
durable state.

### Active-game CPU control

The only remote scheduling mutation, and deliberately narrow:

- applies temporary affinity or CPU Sets to the single active game resolved server-side from
  `ActiveGameMonitor`, only through the coordinator, only for the current session, through the
  `ISessionCpuControlBackend` boundary;
- requests carry an opaque session token and a mode/processor selection, never a PID, path, name or
  priority; identity is revalidated before every mutation and the process stays pinned for the write;
- overrides live in memory, never modify profiles or Library items, are dropped when the session ends
  or changes, and restore re-applies the captured baseline;
- require `read:optimization-cpu` / `write:optimization-cpu`; writes are authenticated on loopback;
- apply and reset are refused during a benchmark; an existing override persists through it;
- protected Riot processes are read-only.

## Benchmark flow

Discovery resolves a Library game from non-destructive observation. `BenchmarkCaptureCoordinator`
reserves before reporting acceptance, preempts live PresentMon, revalidates PID/name/start/path, runs
`PresentMonApiCaptureBackend`, analyzes frames and stores the session. While a capture is reserved or
active, no environment mutation can acquire a lease: the profile watcher skips without queueing,
manual profile changes return `SKIPPED_BENCHMARK_ACTIVE`, and Session and Background App changes are
refused by the same arbiter.

`BenchmarkEnvironmentProvider` takes a one-shot best-effort snapshot (OS, CPU, GPU/driver, RAM,
display). It needs no elevation or Hardware Monitor, collects nothing identifying, and a failed field
becomes null instead of aborting the capture. `BenchmarkComparisonExportService` is a read-only
consumer of storage and comparison math; re-exports are byte-identical.

## Library

`LibraryService` sanitizes, merges and persists items. A rescan keeps a stored executable that still
exists, adopts the scanned one when the stored one is gone, and moves Steam/Epic items from an Unreal
bootstrap to the `-Shipping` binary of the same install; manual items are never changed.

`AppLibraryLaunchService` launches Steam through `steam://run/<AppId>`, Epic through
`com.epicgames.launcher://` (identifier allow-list), Ubisoft through `uplay://launch/<id>/0`, Riot
through the official shortcut with no arguments, and everything else (including GOG) through the
trusted executable. Stored executable paths of store items are observation-only.

`LibraryLaunchReservationService` is one shared three-second per-item cooldown for both remote
launch providers. `GamingQuickActionService` only composes existing launch and Session owners.

The Library grid creates tiles only for the rows in view (`VirtualizingTilePanel`). Game art is read
from local files only (Steam's library cache, else the executable icon) into `GameIconCache`, which is
bounded by decoded bytes; views attach it with `GameArt.Item` and keep no reference of their own.

The core selection is drawn by the `CpuCoreMap` control over `CpuCoreMapViewModel`, which groups the
`CoreInfo` flags by physical core and owns no selection state.

The Dashboard reads the chosen game from the session bar and the suspend rules from the session
coordinator. Its latest-benchmark card reads history off the UI thread when the page is opened, streams
the raw frames of a new capture once and keeps only the reduced line.

## Hardware monitoring and live telemetry

`HardwareMonitorService` is the only sensor backend. Sensors open only while `HardwareMonitorEnabled`
is true and at least one consumer holds a lease; a lease never forces them on. A 200 ms snapshot keeps
simultaneous consumers from repeating a backend refresh. CPU temperature may require elevation and
must not gain a second sensor path. `LivePerformanceTelemetryService` is the only live PresentMon
owner and yields to benchmark capture.

## Companion

`CompanionServer` hosts controllers and static files. `CompanionAuthMiddleware` validates the Host
header and applies one table of endpoint rules; a request matching no rule requires a paired device.
Controllers call provider contracts and contain no benchmark, process or Session rules; App adapters
invoke the existing owners. Remote objects are selected by opaque Library IDs and reloaded from
trusted persistence. Background App control needs explicit opt-in per item and dedicated scopes.

Frontend modules (`app.js` bootstrap, `auth-transport.js`, `telemetry.js`, `benchmarks.js`,
`library.js`, `session-optimization.js`, `i18n.js`) hold transport and presentation only and never
reconstruct benchmark math or Session candidate policy.

## Persistence

Settings, profiles, Library items, Session recovery and benchmark sessions each have one domain
owner. Most JSON stores use `AtomicFileService`; settings, profiles, library and session settings load through `ReadWithBackup`, which keeps a damaged file as `.corrupt` and restores the `.bak` copy. `DeviceRecordStore` keeps its own temp-plus-overwrite
writer on purpose: it persists before publishing and enters a faulted state after a failure.
Credentials are protected at rest; plaintext is never stored. `AppPaths` honors
`FRAMEHUB_DATA_DIR` / `FRAMEHUB_LOCAL_DATA_DIR` so tests and measurements can use an isolated
directory; the default stays `%APPDATA%\FrameHub`.

`DnsDiagnosticsService` is read-only by design and has no mutation API. A DNS change would need
explicit user action, elevation, verified rollback and connectivity checks.

## Background work

This table is canonical. Update it whenever a timer, loop, interval, start or stop condition changes.

| Component | Interval | Start / stop | Work |
|---|---:|---|---|
| Profile watcher (`AppRuntimeService`) | 1–30 s, default 2 s | Runtime start / dispose | Targeted name queries; identity check; mutation only with a benchmark lease, otherwise skipped |
| Process page refresh (`ProcessesViewModel`) | 1–10 s | Page shown / left | Full enumeration and the only CPU sampling |
| Session auto detection (`SessionOptimizationViewModel`) | 3 s | Auto mode on / off | Shared observation; may start or restore a session |
| Active Game monitor (`ActiveGameMonitor`) | 2 s | Companion server on / off | Library load and shared observation |
| Benchmark target detector (`BenchmarkViewModel`) | 5 s | Detection enabled / view model stop | Shared observation |
| Benchmark progress (`BenchmarkViewModel`) | 200 ms | Capture UI active / terminal state | Presentation only |
| CS2 process check (`LibraryViewModel`) | 2 s | CS2 item selected / deselected or dispose | Targeted query gating config edits |
| Hardware page refresh (`HardwareViewModel`) | 1–10 s | Page active and monitoring enabled / otherwise | Lease-backed sensor read |
| Companion snapshot publisher (`AppTelemetrySnapshotProvider`) | 500 ms | Companion server on / off | Composes Active Game, live performance and leased hardware |
| Telemetry WebSocket sender (`TelemetryWebSocketHandler`) | 500 ms | Socket connected / closed | Sends the snapshot; holds one hardware consumer |
| Live PresentMon (`LivePerformanceTelemetryService`) | 250 ms, 5 s retry | Companion and `LiveTelemetryEnabled` / off or benchmark | PresentMon queries for the Active Game |
| Benchmark capture read loop (`PresentMonApiFrameSource`) | 20 ms | Capture start / end | Frames of the exact PID |
| Companion benchmark poll (`benchmarks.js`) | 1 s | Page init / unload | Status request with deduplicated result fetches |
| Companion Session poll (`session-optimization.js`) | 4 s | Page init / unload | Session and CPU state with in-flight guards |
| Companion telemetry fallback (`auth-transport.js`) | 1 s | WebSocket unavailable / open or unload | REST telemetry |
| Companion WebSocket reconnect (`auth-transport.js`) | Timeout, scope retry 30 s | Connection failure / reconnect or unload | Ticket and reconnect with generation guards |
| Telemetry stale marker (`telemetry.js`) | 3 s one-shot | Each render / next snapshot | Clears stale values |

Idle with no page or Companion, only the profile watcher runs. Four loops can request a full process
view (Processes page, Session auto detection, Active Game monitor, benchmark detector); the last
three can share the short-lived snapshot. Background App and Library refreshes are on demand.

## Where to change things

| I want to… | Start at |
|---|---|
| List processes for display or discovery | `ProcessObservationSnapshotProvider` + a `ProcessScannerService` projection |
| Change priority, affinity, CPU Sets | `OptimizationService` + `ProcessService`, under mutation arbitration |
| Change process profiles or the watcher | `ProfileService`, `AppRuntimeService.RunProfileWatcherOnceAsync` |
| Change Session lifecycle, preview or rules | `SessionOptimizationCoordinator`, `SessionStateService`, `BackgroundProcessRuleFactory` |
| Change the benchmark lifecycle | `BenchmarkCaptureCoordinator` |
| Detect games | `BenchmarkGameDetectionService`, `BenchmarkGameResolver` |
| Change benchmark statistics | `BenchmarkAnalyzer`, `BenchmarkStatistics`, quality evaluator |
| Change history, comparison or export | `BenchmarkStorageService`, `BenchmarkComparisonService`, `BenchmarkComparisonExportService` |
| Scan or persist Library items | scanner services, `LibraryService` |
| Marshal a callback to the UI thread | `UiThreadDispatch` |
| Add a Companion route | controller + provider contract; rules stay in Core/App |
| Change auth or scopes | `CompanionAuthMiddleware`, `PairingEngine`, `CompanionScopes`, `DeviceRecordStore` |
| Add a remote mutation | opaque ID, explicit write scope, server reload, arbitration, fresh identity |
| Change Companion UI | the matching `wwwroot/js` module; EN/PL strings in `i18n.js` |
| Change CS2 integration | `Cs2OptimizationService`, `Cs2OptimizationViewModel` |
| Add localization | `LocalizationService` (Desktop), `i18n.js` (Companion) |
