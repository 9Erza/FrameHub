# CodeHealth register

The single progress register while the CodeScene refactoring runs (project `88997`). Gates are in
[AGENTS.md](../AGENTS.md#8-codescene-code-health-gates). Cloud values come from a project analysis;
file values from a local MCP review. Never average local scores into a project score.

## Cloud metrics

| Metric | Original baseline (job `8843212`) | 2026-12-12 13:45 |
|---|---:|---:|
| Project Code Health | 8.08 | 8.61 (8.34 before the cleanup) |
| Hotspot Code Health | 7.19 | not read |
| Lines of code | | 61,260 |

The 2026-12-12 values were confirmed by the owner on the CodeScene dashboard.

## Files

Local values were measured on `main` after the second December 2026 cleanup. Cloud values come from
job `8852233`, which predates both cleanups; a new project analysis has not been read yet.

| File | Cloud before | Local now | Status |
|---|---:|---:|---|
| `BenchmarkViewModel.cs` | 5.66 | 8.01 | Low cohesion needs a child view model and XAML rebinding |
| `SessionOptimizationViewModel.cs` | 6.19 | 9.68 | Done |
| `BenchmarkUiCoreTests.cs` | 6.30 | 9.09 | Split per test class |
| `MainWindow.xaml.cs` | 6.34 | 8.95 | Done; tray moved to `TrayIconController` (10.0) |
| `SettingsViewModel.cs` | 7.42 | 8.54 | Low cohesion needs child view models and XAML rebinding |
| `DashboardViewModel.cs` | 7.84 | 9.68 | Done |
| `AppRuntimeService.cs` | 8.00 | 8.51 | Lifecycle code; change only with a concrete need |
| `ShellViewModel.cs` | 8.29 | 9.07 | Done |
| `LocalizationService.cs` | 9.10 | 9.09 | Leave unless a real issue appears |

## Desktop redesign

The Dashboard stage's staged Steam artwork lookup initially scored 8.72 and introduced a
Primitive Obsession finding in `SteamLibraryScanner.cs`. Cover and banner lookup now share one
typed artwork selection and one lookup path. The file review scores 8.99 and the staged safeguard
reports no degraded files.

The shared CPU map keeps the Processes and Profiles editor state in their current owners. Local
reviews score 9.53 for `ProcessesViewModel.cs` and 9.68 for `ProfilesViewModel.cs`, unchanged.

## Below 9.0

Local values of the large files. None is below 7.0. Change one only together with real work in it,
with behavior tests first.

| File | Local |
|---|---:|
| `Cs2OptimizationService.cs` | 7.88 |
| `BenchmarkViewModel.cs` | 8.01 |
| `BenchmarkCaptureCoordinator.cs` | 8.12 |
| `BenchmarkController.cs` | 8.15 |
| `AppRuntimeService.cs` | 8.51 |
| `SettingsViewModel.cs` | 8.54 |
| `AppSessionOptimizationProvider.cs` | 8.54 |
| `ProcessScannerService.cs` | 8.56 |
| `SessionOptimizationCoordinator.cs` | 8.57 |
| `PairingEngine.cs` | 8.73 |
| `CompanionServer.cs` | 8.75 |
| `wwwroot/js/app.js` | 8.87 |
| `MainWindow.xaml.cs` | 8.95 |

## Rules learned

- Keep one CS2 mutation owner; config keys and paths stay strings at the Valve/filesystem boundary.
- Keep `SessionOptimizationCoordinator` as the only lifecycle owner; decompose within it.
- `DeviceRecordStore` keeps its own atomic writer: `AtomicFileService` leaves a `.bak` copy, which
  here would retain revoked devices and their credential hashes.
- Command handlers handle expected failures themselves; anything else reaches the dispatcher handler,
  which logs it.

## Resume point

Take a file from the table only when a task touches it, and cover its behavior before changing it.

The Hardware monitor stage exposes existing readings through the current sensor lease. Local
reviews preserve the Hardware view model score of 9.09.

Benchmark Comparison shares `FrametimeChart` and uses a presentation model for the two reduced
series. The existing `BenchmarkViewModel.cs` remains at 8.01 in local review.

The session recovery view uses the existing coordinator and tests both active and recovery-only
state. The settings stage reuses the shared desktop confirmation service. The accessibility stage
removes unused shell subtitle state and tests compact synthetic EN/PL renders at four bitmap DPIs.
