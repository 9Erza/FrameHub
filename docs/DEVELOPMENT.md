# Development

Required validation commands, CodeScene gates and Git rules are in [AGENTS.md](../AGENTS.md).

## Environment

Windows 10/11, .NET 10 SDK, Node.js 22 or newer (Companion behaviour tests only; the frontend has no build step or packages).

```powershell
dotnet restore .\FrameHub.slnx
dotnet build .\FrameHub.slnx --configuration Release
dotnet test .\FrameHub.slnx --configuration Release --no-build
node --test "FrameHub.Companion.Tests/js/*.test.mjs"
```

The installer is built with `installer\Build-Installer.ps1`. CI (`.github/workflows/ci.yml`) builds
and tests the solution and runs the JavaScript tests. Those tests, in `FrameHub.Companion.Tests/js`, load
the real `wwwroot` scripts into a fake browser (`harness.mjs`).

## Testing safety

- Never mutate the host: no real affinity, CPU Sets, suspend, kill, game launch, sensor or driver
  access. Use the existing seams (`ISessionCpuControlBackend`, `IHardwareMonitorBackend`,
  `IPresentMonBackend`, injected delegates) rather than adding a second production backend.
- Persistence tests use temporary directories (or the `AppPaths` overrides) and clean them up.
- Both test projects redirect the `AppPaths` data folders to a temporary directory for the whole run
  (`TestDataIsolationTests`). Any other tool that runs FrameHub code must set the overrides itself.
- Companion integration tests allocate free loopback ports.
- Test fail-closed behavior explicitly: stale tokens, PID reuse, missing scopes, protected games.
- A hanging run: find the test with `dotnet test --blame-hang`, and stop only your own `testhost`.
- The opt-in `DevCapture` UI test (`CaptureLiveShell`) opens real windows and is skipped by default.

## UI guidelines

FrameHub is an operating tool: the current task, real system state and recovery actions lead. Copy no
other product's branding, and show an unavailable measurement as a state, never as a made-up value.

- `FrameHub.App/Themes/Colors.xaml` and `Typography.xaml` are authoritative for values; shared styles
  are in `Themes/Controls.xaml`, high contrast in `HighContrast.xaml`. Barlow for text and Barlow
  Condensed for view titles and large figures (bundled in `FrameHub.App/Assets/Fonts`), Consolas for
  data and logs, existing spacing tokens.
- Tables keep a finite scrolling viewport and column minimums; lists stay virtualized.
- Keep focus distinct from selection, pair color with text for state, no decorative motion or blur.
- Put the primary action first; inspectors open beside a list on wide windows and below on compact
  ones.
- A change to visuals needs rendered-screen and accessibility checks, not only token edits.
- Processes (one-off changes), Profiles (persistent rules), Session (temporary background suspension)
  and Game CPU Assignment (temporary active-game scheduling) stay distinct concepts.

Terms shared by `LocalizationService.cs` and `wwwroot/js/i18n.js`: Dashboard = Panel główny,
Library = Biblioteka, Session Optimization = Optymalizacja sesji, Processes & CPU = Procesy i CPU,
Profiles = Profile, Hardware Monitor = Monitor sprzętu, Logs = Dziennik, Settings = Ustawienia,
Launch and optimize = Uruchom i optymalizuj, Apply now = Zastosuj, Restore = Przywróć.
UI numbers and times follow the active culture; CSV/Markdown export is always `InvariantCulture` with
UTC `yyyy-MM-ddTHH:mm:ssZ`.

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

### Overhead procedure

Run by the owner, who decides when FrameHub may start; agents do not run it. Compare two Release
builds on the same machine with the same data, no game running, no FrameHub already open and
Hardware monitor switched off. Start-up, from process start until the window accepts input:

```powershell
$t = [Diagnostics.Stopwatch]::StartNew(); $p = Start-Process .\FrameHub.App\bin\Release\net10.0-windows\FrameHub.App.exe -PassThru; $null = $p.WaitForInputIdle(); "{0:N0} ms" -f $t.ElapsedMilliseconds
```

After 60 s of warm-up, sample memory and CPU over 60 s, once on the Dashboard and once minimized:

```powershell
$p = Get-Process FrameHub.App; $c = $p.CPU; Start-Sleep 60; $p.Refresh(); "{0:N2} % CPU, {1:N0} MB working set, {2:N0} MB private" -f (($p.CPU - $c) / 60 / $env:NUMBER_OF_PROCESSORS * 100), ($p.WorkingSet64 / 1MB), ($p.PrivateMemorySize64 / 1MB)
```

Repeat each measurement three times and report the median. Impact on a game is measured with a
FrameHub benchmark of the same scene, with the window minimized and then visible, at least three
runs of each.
