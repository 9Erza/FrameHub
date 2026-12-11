# FrameHub Product Quality Plan

**Status:** Implementation in progress; no phase is complete.
**Plan owner:** Repository owner.
**Current product baseline:** FrameHub v1.1.1; repository snapshot reviewed at `644dcfaef19fd7c2e1e1085d9334a1001f95b0e5` on 2026-12-10.

This is the single execution plan for reducing FrameHub's user-facing complexity, improving maintainability, measuring performance, and preparing a release-quality finish. It supplements `docs/ROADMAP.md`; it does not replace the architecture, safety, security, or validation contracts.

## Desired outcome

FrameHub should make its common jobs clear without removing the advanced control that distinguishes it:

1. Find or add a game and understand whether it is ready.
2. Start a game or prepare a safe optimization session.
3. Understand what FrameHub will change and restore it afterwards.
4. Capture and compare a benchmark when the user chooses to do so.

The interface should expose a small set of common tasks first and reveal specialist controls when they are relevant. Existing capabilities and user data remain available unless the owner explicitly approves a separate removal or migration decision.

## Guardrails

- **No feature expansion by default.** Do not add a new module, launcher, system tweak, HUD, cloud service, or language migration as part of this quality effort.
- **Reduce visible complexity before deleting capability.** Group or progressively disclose advanced tools; do not silently remove, disable, or migrate existing behavior.
- **Preserve authoritative owners and safety invariants.** UI work must continue to delegate to existing Core/App owners. Do not duplicate process mutation, session recovery, benchmark arbitration, telemetry, or hardware-monitor ownership.
- **Measure before optimizing.** Historical measurements in audit documents are context, not a current release baseline. Do not alter polling intervals or introduce caches/timers without a measured need and an updated `docs/architecture/BACKGROUND-WORK.md`.
- **Keep proposals distinct from decisions.** Navigation structure, screen flow, and launcher priorities below are recommendations until the owner approves the relevant design. An agent must not infer product authorization from this plan alone.
- **Keep each implementation change narrow.** Implement and validate one coherent phase slice at a time; update this document only with verified progress.
- **Do not commit or push unless explicitly requested.**

## Current evidence and known limitations

- Desktop navigation has nine discoverable destinations. An initial grouping makes four common destinations primary and places five specialist destinations under Advanced; the final information architecture remains subject to user-task validation.
- The desktop sidebar now keeps Dashboard, Library, Session, and Benchmarks visible and groups Processes, Profiles, Hardware, Logs, and Settings under a collapsible Advanced section. Narrow-window navigation still exposes all destinations; this change has not yet had formative user testing.
- The first-run setup now presents three steps instead of six: welcome, optional features, and a review. All optional settings, cost explanations, opt-in defaults, and the final summary remain available.
- The Session Optimization screen is documented as a long page in `docs/RELEASE_NOTES_1.1.0.md`.
- `FrameHub.App/ViewModels/LibraryViewModel.cs` was 2,112 lines at the reviewed repository snapshot. It combines Library presentation with launch/profile and CS2 workflows. The existing extraction candidate is documented in `docs/architecture/REFACTOR-CANDIDATES.md`.
- `SettingsViewModel` and `SessionOptimizationViewModel` are also large; file size alone is not sufficient justification to split them.
- EA app and Battle.net are not automatically discovered; manual addition/custom folders are documented alternatives. This is a known coverage limit, not a verified defect.
- Benchmark analysis v1 does not segment warm-up, pauses, scenes, or loading screens; Windows 10 uses a FrameHub-drawn window border. See `docs/BENCHMARKING.md` and the release notes.
- Earlier performance work measured specific historical builds and environments. Re-measure the current release before setting numerical performance gates.
- A static repository review did not establish that other product features are broken. Do not describe an unverified limitation as a confirmed defect.

## Phases and completion gates

Phases are ordered dependencies, not a commitment to implement every proposal. The owner may reprioritize them. UI design decisions that change the product's visible behavior require approval before implementation.

### Phase 0 — Establish a current baseline

**Status: PARTIAL — repository inspection and build/test validation recorded; performance and user-task baselines remain outstanding.**

1. Verify branch, commit, and clean worktree before implementation.
2. On a machine/runner with the .NET 10 SDK, run the authoritative Release build, Desktop and Companion tests, JavaScript syntax checks, and `git diff --check` from `AGENTS.md`.
3. Measure the current release using repeatable scenarios: cold/warm start; first visit to Library and Session; page navigation; idle and tray; Companion enabled; representative large Library and benchmark history.
4. Record machine/OS, build SHA, app version, data set, warm-up, sample duration, measurement method, and raw results. Separate observed values from estimates.
5. Observe representative users performing: add/find a game, start/restore a session, change a game CPU setting, and capture a benchmark. Record completion, time, errors, and points of hesitation.

**Exit gate:** reproducible current baseline exists; unresolved test/build failures are recorded, not silently treated as passing; major UX friction is supported by observations.

### Phase 1 — Confirm product scope and information architecture

**Status: IN PROGRESS — an initial primary/advanced grouping is implemented; terminology and the complete content map remain undecided.**

1. Review the desired common jobs above and the Phase 0 evidence.
2. Decide which destinations are primary and which are advanced. A suggested starting point is Dashboard, Games/Library, Session Optimization, and Benchmarks as primary; Processes, Profiles, Hardware, Logs, and specialist Settings remain discoverable as advanced tools.
3. Preserve the distinctions between one-off process control, saved profiles, temporary Session Optimization, and active-game CPU assignment.
4. Define what “ready”, “running”, “unavailable”, “needs attention”, and “restored” mean consistently in Polish and English.
5. Decide whether EA app/Battle.net discovery is a release goal based on user demand and safe discovery/launch requirements; do not promise complete launcher coverage by default.

**Exit gate:** owner-approved navigation/content map, user-visible terminology, and explicit in/out-of-scope list. Items not decided remain `TBD`.

### Phase 2 — Simplify navigation and Dashboard

**Status: IN PROGRESS — the desktop sidebar and shorter onboarding are implemented; formative usability validation remains. Dashboard has state-dependent quick actions and an explicitly named, localized game selector for assistive technology.**

1. Prototype the approved navigation hierarchy before changing bindings or deleting any destination.
2. Make Dashboard's primary action state-dependent: guide an empty Library to add/scan; guide a ready game to launch/prepare; show the active session and restore action when a session is active.
3. Remove repeated or contradictory status presentations while retaining useful diagnostics.
4. Preserve keyboard navigation, focus visibility, automation names, screen-reader semantics, minimum window size, and DPI behavior.
5. Check translated text fit and access to every specialist destination.
6. Keep first-run setup concise while retaining optional-feature choices, their cost explanations, safe defaults, and a review before applying settings.

**Exit gate:** formative test with five representative users; target at least four completing the agreed core tasks without help and no critical navigation, safety, or accessibility failure. Record the observed results and owner decision.

### Phase 3 — Simplify Library and Session workflows

**Status: NOT STARTED; depends on Phase 1.**

1. In Library, prioritize game readiness and the next useful action. Keep scan/add functions discoverable but visually secondary to the selected game's actions.
2. Present per-game CPU/profile/CS2 settings in the context of the selected game without duplicating their domain logic or making missing executables actionable.
3. Prototype a shorter Session workflow: choose game/mode; review the affected rules/processes; confirm and start. Keep advanced options available but out of the default path.
4. Keep active-session state and Restore available without requiring a long-page search.
5. Preserve manual and automatic modes and make their relationship explicit; do not silently change which processes are eligible or selected.

**Required regression evidence:** no-game and ambiguous-game cases; manual and automatic start; protected Riot identities; benchmark-active arbitration; identity revalidation; cancellation/failure; recovery after interruption; successful restore. Existing safety owners and tests remain authoritative.

**Exit gate:** approved prototypes and task tests show the expected action, impact, and restore path clearly; safety-related regressions pass.

### Phase 4 — Clarify advanced tools and Companion

**Status: NOT STARTED; depends on Phase 1.**

1. State the difference between Processes (one-off changes), Profiles (persistent rules), Session (temporary background-process suspension), and Game CPU Assignment (temporary active-game scheduling).
2. Make risk, persistence, scope, and reversal visible next to the relevant action; avoid duplicating the same setting across pages.
3. Keep hardware monitoring and Live FPS opt-in and explain prerequisites/unavailable states.
4. Review Companion phone and wide-screen layouts, pairing, missing permissions, reconnect, and session restoration. Never broaden device scopes silently.

**Exit gate:** each advanced action has a clear target, effect, persistence/reversal explanation, and authorization state; PL/EN and keyboard paths remain usable.

### Phase 5 — Improve presentation-layer maintainability

**Status: IN PROGRESS — the Stage 3 CS2 presentation/workflow extraction and validation are verified; broader UX stabilization and usability gates remain outstanding.**

1. Consider extracting the CS2 presentation/workflow from `LibraryViewModel` into a cohesive presentation component, following the evidence and risk notes in `docs/architecture/REFACTOR-CANDIDATES.md`.
2. Keep behavior and domain authority in current owners; this is a presentation extraction, not a new CS2 backend or parallel configuration implementation.
3. Split other large ViewModels only when a cohesive responsibility and lifecycle boundary are demonstrated. Do not refactor solely to reduce line count.
4. Add focused regression tests for changed bindings/commands, disposal/subscriptions, localization, and CS2 backup/configuration behavior.

**Exit gate:** no behavior change is intended by extraction; targeted tests and the full relevant suites pass, with no new owner or uncatalogued background work.

### Phase 6 — Optimize measured performance and test gaps

**Status: NOT STARTED; requires Phase 0 measurements.**

1. Profile the current build under the Phase 0 scenarios. Investigate the first Library/Session visit and large data sets only if the measurements show a user-visible cost.
2. Change one bottleneck at a time and repeat the same scenario on the same environment. Record before/after and trade-offs.
3. Do not trade safety, clarity, or freshness of process identity for a faster UI. Do not use cached observation to authorize mutation.
4. Add behavior-level JavaScript tests where the measured risk warrants them; syntax validation alone is not behavioral coverage.
5. Update the background-work inventory for every recurring interval/lifecycle change.

**Exit gate:** each optimization has comparable measurements and tests; no unmeasured interval increase, parallel sampler, unsafe cache, or unbounded retention is introduced.

### Phase 7 — Documentation and release readiness

**Status: PARTIAL — this plan and agent routing are being documented; release audit is not started.**

1. Keep README, release notes, `docs/ROADMAP.md`, feature map, and this plan consistent with the shipped version and verified limitations.
2. Test install, upgrade, data preservation, first-run/upgrade behavior, optional PresentMon, Companion pairing/scopes, and uninstall on a clean supported Windows environment.
3. Run all validation commands in `AGENTS.md` and record exact results; do not substitute historical counts or prior CI runs for current evidence.
4. Publish only verified limitations and behavior. Keep the plan's progress status current when work is performed.

**Release exit gate:** clean Release build with required warning/error policy; all required tests green; JS and diff checks green; install/upgrade and data-preservation scenarios verified; release documentation matches the artifact.

## Deferred unless separately approved

- Rust rewrite, WPF-to-WinUI migration, or a second production implementation.
- HUD/overlay, public cloud/server, generic “FPS boost” system tweaks, and unrelated new feature modules.
- Automatic discovery of additional launchers without a confirmed user need and a safe, testable design.
- Removing or permanently disabling existing capabilities.

## Progress tracking

Use only these statuses: `NOT STARTED`, `IN PROGRESS`, `BLOCKED`, `PARTIAL`, `COMPLETE`.

Update the phase status and append a dated entry below only after work is verified. Each entry must state the phase, concrete change/evidence, validation performed, and any remaining blocker. Planning or a code change without validation is not `COMPLETE`. Do not record user approval unless it was explicitly given.

| Date | Phase | Status | Verified progress / blocker |
|---|---|---|---|
| 2026-12-10 | 0, 7 | PARTIAL | Static repository review at `644dcfa`; plan and agent routing prepared. Local documentation targets exist and `git diff --check` is clean. Build/test baseline and runtime measurements remain outstanding; the review environment did not have `dotnet` available. No product implementation is recorded as complete. |
| 2026-12-10 | 0, 1, 2 | PARTIAL / IN PROGRESS | The primary/advanced desktop navigation grouping is implemented, with all nine destinations retained. Release build passed with 0 warnings/errors; Desktop tests passed (971 passed, 1 skipped), Companion tests passed (148), JavaScript syntax checks and `git diff --check` passed. NuGet sources were not configured on this machine, so dependencies were restored using the explicit official NuGet feed without changing repository configuration. The opt-in `DevCapture` UI test timed out after five minutes before producing screenshots; visual fit is unverified. Repeatable runtime measurements and formative user-task testing remain outstanding; navigation is not marked complete. |
| 2026-12-11 | 5 | PARTIAL | Verified and merged the requested Library CS2 presentation/workflow extraction without changing UX behavior or introducing another domain owner. The CS2 tabs bind to the child view model; existing timer ownership and disposal are covered. Typed CS2 operation/load-mode/category/display values removed unnecessary primitive action/mode arguments; final CodeScene change-set and pre-commit gates pass. Release build passed with 0 warnings/errors; Desktop tests passed (977 passed, 1 skipped), Companion tests passed (148), focused Library/CS2 tests passed (53), and JavaScript syntax plus `git diff --check` passed. PR #42 merged at `972d6e521fcf71d373fe43015a0b0f72bb00b1e1`. Broader UX stabilization/usability gates remain outstanding. |
| 2026-12-10 | 2 | IN PROGRESS | Reduced first-run setup from six screens to three while preserving all optional settings, lightweight defaults, cost explanations, PL/EN text, and the review step. Release build passed with 0 warnings/errors; focused first-run tests passed (37/37), Companion tests passed (148), and JavaScript syntax plus `git diff --check` passed. The full Desktop suite did not complete locally before the handoff; cloud validation is required. Formative usability testing remains outstanding. |
| 2026-12-10 | 0, 2 | PARTIAL / IN PROGRESS | Added a localized EN/PL automation name to the Dashboard game selector and focused translation/XAML binding regression tests. Windows CI on `cb81e4f6da1c0eb8d6cdd9c3aa2f018137a31b0f` passed the Release build (0 warnings/errors), Desktop tests (972 passed, 1 skipped: `CaptureLiveShell`), Companion tests (148/148), and Supporter compatibility tests (6/6). JavaScript syntax checks and `git diff --check` passed locally. The Linux host lacks `Microsoft.WindowsDesktop.App` 10.0, so Desktop tests were verified on Windows CI. Formative usability testing remains outstanding. |
