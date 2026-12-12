# Desktop design

FrameHub is an operating tool: the current task, real system state and recovery actions lead. Keep it
distinctive and restrained, copy no other product's branding, and show an unavailable measurement as a
state, never as a made-up value.

## Tokens and controls

`FrameHub.App/Themes/Colors.xaml` and `Typography.xaml` are authoritative for values; shared button,
focus, navigation, state, surface and table styles are in `Themes/Controls.xaml`, with
`HighContrast.xaml` for high contrast. Use Segoe UI for text, Consolas for data and logs, and the
existing spacing tokens.

- Tables keep a finite scrolling viewport and column minimums; no unbounded horizontal scroller.
- Keep focus distinct from selection, pair color with text for state, avoid decorative motion, blur
  and looping animation.
- Lists stay virtualized.

## Compositions

- Shell: grouped navigation with Advanced destinations collapsible, session/profile status visible, a
  compact rail below the breakpoint.
- Dashboard: game selection and primary action first, then session status and system state.
- Library: one primary scan action, source-specific actions secondary.
- Session: manual start before automation; controls stack when narrow.
- Processes and Profiles: the list takes the width until an item is selected; the inspector opens
  beside it on wide windows and below on compact ones.
- Settings: category workspace with side index or compact selector.

A change to visuals needs rendered-screen and accessibility checks, not only token edits.

## Canonical EN/PL terms

Dictionaries: `FrameHub.App/Services/LocalizationService.cs` and
`FrameHub.Companion/wwwroot/js/i18n.js`. Both use these terms.

| EN | PL |
|---|---|
| Dashboard | Panel główny (not `Pulpit`) |
| Library | Biblioteka |
| Session Optimization | Optymalizacja sesji |
| Benchmarks | Benchmarki |
| Processes & CPU | Procesy i CPU |
| Profiles | Profile |
| Hardware Monitor | Monitor sprzętu |
| Logs | Dziennik (not `Logi`) |
| Settings | Ustawienia |
| Quick Start | Szybki start |
| Scan / Refresh / Apply now / Save profile | Skanuj / Odśwież / Zastosuj / Zapisz profil |
| Restore | Przywróć |
| No active session | Brak aktywnej sesji |
| Profile monitor active | Monitor profili aktywny |
| Sensors closed | Czujniki wyłączone |
| Support the project | Wesprzyj projekt (`Supporter` is a proper name) |
| Network diagnostics (read-only) | Diagnostyka sieci (tylko odczyt) |
| Restart FrameHub (as administrator) | Uruchom ponownie FrameHub (jako administrator) |

UI numbers and times follow the active culture. CSV/Markdown export is always `InvariantCulture` with
UTC `yyyy-MM-ddTHH:mm:ssZ`. OS-provided tokens are shown verbatim.
