# Instrukcja użytkownika FrameHub

[English](USER_GUIDE.md)

## Instalacja lub aktualizacja (v1.1.1)

Po opublikowaniu wydania pobierz `FrameHub-Setup-1.1.1.exe` z sekcji **Assets** wydania **v1.1.1** na [oficjalnej stronie GitHub Releases](https://github.com/9Erza/FrameHub/releases). Automatyczne archiwum ZIP ze źródłami nie jest instalatorem. Wymagany jest Windows 10/11 x64 oraz akceptacja uprawnień administratora.

Instalator oferuje **Intel PresentMon 2.5.1** jako domyślnie zaznaczony komponent opcjonalny. Po zaznaczeniu instalator wykorzystuje zweryfikowaną współdzieloną usługę/API v2.5.1 albo instaluje osadzony MSI po cichu (`/qn /norestart`); nowsza lub niezweryfikowana współdzielona instalacja nigdy nie jest automatycznie obniżana. Po odznaczeniu instalator nic nie instaluje, niczego nie naprawia i nie uruchamia `msiexec` dla PresentMon — istniejący PresentMon zostaje nietknięty i nadal może być używany. PresentMon jest współdzielonym składnikiem i może pozostać w systemie po usunięciu FrameHub. Bez PresentMon aplikacja działa normalnie, a podgląd FPS i benchmarki zgłaszają brak zależności z podaniem przyczyny.

Jeśli FrameHub był już zainstalowany przez Inno Setup (także 1.0.0), **zamknij program i uruchom nowy instalator bez odinstalowywania poprzedniego**. Historyczny identyfikator instalacji `AppId` jest zachowany, podobnie jak poprzednia lokalizacja. Ustawienia, profile i biblioteka znajdują się osobno w `%APPDATA%\FrameHub`, a historia benchmarków w `%LOCALAPPDATA%\FrameHub\Benchmarks`. Kreator pierwszego uruchomienia nie pojawia się ponownie w istniejących instalacjach. Przy aktualizacji z 1.0.0 krok PresentMon jest domyślnie zaznaczony (1.0.0 nie miało takiego wyboru); przy kolejnych aktualizacjach wybór jest wstępnie zaznaczany z poprzedniej instalacji. Przed większą aktualizacją warto wykonać kopię ustawień.

Program jedynie sprawdza dostępność nowej wersji i kieruje na GitHub — nie pobiera ani nie uruchamia instalatora automatycznie.

---

## Pierwsze uruchomienie (v1.1.1)

Przy świeżej instalacji (lub po pełnym wyczyszczeniu danych) FrameHub pokazuje trzykrokowy kreator: powitanie i język, funkcje opcjonalne (monitor sprzętu, Companion, Live FPS, start z Windows) i podsumowanie. Moduły opcjonalne są domyślnie WYŁĄCZONE (lekki ślad); bazowe sterowanie procesami/CPU, profile i monitor profili są zawsze włączone i nie ma ich tu do przełączenia. Kreator pracuje na szkicu zapisywanym dopiero przy Zakończ/Pomiń, więc jego zamknięcie nie uszkodzi ustawień; przerwane pierwsze uruchomienie wznawia kreatora przy kolejnym starcie.

Aktualizacje nigdy nie pokazują kreatora. Możesz go otworzyć w każdej chwili z **Ustawienia → Dane aplikacji i reset → Kreator pierwszego uruchomienia**. Obsługa klawiatury jest przewidywalna: fokus startuje na widocznej akcji, Enter aktywuje Zakończ na podsumowaniu, Esc aktywuje Pomiń. Wyłączenie Companion w kreatorze wyłącza też Live FPS, bo Live FPS wymaga Companion.

---

Po pierwszym uruchomieniu przeskanuj **Bibliotekę**. Dodaj folder lub plik EXE ręcznie, jeśli launcher nie wykrył gry. Zapis profilu utrwala regułę; **Optymalizuj/Zastosuj** próbuje zmienić pasujące, uruchomione procesy. Pasek sesji pod każdym widokiem pokazuje wybraną grę i ma jedną akcję: **Uruchom i optymalizuj**, a w trakcie sesji **Przywróć**.

W **Optymalizacji sesji** wybierasz procesy w tle do wstrzymania, sprawdzasz podgląd i uruchamiasz sesję ręcznie albo automatycznie. FrameHub zapisuje wstrzymane procesy i wznawia je bezpiecznie przy zakończeniu lub odzyskiwaniu — nie kończy ich działania. Zamknięcie lub ponowne uruchomienie FrameHub najpierw przywraca aktywną sesję; zminimalizowanie do zasobnika jej nie kończy. Jeśli przywracanie się nie powiedzie, FrameHub nie uruchamia się ponownie, przed zamknięciem pyta o zgodę i zachowuje dziennik odzyskiwania. Jeśli FrameHub został zamknięty nieprawidłowo, nie wie, czy proces jest nadal wstrzymany, i prosi o ręczne zamknięcie wskazanych procesów.

Moduł **Procesy i CPU** służy do bezpośredniego sterowania działającymi procesami (CPU Sets, Processor Affinity, priorytet). **Profile** zarządzają trwałymi ustawieniami stosowanymi automatycznie przez monitor profili.

CS2 należy zamknąć przed edycją konfiguracji; tworzone są kopie zapasowe. Monitor sprzętu jest opcjonalny i działa na żądanie (lease-controlled). Zakładka **Ustawienia** obejmuje zasobnik systemowy, język, logi, autostart, parowanie z serwerem Companion i opcjonalne uprawnienia administratora. Dane i logi: `%APPDATA%\FrameHub`.

Gdy istnieje jeden prawidłowy folder Steam userdata CS2, FrameHub wybiera go automatycznie. Przy kilku folderach wybierz numeryczne ID userdata w szczegółach CS2. Do tego czasu FrameHub blokuje odczyt edytowalnej konfiguracji i wszystkie zapisy CS2. Nowe kopie zapasowe są rozdzielane według wybranej ścieżki userdata. Przed przywróceniem kopii FrameHub zapisuje zastępowane pliki w `%APPDATA%\FrameHub\Backups\CS2\before-restore`, więc można je odzyskać ręcznie.

---

## Ekrany

- **Panel główny:** wybrana gra i to, co wstrzyma jej uruchomienie, przełącznik gier, stan profili i
  silnika benchmarków, ostatni benchmark, obciążenie CPU i ostatnia aktywność.
- **Biblioteka:** okładki albo tabela, filtry, ustawienia CPU gry i konfiguracja CS2.
- **Sesja:** konfiguracja → podgląd → start → przywrócenie; „Przywróć” jest zawsze dostępne.
- **Benchmarki:** ekran podaje konkretną przyczynę, gdy pomiar jest niemożliwy; historia i porównanie
  z eksportem CSV/Markdown.
- **Procesy / Profile:** jednorazowe zmiany i trwałe reguły; procesy Riot oraz objęte benchmarkiem są
  pomijane.
- **Monitor sprzętu:** wyłączony, włączony albo niedostępny; czujniki działają tylko po włączeniu i
  gdy są potrzebne.
- **Dziennik:** filtr ważności, wyszukiwanie i szczegóły wybranego wpisu.
- **Ustawienia → Companion i sieć:** także diagnostyka DNS tylko do odczytu — niczego nie zmienia.
- **Ustawienia → Dane aplikacji i reset:** przywrócenie ustawień domyślnych (biblioteka, profile,
  benchmarki i sparowane urządzenia zostają) albo pełne usunięcie danych po wpisaniu `RESET`.
  Usuwanie jest zablokowane podczas benchmarku, sesji lub przywracania.

Język (PL/EN) zmienisz w **Ustawieniach**. Pliki eksportu zawsze używają formatu niezależnego od
języka i czasu UTC.

---

## Serwer LAN Companion i Przydział CPU dla gry

1. W aplikacji desktopowej FrameHub przejdź do **Ustawienia > Companion i sieć** i upewnij się, że serwer jest włączony.
2. Otwórz okno parowania, aby wyświetlić adres w sieci lokalnej i kod QR.
3. Na smartfonie (połączonym z tą samą siecią Wi-Fi/LAN) zeskanuj kod QR lub wpisz adres URL w przeglądarce.
4. Przeprowadź jednorazowe parowanie, aby utworzyć bezpieczny token sesji.
5. W interfejsie mobilnym Companion:
   - **Telemetria**: Przeglądaj telemetrię CPU, GPU, RAM i czasu klatek strumieniowaną w czasie rzeczywistym przez WebSocket.
     Podgląd Live FPS to osobna zgoda (**Ustawienia > Companion i sieć > monitorowanie Live FPS**, domyślnie WYŁ.):
     ciągła pętla PresentMon działa tylko przy włączonym Companion **i** Live FPS. Wyłączenie Companion wyłącza
     też Live FPS. Jednorazowe benchmarki działają niezależnie od tego przełącznika.
   - **Biblioteka i uruchamianie gier**: Przeglądaj wykryte gry i uruchamiaj je zdalnie.
   - **Przydział CPU dla gry**: Przy aktywnej grze tymczasowo dostosuj przydział rdzeni procesora przy użyciu presetów topologii (Wszystkie rdzenie, Tylko fizyczne, Wyczyść) lub CPU Sets.
   - **Optymalizacja sesji**: Monitoruj i kontroluj stan wstrzymania aplikacji w tle.
   - **Benchmarki**: Śledź postęp testów lub uruchamiaj pomiary zdalnie.
6. Companion dostosowuje się do ekranu: w szerokim oknie przeglądarki na komputerze pokazuje boczną szynę nawigacji z wielokolumnowymi sekcjami; na telefonie działa jako mobilna powłoka aplikacji — dolna nawigacja pozostaje stała podczas przewijania treści, działa w mobilnym Safari/Chrome, a stronę można dodać do ekranu głównego z ikoną FrameHub. Działająca wersja produktu jest widoczna w **Ustawienia > Informacje** (oraz w stopce).

---

## Sprawdzanie aktualizacji

Po włączeniu **Ustawienia > Sprawdzaj aktualizacje przy starcie** FrameHub sprawdza dostępność nowej wersji raz na uruchomienie aplikacji — ale dopiero wtedy, gdy okno główne zostanie faktycznie pokazane. Nie przerywa cichego startu do zasobnika/zminimalizowanego, milczy, gdy wersja jest aktualna lub brakuje internetu, a przy nowej wersji wyświetla okno w stylu FrameHub z bezpośrednim odnośnikiem do strony wydania. Powiadomienie pojawia się tylko, gdy pasujące wydanie GitHub jest rzeczywiście opublikowane i zawiera oczekiwany asset `FrameHub-Setup-X.Y.Z.exe` — sam nowszy numer wersji bez gotowego wydania nigdy nie wywołuje dialogu. Przycisk **Ustawienia > Sprawdź teraz** wykonuje ręczne sprawdzenie w dowolnym momencie i używa tego samego okna; instalatory nie są pobierane ani uruchamiane automatycznie.

---

## Benchmarki

1. Dodaj lub przeskanuj grę w **Bibliotece gier**.
2. Uruchom grę.
3. Otwórz **Benchmarki** albo wybierz grę i użyj przycisku **Benchmark** w jej szczegółach.
4. Wybierz 30, 60, 120 sekund lub własny czas 10–600 sekund oraz opcjonalne odliczanie.
5. Rozpocznij test, wróć do gry i odtwórz zamierzoną scenę lub obciążenie.
6. Sprawdź średnie FPS, 1% Low, 0,1% Low, P95/P99 czasu klatki, metadane środowiska (system, CPU, GPU, RAM, ekran), ostrzeżenia jakości i wykres czasu klatek.
7. Powtórz pomiar przy tych samych ustawieniach gry, scenie i warunkach systemowych.
8. W zakładce **Porównanie** wybierz dwie ukończone sesje tej samej gry. Czasy klatek są na wspólnym
   wykresie; każda linia kończy się wraz ze swoim nagraniem.

Globalny skrót benchmarku jest domyślnie nieprzypisany i wyłączony. Skonfiguruj go w sekcji **Ustawienia > Skrót benchmarku**: wybierz **Zmień / nagraj skrót**, a następnie naciśnij obsługiwaną kombinację z modyfikatorem (albo F8–F12). Ten sam skrót rozpoczyna i zatrzymuje pomiar, gdy FrameHub ma fokus, jest zminimalizowany, działa w zasobniku albo gdy fokus ma gra. Start skrótem jest natychmiastowy; zwykły przycisk nadal używa ustawionego odliczania, którego skrót nie zmienia. FrameHub korzysta z interfejsu Windows `RegisterHotKey` i nie instaluje haka klawiatury.

Skrót używa wybranej, uruchomionej gry z biblioteki. Jeśli żadnej nie wybrano, FrameHub rozpocznie pomiar tylko wtedy, gdy działa dokładnie jedna gra dostępna do benchmarku. Przy kilku uruchomionych grach program zapisuje zdarzenie i prosi o wybranie celu w FrameHub zamiast zgadywać.

Średnie FPS opisuje przepustowość, natomiast 1%/0,1% Low i wysokie percentyle czasu klatki pomagają zauważyć okresowe przycięcia i problemy z płynnością. Same nie wskazują ich przyczyny. Pomiar zapisuje aktywny profil CPU, stan Optymalizacji sesji oraz metadane środowiska, ale nie zmienia procesów gry. **Historia** rozpoznaje lokalne sesje schema-v1 utworzone przez aplikację i narzędzie deweloperskie, pozwala otworzyć folder oraz trwale usunąć jedną zweryfikowaną sesję.

Dane pozostają w `%LOCALAPPDATA%\FrameHub\Benchmarks`; ustawienia i logi w `%APPDATA%\FrameHub`. Wyniki nie są wysyłane do chmury. Gdy silnik benchmarków jest niedostępny, widok Benchmarki nazywa konkretną przyczynę (nie wybrano/uruchomiono gry, brak serwisu PresentMon, brak uprawnień albo nieustawiony skrót) zamiast ogólnej podpowiedzi o reinstalacji. Instalator oferuje wymagany PresentMon jako domyślnie zaznaczony komponent opcjonalny — zostaw go zaznaczonego, chyba że zarządzasz PresentMon samodzielnie; naprawiaj lub instaluj ponownie tylko wtedy, gdy panel silnika zgłasza brak samego serwisu. Sam FrameHub nie wstrzykuje kodu do gier ani nie odczytuje pamięci gry; zgodność z konkretną grą lub anti-cheat może się różnić.
