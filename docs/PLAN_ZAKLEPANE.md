# Plan: „Zaklepane” (przyjęty, wdrożony)

> Gra powstała 2026-12-30. Odstępstwa od planu są w [DECISIONS.md](DECISIONS.md), sekcja „Zaklepane”.

Obszar gry jest podzielony na regiony. Kto pierwszy wjedzie do regionu, ten go zaklepuje. Zaklepany region można jednak stracić,
dopóki ktoś nie wykona w nim zadania i nie założy plomby. Wygrywa drużyna, która na koniec trzyma więcej regionów.

Źródło: sześć odcinków z folderu wskazanego przez użytkownika (plansze z zasadami, wszystkie pokazane karty, tablice wyników,
zapis mowy) oraz obecny kod. Oznaczenia: **[film]** — powiedziane lub pokazane wprost, **[wniosek]** — wynika z przebiegu,
**[nasze]** — moja propozycja.

To jeden z trzech niezależnych planów. Proponuję zrobić tę grę jako drugą: ma najprostsze zasady, ale jako pierwsza potrzebuje
regionów na mapie, z których skorzysta potem Rajd.

## 1. Zasady docelowe

1. **Cel.** O ustalonej godzinie wygrywa drużyna z większą liczbą regionów. [film] Przy remisie decyduje **łączna powierzchnia**. [film]
2. **Zaklepanie.** Wystarczy znaleźć się w wolnym regionie, także przejazdem, bez wysiadania. [film] Przelot się nie liczy,
   lądowanie tak. [wniosek]
3. **Zaklepany region jest wasz, ale da się go ukraść.** Rywal, który tylko do niego wjedzie, niczego nie zmienia. [film]
4. **Zadanie i plomba.** Każdy region ma jedno zaklejone zadanie. Drużyna, która trzyma region, ma **jedną próbę**. Gdy się uda,
   region jest zaplombowany i zostaje jej do końca gry. [film]
5. **Kradzież.** Dopóki plomby nie ma, rywal może przyjechać i spróbować tego samego zadania. Gdy mu się uda, przejmuje region i od
   razu go plombuje. [film] Kradzież zmienia wynik o dwa: wam ubywa, jemu przybywa.
6. **Porażka.** Kto nie wykonał zadania, nie może próbować drugi raz. [film] Region zostaje przy tym, kto go trzyma, i czeka na
   rywala. [film] Gdy nie uda się obu drużynom, nikt już go nie zmieni. [wniosek]
7. **Tajemnica.** Treść poznaje tylko drużyna, która otworzyła kopertę w tym regionie. [film] Rywal dostaje sam wynik: „udało się”
   albo „nie udało się”. W filmie gracze blefowali, czy zadanie było trudne.
8. **Otwarte zadanie nie ucieka.** Można je otworzyć wieczorem, wyjechać i wykonać rano. [film] Limit czasu z karty rusza w chwili,
   którą karta wskazuje, na przykład „30 minut od wejścia do sklepu”. [film]
9. **Komunikacja publiczna bez ograniczeń,** a na loty każda drużyna ma stały budżet 4000 dolarów. [film]
10. **Widoczność.** Drużyny widzą swoje pozycje na żywo. [film]
11. **Przerwa nocna** 17:30–7:30. Gra wraca w to samo miejsce. [film]

Dwie proste zasady dają cały wybór: brać szybko wiele słabych regionów czy tracić czas na plomby. W filmie średnie zadanie zajmowało
około 45 minut, a skończyło się wynikiem 10:7 przy 9 i 5 plombach.

### Dwa zestawy

W filmie było 29 krajów i kilka mikropaństw na sześć dni. Zajęto około połowy, dlatego regionów powinno być mniej więcej dwa razy tyle,
ile obie drużyny zdążą odwiedzić.

| | Wyprawa (wartości z filmu) | Miasto [nasze] |
|---|---|---|
| Regiony | powiaty lub województwa, 20–35 | dzielnice lub osiedla, 12–24 |
| Czas gry | 6 dni (do ustawienia od 2) | 5 h |
| Zaklepanie | od razu po wjeździe | po 2 minutach w regionie |
| Limity czasu na kartach | z karty, zwykle 25–60 min | połowa |
| Budżet na skróty | 400 zł | 60 zł |
| Przerwa nocna | 17:30–7:30 | brak |

- **Dwie minuty w Mieście** [nasze] zapobiegają zaklepywaniu dzielnicy, o której róg tramwaj tylko zahacza.
- **Budżet na skróty** [nasze] zastępuje budżet na loty. W Mieście płaci się z niego za taksówki i hulajnogi, na Wyprawie za
  pociągi ekspresowe i samoloty. Kwotę z biletu wpisuje się w aplikacji, a poniżej zera zejść nie można.

## 2. Regiony na mapie

- **Pobieranie.** Aplikacja umie dziś pobrać dzielnice jako miejsca do pytań. Rozszerzam to o dowolny poziom podziału:
  województwa, powiaty, gminy, dzielnice, osiedla. Kreator pokazuje dla każdego poziomu liczbę regionów i zaznacza zalecany.
- **Wybór.** Region wyłącza się dotknięciem, jak dziś stację. Domyślnie odpadają regiony bez żadnego przystanku i te, które leżą w
  obszarze gry mniejszą częścią.
- **Wspólne granice.** Zwykłe upraszczanie zostawia szpary między sąsiadami. Biblioteka, której używamy, ma upraszczanie całego
  podziału naraz, więc granice pozostaną wspólne.
- **Wejście do regionu** wykrywa telefon. Dwa kolejne odczyty muszą wskazywać ten sam region, a niepewność GPS musi być mniejsza niż
  odległość od granicy. W metrze można zaklepać region ręcznie, z dopiskiem „bez GPS”.
- **Europa** [nasze, do decyzji]: gotowy podział na kraje z publicznie dostępnego zbioru Natural Earth, dołączony do aplikacji.
  To wariant najbliższy filmowi i nie wymaga pobierania ciężkich granic.

## 3. Zadania

W filmie każde zadanie napisano dla konkretnego kraju. Nasze muszą pasować do dowolnego regionu, więc karta mówi, czego potrzebuje
(sklep, park, zabytek, przejście podziemne), a aplikacja przydziela ją tylko tam, gdzie OpenStreetMap to pokazuje. Przydział zapada na
starcie i jest tajny. Wszystkie teksty są nasze.

Talia docelowa: 36 kart, żeby starczyło na 35 regionów bez powtórek. Poniżej 24; pozostałe dopiszę w etapie 4 w tych samych grupach.

| # | Zadanie | Potrzebne | Próba kończy się, gdy | Względem filmu |
|---|---|---|---|---|
| 1 | **Dzisiejszy solenizant.** Znajdźcie wydrukowane imię osoby, która ma dziś imieniny. Ekrany się nie liczą. | — | minie 30 min | zostaje |
| 2 | **Pełna forma.** Z 2 m wrzućcie po cukierku do każdego z 12 gniazd formy lub pudełka. Każdy cukierek leci raz. | sklep | skończy się paczka | gofr → forma |
| 3 | **Smak z adresem.** Zjedzcie coś, co ma w nazwie miejscowość lub dzielnicę z obszaru gry. | sklep | minie 30 min | zostaje |
| 4 | **Bukiet na zamówienie.** Aplikacja losuje pięć warunków (kolory, liczba, układ). Bez zrywania z zieleni miejskiej. | kwiaciarnia | minie 30 min od dotknięcia kwiatu | zostaje |
| 5 | **Muzeum jednej minuty.** Wystawa z trzech rzeczy na 1 m². Przez 10 min ma ją minąć pięć osób i żadna nie może przystanąć na dłużej niż 5 s. | park, plac | ktoś przystanie | zostaje |
| 6 | **Orkiestra z plecaka.** Zagrajcie wylosowaną melodię bez instrumentów. Próby do woli, występ jeden. | — | występ nieudany | zostaje |
| 7 | **Dubel.** Nagrajcie minutową scenę z dialogiem, a potem powtórzcie ją słowo w słowo. Aplikacja pokaże obie obok siebie. | — | pomyłka w tekście | bez nawiązań do programu |
| 8 | **Setka.** Przysiady + działania na kartce + łamańce językowe mają dać 100 w 15 min. | — | minie 15 min | 96 → 100, bez alkoholu |
| 9 | **Bez zegarka.** Zróbcie trzy z pięciu zajęć i podajcie godzinę z błędem do 5 min. Aplikacja chowa zegar. | — | zła godzina | zostaje |
| 10 | **Dwa dwory.** W godzinę podejdźcie do dwóch zabytków i przy każdym wygłoście dekret w koronie z czegokolwiek. | 2 zabytki | minie 60 min | zamki → zabytki |
| 11 | **Sufit artysty.** Narysujcie widok, trzymając kartkę nad głową. Partner, który go nie widział, ma go rozpoznać spośród czterech zdjęć. | — | zły wybór | fresk → widok |
| 12 | **Pod poprzeczką.** Zejdźcie pod ziemię. Jedna kostka to wysokość limbo, druga liczba prób. | przejście podziemne | skończą się próby | zostaje |
| 13 | **Towar bez opisu.** W dużym sklepie znajdźcie produkt, znając tylko jego nazwę. Nie wolno pytać ani szukać w sieci. | duży sklep | minie 25 min | zostaje |
| 14 | **Montaż na ślepo.** Jedna osoba z zasłoniętymi oczami składa papierowy tramwaj, druga ją prowadzi. | — | minie 45 min | klocki → papier |
| 15 | **Zburzcie wiatę.** Z 14 przedmiotów zbudujcie wieżę z „pasażerem” i strąćcie go trzema rzutami. | — | trzeci rzut chybi | gra → rzuty |
| 16 | **Dziesięć rzeczy.** 10 min ciszy: jedna osoba spisuje, druga rysuje. Wszystko z listy ma być na rysunku. Trzy próby, każda kilometr dalej. | — | trzecia próba | zostaje |
| 17 | **Środek regionu.** Dojdźcie pieszo na środek ciężkości regionu z dokładnością do 100 m. | — | minie 45 min | nasze, sprawdza GPS |
| 18 | **Jedną nogą.** Stańcie na granicy dwóch regionów tak, by każda noga była w innym. | — | minie 40 min | nasze, sprawdza GPS |
| 19 | **Dwa krańce.** Zdjęcia przy najbardziej wysuniętych na północ i południe przystankach regionu. | — | minie 60 min | nasze, sprawdza GPS |
| 20 | **Przesiadka idealna.** Trzy różne środki transportu w regionie, każda przesiadka poniżej 5 min. | 2 środki | dłuższa przerwa | nasze |
| 21 | **Lektor linii.** Nagrajcie zapowiedź dziesięciu kolejnych przystanków bez pomyłki i bez patrzenia. | — | trzecia próba | nasze |
| 22 | **Zgodne głosy.** Zapytajcie nieznajomych o najlepsze miejsce w okolicy. Dwie osoby mają wskazać to samo. | — | szósta osoba | nasze |
| 23 | **Legenda z tablicy.** Nauczcie się tekstu z tablicy pamiątkowej i powtórzcie trzy fakty 200 m dalej. | tablica | brak faktu | nasze |
| 24 | **Wycena.** W trzech sklepach zgadnijcie cenę wylosowanego produktu z błędem do 10%. Dwa trafienia z trzech. | sklepy | drugie pudło | nasze |

Średni czas ma być podobny do filmowego, około 45 min na Wyprawie i 20 min w Mieście. Własną talię można wczytać z pliku JSON.

## 4. Ekrany i animacje

W filmie: kolorowe koperty z flagą na tle zębatych promieni, wielkie napisy „zaklepane / ukradzione / udało się”, kłódki na mapie, tabela
z gwiazdkami. **Niczego z tego nie kopiuję.** Pełnią te same role:

| Moment | Nasza wersja | Skąd |
|---|---|---|
| Wjazd do wolnego regionu | stempel kontrolera z nazwą, godziną i kolorem drużyny uderza w mapę, a obrys regionu się barwi | nowe |
| Zaklepał rywal | ten sam stempel w jego kolorze i krótkie powiadomienie | nowe |
| Koperta z zadaniem | list przewozowy: zrywacie sznurek, papier się rozwija | nowe, treść przez `ShowCardAsync` |
| Limit czasu | zegar dworcowy | wspólny z grą „Stacja po stacji” |
| Zadanie udane | szczypce zaciskają ołowianą plombę, a region wypełnia się kolorem | nowe |
| Kradzież | tablica kierunkowa na wagonie przewraca się na wasz kolor, potem plomba | tablica klapkowa Chowanego, przeniesiona do części wspólnej |
| Porażka | rogatka opada, list dostaje stempel „nie doręczono” | jest: `BarrierScene` |
| Wynik | **dwa składy pociągów**: każdy region to wagon, zaplombowany ma widoczną plombę. Dłuższy skład prowadzi | nowe |
| Zmiana prowadzenia | dłuższy skład wyprzedza drugi na sąsiednim torze | nowe |
| Przerwa nocna, zwycięzca | nocny tramwaj, przystanek końcowy | jest |
| Podsumowanie | mapa odtwarza całą grę: regiony zapalają się w kolejności, składy rosną | nowe |

Na mapie cztery stany muszą być rozpoznawalne także bez kolorów: wolny (pusty), zaklepany (obrys i kreskowanie), z nieudaną próbą
trzymającego (kreskowanie i znak „!”), zaplombowany (pełne wypełnienie i plomba).

**Ekrany:** mapa regionów ze składami, karta regionu (kto trzyma, kto już próbował, jakie są stąd granice), zadanie, budżet, dziennik, wyniki.

## 5. Technika

- `TransitGames.Games.RegionClaim` (zasady) i `.Maui` (ekrany), `tests/…RegionClaim.Tests`.
- **Regiony** w `TransitGames.Geo`: katalog regionów z pamięcią podręczną, upraszczanie podziału, wyszukiwanie regionu dla pozycji. Trafiają
  do ustawień gry, więc wszystkie telefony mają identyczne granice.
- **Części wspólne** (opisane dokładniej w planie „Stacja po stacji”): drużyny jako role, pozycje w obie strony, karty zadań, zegar i **oś
  zdarzeń** układana według czasu. Jeśli ta gra powstanie pierwsza, zrobię je tutaj w etapie 1.
- **Dwie drużyny wjeżdżają prawie jednocześnie, jedna bez zasięgu:** decyduje chwila wjazdu na telefonie, poprawiona o różnicę zegarów.
  Spóźniona wiadomość może więc odebrać region, który już wyglądał na zaklepany. Aplikacja pokazuje wtedy, dlaczego.
- **Tajemnica treści:** otwarcie zadania widzą wszyscy, treść i zdjęcia dostaje tylko własna drużyna (serwer to egzekwuje). Przydział kart
  jest jednak w ustawieniach gry, więc ukrywa go aplikacja, a nie serwer. Między znajomymi wystarczy, tak samo działały ukryte cele w Berku.
- Wiadomości: `rc.start`, `rc.enter`, `rc.challenge.open`, `rc.challenge.result`, `rc.budget`, `rc.adjust` (poprawka gospodarza).
- Nowy numer protokołu (dziś 5), wspólny dla trzech gier, jeśli wyjdą w jednym wydaniu.

## 6. Etapy prac

1. **Części wspólne,** jeśli jeszcze ich nie ma: oś zdarzeń, czas serwera, format kart, zegar.
2. **Regiony:** pobieranie dowolnego poziomu, wspólne upraszczanie, wybór w kreatorze, wykrywanie wjazdu. Sprawdzenie na Warszawie,
   Krakowie i na powiatach dwóch województw.
3. **Zasady:** zaklepanie, plomba, kradzież, porażki, budżet, remis, koniec.
4. **Talia:** 36 kart pl/en z warunkami miejsca, przydział do regionów, zadania sprawdzane przez GPS i rozgrywane w aplikacji.
5. **Ekrany.**
6. **Animacje i dźwięki.**
7. **Balans:** symulator dwóch stylów gry: „zaklepuję i jadę dalej” oraz „plombuję wszystko”. Żaden nie powinien wygrywać częściej niż w
   60% gier. Wynik pokażę przed zakończeniem; gdy będzie potrzeba, zmienię czas zadań albo liczbę regionów.
8. **Dokumentacja i próba** na emulatorze z botami, na końcu testy jednostkowe.

Po każdym etapie osobny commit na `main`.

## 7. Ryzyka

- **Nierówny podział.** Osiedla są w OpenStreetMap kompletne tylko w części miast. Kreator pokazuje pokrycie i pozwala narysować
  regiony ręcznie albo podzielić obszar na równe pola.
- **Granice i GPS.** Przy samej granicy pozycja skacze. Stąd dwa odczyty i zapas; sporne wejście poprawia gospodarz.
- **Duże regiony na skraju** kuszą mniej niż małe w centrum. Remis rozstrzyga powierzchnia, co trochę to równoważy.
- **Ciężkie dane.** Powiaty kilku województw to dziesiątki granic. Pobieram je kawałkami i zapamiętuję; w razie porażki można wczytać GeoJSON.
- **Wartości „Miasta” są obliczone,** nie sprawdzone w terenie.

## 8. Decyzje

1. **Nazwa** „Zaklepane” (ang. *Dibs*) — może być?
2. **Pozycje w obie strony** (proponuję, jak w filmie). To odstępstwo od dotychczasowej zasady widoczności jednostronnej.
3. **Podział na kraje Europy** dołączony do aplikacji: tak (proponuję, mały koszt) czy zostajemy przy Polsce i miastach?
4. **Budżet na skróty:** taksówki i ekspresy w ramach kwoty (proponuję) czy całkowity zakaz?
