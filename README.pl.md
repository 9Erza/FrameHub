<div align="center">

<img src="FrameHub.App/Assets/FrameHubLogo.png" alt="Logo FrameHub" width="220" />

# FrameHub

**Kontrola wydajności i optymalizacji gier w Windows — bez ukrytych tweaków i „magicznych” paczek FPS.**

Biblioteka gier, profile CPU, optymalizacja sesji i lokalne benchmarki czasu klatek,
serwer LAN Companion, konfiguracja CS2 oraz monitoring sprzętu w jednej aplikacji desktopowej.

[English](README.md) · [**Polski**](README.pl.md)

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)
[![CI](https://github.com/9Erza/FrameHub/actions/workflows/ci.yml/badge.svg)](https://github.com/9Erza/FrameHub/actions/workflows/ci.yml)
[![Licencja](https://img.shields.io/badge/licencja-MIT-2EA44F?style=flat-square)](LICENSE)
![Wydanie](https://img.shields.io/badge/wydanie-v1.2.0-FF5B36?style=flat-square)

</div>

<div align="center">

### [⬇ Pobierz FrameHub-Setup-1.2.0.exe](https://github.com/9Erza/FrameHub/releases/download/v1.2.0/FrameHub-Setup-1.2.0.exe)

[**Strona produktu**](https://erza.studio/framehub/) · [Informacje o wydaniu](https://github.com/9Erza/FrameHub/releases/tag/v1.2.0) · [Lista zmian](CHANGELOG.pl.md)

<a href="docs/screenshots/dashboard-pl.webp"><img src="docs/screenshots/dashboard-pl.webp" alt="Panel główny FrameHub z banerem Counter-Strike 2, ostatnim benchmarkiem i paskiem sesji" width="100%"></a>

</div>

---

## Nowości w 1.2.0

- **Zupełnie nowy interfejs** aplikacji w jednym spójnym stylu.
- **Okładki gier i nowy Panel główny** zbudowany wokół Twojej gry.
- **Nowa mapa rdzeni CPU** z rdzeniami i ich wątkami, wspólna dla całej aplikacji.
- **Globalny pasek sesji:** uruchom i optymalizuj albo przywróć z każdego ekranu.
- **Lepsze benchmarki:** historia i dwa pomiary na jednym wykresie.
- **Poprawki stabilności i bezpieczeństwa**, m.in. przywracanie sesji przed zamknięciem FrameHub.
- **Lżejszy kod i mniejsze zużycie zasobów**, np. strumieniowanie długich pomiarów na dysk.

## Zrzuty ekranu

<table>
<tr>
<td width="50%" valign="top"><a href="docs/screenshots/library-pl.webp"><img src="docs/screenshots/library-pl.webp" alt="Gry z okładkami, które Steam ma już na dysku, jako siatka lub tabela."></a><br><sub><b>Biblioteka</b> — Gry z okładkami, które Steam ma już na dysku, jako siatka lub tabela.</sub></td>
<td width="50%" valign="top"><a href="docs/screenshots/library-cpu-pl.webp"><img src="docs/screenshots/library-cpu-pl.webp" alt="Wybierz rdzenie i wątki, z których może korzystać gra."></a><br><sub><b>Mapa rdzeni CPU</b> — Wybierz rdzenie i wątki, z których może korzystać gra.</sub></td>
</tr>
<tr>
<td width="50%" valign="top"><a href="docs/screenshots/session-pl.webp"><img src="docs/screenshots/session-pl.webp" alt="Zobacz przed startem, co zostanie wstrzymane."></a><br><sub><b>Optymalizacja sesji</b> — Zobacz przed startem, co zostanie wstrzymane.</sub></td>
<td width="50%" valign="top"><a href="docs/screenshots/benchmarks-pl.webp"><img src="docs/screenshots/benchmarks-pl.webp" alt="Pomiar czasu klatek z FPS low, percentylami i wykresem."></a><br><sub><b>Benchmarki</b> — Pomiar czasu klatek z FPS low, percentylami i wykresem.</sub></td>
</tr>
</table>

Zrzuty pochodzą z wydanej aplikacji 1.2.0. Pełna galeria, także procesy, profile i monitor sprzętu, jest na [erza.studio/framehub](https://erza.studio/framehub/).

---

## Pobieranie, instalacja i aktualizacja

1. Wejdź na [oficjalną stronę GitHub Releases](https://github.com/9Erza/FrameHub/releases). Otwórz najnowsze wydanie (v1.2.0), rozwiń **Assets** i pobierz **`FrameHub-Setup-1.2.0.exe`**. Automatyczne archiwum ZIP z kodem źródłowym na GitHubie **nie jest instalatorem** Windows.
2. Uruchom instalator w **Windows 10/11 x64** i zaakceptuj wymagane uprawnienia administratora. Jeden plik instalacyjny zawiera Intel PresentMon 2.5.1 używany przez benchmarki.
3. **Aktualizacja starszej instalacji Inno Setup:** uruchom nowy instalator bez wcześniejszego odinstalowywania. FrameHub zachowuje identyfikator instalacji (`AppId`) używany od 0.4.0, odzyskany wcześniej z 0.3.1. Inno Setup wykorzystuje poprzedni katalog instalacji. Ustawienia i biblioteka znajdują się osobno w `%APPDATA%\FrameHub`, a benchmarki w `%LOCALAPPDATA%\FrameHub\Benchmarks`.

Przed aktualizacją zamknij FrameHub — instalator może poprosić o jego zamknięcie. Przy większej aktualizacji warto wcześniej zrobić kopię swoich ustawień. Instalator pobieraj z oficjalnego wydania; aplikacja nie pobiera ani nie uruchamia go automatycznie.

---

## Czym jest FrameHub?

**FrameHub** to otwartoźródłowe narzędzie dla Windows stworzone z myślą o świadomej, odwracalnej i kontrolowanej przez użytkownika optymalizacji gier.

Zamiast stosować ukryte zmiany systemowe lub gotowe „paczki FPS”, FrameHub daje bezpośrednią kontrolę nad:

- tym, co jest zmieniane,
- momentem zastosowania ustawień,
- procesami objętymi optymalizacją,
- oraz tym, co powinno zostać przywrócone po zakończeniu sesji.

Projekt skupia się obecnie na:

- **profilach CPU i procesów dla konkretnych gier,**
- **tymczasowym ograniczaniu aplikacji działających w tle podczas grania,**
- **przydziale CPU dla aktywnej gry (CPU Sets i Affinity),**
- **serwerze LAN Companion do podglądu i sterowania ze smartfona,**
- **lokalnych benchmarkach pojedynczych klatek, historii i porównywaniu wyników wraz z metadanymi środowiska,**
- **bezpiecznej konfiguracji Counter-Strike 2,**
- **opcjonalnym lokalnym monitoringu sprzętu i diagnostyce.**

---

## Moduły

| Moduł | Zastosowanie |
| --- | --- |
| **Gry i optymalizacja** | Skanowanie Steam, Epic i własnych folderów, ręczne dodawanie plików wykonywalnych, uruchamianie gier oraz konfiguracja ustawień optymalizacji CPU dla konkretnej gry. |
| **Optymalizacja sesji** | Tymczasowe wstrzymywanie wybranych aplikacji działających w tle podczas aktywnej sesji gry i bezpieczne przywracanie ich po zakończeniu. |
| **Przydział CPU dla gry** | Tymczasowe przypisywanie rdzeni CPU dla aktywnej gry (Affinity / CPU Sets) z profilami topologii (Wszystkie, Tylko fizyczne, Wyczyść). |
| **Serwer Companion** | Lokalny serwer WWW w sieci LAN umożliwiający strumieniowanie telemetrii sprzętowej, kontrolę benchmarków i uruchamianie gier ze smartfona. |
| **Benchmarki** | Wykrywanie uruchomionych gier z biblioteki, pomiar dokładnego procesu z metadanymi środowiska, wykres czasu klatek, lokalna historia i porównanie sesji. |
| **Procesy i CPU** | Podgląd uruchomionego procesu i natychmiastowe zastosowanie CPU Sets, Processor Affinity lub priorytetu procesu. |
| **Profile i reguły** | Zapisywanie ustawień procesów i automatyczne stosowanie ich przez monitor profili po uruchomieniu odpowiedniego pliku wykonywalnego. |
| **Monitor sprzętu** | Opcjonalna lokalna telemetria CPU, GPU i RAM z automatycznym cyklem życia czujników na żądanie. |
| **Logi i ustawienia** | Diagnostyka, język, zachowanie w zasobniku systemowym, parowanie urządzeń Companion oraz konfiguracja autostartu Windows. |

---

### Benchmarki

Pomiar czasu klatek korzysta z Intel PresentMon Shared Service/API. Przypięty MSI PresentMon 2.5.1
jest częścią instalatora FrameHub; to współdzielony składnik (licencja MIT), który może pozostać po
odinstalowaniu programu ([informacje o komponentach](docs/THIRD-PARTY-NOTICES.md)). Surowe dane
zostają na tym komputerze w `%LOCALAPPDATA%\FrameHub\Benchmarks`.

---

## Bezpieczeństwo i przejrzystość

FrameHub podchodzi do optymalizacji w sposób celowo ostrożny i bezpieczny.

FrameHub **nie**:

- wstrzykuje bibliotek DLL do gier,
- modyfikuje pamięci gry,
- instaluje sterowników jądra (kernel driver),
- omija systemów anti-cheat,
- stosuje po cichu nieudokumentowanych zmian w rejestrze,
- korzysta z gotowych „magicznych paczek FPS”,
- modyfikuje ani nie benchmarkuje procesów gier, klienta i Vanguard firmy Riot Games,
- zapisuje danych do niejednoznacznych kont Steam CS2.

Zmiany dotyczące CPU i procesów są jawne i kontrolowane przez użytkownika.

Optymalizacja sesji rejestruje wstrzymane procesy, aby bezpiecznie przywrócić je po zakończeniu grania.

Zmiany w konfiguracji CS2 opierają się na plikach tekstowych i są chronione kopiami zapasowymi oraz walidacją stanu gry.

Czujniki sprzętowe są inicjalizowane dopiero po jawnym włączeniu monitoringu lub podłączeniu klienta.

> [!WARNING]
> Żadne zewnętrzne narzędzie nie może zagwarantować pełnej zgodności z każdą grą, platformą anti-cheat lub konfiguracją sprzętową.
> Zawsze weryfikuj stosowane ustawienia i testuj zmiany na swoim komputerze.

---

## Rozwój, wsparcie i zgodność

### Przejrzystość procesu rozwoju

FrameHub to niezależny projekt hobbystyczny rozwijany i utrzymywany przez jednego autora w czasie wolnym. Ponieważ za projektem nie stoi firma ani dedykowany zespół programistów, dostępny czas na rozwój jest w naturalny sposób ograniczony.

Prace nad projektem opierają się na testach automatycznych, ukierunkowanym przeglądzie kodu i ostrożnych decyzjach technicznych. Nowoczesne narzędzia, w tym asystenci programistyczni AI, są wykorzystywane na każdym etapie prac do wspierania implementacji, testów, ukierunkowanego przeglądu kodu, dokumentacji i analizy technicznej. Kierunek architektoniczny, zakres funkcji, granice bezpieczeństwa i decyzje o wydaniach pozostają w pełni pod kontrolą autora.

### Wsparcie, gwarancja i zgodność z grami

- **Wsparcie i zgłoszenia**: Zgłoszenia błędów oraz uwag dotyczących bezpieczeństwa są mile widziane poprzez GitHub Issues oraz kontakt z autorem (zobacz [Politykę bezpieczeństwa](SECURITY.md)). Autor dokłada starań, aby analizować i rozwiązywać istotne problemy w miarę dostępnego czasu, jednak nie gwarantuje określonego czasu reakcji, terminów napraw (SLA) ani stałego cyklu wydań.
- **Licencja i brak gwarancji**: FrameHub jest udostępniany na warunkach [Licencji MIT](LICENSE) na zasadzie „tak jak jest” (AS IS), bez jakichkolwiek gwarancji. Szczegółowe warunki prawne znajdują się w pliku [LICENSE](LICENSE).
- **Filozofia bezpieczeństwa i nieinwazyjność**: FrameHub został zaprojektowany z myślą o maksymalnym poszanowaniu środowiska gier i platform anti-cheat. Projekt unika stosowania metod inwazyjnych, takich jak wstrzykiwanie bibliotek DLL, modyfikacja pamięci gier, sterowniki trybu jądra (kernel-mode drivers), podpinanie debuggera, omijanie zabezpieczeń czy nieudokumentowane hooki.
- **Research i ocena ryzyka**: Wszelkie funkcjonalności wchodzące w interakcję z grami, procesami systemowymi lub telemetrią są analizowane w oparciu o oficjalną dokumentację, źródła techniczne oraz manualny research, a także dodatkowo weryfikowane przy pomocy niezależnych narzędzi badawczych opartych na AI. W przypadku pojawienia się istotnych wątpliwości, niepotrzebnej inwazyjności lub niejasnego wpływu na systemy zabezpieczeń gier, zasadą projektu jest odrzucenie lub zaniechanie danej funkcji zamiast akceptowania niepotrzebnego ryzyka.
- **Reakcja na nowe ryzyka**: W przypadku pojawienia się wiarygodnych przesłanek, że jakakolwiek funkcja FrameHub może stwarzać nieakceptowalne ryzyko kompatybilności z systemami anti-cheat lub stabilności, priorytetem jest jej natychmiastowe ograniczenie, wyłączenie lub usunięcie do czasu bezpiecznego wyjaśnienia sprawy.
- **Brak formalnych certyfikacji**: FrameHub jest niezależnym projektem hobbystycznym i nie posiada formalnych partnerstw, aprobat ani certyfikatów od producentów gier czy dostawców systemów anti-cheat. Z uwagi na ciągłe zmiany w grach, aktualizacje systemu Windows, sterowników oraz niejawny charakter mechanizmów anti-cheat, żadne narzędzie zewnętrzne nie może zagwarantować 100% zgodności. Zaleca się świadome stosowanie ustawień i weryfikację ich działania na własnym sprzęcie.

---

## Szybki start

1. Otwórz **Gry i optymalizacja** (Bibliotekę gier).
2. Przeskanuj Steam, Epic lub własne foldery, albo dodaj grę ręcznie.
3. Wybierz grę i skonfiguruj profil CPU lub skorzystaj z akcji **Uruchom i optymalizuj** na pasku sesji.
4. Skonfiguruj **Optymalizację sesji**, jeśli chcesz wstrzymywać wybrane aplikacje w tle podczas grania.
5. Użyj modułu **Procesy i CPU**, gdy chcesz zmienić ustawienia aktualnie działającego procesu.
6. Sparuj telefon w zakładce **Ustawienia > Companion**, aby monitorować komputer w sieci LAN.
7. Włącz **Monitor sprzętu** tylko wtedy, gdy potrzebujesz lokalnej telemetrii.

Szczegółowe informacje znajdziesz w [Instrukcji użytkownika](docs/USER_GUIDE.pl.md).

---

## Budowanie ze źródeł

Wymagane: Windows 10/11, .NET 10 SDK, Git.

```powershell
dotnet build .\FrameHub.slnx
dotnet test .\FrameHub.slnx
dotnet run --project .\FrameHub.App\FrameHub.App.csproj
```

Instalator (wymaga Inno Setup 6): `installer\Build-Installer.ps1`. Szczegóły:
[dokumentacja deweloperska](docs/DEVELOPMENT.md).

---

## Dane aplikacji

FrameHub przechowuje dane w katalogu:

```text
%APPDATA%\FrameHub
```

Obejmuje to:

- ustawienia,
- dane biblioteki gier,
- zapisane profile,
- sparowane urządzenia Companion,
- logi aplikacji,
- stan przywracania Optymalizacji sesji,
- kopie zapasowe konfiguracji.

---

## Dokumentacja

- **[Instrukcja użytkownika](docs/USER_GUIDE.pl.md)**
  Szczegółowy opis obsługi programu.

- **[Instrukcja po angielsku](docs/USER_GUIDE.md)**
  User guide in English.

- **[Architektura](docs/ARCHITECTURE.md)**
  Opis architektury i granic usług.

- **[Roadmapa](docs/ROADMAP.md)**
  Planowane i zrealizowane funkcje.

- **[Lista zmian po polsku](CHANGELOG.pl.md)**
  Opis wydania 1.0.0 po polsku.

- **[Changelog (EN)](CHANGELOG.md)**
  Pełna historia wcześniejszych zmian.

- **[Współtworzenie](CONTRIBUTING.md)**
  Zasady rozwoju projektu.

- **[Zasady bezpieczeństwa](SECURITY.md)**
  Informacje o zgłaszaniu podatności.

---

## Autor i wsparcie

### Autor

[**9Erza na GitHubie**](https://github.com/9Erza)

### Strona internetowa

[**DobryPC.pl**](https://dobrypc.pl)

### Wsparcie projektu

[**☕ Postaw kawę (Buy Me a Coffee)**](https://buymeacoffee.com/9erza)

### Repozytorium

[**github.com/9Erza/FrameHub**](https://github.com/9Erza/FrameHub)

Jeśli FrameHub jest dla Ciebie przydatny, **gwiazdka na GitHubie** lub wsparcie projektu pomaga w jego dalszym rozwoju.

---

## Licencja

FrameHub jest udostępniany na warunkach [Licencji MIT](LICENSE).
