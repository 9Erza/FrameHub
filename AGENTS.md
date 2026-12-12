# FrameHub Agent Instructions

This file is the single source of agent rules for this repository, for every coding agent and
contributor. Do not add per-model or per-tool instruction files.

## 1. Project

FrameHub is a Windows gaming performance toolkit: a .NET 10 WPF desktop app, benchmarking on the
Intel PresentMon Shared Service/API, and an ASP.NET Core LAN Companion with a vanilla JavaScript
mobile frontend. It is MIT licensed, bilingual (EN/PL), and must stay safe, reversible and light
on system resources. Product scope: [docs/ROADMAP.md](docs/ROADMAP.md).

| Path | Content |
|---|---|
| `FrameHub.Core` | Domain models, native Windows services, persistence, benchmarking |
| `FrameHub.App` | WPF presentation, composition, Session coordination, Companion adapters |
| `FrameHub.Companion` | HTTP/WebSocket host, auth, DTOs, `wwwroot` frontend |
| `FrameHub.BenchmarkHarness` | Developer-only capture harness |
| `FrameHub.Tests`, `FrameHub.Companion.Tests` | Regression suites |
| `installer/` | Inno Setup installer and PresentMon prerequisite scripts |
| `supporter/` | Supporter edition manifest ([rules](docs/supporter/EDITION-INTEGRATION.md)) |

## 2. What to read

Start with this file, the current repository state and the task itself. Read further only as needed:

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): layers, owners, invariants, "where do I change X".
- [docs/architecture/SERVICE-CATALOG.md](docs/architecture/SERVICE-CATALOG.md): per-service detail.
- [docs/architecture/BACKGROUND-WORK.md](docs/architecture/BACKGROUND-WORK.md): all timers and loops.
- [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md): environment, testing safety, review, handoff.
- [docs/BENCHMARKING.md](docs/BENCHMARKING.md): capture, PresentMon, statistics, storage.
- [docs/BACKLOG.md](docs/BACKLOG.md) and [docs/CODEHEALTH.md](docs/CODEHEALTH.md): open work.

Always inspect the existing implementation and its tests before writing code.

## 3. Reuse-first, single owner

**Before creating any Service, Manager, Coordinator, Backend, domain-bearing Provider, worker,
timer, polling loop, cache, state machine, process scanner, hardware monitor, PresentMon owner or
native mutation: find the existing owner and extend it.**

| Responsibility | Sole owner |
|---|---|
| Priority, affinity, CPU Sets (native) | `ProcessService` |
| Suspend/resume and live identity revalidation | `ProcessSuspendService` |
| Session lifecycle, recovery, active-game CPU policy | `SessionOptimizationCoordinator` |
| Benchmark lifecycle and mutation arbitration | `BenchmarkCaptureCoordinator` |
| Live PresentMon | `LivePerformanceTelemetryService` |
| Shared on-demand process observation (250 ms TTL) | `ProcessObservationSnapshotProvider` |
| Process projections and the only CPU delta sampler | `ProcessScannerService` |
| Runtime composition and profile watcher | `AppRuntimeService` |
| Hardware sensors | `HardwareMonitorService` |
| Desktop Library launch | `AppLibraryLaunchService` |
| CS2 configuration | `Cs2OptimizationService` |
| Paired-device records | `DeviceRecordStore` |

- A new consumer (Desktop view, Companion view, API route) is not a new responsibility.
- Adapters at project boundaries delegate only. Never duplicate mutation, persistence, scheduling,
  validation, monitoring, lifecycle or benchmark math in them. Existing pass-through wrappers are
  not a precedent.
- A new abstraction needs concrete answers: what responsibility is new, which owners were searched,
  why none can hold it, what state it owns, and why it cannot create a second implementation.
  Without them, do not create it.

## 4. Safety invariants

- **Cached observation never authorizes mutation.** Before kill, close, suspend, resume, priority,
  affinity or CPU Set changes, freshly reacquire the process and validate PID, start time, name and
  executable path where required. Fail closed on ambiguity.
- **Recovery intent is persisted before mutation** (write-ahead). Recovery stays conservative when
  identity or durable state is ambiguous. Keep restore paths reachable and single-resume.
- **Benchmark arbitration is authoritative.** Reservations and external mutation leases exclude each
  other under `BenchmarkCaptureCoordinator`; do not add a second lock beside it.
- **Riot Games:** discovery and launch through official Start Menu shortcuts only. Riot game, client
  and Vanguard processes are never suspended, resumed, killed, reprioritized, pinned or
  benchmarked. No memory access, injection, hooks, anti-cheat workarounds or private APIs.
- **Companion:** transport and presentation only, disabled by default. Remote DTOs carry opaque IDs,
  never paths, PIDs, command lines or credentials. Writes need explicit write scopes, `read` never
  implies `write`, paired devices never gain scopes silently, loopback writes are authenticated too.
  Remote CPU control exists only for the server-resolved active game, within the current session.
- **Hardware:** one backend; sensors open only while `HardwareMonitorEnabled` is true and a consumer
  holds a lease. **PresentMon:** one live owner, preempted by benchmark capture.
- **CS2 config:** validate paths and reparse points, back up before writing, roll back on failure.
- **Background work:** no uncatalogued timer or loop; update `BACKGROUND-WORK.md` with the code.

## 5. The owner's computer

The owner may be gaming or working while an agent runs. Without explicit approval, do not: launch
FrameHub visibly, start or stop games or apps, touch real processes, power plan, taskbar, registry,
network, firewall or services, install or uninstall software, run a real capture, expose Companion
on the LAN, modify real FrameHub, Steam or CS2 data, take screenshots, or simulate input.
Use temporary directories, fixtures, fakes and existing test seams. Anything that needs a real
mutation or a visual check is reported as `NOT TESTED` or `UI NOT VERIFIED`, never as passed.

## 6. Code standards

- Smallest coherent change; no opportunistic restyling or unrelated refactoring.
- `Core` holds domain and native code, `App` presentation and composition, `Companion` transport.
  ViewModels present; they do not own domain policy.
- Keep EN/PL localization keys in parity. Frontend renders dynamic data through safe DOM APIs.
- No silent `catch`; a failed user-visible operation must be shown to the user. No unbounded retries
  or caches. No new cloud, telemetry or automatic data upload.
- Keep compatibility with previously saved settings, profiles and benchmark data.

## 7. Build and test

```powershell
dotnet build --configuration Release
dotnet test FrameHub.Tests/FrameHub.Tests.csproj --configuration Release --no-build
dotnet test FrameHub.Companion.Tests/FrameHub.Companion.Tests.csproj --configuration Release --no-build
Get-ChildItem -Path "FrameHub.Companion/wwwroot/js" -Filter *.js -Recurse | ForEach-Object { node --check $_.FullName }
git diff --check
git status --short --untracked-files=all
git diff --stat
```

Required: 0 warnings, 0 errors, all tests green. Report real counts, including skips, and never
quote earlier results as current. Do not weaken, delete or skip a test to get green.
Documentation-only changes need the diff checks and the documentation tests.

## 8. CodeScene Code Health gates

Use the CodeScene MCP tools (project ID `88997`) for application code:

1. `code_health_review` on each supported source file before changing it; keep the baseline.
2. `code_health_review` again on every changed or new file; fix regressions.
3. `pre_commit_code_health_safeguard` before committing; a failed gate blocks the commit.
4. `analyze_change_set` against `main` before opening a pull request.

Never change analysis rules, thresholds or exclusions to improve a score, and never split code only
to move complexity. Safety and correctness outrank the score. Local file scores are not project
scores. Record progress in [docs/CODEHEALTH.md](docs/CODEHEALTH.md).

## 9. Git, pull requests and autonomy

- By default leave work uncommitted and unstaged. Commit, push, open PRs or merge only when the
  current task authorizes it; that authorization does not carry over to later tasks.
- One task = one temporary branch = one pull request. Conventional Commits, in English.
- After a merge, delete the local branch and run `git fetch --prune`. Keep active, protected,
  worktree-bound and unmerged branches; do not keep merged ones for history.
- Merge only when review, build, tests, CodeScene gates and required CI pass and no hardware check or
  owner decision is pending. A missing or skipped check is not a passed check.
- Never force-push, rewrite published history, bypass protections or hooks, or discard work you did
  not create (`reset --hard`, `clean -fd`, `restore .`, `stash`).
- Unexpected uncommitted changes: stop, or work in a separate worktree from `origin/main`.
- Do not publish releases, tags or installers, or change license or product scope, without approval.

## 10. Acceptance and decisions

A change is done when behavior is tested, invariants hold, gates pass, docs match and limitations
are stated. Do not invent product decisions: check the roadmap and architecture docs, then present
options or mark `TBD`. When documents conflict, verify against code and fix the wrong one.

## 11. Documentation

- One fact has one canonical place. Update an existing document before adding one.
- No per-session reports, transcripts, logs or terminal dumps in the repository. Finished work lives
  in git history and pull requests.
- Open work goes to `docs/BACKLOG.md`; plans go to `docs/ROADMAP.md` and nowhere else.
- Update documentation in the same change as the code. Keep this file short and free of dates,
  scores and PR status.
- Public, user and release documentation stays in EN and PL; code and agent rules in English.
