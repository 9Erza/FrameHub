# FrameHub v1.2.0 — Redesign, Performance & Reliability Update

Release page and installer: [v1.2.0](https://github.com/9Erza/FrameHub/releases/tag/v1.2.0). English first, [Polish below](#polski).

## English

The biggest update since 1.0: a completely new desktop interface, a long list of reliability and safety fixes and a much leaner codebase underneath. Your settings and data carry over.

### A completely new look

- A redesigned interface throughout: graphite surfaces, one ember accent, the Barlow typeface and no text smaller than 12 px.
- A new **Dashboard** built around your chosen game, with its banner, CPU profile, what launching would suspend, your latest benchmark and CPU load.
- **Library** as a cover grid or a detailed table. Games show the cover your Steam client already stores, otherwise their icon. Nothing is downloaded.
- One **session bar** on every page: *Launch and optimize*, or *Restore*.
- A new **CPU core map** showing performance cores with their threads and efficiency cores separately, shared by Library, Processes and Profiles.
- Rebuilt **Benchmarks** (compare two captures on one chart), **Session Optimization**, **Processes**, **Profiles**, **Hardware monitor**, **Settings**, **CS2** tools, setup wizard and dialogs.
- Problems now appear as clear banners that offer the next step.
- Better accessibility: screen reader names, compact-window layouts and a purpose-made high contrast theme.
- The original FrameHub logo, refreshed with ember corners.

### Performance and resource use

- Long benchmark captures use far less memory: raw frame data is now streamed to and from disk.
- Game artwork loads in the background, and only the artwork you already have is used.
- A page you have left no longer keeps refreshing the process list.
- Redundant and duplicated logic was removed, and the redesign adds no new timers or animations.

### Stability, reliability and safety

- Exiting or restarting FrameHub restores an active optimization session first, so suspended apps are not left frozen. A failed restore is shown and asks before exiting.
- FrameHub re-checks process identity before changing a process, so a reused process ID cannot redirect an action.
- Fixed race conditions around stopping and finishing benchmarks, ending games and temporary CPU selections.
- Damaged settings, profiles, library or session data are recovered from their backup copies.
- CS2: config files are written without a byte order mark, and restoring a backup keeps the files it replaces.
- Captures without display timing no longer report every frame as not displayed.
- The Hardware monitor shows your graphics card rather than the integrated GPU.
- Uninstalling removes FrameHub's startup entries.
- Fixed game lists, session status, dialog closing and several interface states.

### LAN Companion

- Ignores ASP.NET settings present on the PC, which could add listeners or expose error details.
- Closes revoked and busy telemetry connections cleanly.
- Internal cleanup with new automated tests for the mobile frontend, and matching branding. The Companion interface itself was not redesigned.

### Code quality

- Extensive Code Health work guided by CodeScene: large components split, duplicated responsibilities merged.
- Removed dead code, unused resources and strings, and unfinished experiments.
- Consolidated architecture and user documentation, and many new regression tests.

### Free and open source

FrameHub is one complete, free, MIT-licensed application. Leftovers of a planned Supporter edition are gone; voluntary support stays available.

### Install or upgrade

- **Requirements:** Windows 10 or 11, x64, administrator rights for setup. .NET is included.
- Download `FrameHub-Setup-1.2.0.exe` under **Assets**, close FrameHub and run it over your current installation. No uninstall needed: settings, library, profiles, benchmark history and paired devices are kept.
- Intel PresentMon 2.5.1 (benchmarks and FPS) is bundled as an optional, recommended component.
- The setup is not code-signed, so Windows SmartScreen may warn. Verify the SHA-256 on the release page.

### Known limitations

- EA app and Battle.net games are not discovered automatically; add them manually.
- Benchmark analysis does not separate warm-up, pauses or loading screens.
- Windows 10 uses a window border drawn by FrameHub.
- Automated tests cover the logic and the screens were checked as renders. Live capture, sensors on varied hardware, screen readers and display scaling have not been systematically verified by hand. Please report what you find.

[User guide](https://github.com/9Erza/FrameHub/blob/v1.2.0/docs/USER_GUIDE.md) · [Changelog](https://github.com/9Erza/FrameHub/blob/v1.2.0/CHANGELOG.md) · [Report an issue](https://github.com/9Erza/FrameHub/issues)

## Polski

Największa aktualizacja od wersji 1.0: zupełnie nowy interfejs aplikacji, długa lista poprawek niezawodności i bezpieczeństwa oraz znacznie lżejszy kod. Twoje ustawienia i dane zostają.

### Zupełnie nowy wygląd

- Przeprojektowany cały interfejs: grafitowe powierzchnie, jeden pomarańczowy akcent, czcionka Barlow i żadnego tekstu mniejszego niż 12 px.
- Nowy **Panel główny** wokół wybranej gry: baner, profil CPU, to, co wstrzyma uruchomienie, ostatni benchmark i obciążenie CPU.
- **Biblioteka** jako siatka okładek albo szczegółowa tabela. Gry pokazują okładkę, którą Steam już ma na dysku, w innym razie ikonę. Nic nie jest pobierane.
- Jeden **pasek sesji** na każdym ekranie: *Uruchom i optymalizuj* albo *Przywróć*.
- Nowa **mapa rdzeni CPU** z osobnymi rdzeniami wydajnymi (z wątkami) i energooszczędnymi, wspólna dla Biblioteki, Procesów i Profili.
- Przebudowane **Benchmarki** (dwa pomiary na jednym wykresie), **Optymalizacja sesji**, **Procesy**, **Profile**, **Monitor sprzętu**, **Ustawienia**, narzędzia **CS2**, kreator i okna dialogowe.
- Problemy są pokazywane jako czytelne komunikaty z następnym krokiem.
- Lepsza dostępność: nazwy dla czytników ekranu, układy dla małych okien i osobno zaprojektowany wysoki kontrast.
- Oryginalne logo FrameHub, odświeżone pomarańczowymi narożnikami.

### Wydajność i zużycie zasobów

- Długie benchmarki zużywają znacznie mniej pamięci: surowe dane klatek są strumieniowane na dysk i z dysku.
- Okładki ładują się w tle i wykorzystywane są tylko te, które już masz.
- Opuszczony ekran nie odświeża już w tle listy procesów.
- Usunięto zbędną i powieloną logikę; redesign nie dodaje nowych timerów ani animacji.

### Stabilność, niezawodność i bezpieczeństwo

- Zamknięcie lub restart FrameHub najpierw przywraca aktywną sesję, więc wstrzymane aplikacje nie zostają zamrożone. Nieudane przywracanie jest pokazywane i wymaga potwierdzenia wyjścia.
- Przed zmianą procesu FrameHub ponownie sprawdza jego tożsamość, więc ponownie użyty identyfikator procesu nie przekieruje akcji.
- Naprawione wyścigi przy zatrzymywaniu i kończeniu benchmarków, zamykaniu gier i tymczasowym wyborze rdzeni.
- Uszkodzone ustawienia, profile, biblioteka i dane sesji są odzyskiwane z kopii zapasowych.
- CS2: pliki konfiguracji są zapisywane bez znacznika BOM, a przywrócenie kopii zachowuje zastępowane pliki.
- Pomiary bez czasu wyświetlania nie oznaczają już wszystkich klatek jako niewyświetlonych.
- Monitor sprzętu pokazuje kartę graficzną zamiast zintegrowanego układu.
- Odinstalowanie usuwa wpisy autostartu FrameHub.
- Poprawione listy gier, stan sesji, zamykanie okien i kilka stanów interfejsu.

### LAN Companion

- Ignoruje ustawienia ASP.NET obecne w systemie, które mogły dodawać nasłuchiwanie lub ujawniać szczegóły błędów.
- Poprawnie zamyka odwołane i zajęte połączenia telemetrii.
- Porządki w kodzie, nowe testy automatyczne interfejsu mobilnego i spójne logo. Sam interfejs Companion nie był przeprojektowywany.

### Jakość kodu

- Szeroko zakrojone prace nad Code Health z pomocą CodeScene: podział dużych komponentów i scalenie powielonych odpowiedzialności.
- Usunięty martwy kod, nieużywane zasoby i teksty oraz niedokończone eksperymenty.
- Uporządkowana dokumentacja i wiele nowych testów regresji.

### Darmowe i otwarte

FrameHub to jedna kompletna, darmowa aplikacja na licencji MIT. Pozostałości planowanej edycji Supporter zostały usunięte; dobrowolne wsparcie nadal jest możliwe.

### Instalacja i aktualizacja

- **Wymagania:** Windows 10 lub 11 x64, uprawnienia administratora do instalacji. .NET jest w zestawie.
- Pobierz `FrameHub-Setup-1.2.0.exe` z sekcji **Assets**, zamknij FrameHub i uruchom instalator na obecnej instalacji. Nie trzeba odinstalowywać: ustawienia, biblioteka, profile, historia benchmarków i sparowane urządzenia zostają.
- Intel PresentMon 2.5.1 (benchmarki i FPS) jest dołączony jako opcjonalny, zalecany komponent.
- Instalator nie jest podpisany, więc Windows SmartScreen może ostrzec. Sprawdź SHA-256 na stronie wydania.

### Znane ograniczenia

- Gry z EA app i Battle.net nie są wykrywane automatycznie; dodaj je ręcznie.
- Analiza benchmarku nie oddziela rozgrzewki, pauz ani ekranów ładowania.
- W Windows 10 ramkę okna rysuje FrameHub.
- Logikę obejmują testy automatyczne, a ekrany sprawdzono na renderach. Pomiar na żywo, czujniki na różnym sprzęcie, czytniki ekranu i skalowanie nie były systematycznie sprawdzane ręcznie. Zgłaszajcie, co znajdziecie.

[Instrukcja](https://github.com/9Erza/FrameHub/blob/v1.2.0/docs/USER_GUIDE.pl.md) · [Lista zmian](https://github.com/9Erza/FrameHub/blob/v1.2.0/CHANGELOG.pl.md) · [Zgłoś problem](https://github.com/9Erza/FrameHub/issues)
