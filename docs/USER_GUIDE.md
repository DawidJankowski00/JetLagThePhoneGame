# Transit Games — instrukcja dla graczy

Transit Games to gry terenowe po mieście z użyciem komunikacji zbiorowej.
Każda drużyna gra na jednym telefonie (albo na kilku, jeśli gracie online). Aplikacja pilnuje czasu, mapy,
pytań, celów i wyników — zasady fair play zostają po stronie graczy.

## Zanim zaczniecie

- **Lokalizacja:** zezwól aplikacji na dostęp do lokalizacji. Trasa GPS nagrywa się także przy wygaszonym ekranie
  (na Androidzie widać wtedy stałe powiadomienie „Nagrywanie trasy GPS”).
- **Powiadomienia:** przy pierwszym wejściu do gry aplikacja poprosi o zgodę. Dzięki niej dostaniesz przypomnienia
  (koniec czasu ukrycia, koniec przewagi lub weta, przerwa nocna) i nowości od drugiej drużyny, gdy telefon jest w kieszeni.
  Można je wyłączyć w *Ustawienia → Powiadomienia z gry*.
- **Gra online (opcjonalnie):** w *Ustawienia → Gra online* wpisz adres serwera i swoją nazwę, włącz VPN do serwera
  i naciśnij „Sprawdź połączenie”. Bez serwera gra działa offline — drużyny przekazują sobie informacje same
  (np. komunikatorem), a aplikacja pomaga je wpisać.
- **Bateria:** nagrywanie trasy zużywa baterię; w *Ustawienia → Nagrywanie trasy GPS* jest tryb oszczędzania.
  Weźcie powerbank.

## Nowa gra

1. Na ekranie *Gry* wybierz grę i **swoją rolę**.
2. **Obszar gry:** narysuj go na mapie, dotknij miasta lub dzielnicy (granica z OpenStreetMap), wczytaj plik GeoJSON
   albo wybierz zapisany obszar.
3. **Stacje:** wybierz rodzaje (kolej, metro, tramwaj, autobus) i naciśnij „Pobierz”. Stację wyłączasz dotknięciem na
   mapie lub na liście; możesz dodać własne. Stacje zapisują się w telefonie, więc później działają bez internetu.
4. **Ustawienia gry** (np. czas ukrycia, rundy, cele) i przełącznik **„Graj online”**.
5. „Rozpocznij grę”. W grze online pojawi się **kod gry** — druga drużyna na ekranie startowym wybiera
   „Dołącz do gry online”, wpisuje kod i swoją rolę.

Gra zapisuje się na bieżąco. Jeśli telefon zamknie aplikację, po jej otwarciu wrócisz do gry. „Wyjdź” zostawia grę
otwartą (trwa dalej w świecie), „Zakończ” kończy ją — w grze online na wszystkich telefonach.

## Aktualizacje

Na Androidzie aplikacja sama znajduje nową wersję i pobiera ją przez Wi-Fi. Wystarczy dotknąć „Aktualizuj”; aplikacja zamknie się na
chwilę, a powiadomienie pozwoli ją otworzyć. Gry i ustawienia zostają. Za pierwszym razem Android prosi o zgodę „Zezwalaj z tego
źródła”, a Google Play Protect może zapytać o skan aplikacji; na oba pytania się zgódź. Wyłącznik i „Sprawdź aktualizacje” są w Ustawieniach. Wszyscy gracze powinni mieć tę samą wersję.

## Chowany (Hide and Seek)

Tylko online — każdy gracz potrzebuje telefonu z aplikacją. Jedna osoba się ukrywa, reszta szuka razem. Znaleziony wraca
do szukających, a następna osoba rusza się ukryć z tego miejsca. **Wygrywa najdłuższe pojedyncze ukrycie.**

1. **Host:** Gry → Chowany → obszar → stacje → ustawienia („Miasto” na kilka godzin albo „Wyprawa” na cztery dni) →
   „Rozpocznij grę”. Podaj innym kod. Gdy wszyscy dołączą: „Rozpocznij grę” na ekranie gry. Kolejność ukrywania jest losowana.
2. **Ukrywający — dojazd.** Masz czas na ukrycie (miasto 45 min, wyprawa 2,5 h). Gdy minie, wokół ciebie powstaje strefa
   (400 m / 800 m). Musi w niej być stacja; jeśli jej nie ma, strefa powstaje wokół najbliższej stacji i musisz tam dojść.
   „Ustaw strefę tutaj” ustala ją wcześniej. Potem ruszaj się tylko w strefie.
3. **Szukający — pytania.** „Zapytaj” otwiera rozkład pytań: pięć kolorowych linii.

   | Linia | Cena | Pytań | Przerwa |
   |---|---|---|---|
   | Porównanie | 40 | 16 | 10 min / 30 min |
   | Radar | 30 | 10 | 10 min / 30 min |
   | Zdjęcie | 15 | 14 | 10 min / 30 min |
   | Zadanie | 10 | 12 | 10 min / 30 min |
   | Precyzyjne | 10 | 24 | brak |

   Cena trafia do ukrywającego. Każde pytanie można zadać raz na rundę. Po odpowiedzi mapa się zaciemnia, a licznik
   pokazuje, ile stacji zostało. Stację możesz też skreślić sam: dotknij jej na mapie. „Notatnik” trzyma wszystkie
   odpowiedzi, zdjęcia i nagrania.
4. **Ukrywający — odpowiedzi.** „Odpowiedz” pokazuje pytanie i podpowiedź z GPS. Masz 5 minut, a na zdjęcie lub zadanie 10
   (wyprawa: 20). Spóźnienie zatrzymuje twój zegar. Gdy czegoś nie da się zrobić, wyślij „nie mogę tego zrobić”.
5. **Kostki.** Za 50 monet kupujesz kostkę. Im więcej kostek naraz, tym wyższa suma i gorsze zakłócenie dla szukających. Od
   sumy 21 możesz zmienić kryjówkę: zegar stoi, a wcześniejsze odpowiedzi przestają obowiązywać. Monety przepadają na końcu
   rundy. Tabela jest pod przyciskiem „Zakłócenia”.
6. **Końcówka.** Gdy szukający wejdą do strefy, twój telefon da znać i od tej chwili nie możesz się ruszyć. Szukający się
   o tym nie dowiadują.
7. **Koniec rundy.** Szukający naciskają „Znaleźliśmy!”, a ukrywający potwierdza „Znaleźli mnie”. Gdy jego telefon nie działa,
   potwierdza host.

### Tryb ekspert

Włącza go host w ustawieniach gry. Pasuje do „Miasta” i do „Wyprawy”. Szukającym jest trudniej, a ukrywający zamiast monet
i kostek zbiera **karty**.

- **Inne menu:** 53 pytania.

  | Linia | Pytań | Karty dla ukrywającego |
  |---|---|---|
  | Porównanie (wszystkie typu „to samo?”) | 21 | tak: 1 z 2, **nie: 2 z 4** |
  | Radar | 5 | tak: 1 z 2, **nie: 2 z 4** |
  | Termometr | 2 | tak: 1 z 2, **nie: 2 z 4** |
  | Pogoda | 5 | 1 z 2 |
  | Zdjęcie | 20 | 1 z 1 |

  Pudło daje ukrywającemu dwa razy więcej, więc najpierw zbierzcie poszlaki zdjęciami i pogodą.
- **Termometr:** „Ruszamy” zapamiętuje miejsce. Gdy odjedziecie dość daleko (miasto 2 i 4 km, wyprawa 40 i 80 km w linii
  prostej), „Odczytaj termometr” pyta, czy jesteście bliżej niż na początku.
- **Pogoda:** aplikacja porównuje aktualne dane i sama zaciemnia mapę. Przed pytaniem widzicie wartość u siebie i zakres w całym
  obszarze. Dane: [Open-Meteo.com](https://open-meteo.com/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)).
- **Zdjęcie z wylosowanego miejsca:** aplikacja losuje ukrywającemu punkt w strefie i stronę, w którą patrzy aparat.
- **Karty ukrywającego** („Karty”): po odpowiedzi wybierasz, co zatrzymać. Mieścisz 6 kart.
  - *Opóźnienia* dodają minuty do wyniku, jeśli masz je na koniec rundy. Długość „nieznanego” poznasz dopiero wtedy.
  - *Okienko zamknięte*: nie odpowiadasz na pytanie. *Zmiana peronu*: pytanie zamienia się w losowe inne z tej samej linii.
    W obu przypadkach szukający mogą później zadać to pierwsze jeszcze raz.
  - *Duplikat* kopiuje inną kartę; niezagrany podwaja na koniec najlepsze opóźnienie. *Wymiana* i *Dodatkowa półka* dają nowe karty.
  - *Zakłócenia* utrudniają życie szukającym. Większość kosztuje oddanie innych kart.
- **W końcówce** możesz robić tylko zdjęcia, które nie wymagają ruszania się.
- Całą talię widzi każdy pod przyciskiem „Talia”. Szukający wiedzą, ile masz kart, ale nie jakie.

**Prywatność:** ukrywający widzi szukających na żywo. Pozycja ukrywającego i jego strefa nie są nikomu wysyłane, dopóki go nie
znajdą. Ze zdjęć aplikacja usuwa współrzędne i inne dane. Nie fotografujcie obcych osób, zwłaszcza dzieci.

## Berek (Tag)

Tylko online — każdy gracz potrzebuje telefonu z aplikacją. Zasady: [README](../README.md#berek-tag--zasady).

1. **Host:** Gry → Berek → (rola „Goniący” jest ustawiona) → obszar → stacje → ustawienia → „Rozpocznij grę”.
   Podaj innym kod gry.
2. **Pozostali:** „Dołącz do gry online” → kod → „Dołącz jako: Goniący”.
3. **Cele:** „🎯 Mój cel” → dotknij mapy (przy stacji wybiera się stacja) → „Zatwierdź”. W trybie „host ustawia”
   host używa „🎯 Cele graczy”; w trybie losowania cele pojawią się po starcie.
4. **Start (host):** „🚦 Start” → punkt startowy z GPS albo z mapy → potwierdź. Aplikacja losuje kolejność uciekania.
5. **Uciekinier:**
   - „🃏 Losuj kartę” → karta wyjeżdża jak bilet z automatu: „Wykonane” / „Przyjmuję”, „Weto” albo „Później”
     (karta zostaje w ręce, wracasz do niej przez „🃏 Pokaż kartę”).
   - „🎫 Kiosk” → bilet: wybierz środek transportu i wpisz minuty z rozkładu; po wyjściu „🛑 Koniec przejazdu”.
     Niżej w kiosku jest wsparcie.
   - „🐷 Cel oszczędzania” → pasek pokazuje, ile monet brakuje np. do biletu (tylko na Twoim telefonie).
   - Przy celu aplikacja sama zapyta „Jesteś na miejscu?”. Złapany naciska „🙌 Złapany”.
6. **Goniący:** po przewadze „✋ Złapałem!” wysyła prośbę do uciekiniera. Gdy uciekinier kupi „Lornetkę”, Twój telefon
   raz wyśle mu Twoją pozycję — poza tym nikt jej nie widzi.
7. **Host** ma też „⚠️ Wymuś złapanie”, „🪙 Korekta monet” i — gdy po czasie gry telefon uciekiniera milczy —
   „📍 Ostatnia pozycja” / „🗺️ Zaznacz na mapie”.
8. **Mapa:** kolor gracza to jego cel i strefa wygranej. Gdy skończy się czas, wygrywa właściciel strefy, w której
   jest uciekinier.
9. **Wyniki** („🏆 Wyniki”): zwycięzca, ranking celów, tury, salda i Twoja historia monet.

**Wyprawa na kilka dni:** kreator wymaga obszaru i co najmniej jednej stacji. Dla całego kraju narysuj obszar na mapie
i dodaj jedną własną stację zamiast pobierać wszystkie — cele i tak wybiera się dowolnie na mapie.

## Historia gier

Zakładka *Historia* pokazuje rozegrane gry z wynikiem. Po dotknięciu gry zobaczysz:

- wynik (np. zwycięzca i tury w Berku, czas ukrycia w Chowanym),
- **przebieg gry** — oś czasu: pytania i odpowiedzi, karty, zdobyte cele, złapania, początek i koniec gry,
- nagraną **trasę** — „Podgląd” otwiera ją na mapie.

Grę zakończoną można usunąć z historii (trasa zostaje w zakładce *Trasy GPS*).

## Trasy GPS

Każda gra nagrywa trasę telefonu; można też nagrać trasę ręcznie („Nagrywaj trasę”). W zakładce *Trasy GPS*:

- **Podgląd:** trasa na mapie z suwakiem czasu i odtwarzaniem. Trasa gry pokazuje też obszar gry i jej zdarzenia —
  przyciski „◀ Zdarzenie / Zdarzenie ▶” przeskakują między nimi.
- **Udostępnianie:** GPX (np. do Stravy, OsmAnd, Google Earth) lub GeoJSON (np. geojson.io, QGIS). Zdarzenia gry
  z miejscem trafiają do pliku jako punkty.

## Ustawienia

- **Język:** systemowy, polski lub angielski. Zmiana działa od razu. To samo robi przycisk „English” / „Polski” w rogu ekranu
  startowego. Ustawienie „systemowy” daje polski na polskim telefonie, a na każdym innym angielski.
- **Motyw:** systemowy, jasny lub ciemny.
- **Powiadomienia z gry**, **Gra online**, **Nagrywanie trasy GPS** — opisane wyżej.

## Gdy coś nie działa

- **Brak pozycji / trasa się nie nagrywa:** sprawdź zgodę na lokalizację i czy GPS jest włączony.
- **Nie przychodzą powiadomienia:** sprawdź zgodę na powiadomienia w ustawieniach systemu i przełącznik w aplikacji.
  Po restarcie telefonu otwórz aplikację raz, żeby przypomnienia zaplanowały się ponownie.
- **„Brak połączenia” w grze online:** włącz VPN do serwera. Wiadomości wysłane bez połączenia czekają w kolejce
  i dotrą, gdy połączenie wróci.
- **Brak stacji po pobraniu:** Overpass (serwer danych OSM) bywa przeciążony — spróbuj ponownie za chwilę.
