# Lista zmian / Changelog (PL)

[English changelog — pełna historia wydań](CHANGELOG.md) · [Opis wydania v1.1.1 (PL/EN)](docs/RELEASE_NOTES_1.1.1.md)

## [1.2.0] — 2026-12-13

Redesign, Performance & Reliability Update. Opis wydania (po angielsku i polsku): [FrameHub v1.2.0](docs/RELEASE_NOTES_1.2.0.md). Instalator: `FrameHub-Setup-1.2.0.exe` w **Assets** na [GitHub Releases](https://github.com/9Erza/FrameHub/releases); aktualizacja zachowuje tożsamość instalatora i wszystkie dane.

### Naprawiono

- Przycisk zamykający szczegóły gry w Bibliotece był pusty i nie działał.
- Zamknięcie lub restart FrameHub przywraca aktywną sesję optymalizacji i tymczasowe ustawienia CPU.
  Wcześniej zawieszone procesy pozostawały zamrożone, a kolejne uruchomienie ich nie wznawiało.
  Nieudane przywracanie jest pokazywane, blokuje restart i wymaga zgody na zamknięcie.
- Companion w sieci LAN ignoruje ustawienia środowiskowe ASP.NET na komputerze, które mogły dodać
  nasłuch na kolejnym adresie albo zwracać szczegóły błędów.
- Stop wysłany w chwili zakończenia benchmarku nie blokuje już wszystkich optymalizacji.
- Tymczasowy wybór rdzeni i zamykanie aplikacji w tle nie mogą trafić w inny proces, który przejął ten
  sam identyfikator.
- Optymalizacja sesji pokazuje gry dodane do Biblioteki po uruchomieniu aplikacji.
- Panel główny nie pokazuje już „Brak aktywnej sesji”, gdy sesja trwa.
- Proces, którego nie udało się wstrzymać, jest teraz zapisywany w dzienniku razem z przyczyną.
- Pliki konfiguracji CS2 są zapisywane bez znacznika BOM, który mógł psuć pierwszą komendę
  `autoexec.cfg`.
- Przywrócenie kopii CS2 najpierw zachowuje zastępowane pliki w `Backups\CS2\before-restore`.
- Uszkodzone ustawienia, profile, biblioteka i ustawienia sesji są odtwarzane z kopii zapasowej.
- Przechwytywanie bez czasu wyświetlania nie oznacza już wszystkich klatek jako niewyświetlonych.
- Esc zamyka okna dialogowe FrameHub, a „O programie” ma przycisk zamknięcia.
- Nagłówki i duże liczby używają zwężonych krojów Barlow, które były dołączone, ale nie były rysowane.
- Monitor sprzętu pokazuje kartę graficzną, a nie układ zintegrowany.
- Odinstalowanie usuwa wpisy autostartu utworzone przez FrameHub.
- Zatrzymany pomiar pozostaje anulowany, a opuszczenie ekranu Procesy kończy jego automatyczne odświeżanie.
- Przywracanie priorytetu zakończonej gry nie ściga się już z inną zmianą.
- Zestaw z najnowszej kopii CS2 pokazuje zapisane w niej wartości.
- Odwołane i zajęte połączenia telemetrii Companion zamykają się poprawnie.

### Zmieniono

- Nowy wygląd w ramach przebudowy interfejsu: grafitowe powierzchnie z jednym akcentem, dołączona
  czcionka Barlow i spójne kontrolki. Żaden tekst nie jest mniejszy niż 12 px.
- Nawigacja to jedna płaska lista z Ustawieniami na dole. Linki projektu są w oknie „O programie”.
- Pasek sesji pod każdym widokiem pokazuje wybraną grę i stan sesji oraz ma jedną akcję: uruchom i
  optymalizuj albo przywróć. Zastępuje szybki start na panelu głównym i linie stanu w nawigacji.
- Gry pokazują okładkę, którą klient Steam już przechowuje na dysku, w innym razie dużą ikonę gry, a bez
  niej inicjały. Nic nie jest pobierane.
- Biblioteka to siatka okładek z filtrami, które pokazują liczbę gier. Wybór gry otwiera jej ustawienia
  obok siatki, a w wąskim oknie w jej miejscu.
- Biblioteka ma też widok tabeli z profilem CPU, stanem, średnim FPS i datą ostatniego benchmarku każdej
  gry. Wybrany widok jest zapamiętywany.
- Długie przechwytywania zużywają znacznie mniej pamięci przy zapisie i otwieraniu.
- Panel gry w Bibliotece ma nowy układ: uruchomienie, benchmark i optymalizacja u góry, niżej zakładki
  procesora, grafiki CS2 i konfiguracji CS2 oraz mapa rdzeni, która osobno pokazuje rdzenie wydajne z
  ich wątkami i rdzenie energooszczędne. Kliknięcie nazwy rdzenia zaznacza cały rdzeń.
- Panel główny ma nowy układ wokół wybranej gry: baner ze Steama, profil CPU i to, co wstrzyma
  uruchomienie, szybki przełącznik gier, ostatni benchmark z wykresem czasu klatki, obciążenie CPU i
  ostatnia aktywność. Podczas sesji pokazuje, ile procesów wstrzymuje każda reguła.
- Wykresy czasu klatki mają skalę w milisekundach, a porównanie rysuje oba pomiary na jednym
  wykresie.
- Biblioteka, Procesy i Profile korzystają z jednej mapy rdzeni CPU. W Procesach lista i panel
  szczegółów są obok siebie od szerokości 1100 px.
- Monitor sprzętu pokazuje każdy procesor i kartę graficzną z nazwy, z obciążeniem, zegarem, mocą i
  temperaturami, a temperatury rdzeni numeruje według rdzeni.
- Kreator, stany paska sesji i wszystkie potwierdzenia mają nowy układ. Usunięcie wszystkich danych
  wymaga wpisania `RESET` w osobnym oknie.
- Nieudane uruchomienie, niedostępny lub przerwany benchmark, kilka kopii gry, sprzeczne profile,
  niepełne przywrócenie i uszkodzona lista sparowanych urządzeń są pokazywane jako komunikaty z
  następnym krokiem.
- Dziennik ma panel szczegółów. Ustawienia pozwalają wybrać poziom logów i serwery DNS do porównania,
  pokazują sparowane urządzenia z uprawnieniami i mają przycisk „O programie”.
- Zakładka grafiki CS2 przełącza konta Steam; edytor autoexec numeruje wiersze, oznacza niezapisane
  zmiany i ma skalę radaru.
- Wysoki kontrast ma własny projekt: cyjanowy akcent, wypełnioną wybraną pozycję menu i obramowane
  panele.
- Narożniki logo FrameHub i ikony aplikacji są pomarańczowe, zgodnie z nowym wyglądem.

### Usunięto

- Nieużywany kod, zasoby i teksty, deweloperskie narzędzie benchmarkowe, niewykorzystana koncepcja GameData i prototyp edycji Supporter.

## [1.1.1] — 2026-11-22

Opis wydania (PL/EN): [FrameHub v1.1.1](docs/RELEASE_NOTES_1.1.1.md). Instalator: `FrameHub-Setup-1.1.1.exe` w sekcji **Assets** na [GitHub Releases](https://github.com/9Erza/FrameHub/releases); aktualizacja zachowuje wszystkie dane użytkownika.

### Naprawiono

- „Stan systemu” na Panelu głównym nie ucina nazw w oknie 1280 px.
- Status monitora profili w pasku bocznym odświeża się po zmianie profili.
- Lista najbardziej obciążających procesów pomija sam FrameHub.
- Numer wersji odczytywany z FrameHub.Core (version.txt).

## [1.1.0] — 2026-11-22

Opis wydania (PL/EN): [FrameHub v1.1.0](docs/RELEASE_NOTES_1.1.0.md). Instalator: `FrameHub-Setup-1.1.0.exe` w sekcji **Assets** na [GitHub Releases](https://github.com/9Erza/FrameHub/releases). Aktualizacja zachowuje tożsamość instalatora (`AppId A073F5F3-E7D0-45C7-A233-8A98B033385B`) i folder instalacji oraz ustawienia, bibliotekę, profile, historię benchmarków i sparowane urządzenia.

### Dodano

- Wykrywanie gier z GOG i Ubisoft Connect (tylko odczyt rejestru); gry Ubisoft startują przez `uplay://launch/<id>/0`, gry Epic przez protokół Epic Games Launchera.
- Link do erza.studio w stopce paska bocznego i w oknie O programie.

### Naprawiono

- Autostart z uprawnieniami administratora miał priorytet „poniżej normalnego”, dziedziczony przez FrameHub i uruchamiane gry; nowe zadania mają normalny priorytet, stare są oznaczane do naprawy.
- CPU Sets nie są już zawężane przez starą maskę koligacji; profile są nakładane ponownie, gdy gra zresetuje ustawienia CPU.
- Gry Unreal Engine rozpoznawane po procesie `-Shipping`; skan naprawia nieaktualne ścieżki; Steam bez podwójnego skanu; Epic bez silników, pluginów, DLC i niedokończonych instalacji.
- Skanowanie biblioteki w tle bez zawieszania okna; sprzeczne i powtarzające się statusy w interfejsie.

### Zmieniono

- Ścieżki procesów odczytywane przez `QueryFullProcessImageName` (nigdy dla procesów Riot).
- Nazwy w pasku bocznym takie same jak nagłówki stron; ustawienia CPU gry w Bibliotece.
- Natywna ramka okna w Windows 11; szybsze przełączanie stron.
- `version.txt` ma `1.1.0`.

## [1.0.1] — 2026-11-02

Zbiorcze wydanie na bazie opublikowanego instalatora 1.0.0: `FrameHub-Setup-1.0.1.exe` w sekcji **Assets** na [GitHub Releases](https://github.com/9Erza/FrameHub/releases). Aktualizacja zachowuje historyczną tożsamość instalatora (`AppId A073F5F3-E7D0-45C7-A233-8A98B033385B`), wykorzystuje poprzedni katalog instalacji, zachowuje ustawienia/profile/bibliotekę/historię benchmarków/sparowane urządzenia, nie uruchamia ponownie kreatora w istniejących instalacjach i nigdy nie wymusza PresentMon po jego odznaczeniu.

### Nowości

- Sześciokrokowy kreator pierwszego uruchomienia (powitanie/język, monitor sprzętu, Companion, Live FPS, start z Windows, podsumowanie) dla świeżych instalacji i przerwanego onboardingu; aktualizacje oznaczane po cichu z zachowaniem ustawień. Zapis wyłącznie szkicu (przy Zakończ/Pomiń), lekkie domyślnie WYŁĄCZONE moduły, zawsze włączone sterowanie procesami/CPU i monitor profili, ponowne otwarcie z Ustawień.
- Jawny Live FPS (`LiveTelemetryEnabled`, domyślnie WYŁ.) — natywna pętla PresentMon 250 ms działa tylko przy włączonym Companion i Live FPS; jednorazowe benchmarki niezależne; wyłączenie Companion wyłącza Live FPS.
- Sekcja danych aplikacji i resetu (siódma kategoria): przywracanie domyślnych z zachowaniem biblioteki/profili/historii/parowań; pełne czyszczenie po wpisaniu `RESET` tylko danych FrameHub, blokowane podczas benchmarku/sesji/odzyskiwania, pozostały wpis autostartu ostrzega bez psucia czyszczenia, restart do kreatora.
- Opcjonalny krok instalacji PresentMon (domyślnie zaznaczony): odznaczenie nic nie instaluje/naprawia i nie uruchamia `msiexec` dla PresentMon; zweryfikowana usługa/API v2.5.1 wykorzystywana ponownie, inaczej cichy MSI (`/qn /norestart`); nowsze/niezweryfikowane instalacje nigdy nie obniżane; PresentMon nie usuwany z FrameHub.
- Uczciwe powiadomienia o aktualizacji: tylko gdy pasujący tag wydania GitHub jest opublikowany (nie szkic, nie prerelease) i zawiera oczekiwany asset `FrameHub-Setup-X.Y.Z.exe`; niejednoznaczna weryfikacja zgłasza uczciwy błąd; brak pobierania i uruchamiania.

### Poprawki

- Obsługa klawiatury kreatora (fokus na widocznej akcji Dalej/Zakończ, Enter na podsumowaniu, podsumowanie zgodne z wyborami, Esc/Pomiń z lekką konfiguracją).
- Zarządzanie oknami W1 (FH-100-001/002/003/005/007/015/016): clamp `WM_GETMINMAXINFO` do obszaru roboczego, ciemne menu skanowania biblioteki, ograniczone wirtualizowane listy gier, przewodnik sesji, zachowanie filtrów.
- Dopracowanie interfejsu i lokalizacji W2.
- Podział statusu pełnego czyszczenia: pozostałość autostartu ostrzega bez psucia usuwania i bez blokowania restartu do kreatora.
- Przecieki view-modeli i nieograniczone cache (współdzielony LRU ikon 96 wpisów, cache blob-URL Companion 200 wpisów ze zwalnianiem, odpinanie lifecycle przy usuwaniu).
- Uzgadnianie rejestracji autostartu (Rejestr / zadanie z podwyższeniem / konflikt / uszkodzony względem stanu rzeczywistego, informacja o anulowaniu UAC).

### Zmiany

- `version.txt` ma teraz `1.0.1`; każda widoczna powierzchnia raportuje 1.0.1 z tego jednego źródła (WPF, Companion, nazwa instalatora, About, status API, metadane benchmarków).
- Silnik benchmarków (przechwytywanie/analiza) bez zmian (wirtualizacja i cache ikon tylko w prezentacji).
- Manifest Windows deklaruje 1.0.1.0; statyczne znaczniki wersji Companion i cache-busting assetów deklarują 1.0.1.

Historia wcześniejszych wydań pozostaje poniżej bez zmian.

## [1.0.0] — 2026-10-28

Wydanie dla Windows 10/11 x64: `FrameHub-Setup-1.0.0.exe` będzie dostępne w sekcji **Assets** na [GitHub Releases](https://github.com/9Erza/FrameHub/releases) po jego opublikowaniu.

### Nowe możliwości i poprawki funkcjonalne (październik 2026)

- **Diagnostyka DNS tylko do odczytu:** karty sieciowe, aktualne resolvery DHCP/ręczne, podgląd poleceń oraz porównanie opóźnień IPv4/IPv6/DoH. Bez zmiany DNS w Windows.
- **Eksport porównań benchmarków do CSV i Markdown** z metadanymi środowiska; czytelniejsze komunikaty niedostępności silnika i błędów zapisu.
- **Procesy i CPU:** wyszukiwanie, sortowanie, widoczne reguły oraz ponowna weryfikacja tożsamości przed zastosowaniem zmian. **Profile:** walidacja, ostrzeżenia o konfliktach, włączanie/wyłączanie i poprawiony zapis stanu.
- **Optymalizacja sesji:** bezpieczniejsze wznawianie procesów, synchronizacja zdarzeń i poprawki błędów przy równoległym odświeżaniu oraz anulowaniu operacji.
- **Restart i zamykanie:** uruchomienie nowej instancji w kontrolowany sposób, limity czasu, komunikaty o odmowie/uprawnieniach i ciągłość logowania.
- **Monitor sprzętu:** opcjonalne czujniki dysków, czytelne stany WŁ./WYŁ./NIEDOSTĘPNY i diagnostyczny (niemodyfikujący) podgląd timera Windows.
- **Dziennik:** filtrowanie po ważności, wyszukiwanie, limit widocznych wpisów i potwierdzenie czyszczenia.
- **Biblioteka i Companion:** lepsze informacje o skanowaniu i brakujących plikach, dopracowane parowanie, telemetria i obsługa uprawnień.

### Przebudowany interfejs

- Desktop: odświeżone ekrany Panelu głównego, Gry i optymalizacji, Sesji, Benchmarków, Procesów, Profili, Monitora, Dziennika i Ustawień.
- Companion: wygodniejszy układ desktopowy i mobilny, dostępność klawiaturą oraz spójna lokalizacja PL/EN.
- Nowy styl Frame Core, jednolita wersja 1.0.0 w aplikacji i instalatorze.

### Funkcje zachowane z wcześniejszych wydań

Biblioteka Steam/Epic, Quick Start, profile CPU, CPU Sets/Affinity, automatyczna i ręczna Optymalizacja sesji, lokalne benchmarki Intel PresentMon, historia i porównania, Companion w LAN oraz bezpieczna obsługa konfiguracji CS2. **Nie przedstawiamy tych funkcji jako wszystkich nowo dodanych w 1.0.0.**

### Usprawnienia i poprawki

- Bardziej czytelne komunikaty o błędach, stanie modułów oraz braku wyników.
- Poprawione komunikaty parowania Companion w obu językach, synchronizacja treści po zmianie języka i prezentacja jednostek RAM/VRAM na telefonach.
- Lepsze zachowanie na małych ekranach, obsługa klawiatury i wsparcie reduced-motion.
- Poprawne informacje wersji w pliku EXE i metadanych benchmarków.
- Korekty lokalizacji PL/EN po zmianie języka interfejsu.

### Instalacja i aktualizacja

- Jeden instalator Windows x64 obejmuje wymagany Intel PresentMon Shared Service/API 2.5.1.
- **Identyfikator `AppId` został zachowany**: instalator aktualizuje istniejącą instalację z tej samej rodziny Inno Setup, bez potrzeby ręcznego odinstalowania starej wersji.
- Ustawienia, profile i biblioteka pozostają w `%APPDATA%\FrameHub`, a benchmarki w `%LOCALAPPDATA%\FrameHub\Benchmarks`. Przed większą aktualizacją warto zrobić kopię ustawień.
- Program sprawdza aktualizacje i kieruje na GitHub; nie pobiera ani nie uruchamia instalatora automatycznie.
- Pliki „Source code ZIP/TAR” dodawane automatycznie przez GitHub nie są instalatorem Windows.

### Ograniczenia

- FrameHub nie omija zabezpieczeń anti-cheat i nie gwarantuje zgodności z każdą grą.
- Dane benchmarków są lokalne; program nie wymaga chmury ani konta.
- Intel PresentMon może pozostać zainstalowany jako współdzielona zależność po usunięciu FrameHub.

Starsze wpisy historii (0.7.1, 0.7.0, 0.6.0 i 0.5.0) są zachowane w [oryginalnym angielskim changelogu](CHANGELOG.md).
