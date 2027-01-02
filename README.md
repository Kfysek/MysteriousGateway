# Mysterious Gateway 0.7.0 • Public Beta

Nieoficjalny launcher Mysterious World. Autor KFY. Współpraca programistyczna ChatGPT (OpenAI).
Ultima Online is a trademark of Electronic Arts Inc. Copyright © Electronic Arts Inc. All rights reserved.

## Zmiany w 0.7.0

- **Nadzór wielu sesji** obsługuje do pięciu kont ClassicUO z Razor Enhanced. Każda sesja ma własne ustawienia ClassicUO, nazwę postaci, pasek postępu i przycisk anulowania.
- Po rozłączeniu lub zamknięciu klienta masz 10 sekund na anulowanie wznowienia. Gdy połączenie straci kilka postaci, MG poczeka na dwa potwierdzenia dostępności MW i uruchomi klientów kolejno.
- MG łączy się ze stroną MW przez IPv4 i dostosowuje częstotliwość sprawdzania statusu do aktywności launchera.

**Pierwsze uruchomienie** — wybierz „Nadzór wielu sesji”, uruchom sesję i zaloguj się na osobne konto z włączonym Save Account w ClassicUO. Poczekaj na „Nadzór aktywny”. Powtórz dla kolejnych kont. MG nie zapisuje haseł.

ClassicUO może wybrać pierwszą postać, jeśli nie znajdzie ostatniej. Po wznowieniu MG wyłącza Auto Login przy zamknięciu klienta. Klienci mogą współdzielić profil Razor Enhanced. Wymuszone zamknięcie zawieszonej gry może spowodować utratę niezapisanych ustawień.

## Zmiany w 0.6.0

**Graj z nadzorem** to opcjonalny tryb dla jednego klienta. Przed startem zamknij pozostałe klienty i włącz Save Account w ClassicUO. Gra użyje zapisanego konta i ostatniej postaci. Jeśli jej nie znajdzie, może wybrać pierwszą. Podczas nadzoru Auto Login jest włączone. Po zamknięciu klienta MG wyłącza Auto Login, nawet jeśli wcześniej zamkniesz okno MG. Dotyczy to również osób, które miały tę opcję włączoną przed uruchomieniem gry.

Po 5 sekundach stabilnego połączenia MG rozpoczyna nadzór. Po zamknięciu gry, utracie połączenia lub wylogowaniu masz 10 sekund na kliknięcie **Anuluj nadzór**. Na czas odliczania okno MG pojawia się na wierzchu. Oba paski pokazują pozostały czas. Anulowanie pozostawia otwartą grę. Jeśli chcesz zakończyć grę bez wznowienia, wyłącz nadzór przed wylogowaniem.

Jeśli gra przez 10 sekund nie odpowiada, MG rozpoczyna 10-sekundowe odliczanie. Powrót sprawności przy aktywnym połączeniu przerywa odliczanie. Jeśli Windows nadal potwierdza zawieszenie, MG może wymusić zamknięcie klienta. Grozi to utratą niezapisanych ustawień. Samo okno dialogowe nie wystarcza do wymuszenia zamknięcia.

MG czeka na potwierdzenie dostępności MW przed wznowieniem i ogranicza liczbę wznowień do trzech w ciągu 10 minut. Brak stabilnego połączenia przez dwie minuty od startu klienta zatrzymuje nadzór.

W Narzędziach można też osobno zainstalować oficjalny launcher ClassicUO.

## Zmiany w 0.5.3

Poprawiono instalowanie patcha MW w katalogach ze znakiem ukośnika na końcu ścieżki. MG sprawdza plik RazorEnhanced.exe i jego wewnętrzną nazwę w bezpośrednich podfolderach ClassicUO\Data\Plugins. Folder może nazywać się np. RE lub Razor. MG wybiera poprawną instalację w RazorEnhanced, a w dalszej kolejności najwyższą wersję z metadanych programu. Pomija foldery oznaczone jako kopie zapasowe. Aktualizacja zachowuje nazwę folderu.

## Zmiany w 0.5.2

MG zaczyna od sprawdzenia statusu MW. Po błędzie sieci lub przekroczeniu czasu oczekiwania ponawia próbę raz po 750 ms. Sprawdzanie aktualizacji w tle czeka na zakończenie odczytu. Kliknięcie ikony obok zegara przywraca okno i prosi Windows o przeniesienie go na pierwszy plan.

Przy instalacji online MG odczytuje wersję RE z manifestu UltimaTools. Dla 1.0.0.17 korzysta z zapisanej sumy SHA-256. Dla nowszych paczek sprawdza sumę publikowaną przez GitHub dla pliku wydania. Brak sumy lub niezgodność wstrzymuje instalację i aktualizację. Przy braku połączenia z manifestem można wykorzystać lokalny ZIP 1.0.0.17, o ile instalacja nie wymaga ponownego pobrania.

## Dla gracza

- **Graj**. Po uruchomieniu ClassicUO launcher pozostaje obok zegara i monitoruje serwer. Aby otworzyć kolejnego klienta, kliknij prawym przyciskiem ikonę MG i wybierz **Graj** lub przywróć okno i kliknij **Graj**. Każdy start wymaga potwierdzenia statusu „Dostępny”. Przed aktualizacją lub reinstalacją zamknij wszystkie klienty i Razor Enhanced.

MG instaluje i aktualizuje Mysterious World, ClassicUO i opcjonalnie Razor Enhanced. Przed pierwszym testem zachowaj własną kopię profili i skryptów. Wersja beta nie ma podpisu cyfrowego. Pliki gry są pobierane osobno.

- **Aktualizacje**. Po rozpoznaniu instalacji MG w tle sprawdza MW, ClassicUO oraz zainstalowany RE. Licznik przy przycisku oznacza dostępne aktualizacje lub naprawy. Szczegóły zobaczysz po najechaniu kursorem. Instalację uruchamiasz samodzielnie.
- **Minimalizacja**. Kliknij minus, aby ukryć MG obok zegara. Kolor kropki wskazuje status serwera. Lewy przycisk przywraca okno, prawy otwiera menu. Krzyżyk zamyka program.
- **Powrót serwera**. Gdy po niedostępności lub uruchamianiu serwer będzie dostępny, zminimalizowany MG poprosi Windows o jedno powiadomienie. Kliknięcie przywraca okno. Sam brak danych nie wywołuje alertu. Dźwięk możesz wyłączyć w Narzędziach. Widoczność alertów zależy od ustawień Windows.

## Uruchamianie

Windows x64 z .NET 10 Desktop Runtime. Wypakuj paczkę wydania i uruchom MysteriousGateway.exe. Wykrywa istniejącą instalację i tworzy nową w oddzielnym katalogu. Domyślna ścieżka to %LocalAppData%\Programs\Ultima Online - MW Shard. Wybierz folder z map1.mul, gdy gra znajduje się gdzie indziej. Wykrywanie obejmuje zapamiętany wybór, typowy katalog instalatora, rejestr oraz popularne lokalizacje na dyskach stałych. Wybór zapisywany w %LocalAppData%\MysteriousGateway\folder.txt.

Klient w ClassicUO\ClassicUO.exe. Opcjonalny asystent w ClassicUO\Data\Plugins\RazorEnhanced\RazorEnhanced.exe. Port 5001, mw-shard.pl, encryption 0, wersja protokołu 6.0.14.3. Reconnect wyłączany przy starcie. Klient może zapisać ustawienia. Nie przekazujemy haseł.

## Zasady działania

Odczyt tabeli Status i Graczy na https://mw-shard.pl/ w tle przed upływem ważności (30 s) oraz przy starcie gry. Kliknięcie Graj podczas odświeżania czeka na wynik trwającego odczytu. Tylko dokładny status Dostępny pozwala na start. Źródło może reagować z opóźnieniem. Kontrola dotyczy startu przez ten program, nie sesji już działającej.

Przy pierwszym rozpoznaniu instalacji, również po migracji z 0.2.5, MG sprawdza 373 pliki danych podstawowych i pliki wykrytych dodatków (stary klient, UOAM, EasyUO). Wersję 8.0.1, 8.0.8 lub 8.0.9 rozpoznaje według 11 plików objętych poprawką. Pozostałe różnice raportuje osobno. Potem korzysta z mg-manifest.json w katalogu gry. Po ręcznej zmianie plików wybierz Sprawdź pliki. Kontrola pomija obce pliki, ustawienia, niezależnie aktualizowane składniki CUO i RE oraz zbędne programy z instalatora. Lista różnic znajduje się w manifeście i dzienniku kontroli. Wersja nieznana nie blokuje gry. Bez prawa zapisu w katalogu gry kontrola może powtarzać się przy starcie.

MG odczytuje listę poprawek z mw-shard.pl oraz manifesty projektów ClassicUO i UltimaTools z GitHuba. Zamknij grę i RE przed aktualizacją. CUO pobiera tylko pliki różniące się od manifestu. RE zachowuje lokalne skrypty i profile.

MG pomija pliki zgodne z pobraną paczką. Przy nieznanej sumie zastępowanego pliku wyświetli listę zmian. Wybierz Pomiń, aby zrezygnować, lub Kopiuj i aktualizuj, aby zachować te modyfikacje w osobnym podfolderze MG-Backup. Przywracanie jest ręczne. Po skopiowaniu plików z powrotem użyj Sprawdź pliki. MG pobiera najnowszy patch z mw-shard.pl, zakładając kumulacyjność poprawek. Odczytuje pliki danych z paczki bez uruchamiania EXE. Dla 8.0.8 i 8.0.9 sprawdza także wbudowaną sumę całej paczki. Kolejne wydania wymagają zgodnego formatu Inno Setup 6.5.2. Ich sumy plików pochodzą z pobranej paczki i nie są niezależnym podpisem wydawcy. Jeśli wymiana plików nie powiedzie się, MG próbuje wycofać zmiany. Po sukcesie usuwa kopie robocze, zachowując MG-Backup.

## Kompilacja w folderze projektu

Potrzebne są Windows x64 i .NET 10 SDK. Użyj PowerShell. Wynik znajdziesz w folderze Lite.

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -o Lite
```

Test wymaga paczek MW 8.0.8, MW 8.0.9 i RE 1.0.0.15 w Downloads oraz lokalnego MG-OfflineCache. Test lokalny dla istniejącej instalacji MW 8.0.9, bez połączenia z grą, tworzy test.png i result.log w katalogu roboczym. Testowe okno zamyka się automatycznie.

```powershell
dotnet run -c Debug -p:DefineConstants=SELFTEST
```


## Czysta instalacja

Bez wykrytej gry wybierz Instaluj i wskaż folder nadrzędny. MG utworzy katalog Mysterious World. MW i ClassicUO są wymagane. RE jest opcjonalny. AutoMap wymaga starego klienta.

Po wykryciu gry przycisk Instaluj oferuje Doinstaluj oraz Reinstaluj w bieżącym katalogu. Opcja „Instaluj w innym folderze” tworzy oddzielną instalację bez kopiowania profili. MG przełącza się na nią po udanej instalacji. Doinstalowanie zachowuje istniejące pliki. RE można dodać z samej paczki RE. Przy rozpakowaniu MW 8.0.1 MG zachowuje około 4 MB plików starego klienta, UOAM i EasyUO w %LOCALAPPDATA%\MysteriousGateway\Components\8.0.1. Doinstaluj sprawdza ich sumy SHA-256. Przy braku zgodnych kopii potrzebna jest paczka podstawowa. Odznaczenie starego klienta odznacza też UOAM. Reinstalacja zostawia pominięte dodatki, profile, ustawienia CUO i skrypty RE. Dodatkową kopię danych lokalnych w MG-Backup można wyłączyć. Zmienione zastępowane pliki trafiają do podfolderu Poprzednie. Zewnętrzne profile pozostają w swoim dotychczasowym miejscu. Nie udostępniaj kopii profili i ustawień.

W Narzędziach możesz sprawdzić ścieżkę, zmienić folder gry, zweryfikować pliki i otworzyć logi.

Znane wersje paczek to MW 8.0.1 i 8.0.9, CUO 1.1.0.354 oraz RE 1.0.0.17. Odczyt działa dla konkretnych sum SHA-256 z Layout.json, CUO.json oraz RazorPackage.cs. Dla nowszych poprawek MW instalator odczytuje listę plików z paczki. Pliki można umieścić w podfolderze Paczki obok EXE (pliki CUO luzem według CUO.json). Domyślnie MG sprawdza też Downloads i katalog tymczasowy. Reinstalacja zawsze pobiera wybrane składniki ponownie. MG sprząta własne paczki tymczasowe, zachowuje pliki użytkownika w Pobranych. Testy wykonano na wersjach lokalnych. Trzeba zweryfikować adresy plików CUO na żywo. Brak pliku lub niezgodność sum zatrzyma proces. Nie wyłączaj kontroli sum.

Test offline w osobnym katalogu wymaga przygotowania ../MG-OfflineCache z plikami CUO i ZIP RE, paczek MW w Downloads oraz braku ../MG-Test/Mysterious World. Symbol kompilacji INSTALLTEST jest wyłącznie do kontrolowanego testu instalacji, nigdy do wydania programu.

## Diagnostyka
Każde uruchomienie zapisuje osobny dziennik w %LOCALAPPDATA%\MysteriousGateway\Logs, awaryjnie w %TEMP%\MysteriousGateway\Logs. Otwórz folder przyciskiem Logi. Pliki nie są wysyłane. Mogą zawierać ścieżki i nazwy plików. Nie rejestrujemy treści odpowiedzi, danych logowania do gry ani parametrów zapytań HTTP. Przed udostępnieniem sprawdź zawartość.
Nowa instalacja powstaje w podfolderze Mysterious World. Pliki CUO są pobierane z main/client/diff/. Test automatyczny symuluje odpowiedzi HTTP i nie potwierdza dostępności plików online.













## Odzyskiwanie danych

MG pozwala na jedną instancję w sesji Windows. Aktualizacje i reinstalacja zapisują dziennik przed podmianą plików w %LOCALAPPDATA%\MysteriousGateway\pending-v1.jsonl. Przy następnym starcie MG próbuje wycofać przerwaną wymianę. Pliki z przerwanej operacji mogą pozostać z końcówką .mg-interrupted-… lub w folderze roboczym. Nie usuwaj ich przed sprawdzeniem wyniku. Nie ma gwarancji odtworzenia danych po fizycznej awarii dysku. Zrób oddzielną kopię przed testami.
Brak danych przez 45 sekund przerywa odczyt paczki. Po zwolnieniu miejsca lub przywróceniu internetu ponów operację. Dzienniki MG starsze niż 30 dni są sprzątane przy starcie.

## Zgłoszenia

W zgłoszeniu podaj wersję Windows i MG, sposób odtworzenia usterki oraz komunikat błędu. Usuń prywatne ścieżki i nazwy z logów. Nie przesyłaj danych kont, profili, skryptów ani kopii zapasowych.

## Licencja

Kod Mysterious Gateway jest dostępny na licencji MIT (plik LICENSE). Projekt nie obejmuje praw do znaków towarowych, plików gry ani programów zewnętrznych. Pliki JSON i SHA-256 zawierają metadane potrzebne do rozpoznawania paczek.

## GitHub i testy bez plików gry

Numer programu ustawia element `Version` w MysteriousGateway.csproj. W PowerShell w katalogu repozytorium:

~~~powershell
dotnet run --project Checks -c Release
.\SendToGitHub.ps1 -Preview
.\SendToGitHub.ps1 -Message "Opis zmian"
~~~

Skrypt obsługuje gałąź main w Kfysek/MysteriousGateway. Wyświetla zmienione i nowe pliki kodu w katalogu głównym, projekt testów, README, .gitignore, skrypt i workflow Lite. Pozostałe pliki obsłuż w GitHub Desktop. Po wpisaniu TAK uruchamia testy i kompilację, tworzy commit i wykonuje push. Wymaga działającego logowania do GitHuba w Git. Jeśli push nie powiedzie się po utworzeniu commitu, użyj Push origin w GitHub Desktop.

Po pushu na main, przy pull requeście do main lub ręcznym uruchomieniu w Actions workflow Lite testuje kod i buduje wersję Windows x64. W zakończonym przebiegu w sekcji Artifacts dostępne jest archiwum z samym EXE. Publikacja w Releases pozostaje osobnym krokiem.