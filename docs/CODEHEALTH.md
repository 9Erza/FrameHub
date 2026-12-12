# CodeHealth register

The single progress register while the CodeScene refactoring runs (project `88997`). Gates are in
[AGENTS.md](../AGENTS.md#8-codescene-code-health-gates). Cloud values come from a project analysis;
file values from a local MCP review. Never average local scores into a project score.

## Cloud metrics

| Metric | Original baseline (job `8843212`) | Last known |
|---|---:|---:|
| Project Code Health | 8.08 | 8.34 (reported by the owner) |
| Hotspot Code Health | 7.19 | not re-read |

## Files

Local values were measured on `main` after the December 2026 cleanup. Cloud values come from job
`8852233`, which predates it; a new project analysis has not been read yet.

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

## Queue

Local values. Each needs behavior tests first; the JavaScript files have only a syntax check today.

| File | Local |
|---|---:|
| `wwwroot/js/session-optimization.js` | 5.28 |
| `wwwroot/js/auth-transport.js` | 5.42 |
| `wwwroot/js/benchmarks.js` | 5.95 |
| `SessionOptimizationCoordinator.cs` | 6.07 |
| `wwwroot/js/library.js` | 6.82 |
| `CompanionAuthMiddleware.cs` | 6.93 |
| `ProcessService.cs` | 6.96 |
| `LivePerformanceTelemetryService.cs` | 7.25 |
| `BenchmarkCaptureCoordinator.cs` | 7.70 |
| `ProcessSuspendService.cs` | 7.97 |

`Cs2OptimizationService.cs` (6.32 when last measured) stays on the list.

## Rules learned

- Keep one CS2 mutation owner; config keys and paths stay strings at the Valve/filesystem boundary.
- Keep `SessionOptimizationCoordinator` as the only lifecycle owner; decompose within it.

## Resume point

`CompanionAuthMiddleware`: the repeated authenticate-and-check-scope blocks can become one table of
endpoint rules. Keep default-deny, loopback-only anonymous reads and authenticated writes, and cover
every route with a test before changing it.
