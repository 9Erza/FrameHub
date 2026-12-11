# CodeScene Remediation

## Scope and baseline

This log tracks the read-only CodeScene audit and the staged refactoring work requested on 2026-12-11. The CodeScene project is FrameHub (`88997`); latest available project analysis at baseline is job `8843212`.

| Metric | Baseline |
|---|---:|
| Project Code Health | 8.08 |
| Hotspot Code Health | 7.19 |
| `SessionOptimizationCoordinator.cs` | 3.52 |
| `Cs2OptimizationService.cs` | 4.47 |
| `LibraryViewModel.cs` | 5.07 |
| `BenchmarkViewModel.cs` | 5.66 |
| `SessionOptimizationViewModel.cs` | 6.19 |
| `MainWindow.xaml.cs` | 6.34 |
| `SettingsViewModel.cs` | 7.42 |
| `BenchmarkUiCoreTests.cs` | 6.30 |
| `DashboardViewModel.cs` | 7.84 |
| `AppRuntimeService.cs` | 8.00 |
| `ShellViewModel.cs` | 8.29 |
| `LocalizationService.cs` | 9.10 |

These are actual CodeScene MCP results, not local estimates. Project and hotspot values are cloud-analysis values; single-file review values are local CodeScene CLI results and must not be reported as project-wide metrics.

## Stage tracker

| Stage | Status | Baseline / verified result | PR | Decisions and remaining work |
|---|---|---|---|---|
| 1. SessionOptimizationCoordinator | Validated; PR pending | Local CodeScene review: 3.51 → 6.07. Targeted coordinator tests: 25/25; Desktop: 973 passed, 1 skipped; Companion: 148/148; Release build: 0 warnings/errors. | — | Keep `SessionOptimizationCoordinator` as the sole lifecycle owner. Start and recovery flows are decomposed; WAL-before-mutation, process identity checks, benchmark arbitration, taskbar/power-plan recovery, and single-resume behavior remain covered. File size increased from 1402 to 1563 LOC; CodeScene pre-commit quality gates passed, but the coordinator remains a large class with other complex methods deferred to later scope. |
| 2. Cs2OptimizationService | Not started | CodeScene project baseline 4.47. | — | Keep one CS2 mutation owner; preserve Steam account resolution, path validation, reparse-point checks, backups, rollback, and benchmark arbitration. |
| 3. LibraryViewModel | Not started | CodeScene project baseline 5.07. | — | Follow `REFACTOR-CANDIDATES.md`; presentation extraction only, with XAML/bindings and subscriptions migrated deliberately. |
| 4. BenchmarkViewModel | Not started | CodeScene project baseline 5.66. | — | Keep lifecycle in `BenchmarkCaptureCoordinator`; preserve ordering and stale-snapshot protections. |
| 5. SessionOptimizationViewModel | Not started | CodeScene project baseline 6.19. | — | Keep session policy and lifecycle in `SessionOptimizationCoordinator`. |
| 6. MainWindow and SettingsViewModel | Not started | CodeScene project baselines 6.34 and 7.42. | — | Preserve pairing scopes, tray behavior, localization, and graceful shutdown. |
| 7. Remaining hotspots and tests | Not started | Baselines: BenchmarkUiCoreTests 6.30, DashboardViewModel 7.84, AppRuntimeService 8.00, ShellViewModel 8.29. | — | Improve only evidence-backed issues; no refactor of LocalizationService based solely on size/churn (baseline 9.10). |
| 8. Final audit | Not started | Project baseline job `8843212`. | — | Re-run project hotspot analysis when CodeScene Cloud has a new analysis; record only returned cloud metrics. |

## Environment and integration checks

- `origin/main` was fetched and resolved to `2909f834b335b52d65d816fbfd6de1c97217d275`; this clean worktree is based on that commit.
- GitHub had no open pull requests at the start of the remediation.
- PRs #38 and #39 are merged. Inspection of PR #39 confirms it did not include CodeScene guidance in `AGENTS.md`.
- A separate idle worktree contains an uncommitted CodeScene guidance edit. It was inspected and left untouched; the verified guidance is being integrated on this branch.
- CodeScene authentication, API, and CLI connectivity pass. Installation verification now passes 6/6 with CodeHealth MCP guidance in `AGENTS.md`.
- No local changes have been committed or published as of this initial log entry.

## Progress log

| Date | Stage | Evidence and validation | Remaining blocker |
|---|---|---|---|
| 2026-12-11 | Baseline | Fetched `origin`; verified clean current worktree at the remote main SHA; inspected open/merged PR state and related worktree statuses; captured CodeScene hotspot listing, single-file score, and review for Stage 1. | None for Stage 1. |
| 2026-12-11 | 1 | Refactored session start and recovery into named steps without changing lifecycle ownership. Added a regression test for power-plan query exceptions proving no WAL write or process suspension occurs. CodeScene local review improved from 3.51 to 6.07; mean cyclomatic complexity fell from 5.83 to 4.37. The `StartSessionAsync`/`RestoreStateCore` complexity and nesting findings were removed; `RestoreTaskbarState` was decomposed. `dotnet build --configuration Release` passed with 0 warnings/errors; Desktop suite 973 passed/1 skipped; Companion suite 148/148; JS syntax and `git diff --check` passed; targeted coordinator tests 25/25; `verify_installation` 6/6; pre-commit CodeScene quality gates passed. This remains a local file result; project-wide cloud metrics have not been refreshed. | Commit, push, PR review/checks, and merge still pending. |
