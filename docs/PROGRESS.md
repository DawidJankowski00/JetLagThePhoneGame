# Postęp prac

Plik służy jako podsumowanie do kontynuacji pracy (także w nowej sesji). Specyfikacja: kamienie milowe 1–7.

## ✅ Etap 1 — Szkielet (2026-09-29)

**Działa:**
- Solution (`TransitGames.sln`) + filtr `TransitGames.Libraries.slnf` (biblioteki + testy, bez MAUI).
- Core: `IGameModule`/`GameModule<TSettings,TSession>`, `GameRegistry`, `GameSessionBase<TSettings,TState>`
  (stan jako JSON, `Mutate` → autozapis), `GameSessionManager` (start/wznowienie/koniec, forward zdarzeń do logu),
  `GameEvent` + `IGameEventLog`, `RoundTimer`, `IClock`, `IGameSyncService` + `LocalGameSyncService`,
  `ILocationTracker` (interfejs), `Station` + `IStationRepository`, SQLite (`AppDatabase`, sesje, zdarzenia, stacje).
- Moduły gier (logika): `HideAndSeekModule` (role hider/seeker, ustawienia rozmiaru/promienia/czasu),
  `TagModule` (role runner/chaser, ustawienia rundy/pingów/promienia/celów). Sesje bez logiki gry.
- UI: `TransitGames.UI` (motyw zielony, jasny/ciemny, style `BigButton`/`Card`, kolory warstw mapy,
  `IGameUiModule` + `AddGame<T>()`, `ActiveSessionViewModel` + `SessionHeaderView`, dialogi/nawigacja, `AppPreferences`).
- App: Shell z zakładkami Gry / Historia / Trasy GPS / Ustawienia, kreator nowej gry (wybór roli),
  ekrany gier (placeholder z nagłówkiem, „Zakończ”, „Wyjdź”), historia sesji, ustawienia języka i motywu.
- Lokalizacja: resx pl (neutralny) + en, klasy generowane przy buildzie.
- CI: GitHub Actions (testy na Linuksie, Android na Windows, iOS na macOS).
- Zweryfikowano na emulatorze (Pixel 7, API 36): lista gier → rola → start → ekran gry; po `force-stop`
  aplikacja wraca do trwającej gry.
- Testy: 16/16 (Core 12, HideAndSeek 2, Tag 2).

**Po etapie 1 (ustalenie):** `LocationSharingPolicy` — Hide and Seek: ukrywający widzą szukających;
Tag: goniący widzą uciekających; nigdy odwrotnie. Etapy 4/5/7 muszą z tego korzystać przy pingach i mapach.
Testy: 24/24.

## ✅ Etap 2 — Mapa + obszar + stacje (2026-09-29)

**Działa:**
- `TransitGames.Geo`: `LocalProjection` (metry, ProjNet), `GameArea` (WGS84 + lokalna geometria, klucz,
  `Contains`, uproszczenie), `GeoJson` (odczyt Feature/FeatureCollection/geometrii, suma poligonów),
  `OverpassClient` (User-Agent, fallback serwerów, ponowienie), parsery stacji i granic,
  `StationDeduplicator` (nazwa + 150 m, numery peronów), `GeoJsonStationImporter`, `StationCatalog`
  (pobranie → filtr obszaru → deduplikacja → cache SQLite; offline z cache), `BoundaryService`.
- Core: `GameSettings.Stations` (kopia stacji w sesji), `IGameAreaRepository` (zapisane obszary).
- UI: `IMapLayerProvider`/`MapLayerProvider` (kafelki OSM z cache, warstwy poligonów/punktów/stacji),
  `GameMapView`, `IDeviceLocationService`, `ITextFilePicker`, style `ToolButton`/`HintBanner`.
- Kreator: rola → **obszar** (rysowanie / miasto z OSM przez dotknięcie mapy / GeoJSON / zapisane) →
  **stacje** (tryby, pobranie, włącz/wyłącz na mapie i liście, własne stacje, import GeoJSON) → start.
  Ekrany gier pokazują mapę z obszarem i stacjami.
- Uprawnienia: lokalizacja (Android + iOS `NSLocationWhenInUseUsageDescription`), internet.
- Zweryfikowano na emulatorze z prawdziwymi danymi: Śródmieście (granica OSM, 15,6 km²) → 50 stacji
  (91 elementów, 41 scalonych) → wyłączenie stacji tapnięciem → start gry Tag → po `force-stop` gra wraca
  z mapą, obszarem i 49 stacjami. Rysowanie poligonu („Mój obszar · 6,4 km²”).
- Porządek: usunięty zbędny `SQLitePCLRaw.bundle_green` (duplikat natywnego SQLite w APK).
- Testy: 86/86 (Core 19, Geo 61, HideAndSeek 3, Tag 3).

## ✅ Etap 3 — Nagrywanie GPS + eksport (2026-09-29)

**Działa:**
- `TransitGames.Tracking`:
  - `TrackPointFilter`: dokładność, interwał, minimalny dystans, 1 punkt/min przy postoju, nowy segment po
    przerwie w sygnale.
  - `SqliteTrackStore`: każdy punkt zapisywany od razu, statystyki trasy w tej samej transakcji.
  - `TrackRecorder`: jedna trasa na sesję; wznowienie dopisuje nowy segment.
  - `GpxWriter` (GPX 1.1 zgodny z oficjalnym XSD, waypointy ze zdarzeń gry) i `GeoJsonTrackWriter`
    (RFC 7946, czasy punktów).
  - `TrackExporter` i `TrackPlayback` (interpolacja pozycji, przerwy między segmentami).
- Android: `LocationTrackingService` (usługa pierwszoplanowa typu location z powiadomieniem) i
  `AndroidLocationTracker` (`LocationManager`, fused/GPS). Uprawnienia: `FOREGROUND_SERVICE(_LOCATION)`,
  `ACCESS_BACKGROUND_LOCATION` (tylko zadeklarowane), `POST_NOTIFICATIONS`.
- iOS: `IosLocationTracker` (`CLLocationManager` z aktualizacjami w tle) i `UIBackgroundModes: location`.
- UI:
  - `TrackingCoordinator`: start po wejściu na ekran gry, zamknięcie trasy po zakończeniu gry, ręczne
    nagrywanie.
  - Nagłówek gry: wskaźnik „● GPS” i własna pozycja na mapie.
  - `GameMapView`: właściwości `Track` i `Waypoints`.
  - Zakładka „Trasy GPS”: stan nagrywania, start i stop, lista tras, podgląd, udostępnianie GPX lub GeoJSON,
    usuwanie.
  - Podgląd trasy z suwakiem czasu i odtwarzaniem.
  - Ustawienia nagrywania: automatycznie w grze, oszczędzanie baterii, interwał, dystans, dokładność.
- Zweryfikowano na emulatorze (Pixel 7, API 36):
  - Gra wznowiona po starcie aplikacji włącza nagrywanie, a usługa działa na pierwszym planie z
    powiadomieniem.
  - Przy uśpionym ekranie zapisało się 12 wysłanych pozycji (731 m).
  - Podgląd i odtwarzanie działają.
  - Udostępnianie GPX otwiera systemowe okno Share; plik pobrany z urządzenia przechodzi walidację XSD bez
    błędów.
  - „Zakończ grę” zamyka trasę i zatrzymuje usługę.
  - Po restarcie aplikacji trasa jest kontynuowana w nowym segmencie.
- Testy: 111/111 (Core 19, Geo 61, Tracking 25, HideAndSeek 3, Tag 3).

## ✅ Etap 4 — Tryb online: serwer SignalR w Dockerze (2026-09-29)

Zmiana kolejności (decyzja właściciela): serwer działa w Dockerze na prywatnym serwerze, gra tylko przez VPN.
Tryb online powstał przed grami, żeby Hide and Seek i Tag od razu z niego korzystały. Nowa numeracja:
**5 Hide and Seek, 6 Tag, 7 dopracowanie**.

**Działa:**
- `TransitGames.Server` (ASP.NET Core + SignalR + SQLite):
  - lobby z 6-znakowym kodem (bez mylących znaków), dołączanie z wyborem roli, ustawienia gry dla dołączających;
  - tokeny urządzeń (SHA-256 na serwerze), tożsamość nadawcy z tokenu;
  - routing wiadomości wg roli, egzekwowanie `LocationSharingPolicy` dla pozycji;
  - numery sekwencyjne, `Sync` (nadrabianie), `LatestLocations`, obecność graczy;
  - sprzątanie starych gier, `/health`, `/api/info`.
- Docker: `src/TransitGames.Server/Dockerfile`, `deploy/docker-compose.yml` (wolumen na bazę, `BIND_ADDRESS`
  do nasłuchu tylko na VPN), opis w `docs/SERVER.md`. Obraz zbudowany i uruchomiony lokalnie; gra przetrwała
  restart kontenera.
- `TransitGames.Sync` (klient): `OnlineServerClient` (REST, kody błędów), `SignalRGameSyncService`
  (ponowne łączenie bez końca, nadrabianie w kolejności, trwała kolejka wysyłki, echo lokalne),
  `OnlineSessionStore`.
- Core: `GameSyncRouter` (gry używają `IGameSyncService`, który przełącza się offline/online),
  kontrakty protokołu, wspólne id sesji, `IGameModule.Serialize/DeserializeSettings`,
  `GetLocationShareInterval` (Tag: `RevealInterval`), `GameSessionManager.FinishAsync(id)` i `SessionFinished`.
- UI/App:
  - Ustawienia → „Gra online”: adres serwera, nazwa gracza, „Sprawdź połączenie”.
  - Kreator: przełącznik „Graj online” → kod gry po starcie.
  - Ekran startowy → „Dołącz do gry online”: kod → gra i gracze → wybór roli.
  - Nagłówek gry: stan połączenia i liczba graczy, kod (dotknięcie = udostępnij), kto widzi moją pozycję, jak
    często i kiedy ostatnio.
  - Mapa: pozycje innych graczy (drużyna / przeciwnicy) z wiekiem pozycji.
  - Koniec gry na jednym telefonie kończy ją na wszystkich.
- Zweryfikowano na emulatorze z serwerem w Dockerze i drugim „telefonem” (bot na bibliotece Sync):
  - Tag: emulator dołączył kodem (wpisanym małymi literami z myślnikiem) jako uciekający; goniący dostał jego
    pozycję; nagłówek: „Twoją pozycję widzą: Goniący · co 15 min · ostatnio 10:13”; kolejna pozycja nie została
    wysłana przed upływem interwału; „Zakończ grę” dotarło do goniącego.
  - Hide and Seek: emulator założył grę jako ukrywający; szukający wysyłał pozycję co 5 s → marker
    „Bartek · teraz” na mapie ukrywającego; szukający **nie dostał żadnej** pozycji ukrywającego; koniec gry
    ogłoszony przez szukającego zamknął grę i nagrywanie na emulatorze.
- Testy: 137/137 (Core 25, Geo 61, Tracking 25, Sync 19 — w tym serwer w pamięci: prywatność pozycji,
  podszywanie się pod rolę, nadrabianie po restarcie, kolejka offline; HideAndSeek 3, Tag 4).

## ✅ Etap 5 — Hide and Seek (2026-09-29)

**Działa:**
- Logika (`TransitGames.Games.HideAndSeek`, bez MAUI):
  - pytania `IQuestion` (`Apply` + `SuggestAnswer`): radar, termometr, dopasowanie (Woronoj; dzielnice przez
    zawieranie), mierzenie (suma kół), macki (koło ∩ Woronoj kandydatów), zdjęcie;
  - `EliminationEngine`: obszar = funkcja listy pytań, strefy ukrycia, „zostało X z Y stacji”;
  - `PlaceCatalog`: miejsca z OSM (10 kategorii + stacje gry + dzielnice) z pamięcią podręczną;
  - sesja: fazy (ukrywanie/szukanie/znalezieni), wynik z premiami, stacja ukrywających, termometr;
  - karty: talia JSON (premie, klątwy, weto, „dobierz dwie”), dobieranie N/zostaw K za odpowiedź;
  - wiadomości `hs.*` i `HideAndSeekMessageHandler` (idempotentny).
- Core: `GameSessionManager.MutateAsync`, `IGameMessageHandler` + `GameMessageDispatcher`,
  `GameSettings.StartedAt` (wspólny czas startu gry online).
- UI:
  - kreator: krok „Ustawienia gry” (rozmiar, czas na ukrycie, dostępne pytania z nagrodami, karty, online);
  - mapa: strefy możliwe, obszar wykluczony, stacje wykluczone na szaro, legenda, strefa ukrywających;
  - szukający: zadawanie pytań (GPS z korektą na mapie, pobieranie miejsc, termometr ze startem), historia
    z wpisywaniem/korektą odpowiedzi i usuwaniem, klątwy na ekranie, „znalezieni”;
  - ukrywający: odliczanie, wybór stacji (mapa/losowanie), pytania z podpowiedzią z GPS i wetem, wybór kart,
    zagrywanie kart, „dodaj otrzymane pytanie” offline.
- Zweryfikowano na emulatorze (online, drugi telefon = bot-ukrywający na bibliotece gry):
  - dołączenie kodem jako szukający; odliczanie i blokada pytań w czasie ukrywania;
  - radar 1 km → bot odpowiedział z podpowiedzi „Nie” → strefa środkowa wycięta;
  - dopasowanie „stacja” → „Nie, inne” → stacja Centrum wykluczona (7 z 8), bot zagrał premię +5 min;
  - mierzenie „muzeum” → muzea pobrane z OSM, koła 127 m wycięte ze stref;
  - „znalezieni” → koniec rundy na obu telefonach.
  - offline jako ukrywający: kreator z ustawieniami, wybór stacji z mapy, dodanie otrzymanego pytania, poprawna
    podpowiedź z GPS, odpowiedź → „zostaw 1 z 2 kart” → karta na ręce.
  - Znaleziony i poprawiony błąd: telefon dołączający liczył czas ukrycia od chwili dołączenia.
- Testy: 166/166 (Core 27, Geo 61, Tracking 25, Sync 19, HideAndSeek 29 — w tym test własności podpowiedzi
  na 60 losowych rundach, Tag 4).

## ✅ Etap 6 — Tag (2026-09-29)

**Działa:**
- Logika (`TransitGames.Games.Tag`, bez MAUI):
  - rundy z przewagą na start, czasem rundy i zamianą ról po każdej; drużyny 1/2 niezależne od ról;
  - cele: losowane ze stacji albo miejsc OSM (rozrzucone, nagrody 5/10/15), ręczne, meta z premią;
  - wyzwania w JSON (rozdawane celom lub jako cele z własnym miejscem);
  - wynik: przetrwane minuty + punkty z celów + premia za metę; tryb monet na przejazdy;
  - wiadomości `tag.capture`, `tag.round.end` (z `RoleChange`), `tag.spend` i idempotentny handler.
- Core/serwer: zamiana ról w trakcie gry (`RoleChange`, `RolesVersion` w sesji, bilecie i łączu), serwer z historią
  ról urządzeń, przenoszeniem połączeń między grupami i widocznością wg roli z chwili wysłania (protokół v2);
  `PlaceCatalog` przeniesiony do `TransitGames.Geo`; `GeoPoint.DistanceTo`.
- UI: ustawienia Tag w kreatorze (rundy, czasy, pingi, zasięgi, źródło i liczba celów, wyzwania, nagrody), edytor
  celów i mety na mapie, ekran gry (cele i ich zasięg, pingi, faza i odliczanie, „Złapany”, następna runda, monety,
  ręczne pingi offline), lista celów z wyzwaniami i zdobywaniem, tabela wyników, geofencing w tle.
- Zweryfikowano na emulatorze (online, drugi telefon = bot-uciekający, serwer w Dockerze):
  - kreator: 6 celów wylosowanych ze stacji z wyzwaniami, meta ustawiona w edytorze;
  - goniący widzi pingi bota i zdobyty przez niego cel („Politechnika” na zielono, 1/6); przewaga blokuje „Złapany”;
  - po przewadze goniący naciska „Złapany” → komunikat o końcu rundy i zamianie ról, emulator staje się
    uciekającym i udostępnia pozycję; bot (teraz goniący) dostaje koniec rundy, zmienia rolę, przestaje wysyłać
    pozycję i odbiera pozycję nowego uciekającego; tabela wyników 23 pkt (11 min + 12 pkt za cel) : 0;
  - „Zakończ” kończy grę także u bota;
  - offline jako uciekający (1 runda, bez przewagi, bez wyzwań): przypomnienie o pingu, przesunięcie GPS na
    stację-cel → cel zdobyty automatycznie (geofencing), „Złapali nas” → koniec gry i zwycięzca;
  - znalezione i poprawione: przystanki zasłaniały cele (usunięte z mapy Tag), emoji w etykietach mapy,
    podwójny komunikat o końcu rundy.
- Testy: 188/188 (Core 29, Geo 62, Tracking 25, Sync 25 — w tym 6 testów zamiany ról na serwerze, HideAndSeek 28,
  Tag 19); cała solucja buduje się bez ostrzeżeń.

## ✅ Etap 7 — Dopracowanie (2026-09-29)

**Działa:**
- Powiadomienia:
  - moduły gier opisują przypomnienia (`PlanNotifications`) i nowości (`NotificationFor`, `NotificationForLocation`);
  - Hide and Seek: 5 min do końca ukrywania (ukrywający), koniec ukrywania, nowe pytanie (ukrywający), odpowiedź,
    zagrana karta, „znaleźli was”;
  - Tag: koniec przewagi, koniec czasu rundy, pingi offline, nowy ping online (goniący), zdobyty cel, koniec i
    początek rundy;
  - wspólne: gra zakończona na innym telefonie;
  - `GameNotificationCoordinator` + `NotificationSchedule` (planowanie od nowa po każdej zmianie, tylko różnice,
    ponowne zaplanowanie po starcie aplikacji); nowości tylko, gdy aplikacja jest w tle (`AppLifecycle`);
  - Android: kanał „Wydarzenia w grze”, dokładne alarmy `AlarmManager` + odbiornik; iOS: `UNUserNotificationCenter`;
  - przełącznik w Ustawieniach, prośba o zgodę przy pierwszym wejściu do gry.
- Historia gier: wynik na liście, ekran szczegółów (wynik z modułu, oś czasu zdarzeń z ikonami, trasa GPS,
  „Wróć do gry” / „Zakończ” / „Usuń z historii”); sesje zapisują `FinishedAt`, więc wynik nie rośnie po końcu gry.
- Podgląd trasy: obszar gry, statystyki (dystans, czas, średnia prędkość), zdarzenie w chwili suwaka, przeskoki
  „◀ Zdarzenie / Zdarzenie ▶”.
- Tłumaczenia: test spójności pl/en (klucze, puste teksty, `{n}`); brak tekstów na sztywno w XAML/C#; wybrany język
  ustawia też format dat i liczb.
- Tryb ciemny: przełączniki, akcent natywnych okien, kolor legendy; własna ikona i ekran startowy.
- Dokumentacja: [USER_GUIDE.md](USER_GUIDE.md) (instrukcja dla graczy), ADDING_A_GAME (powiadomienia, wynik, ikony
  zdarzeń), README (uprawnienia), DECISIONS (sekcja etapu 7).
- Zweryfikowano na emulatorze (Android 16):
  - historia: wyniki gier z etapów 5–6, szczegóły z osią czasu, podgląd trasy z obszarem i przeskokami;
  - Tag online (emulator = goniący, bot = uciekający, serwer w Dockerze), aplikacja w tle: „Nowy ping” i „Zdobyty cel”
    od bota; przypomnienie „Koniec przewagi” o czasie (alarm 15:17:23, powiadomienie 15:17:25); dotknięcie
    powiadomienia otwiera grę; „Zakończ” anuluje alarm końca rundy;
  - tryb ciemny i polska wersja językowa na ekranach historii, szczegółów i ustawień;
  - znalezione i poprawione: alarmy niedokładne na Androidzie 16 (spóźnienie do godziny) → `USE_EXACT_ALARM`;
    alarmy znikały po reinstalacji → ponowne planowanie przy starcie; runda przerwana końcem gry opisana jako
    „trwa”; losowa kolejność zdarzeń o tym samym czasie; szary przełącznik w trybie ciemnym; data w formacie US
    przy polskim interfejsie; powtórzony tytuł powiadomienia o celu.
- Testy: 208/208 (Core 40, Geo 62, Tracking 26, Sync 25, HideAndSeek 31, Tag 24); cała solucja bez ostrzeżeń.

**Wszystkie etapy specyfikacji są zrobione.** Możliwe dalsze kroki: test na fizycznym telefonie i iPhonie
(powiadomienia iOS są sprawdzone tylko kompilacją w CI), wdrożenie serwera na prywatny serwer z VPN, kolejne gry.

## ✅ Przebudowa Tag — nowe zasady (2026-09-29)

Specyfikacja: `prompt-tag-zmiany.md` (jeden uciekinier, własne cele i monety, karty Challenge/Curse, opłaty).
Decyzje użytkownika: Tag tylko online; protokół v3 (role per urządzenie); złapanie potwierdza uciekinier (host może
wymusić); dołączanie tylko przed startem.

**Działa:**
- Logika (`TransitGames.Games.Tag`): gracze = urządzenia, losowanie uciekiniera i następcy (losowo / kto złapał),
  tury z przewagą od miejsca złapania, salda z historią transakcji, bonus tury (stały / dopełnienie), opłaty (za km z
  trasy GPS z zaliczką i saldem ujemnym, stała, ręczna), karty z talii JSON (klątwy z czasem trwania i
  egzekwowanymi ograniczeniami), koniec przez dotarcie do celu lub po czasie (ranking odległości, remis), korekty
  hosta, migracja starych gier do historii (tylko odczyt).
- Core: `RoleChange.Devices`, `IGameSession.LocalDeviceId/IsHost`, `IGameModule.RequiresOnline/InitialRoleId`,
  `IGameSessionMigration` + tabela `schema_migrations`, `GameEventData.LocalRole`.
- Serwer/klient: protokół 3 (przypisania ról pojedynczym urządzeniom).
- UI: przygotowanie (cele, punkt startowy, start), panele uciekiniera / goniących / hosta, wybór punktu na mapie,
  wyniki, nowe ustawienia w kreatorze.
- Eksport: odcinki trasy według roli (GPX `tg:role`, GeoJSON osobne obiekty), waypointy zdarzeń Tag.
- Zweryfikowano na emulatorze (serwer v3 w Dockerze, dwa boty na bibliotece Tag):
  kreator bez wyboru roli i z wymuszonym online → 3 graczy w przygotowaniu, cel z mapy przyciągnięty do stacji,
  start z punktem z mapy → wylosowana Celina (bot); u goniącego blokada pościgu z odliczaniem, saldo, klątwa
  „Podwójne ceny” z czasem wygaśnięcia; po przewadze „Złapałem!” → bot potwierdził → emulator uciekinierem
  (30 monet = 20 + bonus), ping od razu u goniących; przejazd tramwajem rozliczony z trasy GPS (1,3 km → 2 monety);
  wejście w promień celu → pytanie „Jesteś na miejscu?” → wygrana u wszystkich; wyniki (ranking, tury, salda,
  historia monet); stare gry Tag w historii ze starym wynikiem.
- Testy: 264/264 (Core 44, Geo 62, Tracking 29, Sync 27, HideAndSeek 31, Tag 71); build Androida bez ostrzeżeń.

**Do zrobienia przy wdrożeniu:** przebudować kontener serwera (`docker compose up -d --build`) — protokół 3.

## ✅ Tag — pościg na żywo (2026-12-25)

Zlecenie użytkownika: zasady jak najbliższe znanemu formatowi, bez cudzych nazw, tekstów i grafiki; stare zasady
usunąć. Uzasadnienia: [DECISIONS.md](DECISIONS.md), sekcja „Tag — pościg na żywo”.

**Działa:** stała kolejność uciekania, pozycja na żywo, bilety za minuty z rozkładu, weto na każdej karcie, zakłócenia do
przyjęcia lub odrzucenia, kiosk z czterema wsparciami, przerwa nocna, strefy wygranej na mapie, zestawy „Miasto” i
„Wyprawa”, nowa talia (22 wyzwania, 10 zakłóceń, pl/en), animacje, cel oszczędzania. Zapisane gry zamyka migracja
`tag.v3-rules`. Protokół 4 (API serwera bez zmian).

**Zweryfikowano na emulatorze** (Android 16, serwer uruchomiony z kodu, dwa boty na bibliotece Tag): pełna gra od dołączenia
do wygranej przez dotarcie; karty wykonane i zawetowane, podwójna stawka, bilet kupiony i bilet odrzucony przed nocą,
lornetka w obie strony, tunel i czerwone światło widziane przez goniącego, dwa złapania z rotacją, przerwa nocna (pozycje
nie wychodziły), powrót do gry po ponownym uruchomieniu aplikacji, wyniki, kreator z oboma zestawami.

**Niesprawdzone na urządzeniu:** przyjęcie zakłócenia, koniec po czasie, wymuszone złapanie i korekta monet z ekranu, migracja
prawdziwej starej bazy, telefony fizyczne, iOS (logikę większości pokrywają testy).

- Testy: 287/287 (Core 44, Geo 62, Tracking 29, Sync 27, HideAndSeek 31, Tag 94).

**Do zrobienia przy wdrożeniu:** przebudować kontener serwera (`docker compose up -d --build`, protokół 4) i zaktualizować
aplikację na wszystkich telefonach.

## ✅ Chowany — rundy, pytania i kostki (2026-12-29)

Zlecenie użytkownika: Chowany według znanego formatu, zbalansowany, bez cudzych nazw, tekstów i grafiki. Plan z jego
decyzjami: [PLAN_CHOWANY.md](PLAN_CHOWANY.md). Uzasadnienia: [DECISIONS.md](DECISIONS.md), sekcja „Hide and Seek — rundy,
pytania i kostki”.

**Działa:** jeden ukrywający i kolejka graczy, wygrywa najdłuższe pojedyncze ukrycie; strefa wokół ukrywającego ze stacją w
środku; 76 pytań w pięciu kategoriach (osobny zestaw dla „Miasta” i „Wyprawy”) z cenami, przerwami i limitem odpowiedzi;
podpowiedzi z GPS i zaciemnianie mapy; kostki i 21 zakłóceń, w tym zmiana kryjówki; końcówka wykrywana na telefonie
ukrywającego; przerwa nocna; zdjęcia, nagrania i kształt trasy jako odpowiedzi; notatnik, wyniki na peronach, animacje.
Zapisane gry zamyka migracja `hide-and-seek.v2-rules`. Protokół 5 (pliki na serwerze).

**Wspólne dla gier:** `NightBreak` w Core, `EffectsView` i sceny, `InfoRow`/`PanelAction`/`SettingsChoice` w UI,
`JpegMetadata`, `GameMedia`. SignalR 10.0.16 (łata CVE-2026-70159).

**Symulacja balansu** (`tools/HideAndSeekSim`, wartości domyślne, ukrywający zbiera na kilka kostek):

| Zestaw | Zbiera na | Średnie ukrycie | 10%–90% | Pytań | Monet | Kostek | Suma 17+ | Suma 21+ |
|---|---|---|---|---|---|---|---|---|
| Miasto | 2 kostki | 1:18 | 0:49–1:51 | 13,0 | 291 | 5,3 | 1% | 0% |
| Miasto | 4 kostki | 1:14 | 0:42–1:46 | 14,3 | 321 | 5,8 | 51% | 18% |
| Miasto | 6 kostek | 1:12 | 0:40–1:49 | 14,7 | 332 | 5,5 | 51% | 25% |
| Wyprawa | 2 kostki | 2:56 | 1:39–4:36 | 12,2 | 249 | 4,5 | 2% | 0% |
| Wyprawa | 4 kostki | 2:51 | 1:35–4:17 | 12,4 | 252 | 4,5 | 29% | 5% |
| Wyprawa | 6 kostek | 2:53 | 1:37–4:19 | 12,4 | 253 | 4,3 | 29% | 6% |

3600 rund. Zbieranie na większy rzut nie wydłuża ukrycia ani go nie skraca, więc oba style gry są równorzędne. Cen i czasów z
planu nie trzeba było zmieniać. Po pięciu pytaniach zostaje około 13% stacji w mieście i 2% w wyprawie.

**Zweryfikowano na emulatorze** (Android 16, serwer uruchomiony z kodu, dwa boty na bibliotece gry): dwie gry od dołączenia
kodem; jako szukający: menu, radar z zaciemnieniem, zdjęcie, kostki, blokada po nieudanym zadaniu, awaria tablic, zmiana
kryjówki, skreślenie stacji, notatnik; jako ukrywający: strefa ręczna i automatyczna, podpowiedź z GPS, zdjęcie z aparatu (na
serwerze bez EXIF), nagranie 30 s, tekst, trasa z symulowanego spaceru, rzut kostką, końcówka, potwierdzenie znalezienia; zamiana
ról, znalezienie wymuszone przez hosta, wyniki, koniec gry, historia, wznowienie po restarcie, kreator ze stacjami z
OpenStreetMap. Prawdziwe granice i miejsca z Warszawy sprawdzone osobno (najwięcej 46 KB na wiadomość).

**Znalezione i poprawione przy testach:** przycisk kończący grę wszystkim w trakcie rundy; stacje wykluczane o dwa promienie
strefy za słabo; kryjówka przy skrajnej stacji, poza obszarem gry, wykluczana błędnie.

**Niesprawdzone na urządzeniu:** przerwa nocna w tej grze, własna tabela zakłóceń, migracja prawdziwej starej bazy, telefony
fizyczne, iOS (kompilacja w CI), gra w skali całego kraju (sama mapa liczy się wtedy kilka sekund, w tle).

- Testy: 305/305 (Core 47, Geo 62, Tracking 29, Sync 29, HideAndSeek 43, Tag 95); build Androida bez ostrzeżeń.

**Do zrobienia przy wdrożeniu:** przebudować kontener serwera (`docker compose up -d --build`, protokół 5) i zaktualizować
aplikację na wszystkich telefonach.

## ✅ Automatyczne aktualizacje (2026-12-29)

Zlecenie użytkownika. Opis: [RELEASING.md](RELEASING.md), uzasadnienia: [DECISIONS.md](DECISIONS.md), sekcja „Automatyczne aktualizacje”.

**Działa:** aplikacja na Androida znajduje wydania na GitHubie, pobiera je przez Wi-Fi i instaluje po jednym dotknięciu; przycisk na
ekranie startowym, wyłącznik i ręczne sprawdzanie w Ustawieniach; powiadomienie po aktualizacji. Tag `vX.Y.Z` uruchamia
`release.yml`: testy, budowa, podpis, kontrola certyfikatu, wydanie.

**Zweryfikowano na emulatorze** (wersje wydaniowe, lokalny serwer zamiast GitHuba): aktualizacja 0.1.1 → 0.2.1 z pytaniem, zgodą
systemu, pytaniem Play Protect, instalacją bez okna systemu i powiadomieniem; prawdziwy GitHub bez wydań → „Masz najnowszą wersję”.
Wersja 0.2.0 z docelowym podpisem działa na Samsungu z Androidem 13.

**Niesprawdzone:** aktualizacja na fizycznym telefonie, Android starszy niż 12, aktualizacja w trakcie gry.

- Testy modułu Core: 57/57 (10 nowych).

## ✅ Tryb ekspert w Chowanym i angielski jednym dotknięciem (2026-12-30, wersja 0.3.0)

Zlecenie użytkownika na podstawie dwóch nowych odcinków (165 minut; zapis mowy zrobiony lokalnie, plansze z menu i kartami odczytane
z obrazu). Zasady: [USER_GUIDE.md](USER_GUIDE.md), sekcja „Tryb ekspert”; uzasadnienia: [DECISIONS.md](DECISIONS.md).

**Działa:** przełącznik w ustawieniach gry; menu 53 pytań w obu zestawach; pudło daje dwa razy więcej kart; termometr; pogoda z
Open-Meteo, która sama zaciemnia mapę; zdjęcie z wylosowanego miejsca; talia 73 kart (36 premii, 19 kart specjalnych, 18 zakłóceń);
ręka na 6 kart z płaceniem kartami; premie doliczane na koniec rundy; animacja taśmy bagażowej. Zwykły tryb bez zmian.

**Język:** polski i angielski przełącza się od razu, także z ekranu startowego. Telefon w innym języku niż polski dostaje angielski.
Przejrzane wszystkie teksty: bez braków w żadnym z języków.

**Balans** (`tools/HideAndSeekSim … expert`, 450 rund, model a nie prognoza):

| Zestaw | Ukrycie | Premie | Wynik | 10–90% | Pytań | „Nie” | Kart |
|---|---|---|---|---|---|---|---|
| Miasto | 1:15 | 0:37 | 1:52 | 1:18–2:27 | 11,2 | 53% | 27,5 |
| Wyprawa | 2:51 | 2:52 | 5:43 | 3:29–7:56 | 8,2 | 45% | 20,1 |

Samo ukrycie trwa tyle, co w zwykłym trybie; dłuższy wynik biorą premie. W pierwowzorze premie dały około 3 godzin, tak jak tutaj.

**Znalezione i poprawione przy testach:** karta i zakłócenie z tabeli kostek o tym samym identyfikatorze zmieniały zwykły tryb;
brak GPS był pokazywany jako brak pogody; mapa ukrywającego robiła się za niska; **na świeżo zainstalowanym telefonie gra nie pytała
o lokalizację**, bo Android odrzucał prośbę wysłaną równocześnie z prośbą o powiadomienia (dotyczyło też Berka).

**Zweryfikowano na telefonie** (Samsung, Android 13, bez dźwięku, symulowana pozycja, serwer z kodu, dwa boty): jako szukający —
pogoda, termometr z „przejazdem”, zakłócenie z karty; jako ukrywający — losowe miejsce, wybór kart, limit ręki, odmowa,
zmiana pytania z prawdziwymi danymi OpenStreetMap, zakłócenie za dwie karty, premie w wyniku; jako host — kreator, start, wynik; zmiana
języka w trakcie gry, aktualizacja w trakcie gry i wznowienie; zwykły tryb z monetami i kostką.

**Niesprawdzone na urządzeniu:** zdjęcie z aparatu w tym trybie (ta sama ścieżka co w zwykłym), karty „Mgła nad torami”, „Pociąg osobowy”,
„Bilet łączony” i „Przesiadka” (testy jednostkowe), iPhone (kompilacja w CI), prawdziwa gra w terenie.

- Testy: 338/338 (Core 57, Geo 66, Tracking 29, Sync 29, HideAndSeek 62, Tag 95).

**Do zrobienia przy wdrożeniu:** przebudować kontener serwera (protokół 6) i zaktualizować aplikację na wszystkich telefonach.

## ✅ Stacja po stacji (2026-12-30, wersja 0.4.0)

Trzecia gra, według planu [PLAN_STACJA_PO_STACJI.md](PLAN_STACJA_PO_STACJI.md). Zasady dla graczy: [USER_GUIDE.md](USER_GUIDE.md), uzasadnienia i
odstępstwa od planu: [DECISIONS.md](DECISIONS.md), sekcja „Stacja po stacji”.

**Działa:** dwie drużyny widoczne dla siebie nawzajem; zajmowanie, wzmacnianie i przejmowanie stacji; jazda na minus; automatyczny żeton na każdej
mijanej wolnej stacji; granie bez GPS; najtańsza trasa z ceną; 30 zadań w prawdziwych miejscach, 8 z nich z narzędziem w aplikacji; cztery rodzaje nagród;
przerwa nocna; poprawki gospodarza; wykres gry i dziennik; animacje i dźwięki.

**Wspólne dla następnych gier:** `EventTimeline` i `GameClock` (Core), `TransitGames.Geo.Network` (kolejność stacji na liniach, najtańsza droga),
`PlacesNearStations`, `PrepareAsync` w module UI, kolory dwóch drużyn i znaki na mapie. Protokół 7 (serwer podaje czas).

**Sieć na prawdziwych danych:** Warszawa (kolej i metro) 104 stacje i 107 połączeń, Kraków z tramwajami 349 i 391, Mazowsze (kolej) 649 i 624. Każde
pobranie trwało 1–2 s. Krakowskie słupki („Cystersów 01”) scalają się teraz w jeden przystanek także w innych grach.

**Symulacja balansu** (`tools/StationControlSim`, wartości domyślne; model, a nie prognoza):

| Sieć | Stacji | Wolne na koniec | Różnica | Zmian prowadzenia | Prowadzący w połowie wygrywa | Rozstrzygają najwyżej 3 stacje | Drużyny bez ruchu |
|---|---|---|---|---|---|---|---|
| Miasto, centrum Warszawy | 61 | 59% | 7,1 | 4,3 | 54% | 34% | 7% |
| Miasto, cała Warszawa | 104 | 72% | 6,9 | 4,0 | 61% | 32% | 5% |
| Wyprawa, kolej wokół Warszawy | 235 | 36% | 33,8 | 9,2 | 79% | 8% | 3% |

200, 200 i 24 gry. Kradzież nie rozstrzyga: drużyna z większą liczbą kradzieży wygrywa w 33–57% gier. Rozrzucanie żetonów i układanie ich w stosy
dają w mieście podobny wynik (50–53%); w wyprawie częściej wygrywało rozrzucanie (62%, mała próba).

**Zweryfikowano na telefonie** (Samsung, Android 13, bez dźwięku, symulowana pozycja, serwer z kodu, bot w drugiej drużynie, wydaniowa wersja testowa
zainstalowana obok właściwej): kreator na mapie Warszawy, gospodarz i gość, jazda przez cztery stacje, wszystkie animacje, zadania z ośmioma narzędziami,
kradzież z obu stron, cofnięcie ruchu przez spóźnioną wiadomość, przerwa nocna, koniec, wyniki, historia, wznowienie po ubiciu aplikacji.

**Znalezione i poprawione przy testach:** zadania były widoczne przed startem; jednostka nagrody i dziennik zdradzały treść zadania przed
dojazdem; ponowne otwarcie narzędzia dawało nowe próby; komunikat o cofniętym ruchu ginął pod innymi.

**Niesprawdzone na urządzeniu:** poprawka żetonów, wymiana zadania i zmiana połączeń z ekranu (zasady połączeń pokrywają testy), dwa telefony w jednej
drużynie, wczytanie własnej talii, sieć bez danych o liniach, wersja angielska tej gry, prawdziwe dźwięki, przejazd z telefonem w kieszeni, wielodniowa
wyprawa, iPhone (kompilacja w CI), prawdziwa gra w terenie.

- Testy: 390/390 (Core 59, Geo 73, Tracking 29, Sync 31, HideAndSeek 62, Tag 95, StationControl 41).

**Do zrobienia przy wdrożeniu:** przebudować kontener serwera (protokół 7) i zaktualizować aplikację na wszystkich telefonach.

## ✅ Zaklepane (2026-12-30, wersja 0.5.0)

Czwarta gra, według planu [PLAN_ZAKLEPANE.md](PLAN_ZAKLEPANE.md). Zasady dla graczy: [USER_GUIDE.md](USER_GUIDE.md), uzasadnienia i odstępstwa od
planu: [DECISIONS.md](DECISIONS.md), sekcja „Zaklepane”.

**Działa:** podział obszaru z OpenStreetMap, siatka, plik GeoJSON i kraje Europy; zaklepywanie przez GPS i ręczne; jedno zadanie na region i jedna próba
na drużynę; plomby i kradzieże; 36 zadań, część z narzędziem w aplikacji; budżet na skróty; przerwa nocna; poprawki gospodarza; dziennik i mapa, która
odtwarza grę; animacje i dźwięki.

**Wspólne dla następnych gier:** `Teams`, `CardText`, `ToolSeed` (Core), `TransitGames.Geo.Regions`, `TeamColors`, tablica klapkowa, zegar i dźwięki (UI),
`SetRegions` na mapie, kreator bez wyboru stacji. Protokół 8.

**Regiony na prawdziwych danych:** Warszawa 18 dzielnic (62 KB), Kraków 18 (97 KB), Mazowieckie 42 powiaty (299 KB), bez szpar między sąsiadami.

**Symulacja balansu** (`tools/RegionClaimSim`; model, a nie prognoza). „Zaklepuję i jadę dalej” przeciw „plombuję wszystko”; plan dopuszczał do 60%:

| Mapa | Wygrane pierwszego stylu |
|---|---|
| Warszawa, 18 regionów | 48% |
| Kraków, 18 | 51% |
| Kraków, 12 | 48% |
| Mazowieckie, 20 | 38% |
| Mazowieckie, 30 | 48% |
| Mazowieckie, 42 | 60% |

Przy 20 powiatach drugi styl wygrywa w 62% gier, czyli nieco ponad założony próg. Najlepiej wypada mieszanie obu. W mieście jest 3–4,5 kradzieży na
grę i około 4 zmian prowadzenia.

**Zweryfikowano na telefonie** (Samsung, Android 13, bez dźwięku, symulowana pozycja, serwer z kodu, bot w drugiej drużynie, wydaniowa wersja testowa
zainstalowana obok właściwej): kreator w Warszawie i na mapie Europy, gospodarz i gość, zaklepanie z GPS i bez, plomba, porażka, kradzież z obu stron, zmiana
prowadzenia, wydatek, narzędzia „Setka”, „Bez zegarka” i „Środek regionu”, noc, koniec, wyniki z odtwarzaniem, historia, cofnięcie ruchu przez spóźnioną
wiadomość, poprawka gospodarza, aktualizacja aplikacji w trakcie gry, wersja angielska.

**Znalezione i poprawione przy testach:** pobieranie z OpenStreetMap nie działało, gdy główny serwer Overpass milczał (dotyczyło wszystkich gier);
czas „od otwarcia zadania” trzeba było włączać ręcznie; „Setka” po ponownym otwarciu powtarzała te same działania; pusta lista zadań zajmowała miejsce.

**Niesprawdzone na urządzeniu:** „Jedną nogą” i losowanie warunków (zasady pokrywają testy), pamięć pobranego podziału (test), wczytanie GeoJSON, dwa
telefony w jednej drużynie, prawdziwe dźwięki, zaklepywanie z telefonem w kieszeni, wielodniowa wyprawa, iPhone (kompilacja w CI), prawdziwa gra w terenie.
Zapasowy serwer Overpass bywa przeciążony, więc pobieranie podziału czasem się nie udaje; aplikacja mówi o tym, a siatka działa bez niego.

- Testy: 428/428 (Core 60, Geo 84, Tracking 29, Sync 31, HideAndSeek 62, Tag 95, StationControl 41, RegionClaim 26).

**Do zrobienia przy wdrożeniu:** przebudować kontener serwera (protokół 8) i zaktualizować aplikację na wszystkich telefonach.

## ✅ Rajd przez regiony (2026-12-30, wersja 0.6.0)

Piąta gra, według planu [PLAN_RAJD.md](PLAN_RAJD.md). Zasady dla graczy: [USER_GUIDE.md](USER_GUIDE.md), uzasadnienia i odstępstwa od planu:
[DECISIONS.md](DECISIONS.md), sekcja „Rajd przez regiony”.

**Działa:** wyścig przez zamknięte regiony; wspólna tablica pięciu zadań; 37 zadań, z tego 16 z narzędziem w aplikacji, 20 zagadek i 20 wskazówek; tajna ręka
kart; talia 60 kart z ekspresami, przepustkami, mnożnikami i 13 utrudnieniami; „Zwrot do nadawcy”; wymiana zadań głosami obu drużyn; ostrzeganie przed granicą;
noc ze spóźnionym dojazdem; pytania ze zdjęciem do rywali; poprawki gospodarza; dziennik i mapa odtwarzająca wyścig; animacje i dźwięki.

**Przeszło do części wspólnej:** wybór podziału na regiony w kreatorze, zdjęcia (`PhotoTaker`, `GameMedia`), zegar, taśma bagażowa, szybkie wyznaczanie
sąsiadów (`RegionSet.Adjacent`: 42 powiaty w 0,05 s zamiast 2,2 s). Protokół 9.

**Symulacja balansu** (`tools/RegionRallySim`; model, a nie prognoza; 1500 i 800 gier na parę stylów):

| Mapa | Regionów na drodze | Czas do mety | Prowadzący w połowie wygrywa | Zmian prowadzenia | Regiony z przepustką |
|---|---|---|---|---|---|
| Warszawa, dzielnice | 5 | 4,2 h | 73% | 1,1–1,2 | 15% |
| Kraków, dzielnice | 5 | 3,9 h | 72–74% | 1,2–1,3 | 14% |
| Mazowieckie, powiaty | 9 | 19 h gry | 69–72% | 2,0–2,1 | 18% |

Plan zakładał 60–70%, więc prowadzący ma trochę większą przewagę, zwłaszcza na krótkich trasach w mieście. Większy udział przepustek dla goniących zmieniał
to tylko o 1–3 punkty, dlatego talia ma proporcje z planu. Granie łatwymi zadaniami i granie „na karty” wygrywa równie często (47–53%). Żadna częsta karta
nie rozstrzyga sama: drużyna, która zagrała ich więcej, wygrywa w 50–65% gier. „Towarzysz podróży” ma 72–77%, ale pada w około 2% gier.

**Zweryfikowano na telefonie** (Samsung, Android 13, bez dźwięku, serwer z kodu, bot jako rywal i jako drugi telefon drużyny, wydaniowa wersja testowa obok
właściwej): kreator na Mazowszu, gospodarz i gość, tajność kart, nagroda, ekspres, zmiana regionu bez GPS, ostrzeżenie i wyjazd za wcześnie z symulowanym
GPS, utrudnienie i jego odesłanie, „Bagaż na wybór”, „Nowy rozkład”, „Kontrola biletów”, zagadka, wskazówka, liczba, lista, sekretny punkt, pytanie ze zdjęciem
(odpowiadanie), wymiana zadań, noc, meta, wyniki, poprawka gospodarza, aktualizacja w trakcie gry, wersja angielska; kreator „Zaklepane” po przeniesieniu.

**Znalezione i poprawione przy testach:** regiony stykające się rogiem skracały trasę; wybór karty czekał na kartę, której rywal już nie miał; animacje
przepadały, gdy wynik zgłaszało się z innej strony; karta czytana przez ofiarę była napisana dla grającego; bez GPS nie dało się zgłosić powrotu.

**Niesprawdzone na urządzeniu:** robienie zdjęć aparatem w tej grze (ta sama część co w Chowanym), „Kryjówka na czas” i sam minutnik, pozostałe
utrudnienia z ekranu (zasady pokrywają testy), wczytanie własnej talii, ostrzeżenie z telefonem w kieszeni, prawdziwe dźwięki, wielodniowa wyprawa, iPhone
(kompilacja w CI), prawdziwa gra w terenie.

- Testy: 459/459 (Core 61, Geo 84, Tracking 29, Sync 31, HideAndSeek 62, Tag 95, StationControl 41, RegionClaim 26, RegionRally 30).

**Do zrobienia przy wdrożeniu:** przebudować kontener serwera (protokół 9) i zaktualizować aplikację na wszystkich telefonach.
