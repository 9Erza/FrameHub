# Development

Required validation commands, CodeScene gates and Git rules are in [AGENTS.md](../AGENTS.md).

## Environment

Windows 10/11, .NET 10 SDK, Node.js (JavaScript syntax checks only; the frontend has no build step).

```powershell
dotnet restore .\FrameHub.slnx
dotnet build .\FrameHub.slnx --configuration Release
dotnet test .\FrameHub.slnx --configuration Release --no-build
```

The installer is built with `installer\Build-Installer.ps1`. CI (`.github/workflows/ci.yml`) builds
and tests the solution; `supporter-compat.yml` runs the Supporter edition tests. Both check out full
history because a test resolves the pinned public SHA.

## Testing safety

- Never mutate the host: no real affinity, CPU Sets, suspend, kill, game launch, sensor or driver
  access. Use the existing seams (`ISessionCpuControlBackend`, `IHardwareMonitorBackend`,
  `IPresentMonBackend`, injected delegates) rather than adding a second production backend.
- Persistence tests use temporary directories (or the `AppPaths` overrides) and clean them up.
- Companion integration tests allocate free loopback ports.
- Test fail-closed behavior explicitly: stale tokens, PID reuse, missing scopes, protected games.
- A hanging run: find the test with `dotnet test --blame-hang`, and stop only your own `testhost`.
- The opt-in `DevCapture` UI test (`CaptureLiveShell`) opens real windows and is skipped by default.

## Review

| Severity | Meaning | Action |
|---|---|---|
| P0 | Security or destructive defect | Blocker |
| P1 | Correctness or invariant violation | Fix before merge |
| P2 | Narrow correctness or UX defect | Fix in one follow-up |
| P3 | Polish | Optional |

Base findings on code evidence. Do one targeted review and one fix round, then revalidate.

## Picking up unfinished work

Confirm the baseline commit, read `git status` and `git diff`, keep valid partial work, finish the
remaining requirements and run the full validation.

## Performance measurements

Record build SHA, configuration, machine, data set, warm-up, duration, repetitions and method, and
compare only like with like. Reference points from 2026-10/11 builds (not current gates): working set
about 185–330 MB with a visible window and about 100 MB minimized; idle CPU at or below 0.25%;
warm start about 1.2 s. Live PresentMon cost, hardware sensors and long real-game sessions have never
been measured.
