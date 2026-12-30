# Plan: „Rajd przez regiony” (przyjęty, wdrożony)

> Gra powstała 2026-12-30. Odstępstwa od planu są w [DECISIONS.md](DECISIONS.md), sekcja „Rajd przez regiony”.

Dwie drużyny ścigają się komunikacją z jednego końca obszaru na drugi. Z żadnego regionu nie wolno wyjechać, dopóki nie wykona się w nim
zadania ze wspólnej tablicy. Za zadania dostaje się karty, a karty dają ekspresy, przepustki i kłopoty dla rywala. Wygrywa ten, kto
pierwszy dotrze do mety.

Źródło: osiem odcinków z folderu wskazanego przez użytkownika (plansze z zasadami, wszystkie pokazane zadania, 92 karty odczytane z
losowań, zapis mowy) oraz obecny kod. Oznaczenia: **[film]** — powiedziane lub pokazane wprost, **[wniosek]** — wynika z przebiegu,
**[nasze]** — moja propozycja.

To jeden z trzech niezależnych planów i największy z nich. Proponuję zrobić tę grę na końcu: potrzebuje regionów z gry „Zaklepane” i
wspólnej osi zdarzeń, a do tego dokłada tajne karty.

## 1. Zasady docelowe

1. **Cel.** Wygrywa drużyna, która pierwsza dotrze na stację końcową **i ma odblokowany ostatni region**. [film]
   Start i meta leżą na przeciwnych krańcach obszaru.
2. **Zamknięty region.** Nie wolno opuścić regionu, dopóki drużyna go nie odblokuje. [film] Dotyczy to także regionu, przez który tylko
   się przejeżdża. [film] Każda drużyna odblokowuje regiony dla siebie.
3. **Wspólna tablica pięciu zadań.** Wykonanie dowolnego z nich odblokowuje region, w którym się jest. Zadanie znika dla obu drużyn, a na
   jego miejsce losuje się nowe. [film] Rywal może więc zabrać wam zadanie sprzed nosa.
4. **Nagroda.** Trudność zadania to liczba kart od 1 do 6. Tyle kart się dobiera, ale **zatrzymuje się jedną**, reszta wraca do talii. [film]
5. **Ekspres tylko z kartą.** Zwykłe pociągi, autobusy, promy są bez ograniczeń. Najszybsza kolej wymaga karty. Samoloty są wykluczone. [film]
6. **Taksówka** tylko do zadania, tylko gdy jest co najmniej o 40% szybsza od komunikacji, i trzeba wrócić tam, gdzie się wsiadło. [film]
7. **Nieudana próba** nie przekreśla zadania. Trzeba odczekać czas z karty, zwykle 5–45 minut. [film] Wyjątkiem są zagadki z jedną próbą. [film]
8. **Przerwa nocna** 19:00–7:00. Gra wraca w to samo miejsce. Kto dojeżdża później, zaczyna rano później o tyle samo. [film]
9. **Poranna wymiana.** Każda drużyna wskazuje trzy zadania do usunięcia. Znikają tylko te, które wskazały **obie**. [film]
   To mała gra w blef: w filmie jedna z drużyn głosowała tak, by ukryć, na czym jej zależy.
10. **Widoczność.** Drużyny widzą swoje pozycje. [film] Karty na ręce są tajne. [film]
11. **Ręka** mieści pięć kart. [film: pięć pól na planszy i słowa „pełna ręka”] Nadmiar trzeba zagrać albo odrzucić. [film]

### Dwa zestawy

| | Wyprawa (wartości z filmu) | Miasto [nasze] |
|---|---|---|
| Regiony na trasie | 12–20 powiatów (w filmie około 20 regionów) | 6–10 dzielnic lub osiedli |
| Czas | 7 dni, do ustawienia od 2 | 6 h |
| Szybka kolej | pociągi ekspresowe i pospieszne | metro i kolej |
| Karty ekspresu | 30, 45, 60 min | 10, 15, 20 min |
| Przerwa po nieudanej próbie | z karty | jedna trzecia, co najmniej 3 min |
| Przerwa nocna | 19:00–7:00 | brak |
| Wymiana zadań | co rano | co 90 min |
| Gdy nikt nie dotrze na czas | — | wygrywa ten, komu zostało mniej regionów, potem mniej kilometrów |

## 2. Karty

Skład talii odtwarzam z 92 kart, które udało się odczytać z losowań w filmie. Proporcje to serce balansu, więc je zachowuję.

| Rodzaj | Udział w filmie | Nasza talia (60 kart) |
|---|---|---|
| Ekspres | 29% | 18 |
| Przepustka (odblokowanie bez zadania) | 28% | 17 |
| Utrudnienie dla rywala | 29% | 17 |
| Zwrot do nadawcy | 4% | 3 |
| Nowy rozkład | 4% | 3 |
| Zwielokrotniona nagroda | 4% | 2 |

Szansa, że wśród dobranych kart będzie co najmniej jedna danego rodzaju (przy proporcjach z filmu):

| Dobrane karty | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|
| Ekspres | 29% | 50% | 65% | 75% | 82% | 88% |
| Przepustka | 28% | 49% | 63% | 74% | 81% | 86% |

Dlatego trudne zadanie za pięć kart kusi, a łatwe za jedną bywa stratą czasu. Takie rozmowy toczyły się w filmie bez przerwy.

### Ekspres i przepustki

- **Ekspres na czas** (30, 45 lub 60 min jazdy) działa z każdego miejsca. **Ekspres z regionu** nie ma limitu czasu, ale trzeba wsiąść w
  regionie spełniającym warunek. [film]
- **Przepustka** otwiera region spełniający warunek, rzadka (3 na 92) każdy. [film]
- **Warunki** liczy aplikacja z mapy. W filmie były to: „rywale już go odblokowali” (najczęstszy), „bez dostępu do morza”, „bez stacji
  szybkiej kolei”, „w danej części kraju”, „nazwa kończy się na…”. Nasze: rywale już go odblokowali; nie leży na skraju obszaru; nie ma
  szybkiej kolei; północna albo południowa połowa; nazwa kończy się na wskazaną literę.
- Warunek „rywale już go odblokowali” pomaga goniącym. Zostaje najczęstszy, bo to naturalne wyrównywanie szans.

### Utrudnienia

Działania są takie jak w filmie, a nazwy i teksty nasze. Klątwy stają się usterkami podróży.

| Nasza nazwa | Działanie | Sztuk |
|---|---|---|
| **Rezerwacja przedziału** | Wybierz odjazd ze swojej stacji. Rywale nie mogą do niego wsiąść. Zostajesz na stacji, aż odjedzie. | 2 |
| **Zmiana toru** | Gdy na tablicę wchodzi nowe zadanie, obejrzyj pięć następnych i podmień je. | 2 |
| **Tor zamknięty** | Nowego zadania na tablicy rywale nie mogą wykonać. | 2 |
| **Pomylony bagaż** | Zabierz rywalom losową kartę. | 1 |
| **Bagaż na wybór** | Obejrzyj rękę rywali i zabierz wybraną kartę. | 1 |
| **Zgubiony bagaż** | Rywale odrzucają losową kartę. | 1 |
| **Przeciekający dach** | Wskaż region bez rywali. Po każdej godzinie spędzonej tam rzucają monetą; reszka zabiera im losową kartę. | 1 |
| **Kontrola biletów** | Zrób zdjęcie co najmniej jednemu rywalowi. Zabierasz całą rękę i odblokowujesz bieżący region. | 1 |
| **Wspólny przedział** | Następny region odblokowany przez rywali otwiera się dla obu drużyn i obie biorą nagrodę. | 1 |
| **Przekierowany ładunek** | Wskaż region bez rywali. Nagrody zdobyte tam trafiają do ciebie. | 1 |
| **Opóźniony ekspres** | Wskaż region. Rywale nie mogą w nim użyć szybkiej kolei. Nie działa tam, gdzie nie ma innej drogi. | 2 |
| **Praktykant** | Następne zadanie rywali możesz powtórzyć w dowolnym regionie i czasie. | 1 |
| **Towarzysz podróży** | Wskaż region. Rywale nie wyjadą z niego, dopóki ty w nim jesteś. | 1 |

- **Zwrot do nadawcy** odbija utrudnienie na tego, kto je zagrał. [film]
- **Nowy rozkład** wymienia całą tablicę; rywale mogą ochronić jedno zadanie. [film]
- **Zwielokrotniona nagroda** (×2 lub ×3) działa w regionie spełniającym warunek i powtarza całe losowanie. Zadanie za pięć kart z ×3 to trzy
  losowania po pięć, a z każdego zostaje jedna karta. [film]

## 3. Zadania

W filmie pokazano 45 zadań. Większość dotyczyła jednego kraju, więc przerabiam je na wykonalne u nas i w mieście. Zachowuję rozkład
trudności: najwięcej zadań za dwie karty, pojedyncze za pięć i sześć.

| Karty | W filmie | Nasza talia (37) |
|---|---|---|
| 1 | 4 | 4 |
| 2 | 21 | 17 |
| 3 | 12 | 9 |
| 4 | 4 | 4 |
| 5 | 3 | 2 |
| 6 | 1 | 1 |

| Karty | Zadanie | Przerwa po porażce | Względem filmu |
|---|---|---|---|
| 1 | **Kaczka na wodzie.** Kamień odbija się co najmniej trzy razy. | 5 min | zostaje |
| 1 | **Pusta sala.** Zamówcie i zjedzcie coś w lokalu, w którym przez cały czas nie ma innych gości. | inny lokal | zostaje |
| 1 | **Sześć smaków.** W godzinę bez telefonu zjedzcie 6 z 8 rzeczy z listy, każdą z innego sklepu. | inna stacja | polska lista |
| 1 | **Cztery psy.** Szczekający, śpiący, jednokolorowy i taki, który sam podejdzie. | — | koty → psy |
| 2 | **Lista podróżnika.** W godzinę bez telefonu znajdźcie 8 z 10: kapliczka, mural, studzienka z herbem, stół do szachów, paczkomat… | inna stacja | polska lista |
| 2 | **Butelka ze źródła.** Napełnijcie butelkę z publicznego zdroju i postawcie ją rzutem na sztorc. | 5 min | słynne źródła → zdroje |
| 2 | **Zagadka pod mostem.** Odpowiedzcie na zagadkę, stojąc pod mostem dłuższym niż 200 m. | brak drugiej próby | nasze zagadki |
| 2 | **Ptak okolicy.** Sfotografujcie wylosowany pospolity gatunek i potwierdźcie go aplikacją do ptaków. | — | zostaje |
| 2 | **Ranking smaków.** Partner z zasłoniętymi oczami ustawia trzy lokalne produkty w kolejności, którą przewidzieliście. | 30 min | połączone trzy zadania |
| 2 | **Głos miejsca.** Nagrajcie dźwięk, z którego znana jest okolica. Nie możecie go sami wywołać. | — | zostaje |
| 2 | **Trzy przymiotniki.** Każdy opisuje zapach miejsca trzema słowami. Jedno musi się powtórzyć. | 30 min | zostaje |
| 2 | **Bezludny peron.** Wysiądźcie tam, gdzie nikt inny nie wysiada, i wsiądźcie tam, gdzie nikt nie wsiada. | — | zostaje |
| 2 | **Czoło pociągu.** Zdjęcie jadącego pociągu prostopadle do toru, z widocznym przodem. Jedno na pociąg, z bezpiecznego miejsca. | następny pociąg | zostaje |
| 2 | **Zieleń maskuje.** Partner chowa się w zieleni. Rywale mają 5 min, by wskazać ćwiartkę zdjęcia. | 30 min | widzowie → rywale |
| 2 | **Kryjówka na czas.** Schowajcie się tak, by partner szukał wylosowaną liczbę minut (2–10), ±1. | 10 min | zostaje |
| 2 | **Danie okolicy.** W godzinę znajdźcie regionalne danie bez nawigacji i zjedzcie kęs. | inna stacja | zostaje |
| 2 | **Trzy na pięć.** Trafcie trzy z pięciu rzutów w lokalu z rzutkami, kulami lub koszem. | 10 min | klatka do baseballu |
| 2 | **Ślepy kurs.** Partner z zasłoniętymi oczami ma w 40 s dotknąć plecaka 10 m dalej. Wolno powiedzieć trzy słowa. | 10 min | bez arbuza |
| 2 | **Obcy statyw.** Znajdźcie kogoś, kto nagrywa ze statywu. Zdjęcie tylko z daleka, bez twarzy. | — | zostaje |
| 2 | **Wiek budynku.** Po 15 min oglądania zabytku podajcie stulecie. | inny zabytek | rodzaj ochrony → wiek |
| 2 | **Karta z podróży.** Zdobądźcie pieczątkę turystyczną. | — | karty zapór → pieczątki |
| 3 | **Przeprawa.** Opuśćcie region promem, tramwajem wodnym albo pieszą kładką nad rzeką. | — | zostaje |
| 3 | **Domek przed domem.** Dwupiętrowy domek z kart przed zabytkowym domem. | 30 min | zostaje |
| 3 | **Policz językiem.** Partner z zasłoniętymi oczami liczy ziarna w ustach (3–20). | 10 min | zostaje |
| 3 | **Widziany z góry.** Z wieży, kolejki lub wzgórza wypatrzcie partnera, który stanął w losowej odległości. | zamiana ról | zostaje |
| 3 | **Sekretny punkt.** Aplikacja wybiera miejsce w parku. Macie 10 min bez mapy; każda minuta spóźnienia to 5 min czekania. | — | bez cudzych miejsc |
| 3 | **Dzikie spotkanie.** Sfotografujcie dzikie zwierzę większe od gołębia. | — | małpa i jeleń |
| 3 | **Pięć pięknych rzeczy.** Na punkcie widokowym każdy spisuje pięć. Trzy muszą się zgadzać. | 30 min | zostaje |
| 3 | **Rysunek zabytku.** Rywale wskazują go wśród czterech nazw. | 30 min | widzowie → rywale |
| 3 | **Rzecz z zagadki.** Najpierw wskazówka, potem nazwa. Minuta na znalezienie. | 15 min | nasze wskazówki |
| 4 | **Kustosz.** Po 20 min w muzeum odpowiedzcie na 8 z 10 pytań partnera o eksponaty. | 20 min | lista światowa → muzeum |
| 4 | **Skarb brzegu.** Znajdźcie muszlę albo kamień z dziurą. | — | małż |
| 4 | **Słowo w słowo.** Minuta tekstu z tablicy lub pomnika z pamięci, na miejscu. | 45 min | bez cudzych filmów |
| 4 | **Trzy osoby w kadrze.** Ustawcie telefon tak, by w ciągu 60 s w kadr weszły dokładnie trzy osoby. Nagranie z daleka, kasowane po sprawdzeniu. | bez przerwy | zostaje, bez słynnych widoków |
| 5 | **Pół godziny kibica.** Wejdźcie na dowolny mecz, koncert albo pokaz i zostańcie 30 min. | — | zostaje |
| 5 | **Świat jest mały.** Spotkajcie przypadkiem kogoś znajomego. Umawianie się wyklucza. | — | rozpoznanie przez widza |
| 6 | **Ostatnie światło.** Zobaczcie zachód słońca z punktu widokowego. Gdy są tam obie drużyny, obie biorą nagrodę. | następny dzień | zostaje |

Wykreślam łowienie ryb: u nas wymaga karty wędkarskiej i zezwolenia, a w filmie kosztowało obie drużyny wiele godzin i skończyło się niczym.
Na tablicy zawsze są co najmniej dwa zadania, które da się wykonać w dowolnym regionie. [nasze]

## 4. Ekrany i animacje

W filmie: automat z kapsułkami, fioletowe gwiazdy, tablica zadań z boku, karty z ikonami, klątwy z czaszką i falami, żetony z „X” do głosowania,
wielka godzina nad mapą. **Niczego z tego nie kopiuję.** Pełnią te same role:

| Moment | Nasza wersja | Skąd |
|---|---|---|
| Tablica zadań | tablica odjazdów: pięć wierszy, numer peronu to liczba kart | tablica klapkowa Chowanego, przeniesiona do części wspólnej |
| Zadanie znika, wchodzi nowe | wiersz „odjechał”, klapki przewracają się na nowy | jest, do rozbudowy |
| Nagroda | **taśma bagażowa**: wyjeżdża od 1 do 6 walizek, otwierają się po kolei, zabieracie jedną, reszta odjeżdża | nowe |
| Odblokowanie regionu | szlaban na granicy podnosi się, region się barwi | `BarrierScene` w drugą stronę |
| Próba wyjazdu z zamkniętego regionu | dzwonek i czerwone światła, nazwa ostatniego przystanku przed granicą | nowe |
| Ekspres | smuga świateł i zegar, który odlicza minuty jazdy | nowe |
| Utrudnienie | pomarańczowa plansza z pasami | jest, wspólna z Berkiem |
| Zwrot do nadawcy | paczka zawraca na taśmie | nowe |
| Kradzież karty | dwie identyczne walizki zamieniają się na taśmie | nowe |
| Nowy rozkład | wszystkie klapki kręcą się naraz | jest, do rozbudowy |
| Głosowanie | kasujecie trzy wiersze; te, które skasowały obie drużyny, spadają z tablicy | z `PunchScene` |
| Przerwa nocna | nocny tramwaj | jest |
| Meta | przystanek końcowy i deszcz biletów | jest: `TerminusScene` |
| Podsumowanie | obie trasy rysują się naraz, regiony otwierają się po kolei | nowe |

Na mapie: moja trasa i trasa rywali, regiony odblokowane przez nas (pełny kolor), przez rywali (kreskowanie), przez obie drużyny (jedno i
drugie), bieżący zamknięty region z grubym obrysem oraz flaga mety.

**Ekrany:** mapa, tablica zadań, zadanie, ręka kart, wybór nagrody, głosowanie, „przez jakie regiony prowadzi trasa”, dziennik, wyniki.

## 5. Technika

- `TransitGames.Games.RegionRally` (zasady) i `.Maui` (ekrany), `tests/…RegionRally.Tests`.
- **Z innych planów:** regiony i wykrywanie granicy („Zaklepane”), drużyny, pozycje w obie strony, karty zadań, zegar i oś zdarzeń („Stacja po
  stacji”). Jeśli ta gra powstanie pierwsza, wchodzą one do etapu 1.
- **Tajne karty** to nowość. Wylosowane karty dostaje tylko własna drużyna, a rywal widzi samą liczbę. Pilnuje tego serwer, bo zna odbiorców
  wiadomości „tylko moja drużyna”.
- **Losowanie ze zwracaniem.** Telefon rywala nie może wiedzieć, jakie karty wyszły, więc wspólnej talii bez zwracania nie da się uczciwie
  prowadzić. Każda karta losuje się według stałych proporcji. W filmie niewybrane karty i tak wracały do talii, więc różnica jest niewielka.
- **Zabieranie karty** wymaga odpowiedzi telefonu ofiary: to on losuje albo pokazuje rękę i wysyła kartę. Bez zasięgu karta czeka i
  rozlicza się po powrocie.
- **Tablica zadań** jest jawna i wynika z tasowania ustalonego identyfikatorem gry. Gdy obie drużyny wykonają to samo zadanie prawie
  jednocześnie, decyduje wcześniejszy czas. Druga drużyna i tak odblokowuje region, ale bez nagrody. [nasze]
- **Granica regionu.** Telefon ostrzega na dwa przystanki przed granicą, licząc z pozycji i listy stacji. Wyjazd bez odblokowania nie kończy gry:
  trzeba wrócić na ostatni przystanek, a rywale widzą wpis w dzienniku. [nasze]
- **Głosy** pokazują się dopiero, gdy oddadzą je obie drużyny.
- Wiadomości: `rr.start`, `rr.unlock`, `rr.board`, `rr.draw` (tylko drużyna), `rr.drawn` (liczba), `rr.play`, `rr.reply`, `rr.express`, `rr.vote`,
  `rr.finish`, `rr.adjust`.
- Nowy numer protokołu (dziś 5), wspólny dla trzech gier, jeśli wyjdą w jednym wydaniu.

## 6. Etapy prac

1. **Części wspólne i regiony,** jeśli jeszcze ich nie ma.
2. **Trasa:** wybór startu i mety, lista regionów po drodze, ostrzeganie przed granicą, atrybuty regionów (skraj, szybka kolej, nazwa).
3. **Zasady podstawowe:** odblokowanie, tablica, nagroda, ekspres, przerwy po porażce, meta. Po tym etapie gra działa bez utrudnień.
4. **Karty:** ręka, przepustki, 13 utrudnień, zwrot, nowy rozkład, mnożniki, tajność i zabieranie kart.
5. **Zadania:** 37 pozycji pl/en, 20 zagadek, 20 wskazówek, głosowanie i wymiana.
6. **Ekrany.**
7. **Animacje i dźwięki.**
8. **Balans:** symulator wyścigu. Sprawdza, jak często wygrywa drużyna, która prowadziła w połowie trasy (cel: 60–70%), ile regionów mija się
   z przepustką i czy żadne utrudnienie nie rozstrzyga gry samo. Wyniki pokażę przed zakończeniem.
9. **Dokumentacja i próba** na emulatorze z botami, na końcu testy jednostkowe.

Po każdym etapie osobny commit na `main`.

## 7. Ryzyka

- **Utknięcie.** Na trasie mogą trafić się same zadania niewykonalne w danym miejscu; w filmie zdarzało się to w słabo zaludnionych regionach.
  Stąd gwarancja dwóch zadań „wszędzie”, wymiana i przepustki.
- **Najwięcej zasad z trzech gier.** Utrudnienia dochodzą dopiero w etapie 4, żeby prostsza wersja dała się wcześniej wypróbować.
- **Miasto może być za krótkie.** Przy ośmiu regionach pojedyncza przepustka to ósma część trasy. Symulacja pokaże, czy zmniejszyć jej udział.
- **Zdjęcie rywala** w „Kontroli biletów” zostaje między graczami i jest kasowane razem z grą, jak inne zdjęcia.
- **Bezpieczeństwo:** zadania przy torach i nad wodą mają na karcie wyraźne zastrzeżenie, a taksówka nie może służyć do ścigania się.
- **Wartości „Miasta” są obliczone,** nie sprawdzone w terenie.

## 8. Decyzje

1. **Nazwa** „Rajd przez regiony” (ang. *Region Rally*) — może być?
2. **Pozycje w obie strony** (proponuję, jak w filmie). To odstępstwo od dotychczasowej zasady widoczności jednostronnej.
3. **Utrudnienia od razu** (proponuję) czy najpierw wydanie bez nich?
4. **Limit w Mieście:** po 6 h decyduje liczba pozostałych regionów (proponuję) czy gramy do skutku?
