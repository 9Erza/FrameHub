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
| 1. SessionOptimizationCoordinator | Merged | Local CodeScene review: 3.51 → 6.07. Targeted coordinator tests: 25/25; Desktop: 973 passed, 1 skipped; Companion: 148/148; Release build: 0 warnings/errors. | [#40](https://github.com/9Erza/FrameHub/pull/40) | Merged to `main` at `c132b17c91c0070f275ebc4c54c3d2aa8b886bf6`. Keep `SessionOptimizationCoordinator` as the sole lifecycle owner. Start and recovery flows are decomposed; WAL-before-mutation, process identity checks, benchmark arbitration, taskbar/power-plan recovery, and single-resume behavior remain covered. File size increased from 1402 to 1563 LOC; CodeScene pre-commit quality gates passed, but the coordinator remains a large class with other complex methods deferred to later scope. |
| 2. Cs2OptimizationService | Validated; PR created | Local CodeScene review: `Cs2OptimizationService.cs` 4.47 → 6.32; new cohesive `Cs2OptimizationService.Apply.cs` 10.0. Project cloud baseline remains 8.08 (project) / 7.19 (hotspot); it was not refreshed for this local refactor. | [#41](https://github.com/9Erza/FrameHub/pull/41) | Keep one CS2 mutation owner; preserve Steam account resolution, path validation, reparse-point checks, backups, rollback, and benchmark arbitration. Release build: 0 warnings/errors; Desktop: 976 passed, 1 skipped; Companion: 148/148; JavaScript syntax and `git diff --check` passed. CodeScene change-set and pre-commit quality gates passed. The analyzer reported low cohesion increasing 3→6 and primitive-argument ratio 33.75%→38.75% in the remaining main file. The apply workflow is now grouped in a partial of the same class, not a second owner; config keys/values and paths remain strings at the Valve/filesystem boundary and are validated before use, so wrapper types would add no enforced invariants. PR checks passed; no required review is outstanding. |
| 3. LibraryViewModel | Merged | CodeScene cloud hotspot baseline 5.07; local `LibraryViewModel.cs` review 5.06 → 9.38. New `Cs2OptimizationViewModel.cs` local review: 10.0 (no pre-change file baseline). | [#42](https://github.com/9Erza/FrameHub/pull/42) | Merged to `main` at `972d6e521fcf71d373fe43015a0b0f72bb00b1e1`; head commit `9cb8d903a5b913c6aba3e17dcc8a6849d6847248`. Extracted CS2 presentation/workflow only; `Cs2OptimizationService` remains the sole config owner. CS2 tab bindings and child timer disposal are verified. A first safeguard run flagged primitive action/mode arguments; replaced those with typed CS2 operation, load-mode, category, and display-setting values, preserving labels and behavior. Final change-set and pre-commit quality gates pass. Release build: 0 warnings/errors; Desktop: 977 passed, 1 skipped; Companion: 148/148; targeted Library/CS2 tests: 53/53; JavaScript syntax and diff hygiene passed. Resume point: Stage 4 `BenchmarkViewModel` remains not started; no Stage 4 work is included here. |
| 4. BenchmarkViewModel | Not started | CodeScene project baseline 5.66. | — | Keep lifecycle in `BenchmarkCaptureCoordinator`; preserve ordering and stale-snapshot protections. |
| 5. SessionOptimizationViewModel | Not started | CodeScene project baseline 6.19. | — | Keep session policy and lifecycle in `SessionOptimizationCoordinator`. |
| 6. MainWindow and SettingsViewModel | Not started | CodeScene project baselines 6.34 and 7.42. | — | Preserve pairing scopes, tray behavior, localization, and graceful shutdown. |
| 7. Remaining hotspots and tests | Not started | Baselines: BenchmarkUiCoreTests 6.30, DashboardViewModel 7.84, AppRuntimeService 8.00, ShellViewModel 8.29. | — | Improve only evidence-backed issues; no refactor of LocalizationService based solely on size/churn (baseline 9.10). |
| 8. Final audit | Not started | Project baseline job `8843212`. | — | Re-run project hotspot analysis when CodeScene Cloud has a new analysis; record only returned cloud metrics. |

## Environment and integration checks

- The Stage 2 worktree was based on `origin/main` at `c132b17c91c0070f275ebc4c54c3d2aa8b886bf6`, the Stage 1 merge commit. The Stage 3 worktree is based on the Stage 2 merge at `f807fff8bf7df99fe51d8fbddea4611ce1f97917`.
- GitHub had no open pull requests at the start of the remediation.
- PRs #38 and #39 are merged. Inspection of PR #39 confirms it did not include CodeScene guidance in `AGENTS.md`.
- A separate idle worktree contains an uncommitted CodeScene guidance edit. It was inspected and left untouched; the verified guidance is being integrated on this branch.
- CodeScene authentication, API, and CLI connectivity pass. Installation verification now passes 6/6 with CodeHealth MCP guidance in `AGENTS.md`.
- No local changes have been committed or published as of this initial log entry.

## Progress log

| Date | Stage | Evidence and validation | Remaining blocker |
|---|---|---|---|
| 2026-12-11 | Baseline | Fetched `origin`; verified clean current worktree at the remote main SHA; inspected open/merged PR state and related worktree statuses; captured CodeScene hotspot listing, single-file score, and review for Stage 1. | None for Stage 1. |
| 2026-12-11 | 1 | Refactored session start and recovery into named steps without changing lifecycle ownership. Added a regression test for power-plan query exceptions proving no WAL write or process suspension occurs. CodeScene local review improved from 3.51 to 6.07; mean cyclomatic complexity fell from 5.83 to 4.37. The `StartSessionAsync`/`RestoreStateCore` complexity and nesting findings were removed; `RestoreTaskbarState` was decomposed. `dotnet build --configuration Release` passed with 0 warnings/errors; Desktop suite 973 passed/1 skipped; Companion suite 148/148; JS syntax and `git diff --check` passed; targeted coordinator tests 25/25; `verify_installation` 6/6; pre-commit CodeScene quality gates passed. This remains a local file result; project-wide cloud metrics have not been refreshed. | Merged as PR #40 at `c132b17c91c0070f275ebc4c54c3d2aa8b886bf6`. |
| 2026-12-11 | 2 | Refactored preset application into validation/preparation, backup verification, writes, and rollback helpers in a partial of the existing `Cs2OptimizationService`. Added tests for resolution field mapping, rollback after a later-file write failure, and reparse-point rejection for preset and autoexec targets. Local CodeScene review: main file 4.47 → 6.32; apply partial 10.0. Change-set and pre-commit quality gates passed; ApplyPreset/BuildCs2SettingChanges complexity and long-method findings were removed; mean cyclomatic complexity improved 4.3269 → 3.4615; excess-argument findings were removed. CodeScene also flags the main file's low-cohesion count (3 → 6) and primitive argument ratio (33.75% → 38.75%); the same-class partial keeps a single mutation owner, and primitive strings are the validated Valve config/path boundary representation. Release build: 0 warnings/errors; Desktop 976 passed/1 skipped; Companion 148/148; targeted CS2 workflow 35/35; JavaScript syntax and `git diff --check` passed. All CodeScene file scores are local CLI results, not refreshed cloud project metrics. PR #41 required checks passed and no required review is outstanding. |
| 2026-12-11 | 3 | Extracted CS2 presentation state, commands, config workflow, and the existing 2-second process timer into `Cs2OptimizationViewModel`; retained `Cs2OptimizationService` as the sole config authority and delegated selection/lifetime from `LibraryViewModel`. Simplified library filtering, CPU preset recommendation, profile updates, CS2 analysis, preset application, backup restoration, and jump-bind logic. Replaced free-form operation names and boolean modes with typed operations/load modes/categories/display settings, keeping user-facing status text unchanged. Verified both CS2 tab binding contexts, direct bindings, parent selection propagation, timer ownership, and disposal. Local CodeScene review: `LibraryViewModel.cs` 5.06 → 9.38; new child view model 10.0; modified Library tests 10.0. Final change-set and pre-commit quality gates passed. Release build: 0 warnings/errors; Desktop 977 passed/1 skipped; Companion 148/148; targeted Library/CS2 tests 53/53; JavaScript syntax and `git diff --check` passed. Commit `9cb8d903a5b913c6aba3e17dcc8a6849d6847248` was merged in PR #42 as `972d6e521fcf71d373fe43015a0b0f72bb00b1e1`. CodeScene file scores are local CLI results, distinct from the cloud project/hotspot baseline. |
