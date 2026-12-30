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

## Stacja po stacji (Station by Station)

Dwie drużyny kładą żetony na stacjach. **Przejechać można tylko przez własne stacje**, a na koniec wygrywa ta drużyna, która trzyma ich
więcej. Przy remisie liczą się żetony, potem wykonane zadania. Gra działa tylko online, a w drużynie może być kilka telefonów.

> W tej grze **obie drużyny widzą się na mapie**. Tylko podczas przerwy nocnej pozycje nie są wysyłane.

**Tworzenie gry.** Wybierz drużynę, obszar i stacje. Najlepiej gra się na 40–80 stacjach w mieście („Miasto”, 5 godzin) albo na 120–250
stacjach kolejowych („Wyprawa”, 5 dni). Przed startem aplikacja pobiera z OpenStreetMap kolejność stacji na liniach i miejsca zadań, a stacje,
na których nic się nie zatrzymuje, pomija. Druga drużyna dołącza kodem.

1. **Żetony.** Na wolnej stacji kładziesz co najmniej 1. Stację rywali przejmujesz, kładąc więcej, niż mają. Największa przewaga to 3 żetony
   w mieście i 5 na wyprawie. Położone żetony nie wracają, a własną stację możesz później wzmocnić.
2. **Jazda.** Każda mijana stacja musi być wasza, także wtedy, gdy pociąg się na niej nie zatrzymuje. Włącznik **„Jedziemy”** sam kładzie 1 żeton
   na każdej mijanej wolnej stacji, również z telefonem w kieszeni. O stacje rywali aplikacja zapyta. Pieszo i poza siecią poruszacie
   się za darmo, wtedy wyłączcie włącznik.
3. **Bez GPS** (metro). „Połóż żetony” pokazuje ostatnią stację i następne na linii. Rywale zobaczą w dzienniku dopisek „bez GPS”.
4. **Trasa.** Dotknij stacji lub zadania na mapie. Aplikacja zaznaczy najtańszą drogę, poda jej cenę i powie, czy was na nią stać.
5. **Zadania** dają żetony. Na mapie widać miejsce i znak: liczba (stała nagroda), „?” (sami deklarujecie wynik, od niego zależy nagroda),
   „×” (dopłata w procentach waszych żetonów), „«»” (kradzież). Treść zobaczycie na miejscu. Każda drużyna ma jedną próbę. Po porażce nagroda
   dla rywali rośnie o połowę. Na początku są trzy zadania, a za każde wykonane pojawiają się dwa nowe.
6. **Bez żetonów** możecie jeździć po swoich stacjach albo „na minus” przez stacje rywali: za każdą dostają tyle żetonów, ile mają na niej przewagi.
7. **Wyniki** pokazują tabelę, wykres całej gry i dziennik.

**Gospodarz** może w „Więcej” poprawić żetony i wymienić zadanie, którego nie da się wykonać (za zgodą obu drużyn), a w karcie stacji dodać
lub usunąć połączenie, gdy mapa linii jest błędna.

Gdy obie drużyny zagrają na tej samej stacji, a jedna nie ma zasięgu, liczy się kolejność ruchów w czasie. Ruch, który przestał być możliwy,
zostaje cofnięty, żetony wracają, a aplikacja o tym informuje.

## Zaklepane (Dibs)

Obszar jest podzielony na regiony. **Kto pierwszy wjedzie do regionu, ten go zaklepuje**, ale dopóki nie założy plomby, rywale mogą go
ukraść. Wygrywa drużyna, która na koniec trzyma więcej regionów, a przy remisie ta, która ma większą powierzchnię. Gra działa tylko online,
a w drużynie może być kilka telefonów.

> W tej grze **obie drużyny widzą się na mapie**. Tylko podczas przerwy nocnej pozycje nie są wysyłane.

**Tworzenie gry.** Wybierz drużynę i obszar, a potem podział. Najlepiej gra się na 12–35 regionach:

- **Dzielnice, gminy, powiaty** — aplikacja pobiera podziały z OpenStreetMap, sama poleca najlepszy i zapamiętuje go w telefonie.
- **Siatka** — równe pola, gdy podziału nie ma albo serwer map nie odpowiada. Działa bez internetu.
- **Plik GeoJSON** — własne regiony.
- **Europa** — kraje, z listy gotowych obszarów. Granice są w aplikacji.

Region na liście można wyłączyć. Czas gry aplikacja dobiera do liczby regionów, możesz go zmienić. Druga drużyna dołącza kodem.

1. **Zaklepanie.** Wystarczy wjechać, także przejazdem. Potem trzeba zostać w regionie kilka minut, a aplikacja zaklepie go sama, również z
   telefonem w kieszeni. Region startowy jest na początku gry niczyj i nie można go zaklepać.
2. **Bez GPS** (metro). Dotknij regionu i wybierz „Zaklep bez GPS”. Rywale zobaczą taki dopisek.
3. **Zadanie.** Każdy region ma jedno zadanie i **każda drużyna ma jedną próbę**. Treść poznajecie dopiero po otwarciu, a rywale widzą tylko wynik.
   Udane zadanie zakłada **plombę**: region jest wasz do końca gry.
4. **Kradzież.** W regionie rywali bez plomby możecie spróbować tego samego zadania. Gdy się uda, region przechodzi do was od razu z plombą.
5. **Czas zadania** biegnie od otwarcia albo od chwili opisanej na karcie. Wtedy naciskacie „Zegar start”.
6. **Budżet** na taksówki i inne skróty jest wspólny dla drużyny. Zapisujecie wydatki sami, a rywale widzą sumę.
7. **Wyniki** pokazują składy pociągów (wagon to region, kropka to plomba), dziennik i mapę, która odtwarza całą grę.

Na mapie region wolny jest pusty, zaklepany kreskowany, a zaplombowany pełny z kropką.

**Gospodarz** może poprawić, kto trzyma region, gdy GPS się pomylił (za zgodą obu drużyn).

Gdy jedna drużyna nie ma zasięgu, liczy się chwila wjazdu, a nie dotarcia wiadomości. Region, który wyglądał na wasz, może wtedy przejść do rywali, a
aplikacja o tym informuje.

## Rajd przez regiony (Region Rally)

Dwie drużyny ścigają się komunikacją z jednego końca obszaru na drugi. **Z regionu nie wolno wyjechać, dopóki się go nie odblokuje**, także
wtedy, gdy tylko przez niego przejeżdżacie. Wygrywa drużyna, która pierwsza dotrze do mety i ma odblokowany jej region. Gra działa tylko online, a w
drużynie może być kilka telefonów.

> W tej grze **obie drużyny widzą się na mapie**, poza przerwą nocną. Rywale widzą też, **ile** macie kart, ale nie jakie.

**Tworzenie gry.** Wybierz drużynę, obszar, stacje (co najmniej kolej i metro) i podział na regiony. Aplikacja sama proponuje start i metę na
przeciwnych krańcach i pokazuje drogę między nimi; możesz wybrać inne. Najlepiej, gdy na drodze jest 6–10 regionów w mieście i 12–20 na wyprawie.
Minimum to 4.

1. **Zadania.** Na wspólnej tablicy jest zawsze pięć zadań. Dowolne z nich odblokowuje region, w którym jesteście. Wykonane zadanie znika obu
   drużynom, a na jego miejsce wchodzi nowe. Gdy rywale zrobią to samo chwilę wcześniej, region też się wam otworzy, ale bez nagrody.
2. **Karty.** Liczba przy zadaniu mówi, z ilu kart wybieracie jedną. Ręka mieści pięć.
3. **Szybka kolej** (w mieście metro i kolej, na wyprawie ekspresy i pociągi pospieszne) tylko z kartą „Ekspres”. Reszta komunikacji jest bez
   ograniczeń, samoloty odpadają. Gdy wysiądziecie, naciśnijcie „Wysiadamy”.
4. **Przepustka** odblokowuje region bez zadania, jeśli spełnia on warunek z karty.
5. **Utrudnienia** (pomarańczowe) grają przeciwko rywalom: zabierają karty, zamykają zadania, opóźniają ekspresy. „Zwrot do nadawcy” odsyła
   ostatnie z nich, ale tylko krótko po zagraniu.
6. **Po nieudanej próbie** czekacie tyle, ile podaje karta. Przy zagadce próba jest jedna.
7. **Granica.** Aplikacja ostrzega przed granicą zamkniętego regionu i podaje ostatni przystanek. Kto wyjedzie za wcześnie, musi wrócić.
   Bez GPS (metro) zgłaszacie regiony przyciskiem „Nowy region” albo dotknięciem mapy.
8. **Wymiana zadań** jest co 90 minut, a na wyprawie wieczorem i rano. Każda drużyna wskazuje do trzech zadań, znikają tylko te, które
   wskazały obie.
9. **Noc na wyprawie:** kto dojedzie po jej rozpoczęciu, naciska „Dojechaliśmy” i rano rusza później o tyle samo.
10. **Taksówka** tylko do zadania, gdy jest co najmniej o 40% szybsza, i trzeba wrócić tam, gdzie się wsiadło. Tego pilnujecie sami.

Gdy nikt nie dotrze do mety na czas, wygrywa drużyna, której zostało mniej regionów, a przy równej liczbie ta, która jest bliżej.

**Gospodarz** może w karcie regionu poprawić, gdzie jest drużyna i czy region jest dla niej otwarty.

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
- **Brak stacji po pobraniu:** Overpass (serwer danych OSM) bywa przeciążony — spróbuj ponownie za chwilę. W „Zaklepane” możesz wtedy zagrać na siatce.
