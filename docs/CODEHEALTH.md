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

| File | Baseline | Current | Change | Status |
|---|---:|---:|---|---|
| `SessionOptimizationCoordinator.cs` | 3.51 | 6.07 (local) | [#40](https://github.com/9Erza/FrameHub/pull/40) | Re-check: large methods remain |
| `Cs2OptimizationService.cs` | 4.47 | 6.32 (local) | [#41](https://github.com/9Erza/FrameHub/pull/41) | Re-check: low cohesion, primitive arguments |
| `Cs2OptimizationService.Apply.cs` | new | 10.0 | #41 | Done |
| `LibraryViewModel.cs` | 5.06 | 9.38 (local) | [#42](https://github.com/9Erza/FrameHub/pull/42) | Done |
| `Cs2OptimizationViewModel.cs` | new | 10.0 | #42 | Done |
| `BenchmarkViewModel.cs` | 5.66 | 5.66 (cloud) | — | Next |
| `SessionOptimizationViewModel.cs` | 6.19 | 6.19 (cloud) | — | Queued |
| `BenchmarkUiCoreTests.cs` | 6.30 | 6.30 (cloud) | — | Queued |
| `MainWindow.xaml.cs` | 6.34 | 6.34 (cloud) | — | Queued |
| `SettingsViewModel.cs` | 7.42 | 7.42 (cloud) | — | Queued |
| `DashboardViewModel.cs` | 7.84 | 7.84 (cloud) | — | Queued |
| `AppRuntimeService.cs` | 8.00 | 8.00 (cloud) | — | Queued |
| `ShellViewModel.cs` | 8.29 | 8.29 (cloud) | — | Queued |
| `LocalizationService.cs` | 9.10 | 9.10 (cloud) | — | Leave unless a real issue appears |

Cloud hotspot values were re-read from job `8852233`.

## Rules learned

- Keep one CS2 mutation owner; config keys and paths stay strings at the Valve/filesystem boundary.
- Keep `SessionOptimizationCoordinator` as the only lifecycle owner; decompose within it.

## Resume point

`BenchmarkViewModel`: keep the lifecycle in `BenchmarkCaptureCoordinator`; preserve event ordering
and stale-snapshot protections.
