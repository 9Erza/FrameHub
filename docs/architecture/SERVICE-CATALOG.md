# Service catalog

Meaningful runtime authorities and extension points are cataloged below. Paths are repository-relative.

## Process and optimization

### ProcessObservationSnapshotProvider

- **NAME:** `ProcessObservationSnapshotProvider`
- **PATH / PROJECT:** `FrameHub.Core/Services/ProcessObservationSnapshotProvider.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** on-demand non-destructive full-process metadata enumeration; short-TTL/single-flight snapshot generation.
- **LIFETIME / MAJOR CONSUMERS:** one under runtime `ProcessScannerService`; Library/Background projections, benchmark discovery, Active Game, Session snapshots.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** 250 ms snapshot, generation, one in-flight task; calls `Process.GetProcesses`; no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** discovery only; never authorize mutation; add projections to scanner instead of adding scanners.

### ProcessScannerService

- **NAME:** `ProcessScannerService`
- **PATH / PROJECT:** `FrameHub.Core/Services/ProcessScannerService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** user/profile/Library process projections and sole CPU delta sampling.
- **LIFETIME / MAJOR CONSUMERS:** App runtime singleton; Processes/Library/Session/Companion adapters.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** CPU-time cache; full enumeration for CPU UI, targeted name scans, shared snapshot projection; no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** fresh targeted Library identities are mutation inputs; preserve start/name/path checks.

### ProcessService

- **NAME:** `ProcessService`
- **PATH / PROJECT:** `FrameHub.Core/Services/ProcessService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** priority, affinity, CPU Sets, user-process classification, current core selection.
- **LIFETIME / MAJOR CONSUMERS:** App runtime singleton; Optimization and process UI.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** no loop; Win32 process handles and CPU Set APIs. Applying CPU Sets first widens a restricted hard-affinity mask back to the system mask (CPU Sets are intersected with affinity, so a stale mask would silently override the selection).
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** call only after identity validation and benchmark arbitration.

### OptimizationService

- **NAME:** `OptimizationService`
- **PATH / PROJECT:** `FrameHub.Core/Services/OptimizationService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** profile application, signature deduplication, scheduling-operation result projection.
- **LIFETIME / MAJOR CONSUMERS:** App runtime singleton; watcher and manual process/profile/Library commands.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** locked applied-signature cache keyed by PID + start time; a cached entry is skipped without the identity re-check unless a cheap read-only drift check (current core selection / priority differs from the profile) says the process changed its own scheduling, in which case identity is revalidated and the profile re-applied; unreadable state never counts as drift; no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** caller must hold benchmark mutation lease; keep fresh PID/start/name/path matching.

## Session Optimization

### SessionOptimizationCoordinator

- **NAME:** `SessionOptimizationCoordinator`
- **PATH / PROJECT:** `FrameHub.App/Services/SessionOptimizationCoordinator.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** sole Session lifecycle, WAL/recovery, taskbar state, mutation gate, and shared preview/query policy.
- **LIFETIME / MAJOR CONSUMERS:** App runtime lifetime; Desktop Session VM and `AppSessionOptimizationProvider`.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** active session, gates, shutdown token; delegates process/taskbar work; no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** obtains benchmark mutation lease and persists intent before mutation; do not split lifecycle state.

### ProcessSuspendService

- **NAME:** `ProcessSuspendService`
- **PATH / PROJECT:** `FrameHub.Core/Services/SessionOptimization/ProcessSuspendService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** snapshot filtering primitives and suspend/resume/resolve native operations.
- **LIFETIME / MAJOR CONSUMERS:** owned by Session coordinator; coordinator queries and lifecycle.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** no cache/timer; shared observation for snapshots; NtSuspend/NtResume plus live identity reads.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** critical/protected/anti-cheat policy and PID reuse validation must remain fail-closed.

### SessionStateService and SessionOptimizationSettingsService

- **NAME:** `SessionStateService`, `SessionOptimizationSettingsService`
- **PATH / PROJECT:** `FrameHub.Core/Services/SessionOptimization/*Service.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** recovery journal and Session preferences respectively.
- **LIFETIME / MAJOR CONSUMERS:** coordinator lifetime; Session coordinator/query path.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** file-backed JSON with atomic service; no native work or timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** preserve WAL persist-before-mutation and conservative recovery semantics.

### ISessionCpuControlBackend and SessionCpuControlBackend

- **NAME:** `ISessionCpuControlBackend`, `SessionCpuControlBackend`
- **PATH / PROJECT:** `FrameHub.Core/Services/SessionOptimization/SessionCpuControlBackend.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** narrow native boundary for session CPU scheduling operations (topology projection, selection validation, fresh identity revalidation, current core reading, and ProcessService core optimization application); synthetic test seam.
- **LIFETIME / MAJOR CONSUMERS:** configured into `SessionOptimizationCoordinator` by `AppRuntimeService`.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** delegates to `ProcessService`, hardware topology, and CPU Set map; no state, no cache, no background loop.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** does not decide session policy, profile lookup, or restore baseline; freshly validates PID/start/name/path identity before mutation and fails closed on change/exit.

## Benchmark and telemetry

### BenchmarkCaptureCoordinator

- **NAME:** `BenchmarkCaptureCoordinator`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/BenchmarkCaptureCoordinator.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** sole benchmark reservation/lifecycle, cancellation, terminal state, preemption, and external mutation arbitration.
- **LIFETIME / MAJOR CONSUMERS:** App runtime lifetime; Benchmark VM/provider, Session, Background Apps, profile mutations.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** locked reservation/state and external-owner count; capture task/countdown only when started.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** use this arbiter for every future environment mutation; no parallel state checks.

### BenchmarkGameDetectionService

- **NAME:** `BenchmarkGameDetectionService`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/BenchmarkGameDetectionService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** Library-game-to-running-process candidate resolution.
- **LIFETIME / MAJOR CONSUMERS:** benchmark and Active Game detectors.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** no state/timer; consumes shared observation adapter.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** candidate discovery is non-authoritative; capture revalidates exact identity.

### PresentMonApiCaptureBackend

- **NAME:** `PresentMonApiCaptureBackend`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/PresentMonApiCaptureBackend.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** benchmark PresentMon frame acquisition and raw-frame persistence.
- **LIFETIME / MAJOR CONSUMERS:** per capture; coordinator pipeline.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** PresentMon query loop during capture; disk writes.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** exact PID only; retain live-owner preemption protocol and benchmark math separation.

### LivePerformanceTelemetryService

- **NAME:** `LivePerformanceTelemetryService`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/LivePerformanceTelemetryService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** sole live PresentMon ownership and live performance snapshots.
- **LIFETIME / MAJOR CONSUMERS:** App runtime/Companion lifetime; telemetry snapshot provider.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** latest snapshot/native generation; 250 ms loop and 5 s retry; native PresentMon.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** benchmark preempts it; no new owner outside protocol.

### ActiveGameMonitor

- **NAME:** `ActiveGameMonitor`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/ActiveGameMonitor.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** live/Companion active-game snapshot and multi-game Session disambiguation.
- **LIFETIME / MAJOR CONSUMERS:** runs while Companion is active; live telemetry and App telemetry.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** latest snapshot; 2 s observation loop; Library/session disk reads.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** not benchmark lifecycle authority; discovery only.

### BenchmarkStorageService

- **NAME:** `BenchmarkStorageService`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/BenchmarkStorageService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** benchmark session directories, schema data, history/detail deletion.
- **LIFETIME / MAJOR CONSUMERS:** benchmark workflow/provider; history UI.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** disk-backed, atomic metadata writes; no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** preserve schema/version and session-directory ownership.

### BenchmarkEnvironmentProvider

- **NAME:** `IBenchmarkEnvironmentProvider`, `BenchmarkEnvironmentProvider`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/BenchmarkEnvironmentProvider.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** one-shot best-effort benchmark environment snapshot (OS/build, CPU, GPU/driver, RAM, primary display) persisted with benchmark sessions.
- **LIFETIME / MAJOR CONSUMERS:** stateless provider supplied by `AppRuntimeService` to `BenchmarkCaptureCoordinator`; developer harness creates one directly per capture.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** no state, cache, timer, or lifecycle; a single `Capture()` call uses one-shot WMI metadata, `GlobalMemoryStatusEx`, and `EnumDisplaySettings` queries.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** contextual data only — never a second capture lifecycle; independent of Hardware Monitor/PawnIO/elevation; collects no personally identifying information; field failures degrade to null and never abort capture.

## Library and remote control

### GamingQuickActionService

- **NAME:** `GamingQuickActionService`
- **PATH / PROJECT:** `FrameHub.App/Services/GamingQuickActionService.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** Desktop Gaming Mode quick-action orchestration policy only (gate order, launch→session sequencing, result projection).
- **LIFETIME / MAJOR CONSUMERS:** App runtime lifetime; Dashboard Gaming Mode section via `AppRuntimeService.GamingQuickActions`.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** one non-queuing action gate; no cache/timer; delegates launch, cooldown, and Session lifecycle to existing owners.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** stateless compose boundary — never a second Session/benchmark authority; already-running discovery is display-level only and never authorizes mutation.

### RiotLibraryScanner and RiotGameProcesses

- **NAME:** `RiotLibraryScanner`, `RiotGameProcesses`
- **PATH / PROJECT:** `FrameHub.Core/Services/Library/RiotLibraryScanner.cs`, `FrameHub.Core/Services/Library/RiotGameProcesses.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** passive Riot Games discovery through official Riot-created Start Menu shortcuts and the curated Riot process/protection knowledge.
- **LIFETIME / MAJOR CONSUMERS:** Library presentation scan commands; `ProcessSuspendService` and `OptimizationService` consume the protected-name set.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** none; reads Start Menu `.lnk` targets/arguments through the Windows shell on demand; no timer, no memory access, no Riot internals.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** launch uses the trusted shortcut itself via ShellExecute with no FrameHub arguments; Riot game/client/Vanguard processes are never mutated and never benchmark targets; do not add Riot metadata, LCU, or network discovery here.

### LibraryService

- **NAME:** `LibraryService`
- **PATH / PROJECT:** `FrameHub.Core/Services/Library/LibraryService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** sanitize, merge, load, and persist Library items.
- **LIFETIME / MAJOR CONSUMERS:** service instances in Library presentation and App providers/coordinator query.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** file-backed atomic JSON; no timer/native work. A rescan merge keeps a stored executable that still exists, adopts the scanned executable when the stored one is gone, and moves Steam/Epic items from an Unreal bootstrap to the `-Shipping` binary of the same install (manual items are never changed).
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** remote providers reload server-side items; preserve sanitization. Launch (`AppLibraryLaunchService`): Steam via `steam://run/<AppId>`, Epic via `com.epicgames.launcher://apps/<AppName>?action=launch&silent=true` (identifier allow-list), Ubisoft via `uplay://launch/<id>/0`, Riot via the official shortcut, everything else (incl. GOG) via the trusted executable; stored executable paths of store items are observation-only.

### AppLibraryProvider

- **NAME:** `AppLibraryProvider`
- **PATH / PROJECT:** `FrameHub.App/Services/AppLibraryProvider.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** regular Companion Library listing and trusted launch orchestration.
- **LIFETIME / MAJOR CONSUMERS:** App runtime lifetime; Companion Library controller.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** non-queuing launch gate; shared cooldown service; on-demand batch observation.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** opaque IDs and safe DTOs; reload and filter server-side items.

### AppBackgroundAppProvider

- **NAME:** `AppBackgroundAppProvider`
- **PATH / PROJECT:** `FrameHub.App/Services/AppBackgroundAppProvider.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** Background App listing and Start/Stop orchestration.
- **LIFETIME / MAJOR CONSUMERS:** App runtime lifetime; Companion Background Apps controller.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** non-queuing operation gate; one batch observation per list; delegates launch/stop.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** explicit opt-in/scopes, benchmark lease, fresh Stop identities, safe DTOs.

### AppLibraryControlService

- **NAME:** `AppLibraryControlService`
- **PATH / PROJECT:** `FrameHub.App/Services/AppLibraryControlService.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** trusted Background App Start/Stop primitive.
- **LIFETIME / MAJOR CONSUMERS:** Background provider lifetime; `AppBackgroundAppProvider`.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** no cache/timer; fresh targeted Stop scan and close/kill terminator.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** terminator revalidates PID/start/name/path immediately before close/kill.

### LibraryLaunchReservationService

- **NAME:** `LibraryLaunchReservationService`
- **PATH / PROJECT:** `FrameHub.App/Services/LibraryLaunchReservationService.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** one shared three-second, per-item post-launch cooldown.
- **LIFETIME / MAJOR CONSUMERS:** one instance per App runtime; `AppLibraryProvider` and `AppBackgroundAppProvider` receive that same instance.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** locked item/timestamp dictionary; no native work and no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** same-item launches are rejected during cooldown while different items remain independent; never duplicate the runtime owner.

## Diagnostics and reporting (24.10, additive)

### DnsDiagnosticsService

- **NAME:** `DnsDiagnosticsService`
- **PATH / PROJECT:** `FrameHub.Core/Services/Network/DnsDiagnosticsService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** read-only DNS diagnostics: adapter enumeration, current per-interface DNS servers (DHCP vs static), per-resolver latency, and exact change-command preview.
- **LIFETIME / MAJOR CONSUMERS:** library-only (2026-10-24): unit tests are the only consumers; no production UI or service calls it. Desktop diagnostics UI explicitly deferred.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** no mutation API by design (no registry/netsh/adapter writes); one-shot `Task.Delay` on a linked CTS only; no timer, no recurring loop.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** acceptance for this phase is "no system change after use". System-wide mutation (Phase 2) requires explicit user action, elevation, verified per-interface rollback, and connectivity self-checks; do not add mutation without those. Never claim DNS changes improve FPS or game ping.

### BenchmarkComparisonExportService

- **NAME:** `BenchmarkComparisonExportService`
- **PATH / PROJECT:** `FrameHub.Core/Services/Benchmarking/BenchmarkComparisonExportService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** additive benchmark A/B comparison export to CSV/Markdown (Premium PAKIET A1, dyrektywa §D).
- **LIFETIME / MAJOR CONSUMERS:** static, stateless; called from `BenchmarkViewModel` Compare tab via WPF `SaveFileDialog` with the main window as owner.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** pure consumer of `BenchmarkStorageService` (data) and `BenchmarkComparisonService` (math); no storage or math changes; byte-identical re-export (InvariantCulture, UTC ISO-8601 dates); no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** fully additive — no existing feature is gated, no license/DRM/paywall/server. Keep new reporting read-only on the existing storage owner.

### AppPaths data-directory override

- **NAME:** `AppPaths` (`FRAMEHUB_DATA_DIR` / `FRAMEHUB_LOCAL_DATA_DIR`)
- **PATH / PROJECT:** `FrameHub.Core/Services/AppPaths.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** optional environment-variable override of the user-data and local-data directories (plus legacy file migration), used to isolate tests/measurements from `%APPDATA%\FrameHub`.
- **LIFETIME / MAJOR CONSUMERS:** process-wide path resolution; QA measurements run with an isolated directory.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** path resolution only; no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** default user path is unchanged; do not relocate user data silently.

## Runtime, hardware, Companion, persistence

### AppRuntimeService

- **NAME:** `AppRuntimeService`
- **PATH / PROJECT:** `FrameHub.App/Services/AppRuntimeService.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** application lifetime composition, profile watcher, shared services, Companion synchronization, hardware consumer reconciliation.
- **LIFETIME / MAJOR CONSUMERS:** one per WPF shell; all major view models and App providers.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** settings/profiles/activity; hardware consumer count reconciled against the persisted `HardwareMonitorEnabled` setting (sensors open only when enabled AND consumers exist, closed otherwise); configurable profile watcher.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** compose shared authorities here; all profile mutation passes benchmark arbitration; hardware leases register consumers only — they never force sensors on.

### UiThreadDispatch

- **NAME:** `UiThreadDispatch`
- **PATH / PROJECT:** `FrameHub.App/Services/UiThreadDispatch.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** marshaling background-thread callbacks to the UI dispatcher.
- **LIFETIME / MAJOR CONSUMERS:** stateless; App runtime and view models.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** none.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** do not copy dispatcher checks into view models; runs inline when no dispatcher can accept the action.

### HardwareMonitorService

- **NAME:** `HardwareMonitorService`
- **PATH / PROJECT:** `FrameHub.Core/Services/HardwareMonitorService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** LibreHardwareMonitor sensor backend (`IHardwareMonitorBackend`) and metrics projection.
- **LIFETIME / MAJOR CONSUMERS:** one private App runtime instance; Hardware VM and Companion snapshots via runtime consumers.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** open sensor computer only while the runtime reconciles it active; synchronous hardware updates; App runtime shares a 200 ms timestamped result; no own timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** reuse this backend and runtime cache; do not add another sensor owner; CPU temperature may require elevation and must not gain a second fallback sensor path.

### AppTelemetrySnapshotProvider

- **NAME:** `AppTelemetrySnapshotProvider`
- **PATH / PROJECT:** `FrameHub.App/Services/AppTelemetrySnapshotProvider.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** composed Companion telemetry snapshot.
- **LIFETIME / MAJOR CONSUMERS:** Companion-enabled runtime; REST and WebSocket providers.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** latest immutable DTO; 500 ms publication loop; conditional hardware read.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** presentation snapshot only; do not move business authority into DTO assembly.

### ICompanionHardwareMonitoringProvider and AppCompanionHardwareMonitoringProvider

- **NAME:** `ICompanionHardwareMonitoringProvider`, `AppCompanionHardwareMonitoringProvider`
- **PATH / PROJECT:** `FrameHub.Companion/Providers/ICompanionHardwareMonitoringProvider.cs`, `FrameHub.App/Services/AppCompanionHardwareMonitoringProvider.cs` / Companion, App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** remote hardware monitoring state query and mutation provider contract and App delegation to `AppRuntimeService.SetHardwareMonitorEnabled`.
- **LIFETIME / MAJOR CONSUMERS:** Companion server singleton; `TelemetryController`.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** delegates to App runtime settings/lifecycle authority; no background loop or cache.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** remote mutations require `write:telemetry` scope without localhost write bypass; safe boolean DTOs only.

### CompanionServer and authentication services

- **NAME:** `CompanionServer`, `CompanionAuthMiddleware`, `PairingEngine`, `CompanionScopes`
- **PATH / PROJECT:** `FrameHub.Companion/*` / Companion
- **RESPONSIBILITY / AUTHORITATIVE FOR:** host lifecycle, transport routing, credential verification, pairing, and scope policy.
- **LIFETIME / MAJOR CONSUMERS:** App runtime server lifetime; controllers, WebSocket handler, browser frontend.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** Kestrel state, rate/ticket stores; network work; no process mutation.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** explicit scopes and loopback/LAN policy; controllers delegate backend rules.

### DeviceRecordStore

- **NAME:** `DeviceRecordStore`
- **PATH / PROJECT:** `FrameHub.Companion/Persistence/DeviceRecordStore.cs` / Companion
- **RESPONSIBILITY / AUTHORITATIVE FOR:** paired-device records and protected credential persistence.
- **LIFETIME / MAJOR CONSUMERS:** Companion server/pairing lifetime.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** locked in-memory list, fault state, temp-plus-overwrite disk write; no timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** persist-before-publish; deliberate `AtomicFileService` exception; never store plaintext credentials.

### LocalizationService

- **NAME:** `LocalizationService`
- **PATH / PROJECT:** `FrameHub.App/Services/LocalizationService.cs` / App
- **RESPONSIBILITY / AUTHORITATIVE FOR:** Desktop EN/PL dictionaries and language change notification.
- **LIFETIME / MAJOR CONSUMERS:** shell lifetime; WPF view models.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** current language/dictionaries; no native work/timer.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** preserve key parity; large cohesive dictionaries are intentionally retained.

### Cs2OptimizationService and GameDataService

- **NAME:** `Cs2OptimizationService`, `GameDataService`
- **PATH / PROJECT:** `FrameHub.Core/Services/GameOptimization/Cs2OptimizationService.cs`, `FrameHub.Core/Services/GameData/GameDataService.cs` / Core
- **RESPONSIBILITY / AUTHORITATIVE FOR:** production CS2 config/backup operations; dormant declarative data loading respectively.
- **LIFETIME / MAJOR CONSUMERS:** CS2 service owned by Library presentation; GameData has no production consumer.
- **STATE/CACHE / OS/NATIVE WORK / BACKGROUND WORK:** filesystem/config work; no own timers.
- **TRUST/SECURITY ROLE / NOTES FOR EXTENSION:** do not create a third game-integration architecture; decide GameData adoption/removal separately.
