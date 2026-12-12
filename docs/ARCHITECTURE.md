# FrameHub architecture

Ownership rules and safety invariants are stated in [AGENTS.md](../AGENTS.md). This document explains
how the system is put together and where to change it. Details:
[service catalog](architecture/SERVICE-CATALOG.md), [background work](architecture/BACKGROUND-WORK.md),
[benchmarking](BENCHMARKING.md).

## Projects and layers

- `FrameHub.Core`: domain models, Windows/native services, process observation and mutation, Library
  persistence and scanning, Session primitives, hardware monitoring, benchmark capture, analysis and
  storage.
- `FrameHub.App`: WPF presentation, localization, application composition, authoritative Session
  coordination, and adapters exposing existing behavior to Companion.
- `FrameHub.Companion`: ASP.NET Core HTTP/WebSocket host, authentication, scopes, rate limits, DTO
  contracts and the static vanilla JavaScript UI.
- `FrameHub.GameData`: dormant declarative integration data; production does not reference it.
- `FrameHub.BenchmarkHarness`: developer-only capture harness outside the installed app.
- `FrameHub.Tests`, `FrameHub.Companion.Tests`: Core/Desktop and Companion regression suites.

## Runtime composition

`ShellViewModel` creates one `AppRuntimeService`. It loads settings, profiles and CPU topology,
composes process observation, benchmarking, Active Game, live telemetry, Session, Library, Background
Apps and the Companion adapters, then starts only configured or required work. Hardware sensors open
only while `HardwareMonitorEnabled` is true and at least one consumer exists; a 200 ms snapshot keeps
simultaneous consumers from repeating a backend refresh.

## Process observation and mutation

- Non-destructive consumers call `ProcessObservationSnapshotProvider.GetSnapshotAsync`. A snapshot is
  reused for 250 ms; an expired one starts a single enumeration that concurrent callers await. The
  provider owns no timer and does no work without a consumer.
- The Processes page CPU sampler stays separate and singular because CPU deltas and working set need
  live handles. Profile watching uses targeted name queries.
- Library and Background App list projections evaluate all items from one snapshot.
- Background App Stop freshly targets by name, captures PID/start/name/path, then the terminator
  reacquires by PID and checks every field before close or kill.
- `OptimizationService` reacquires each PID and matches PID/start/name/path before scheduling.
- `ProcessSuspendService` reads live identity before suspend/resume and fails closed.

## Benchmark flow

Discovery resolves a Library game from non-destructive observation. `BenchmarkCaptureCoordinator`
reserves before reporting acceptance, preempts live PresentMon, revalidates PID/name/start/path, runs
`PresentMonApiCaptureBackend`, analyzes frames and stores the session. While a capture is reserved or
active, no environment mutation can acquire a lease: the profile watcher skips without queueing,
manual profile changes return `SKIPPED_BENCHMARK_ACTIVE`, and Session and Background App changes are
refused by the same arbiter.

## Session flow

Desktop and Companion both call `SessionOptimizationCoordinator`, whose query path loads settings and
Library games, projects rules, filters groups and builds previews. Start obtains benchmark
arbitration, writes recovery intent before any native mutation and delegates suspend/resume to
`ProcessSuspendService`. Restore stays conservative on ambiguous identity or durable state.

Shutdown has one end-to-end budget (`MainWindow` → `ShellViewModel.ShutdownAsync` →
`AppRuntimeService.ShutdownAsync`, 8 s); a timeout surfaces an error instead of a blind kill. Tray
restart starts a verified successor process (whitelisted `--tray` / `--minimized` only), then runs
the same graceful shutdown.

### Active-game CPU control

The only remote process mutation of scheduling, and deliberately narrow:

- applies temporary affinity or CPU Sets to the single active game resolved server-side from
  `ActiveGameMonitor`, only through `SessionOptimizationCoordinator`, only for the current session;
- requests carry an opaque session token and a mode/processor selection, never a PID, path, name or
  priority; identity is revalidated before every mutation;
- overrides live in memory, never modify profiles or Library items, are dropped when the session ends
  or changes, and restore re-applies the captured baseline;
- require `read:optimization-cpu` / `write:optimization-cpu`; writes are authenticated on loopback;
- apply and reset are refused during a benchmark; an existing override persists through it;
- protected Riot processes are read-only.

## Companion

`CompanionServer` hosts controllers and static files. Middleware verifies paired-device credentials
and scopes. Controllers call provider contracts and contain no benchmark, process or Session rules;
App adapters invoke the existing owners. Library and Background App capabilities use separate
providers sharing one `LibraryLaunchReservationService`. Remote objects are selected by opaque Library
IDs and reloaded from trusted persistence. Background App control needs explicit opt-in per item and
dedicated read/write scopes.

Frontend modules (`app.js` bootstrap, `auth-transport.js`, `telemetry.js`, `benchmarks.js`,
`library.js`, `session-optimization.js`, `i18n.js`) hold transport and presentation only and never
reconstruct benchmark math or Session candidate policy.

## Persistence

Settings, profiles, Library items, Session recovery and benchmark sessions each have one domain
owner. Most JSON stores use `AtomicFileService`. `DeviceRecordStore` keeps its own temp-plus-overwrite
writer on purpose: it persists before publishing and enters a faulted state after a failure.
Credentials are protected at rest; plaintext is never stored. `AppPaths` honors
`FRAMEHUB_DATA_DIR` / `FRAMEHUB_LOCAL_DATA_DIR` so tests and measurements can use an isolated
directory; the default stays `%APPDATA%\FrameHub`.

## Where to change things

| I want to… | Start at |
|---|---|
| List processes for display or discovery | `ProcessObservationSnapshotProvider` + a `ProcessScannerService` projection |
| Show process CPU or memory | `ProcessScannerService.ScanUserProcessesAsync` (no second sampler) |
| Change priority, affinity, CPU Sets | `OptimizationService` + `ProcessService`, under mutation arbitration |
| Change process profiles or the watcher | `ProfileService`, `AppRuntimeService.RunProfileWatcherOnceAsync` |
| Change Session lifecycle, preview or rules | `SessionOptimizationCoordinator`, `SessionStateService`, `BackgroundProcessRuleFactory` |
| Change suspend/resume | `ProcessSuspendService` |
| Change the benchmark lifecycle | `BenchmarkCaptureCoordinator` |
| Detect benchmark games | `BenchmarkGameDetectionService`, `BenchmarkGameResolver` |
| Change benchmark statistics | `BenchmarkAnalyzer`, `BenchmarkStatistics`, quality evaluator |
| Change history, comparison or export | `BenchmarkStorageService`, `BenchmarkComparisonService`, `BenchmarkComparisonExportService` |
| Change environment context | `IBenchmarkEnvironmentProvider` |
| Change capture or live PresentMon | `PresentMonApiCaptureBackend`, `LivePerformanceTelemetryService` |
| Change hardware telemetry | `HardwareMonitorService`, runtime leases, `AppTelemetrySnapshotProvider` |
| Scan or persist Library items | scanner services, `LibraryService` |
| Launch a game | `AppLibraryLaunchService`, `LibraryViewModel` |
| Dashboard Gaming Mode | `GamingQuickActionService` (composes existing owners) |
| Add a Companion route | controller + provider contract; rules stay in Core/App |
| Change auth or scopes | `CompanionAuthMiddleware`, `PairingEngine`, `CompanionScopes`, `DeviceRecordStore` |
| Add a remote mutation | opaque ID, explicit write scope, server reload, arbitration, fresh identity |
| Change Companion UI | the matching `wwwroot/js` module; EN/PL strings in `i18n.js` |
| Change CS2 integration | `Cs2OptimizationService`, `Cs2OptimizationViewModel` |
| DNS diagnostics (read-only, no mutation API) | `DnsDiagnosticsService`, `DnsDiagnosticsPanelViewModel` |
| Add localization | `LocalizationService` (Desktop), `i18n.js` (Companion) |
