# Transit Games

A mobile app (.NET MAUI, Android + iOS) for real-world games played on public transport.
Five games are included: **Hide and Seek**, **Tag**, **Station by Station**, **Dibs** and **Region Rally**. Games are modules, so a new one can be added without touching
the existing ones. The UI is in Polish and English and can be switched at any time. The detailed documentation below is in Polish.

## Features
- Map with game area and stations (OpenStreetMap data via Overpass)
- **Hide and Seek**: one player hides near a station, the others buy information from a menu of 76 questions; the coins buy the hider dice that disrupt the search. Answers shade the map; the longest single hiding run wins
- **Expert mode** of Hide and Seek: the hider collects cards instead of coins, a wrong guess brings twice as many, and the menu has 53 other questions, including the weather (data by [Open-Meteo.com](https://open-meteo.com/), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)) and a thermometer
- **Tag**: one runner heads for a goal while chasers follow them live; coins pay for every minute of travel, cards bring challenges and disruptions, a kiosk sells extras
- **Station by Station**: two teams put chips on stations and can only ride through their own; 30 challenges at real places bring more chips. Both teams act at once, so every phone rebuilds the game from one time-ordered list of moves
- **Dibs**: the area is divided into regions (districts, counties, a grid or the countries of Europe). The first team to enter a region claims it, a challenge seals it for good, and until then the rivals can steal it. Borders of European countries come from [Natural Earth](https://www.naturalearthdata.com/) (public domain)
- **Region Rally**: two teams race across the area and may not leave a region before doing one of five shared challenges in it. Challenges bring cards: rides on fast trains, passes, and 13 disruptions for the rivals. The rivals only see how many cards a team holds; the server keeps the rest secret
- Photos and sounds as answers, sent through the game server without their location metadata
- The Android app updates itself from the GitHub releases (signed, one tap)
- Online mode: game server (ASP.NET Core + SignalR + SQLite) in Docker, with an offline message queue on the client
- GPS track recording with GPX / GeoJSON export
- Pluggable game modules (`GameModule` / `GameUiModule`)

## Stack
.NET 10, .NET MAUI, ASP.NET Core, SignalR, SQLite, NetTopologySuite, xUnit, Docker

## How to run
Requirements: .NET SDK 10 (see `global.json`), MAUI workloads (`dotnet workload install maui-android maui-ios`), Android SDK (API 36). Building for iOS needs macOS.

```bash
# libraries and tests (no MAUI needed)
dotnet test TransitGames.Libraries.slnf

# build and run the Android app
dotnet build src/TransitGames.App/TransitGames.App.csproj -f net10.0-android -t:Run

# online game server
cd deploy && docker compose up -d --build
```

---

## Dokumentacja (po polsku)


Aplikacja mobilna (.NET MAUI, Android + iOS) do terenowych gier komunikacyjnych. Jest w niej pięć: **Chowany (Hide and Seek)**, **Berek (Tag)**, **Stacja po stacji (Station by Station)**, **Zaklepane (Dibs)** i **Rajd przez regiony (Region Rally)**. Gry są modułami —
dodanie kolejnej nie wymaga zmian w istniejących grach.

## Struktura

```
TransitGames.sln
TransitGames.Libraries.slnf          # filtr: tylko biblioteki bez MAUI + testy (szybki build/CI na Linuksie)
src/
  TransitGames.Core/                 # kontrakty gier, rejestr, sesja, zdarzenia, timery, SQLite, sync
  TransitGames.Geo/                  # NTS, projekcja metryczna, GeoJSON, Overpass, stacje, granice OSM
  TransitGames.Tracking/             # zapis tras GPS (filtr, SQLite), eksport GPX/GeoJSON, odtwarzanie
  TransitGames.Sync/                 # klient trybu online: REST + SignalR, kolejka wiadomości offline
  TransitGames.Server/               # serwer gry online (ASP.NET Core + SignalR + SQLite, Docker)
  TransitGames.Games.HideAndSeek/    # logika gry (net10.0, bez MAUI)
  TransitGames.Games.Tag/            # logika gry (net10.0, bez MAUI)
  TransitGames.Games.StationControl/ # logika gry „Stacja po stacji” (net10.0, bez MAUI)
  TransitGames.Games.RegionClaim/    # logika gry „Zaklepane” (net10.0, bez MAUI)
  TransitGames.Games.RegionRally/    # logika gry „Rajd przez regiony” (net10.0, bez MAUI)
  TransitGames.UI/                   # wspólne UI (MAUI): IGameUiModule, motyw, kontrolki, usługi platformowe
  TransitGames.Games.HideAndSeek.Maui/  # strony i ViewModele gry
  TransitGames.Games.Tag.Maui/          # strony i ViewModele gry
  TransitGames.Games.StationControl.Maui/  # strony i ViewModele gry
  TransitGames.Games.RegionClaim.Maui/     # strony i ViewModele gry
  TransitGames.Games.RegionRally.Maui/     # strony i ViewModele gry
  TransitGames.App/                  # aplikacja: Shell, ekrany wspólne, DI
tests/                               # xUnit dla Core, Geo, Tracking, Sync (serwer w pamięci) i logiki gier
deploy/docker-compose.yml            # uruchomienie serwera w Dockerze
docs/                                # decyzje, postęp, jak dodać grę
tools/resx.py                        # dopisywanie kluczy do par resx pl/en
tools/HideAndSeekSim/                # symulacja balansu Chowanego (monety, kostki, tempo szukania)
```

## Wymagania

- .NET SDK 10.0.1xx+ (`global.json`), workloady: `dotnet workload install maui-android maui-ios`
- Android SDK (API 36) — emulator lub urządzenie
- iOS: build wymaga macOS (lokalnie lub w CI). Na Windows iOS jest domyślnie wyłączony;
  można go wymusić `-p:EnableIos=true` (wymaga sparowanego Maca).

## Uruchomienie

```bash
dotnet test TransitGames.Libraries.slnf
```

```bash
dotnet build src/TransitGames.App/TransitGames.App.csproj -f net10.0-android
```

```bash
dotnet build src/TransitGames.App/TransitGames.App.csproj -f net10.0-android -t:Run
```

## Uprawnienia

| Platforma | Uprawnienie | Po co |
|-----------|-------------|-------|
| Android | `ACCESS_FINE_LOCATION`, `ACCESS_COARSE_LOCATION` | pozycja w grze, pytania |
| Android | `ACCESS_BACKGROUND_LOCATION`, `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_LOCATION`, `POST_NOTIFICATIONS` | nagrywanie trasy przy wygaszonym ekranie (etap 3) |
| Android | `POST_NOTIFICATIONS`, `USE_EXACT_ALARM` (13+), `SCHEDULE_EXACT_ALARM` (12) | powiadomienia z gry o czasie (koniec ukrycia, przewagi, weta, przerwa nocna) |
| Android | `INTERNET`, `ACCESS_NETWORK_STATE` | kafelki OSM, Overpass, serwer gry |
| Android | `usesCleartextTraffic` | serwer gry przez VPN pod adresem http |
| iOS | `NSLocationWhenInUseUsageDescription`, `NSLocationAlwaysAndWhenInUseUsageDescription`, `UIBackgroundModes: location` | jw. |
| iOS | `NSAppTransportSecurity/NSAllowsArbitraryLoads` | serwer gry przez VPN pod adresem http |

## Berek (Tag) — zasady

Gra tylko online (każdy gracz ma własny telefon). Jeden gracz **ucieka** do swojego celu, pozostali **gonią**.
Host wybiera rodzaj gry, a potem może zmienić każdą wartość:

| | Miasto (domyślnie) | Wyprawa |
|---|---|---|
| Czas gry | 3 h | 72 h, z przerwą nocną 20:00–6:00 |
| Przewaga uciekiniera | 15 min | 45 min |
| Weto | 10 min | 30 min |
| Monety na start | 150 | 2000 |
| Nagrody z kart | 20% wartości z talii | 100% |
| Wsparcie: podwójna stawka / lornetka / tunel / czerwone światło | 50 / 200 / 300 / 400 | 250 / 1000 / 1500 / 2000 |
| Czas działania tunelu i czerwonego światła | 5 min | 10 min |

- **Przygotowanie:** host zakłada grę, pozostali dołączają kodem (wszyscy jako goniący). Każdy ma **własny cel** —
  wybiera go sam na mapie, ustawia host albo cele losują się ze stacji. Host wybiera **punkt startowy** i naciska
  Start; aplikacja losuje **kolejność uciekania**. Cele i strefy wygranej wszystkich graczy widać na mapie.
- **Tura:** uciekinier rusza od razu, goniący czekają **przewagę**. Goniący widzą uciekiniera **na żywo**.
- **Bilety:** uciekinier płaci monetami za każdą **minutę jazdy według rozkładu**, z góry: szybka kolej 25, pociąg 10,
  autobus / tramwaj / metro 5, prom 10, samolot 100, rower lub hulajnoga 1. Opóźnienie nic nie kosztuje,
  wcześniejsze wyjście nic nie zwraca, pieszo zawsze za darmo. Goniący jeżdżą za darmo; taksówką najwyżej
  30 minut na kurs (zasada honorowa).
- **Karty:** monety zarabia się tylko kartami, jedna naraz i nie w trakcie przejazdu. **Wyzwanie** płaci po
  wykonaniu, **zakłócenie** (w kodzie `curse`) płaci od razu po przyjęciu, ale nakłada utrudnienie. Każdą kartę można
  odrzucić — **weto** oznacza czas tylko pieszo i bez kart. Przekroczony limit czasu to też weto. Karta wykonana
  wypada z gry, odrzucona wraca do talii. Format talii: `src/TransitGames.Games.Tag/Cards/cards.json`.
- **Wsparcie w kiosku:** *podwójna stawka* (następna karta płaci 2×, jej weto trwa 2×), *lornetka* (telefony
  goniących raz podają swoją pozycję), *tunel* (pozycja uciekiniera nie jest wysyłana), *czerwone światło*
  (goniący stoją w miejscu i nie mogą łapać).
- **Złapanie:** goniący zgłasza „Złapałem!”, uciekinier potwierdza „Złapany” (host może wymusić złapanie, gdy telefon
  uciekiniera milczy). Ucieka **następna osoba w kolejności**, niezależnie od tego, kto złapał. Tura startuje z
  miejsca złapania, goniący znów czekają przewagę. Każdy zachowuje swoje monety, nikt nie dostaje bonusu.
- **Przerwa nocna** (gdy włączona): liczniki stają, pozycje nie są wysyłane, a rano wszyscy ruszają z tych samych
  miejsc. Przejazd musi skończyć się przed przerwą.
- **Koniec:** uciekinier, który dotrze do swojego celu (+ potwierdzenie), wygrywa od razu. Po upływie czasu wygrywa
  gracz, którego cel jest **najbliżej obecnego uciekiniera** (linia prosta; remis możliwy). Koniec przypadający
  w nocy przesuwa się na poprzedni wieczór.
- **Wyniki:** zwycięzca, ranking odległości, historia tur, salda. Eksport trasy zawiera punkty zdarzeń i odcinki
  oznaczone rolą.
- Gry Berka zapisane według poprzednich zasad otwierają się w historii tylko do odczytu, ze swoim wynikiem.

## Gra online

Serwer działa w kontenerze Docker na prywatnym serwerze, telefony łączą się z nim przez VPN:

```bash
cd deploy && docker compose up -d --build
```

W aplikacji: Ustawienia → Gra online → adres serwera. Szczegóły: [docs/SERVER.md](docs/SERVER.md).

## Jak dodać nową grę

Skrót (szczegóły: [docs/ADDING_A_GAME.md](docs/ADDING_A_GAME.md)):

1. Projekt `TransitGames.Games.X` (net10.0): `XModule : GameModule<XSettings, XSession>`.
2. Projekt `TransitGames.Games.X.Maui` (MAUI lib): `XUiModule : GameUiModule<XModule>` + strony.
3. W `MauiProgram`: `services.AddGame<XUiModule>();`

## Lokalizacja

UI domyślnie po polsku (zasoby neutralne), angielski w plikach `*.en.resx`. Klasy zasobów są generowane
przy buildzie (`Directory.Build.targets`), bez plików Designer. Język zmienia się od razu na ekranie startowym lub w Ustawieniach.

## Dokumentacja

- [docs/USER_GUIDE.md](docs/USER_GUIDE.md) — instrukcja dla graczy
- [docs/PROGRESS.md](docs/PROGRESS.md) — stan prac po każdym etapie
- [docs/DECISIONS.md](docs/DECISIONS.md) — decyzje i uproszczenia
- [docs/ADDING_A_GAME.md](docs/ADDING_A_GAME.md) — dodawanie gier
- [docs/RELEASING.md](docs/RELEASING.md) — wydawanie wersji i automatyczne aktualizacje
- [docs/SERVER.md](docs/SERVER.md) — serwer gry online (Docker, VPN, protokół)
