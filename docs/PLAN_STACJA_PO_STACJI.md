# Plan: „Stacja po stacji” (przyjęty 2026-12-30, wdrożony; odstępstwa w DECISIONS.md)

Dwie drużyny jeżdżą koleją i kładą żetony na stacjach. Przejechać można tylko przez własne stacje, więc żetony są
jednocześnie punktami, murem i paliwem. Wygrywa drużyna, która na koniec trzyma więcej stacji.

Źródło: osiem odcinków z folderu wskazanego przez użytkownika (plansze z zasadami, wszystkie pokazane karty, tablice wyników,
zapis mowy) oraz obecny kod. Oznaczenia: **[film]** — powiedziane lub pokazane wprost, **[wniosek]** — wynika z przebiegu,
**[nasze]** — moja propozycja.

To jeden z trzech niezależnych planów. Proponuję zacząć od tej gry: korzysta ze stacji, które aplikacja już umie pobrać,
i nie potrzebuje granic regionów.

## 1. Zasady docelowe

1. **Cel.** Po upływie czasu wygrywa drużyna z większą liczbą stacji. [film] Przy remisie decyduje liczba żetonów, potem
   liczba wykonanych zadań. [nasze]
2. **Start.** Wszyscy ruszają z jednego miejsca, każda drużyna ma 50 żetonów. [film]
3. **Zajęcie stacji.** Trzeba tam być. Na wolnej stacji kładzie się od 1 do 5 żetonów. Stację rywala przejmuje ten, kto położy
   więcej niż on. [film]
4. **Limit przewagi: 5.** Nie można trzymać stacji przewagą większą niż pięć żetonów. [film] Przejęcie stacji bronionej
   trójką kosztuje więc od 4 do 8. Położone żetony nie wracają. [wniosek] Własną stację można wzmocnić, gdy się na niej jest. [film]
5. **Przejazd tylko przez swoje.** Podróż jest darmowa, ale każda mijana stacja musi należeć do was. Po drodze trzeba położyć na
   niej co najmniej jeden żeton albo ją przejąć. [film] Dotyczy to też pociągów, które na stacji nie stają. [film]
   Mocno obsadzona linia potrafi całkowicie zamknąć rywalowi drogę. [film]
6. **Bankructwo.** Bez żetonów można jeździć tylko po własnych stacjach. Drużyna ze stanem zero może jednak przejechać przez teren
   rywala: niczego nie przejmuje, a na każdej stacji wypłaca rywalowi jego przewagę i schodzi na minus. [film] To wyjście awaryjne,
   żeby nikt nie utknął. W filmie raz rozważono je jako podstęp, a w finale naprawdę użyto. Na minusie nie da się też zajmować
   wolnych stacji. [wniosek]
7. **Zadania** leżą na mapie. Widać miejsce, rodzaj i nagrodę, a treść dopiero na miejscu. [film]
   Na początku są trzy, a każde wykonane odsłania dwa nowe. [film]
8. **Porażka.** Ta drużyna nie może już próbować. Zadanie zostaje, a nagroda dla rywala rośnie o połowę (40 → 60, 8 → 12 za
   odpowiedź). [film] Gdy nie uda się obu drużynom, zadanie znika [film, z mapy], a na jego miejsce pojawia się jedno nowe. [nasze]
9. **Widoczność.** Obie drużyny widzą swoje pozycje, liczbę stacji i żetonów. [film] Dzięki temu można blefować: w finale obie
   strony czekały, aż ruszy się ta druga.
10. **Przerwa nocna** trwa 14 godzin, gra wraca o 7:30 dokładnie w to samo miejsce. [film]

### Cztery rodzaje zadań

| Rodzaj | Co daje | Przykład z filmu |
|---|---|---|
| **Stała nagroda** | 20–110 żetonów, zależnie od trudności i odległości | przejście po kamieniach z pamięci: 40 |
| **Obstaw wynik** | sami deklarujecie poziom; nagroda = poziom × stawka, a poniżej deklaracji nic | 8 za każdą odpowiedź w quizie |
| **Mnożnik** | dopłata w procentach waszego stanu | +45% |
| **Kradzież** | procent żetonów rywala | 45–50% |

Mnożnik i kradzież są sercem strategii: pierwszy każe najpierw zarobić, druga karze za trzymanie zapasu. W filmie drużyny
rozrzucały żetony po stacjach, gdy tylko rywal zbliżał się do kradzieży.

### Dwa zestawy

W filmie były 243 stacje na pięć dni, a na koniec 217 zajętych. Liczby skaluję więc do liczby stacji, a nie do czasu.

| | Wyprawa (wartości z filmu) | Miasto [nasze] |
|---|---|---|
| Sieć | kolej w jednym lub kilku województwach, 120–250 stacji | metro, kolej i wybrane tramwaje, 40–80 stacji |
| Czas gry | 5 dni (do ustawienia od 2) | 5 h |
| Żetony na start | 50 | 1/5 liczby stacji, co najmniej 10 |
| Największa przewaga | 5 | 3 |
| Nagrody stałe | 20–110 | przeliczone: nagroda × liczba stacji / 243, co najmniej 4 |
| Mnożnik / kradzież | 45% / 50% | 45% / 50% |
| Zadania na mapie | 3 na start, bez górnego limitu | 3 na start, najwyżej 8 |
| Limity czasu w zadaniach | z karty | połowa |
| Przerwa nocna | 17:30–7:30 | brak |

Przy 60 stacjach daje to 12 żetonów na start i nagrody od 5 do 27. Aplikacja pokaże w kreatorze przeliczone wartości.

## 2. Sieć i przejazdy w aplikacji

- **Stacje** pochodzą z obecnego kreatora. Dochodzi **kolejność stacji na liniach** z OpenStreetMap (przebieg linii: same
  przystanki, bez torów, więc dane są lekkie).
- **Pociąg pospieszny** tworzyłby skrót omijający stacje. Usuwam każde połączenie A–D, jeśli istnieje droga A–B–C–D o podobnej długości.
- **Pilnowanie przejazdu.** Telefon widzi, że zbliżacie się do następnej stacji, i pyta o żetony: „Za chwilę Ochota: 1 żeton?”.
  Włącznik **„Kładź po 1 na każdej mijanej”** robi to sam. [nasze]
- **Bez zasięgu GPS** (metro) wybiera się stację z listy następnych na linii. Rywal widzi przy niej dopisek „bez GPS”.
- **Kalkulator trasy** [nasze]: dotykacie celu, a aplikacja pokazuje najtańszą drogę w żetonach i mówi, czy was na nią stać.
  W filmie gracze liczyli to na kartce.
- **Poza siecią** (pieszo, autobusem do zadania) chodzi się za darmo i niczego się nie zajmuje.
  [nasze: autobus nie może służyć do omijania stacji sieci]
- **Gdy brakuje danych o liniach,** gra działa na samych punktach: bez kalkulatora i bez rysowanych linii.

## 3. Zadania

Karty z filmu opisują konkretne miejsca na jednej wyspie. Nasze muszą działać wszędzie, dlatego każda karta ma **rodzaj
miejsca**, a aplikacja dobiera prawdziwe miejsce z OpenStreetMap, najwyżej 1 km od stacji sieci. Wszystkie teksty są nasze.

Talia na start: 30 kart (18 stałych, 6 „obstaw wynik”, 3 mnożniki, 3 kradzieże). Nagrody jak dla Wyprawy.

### Stała nagroda

| # | Zadanie | Miejsce | Nagroda | Względem filmu |
|---|---|---|---|---|
| 1 | **Tablica z pamięci.** Jedna osoba przez 2 min czyta tablicę informacyjną, druga zadaje z niej 5 pytań. Potrzebne 4. | park | 30 | ta sama trudność co ptaki |
| 2 | **Dwanaście kroków.** Aplikacja na 2 min pokazuje drogę po płytach. Trzeba ją przejść bez błędu, jedna próba. | plac | 40 | ta sama mechanika |
| 3 | **Pięć ogonów.** W godzinę sfotografujcie psa: na smyczy, w ruchu, leżącego, większego od plecaka i dwa naraz. | park | 25 | koty → psy |
| 4 | **Trzy przystanki.** Bilet jest pod jednym z trzech miejsc. Wybieracie, aplikacja odsłania puste, można zmienić wybór. | dowolne | 30 | ta sama zagadka |
| 5 | **Ślepa bułka.** Z zasłoniętymi oczami rozpoznajcie trzy wypieki z jednej piekarni. | piekarnia | 40 | degustacja |
| 6 | **Sam w kadrze.** 10 min nagrania osoby stojącej 150 m dalej; nikt inny nie może wejść w kadr. | park | 50 | łagodniejsze |
| 7 | **Pora karmienia.** W 20 min nagrajcie jedzące zwierzę. Nie wolno go karmić. | park, zoo | 30 | zostaje |
| 8 | **Dwa spisy.** Każdy osobno liczy okna wskazanego budynku. Różnica do 10%. | dowolne | 40 | meduzy → okna |
| 9 | **Ciepło, zimno.** Znajdźcie wskazany pomnik; aplikacja mówi tylko „bliżej” albo „dalej”. 45 min. | pomnik | 50 | szukanie rzeźby |
| 10 | **Szyfr konduktora.** Odgadnijcie układ czterech kolorowych biletów w siedmiu próbach (gra w aplikacji). | dowolne | 40 | ta sama łamigłówka |
| 11 | **Miara z człowieka.** Oszacujcie odległość między dwoma punktami, mierząc tylko własnym ciałem. Błąd do 15%. | dowolne | 40 | zostaje |
| 12 | **Kto jest kim.** Cztery zdjęcia przedmiotów mają pasować do czterech graczy; druga osoba zgaduje wszystkie. | dowolne | 40 | bez festiwalu |
| 13 | **Mural na słowo.** Jedna osoba opisuje szczegół, druga musi go znaleźć. Jedna poprawka. | centrum | 50 | podobne |
| 14 | **Z dwóch brzegów.** Stańcie na końcach kładki i zagrajcie w papier, kamień, nożyce. Musi wygrać osoba od północy; inaczej 30 min czekania. | kładka, most | 50 | wieże → brzegi |
| 15 | **Ostatni odjazd.** Podajcie bez telefonu godzinę ostatniego kursu trzech linii. | dworzec | 20 | nasze |
| 16 | **Trzy piętra.** Zróbcie zdjęcia tego samego punktu z trzech różnych wysokości. | punkt widokowy | 55 | nasze |
| 17 | **Alfabet peronu.** W 30 min sfotografujcie litery nazwy tej stacji, każdą z innego napisu. | stacja | 70 | nasze |
| 18 | **Koniec linii.** Dojedźcie na ostatnią stację linii i wróćcie tym samym składem. | koniec linii | 90–110 | nagroda za odległość |

### Obstaw wynik

| # | Zadanie | Stawka | Względem filmu |
|---|---|---|---|
| 19 | **Gorące siedzenie.** Ile odpowiedzi w 60 s? Pytania tworzy aplikacja ze stacji („która leży dalej na północ?”), więc nie da się ich znać. | 8 | quiz bez cudzych pytań |
| 20 | **Zegar w głowie.** Zadeklarujcie minuty i zatrzymajcie stoper bez patrzenia. Błąd do minuty. | 5 za minutę | zostaje |
| 21 | **Wieża na spacerze.** Ile puszek w stosie przeniesiecie 60 m? | 20 | zostaje |
| 22 | **Rzut do czapki.** Ile z 20 rzutów z 3 m trafi? | 3 | kulki → rzut |
| 23 | **Prognoza ruchu.** Ile pojazdów komunikacji minie was w 20 min? | 2 | małpy → pojazdy |
| 24 | **Znaki z kamyków.** Ile rysunków z 50 kamyków odgadnie partner? Muszą być wszystkie. | 13 | zodiak → znaki |

### Mnożniki i kradzieże

| # | Zadanie | Efekt | Względem filmu |
|---|---|---|---|
| 25 | **Siedem przystanków.** Jednym słowem naprowadzacie partnera na nazwę stacji. Potrzebne 5 z 7. | +45% | kolory → stacje |
| 26 | **Bączek z drobiazgów.** Zbudowany bączek ma się kręcić 30 s. Jedna oficjalna próba. | +45% | zostaje |
| 27 | **Ten sam kadr.** Zróbcie zdjęcie w miejscu starej fotografii z tablicy, z tego samego punktu. | +45% | nasze |
| 28 | **Obserwatorzy.** Z punktu widokowego znajdźcie i sfotografujcie partnera na dole w 5 min. | kradzież 50% | zostaje |
| 29 | **Cicha kasa.** Kupcie bilet do wylosowanej stacji bez słowa i bez pisania. | kradzież 50% | nasze |
| 30 | **Bieg przez perony.** Dotknijcie tabliczek wszystkich peronów stacji w limicie zależnym od jej wielkości. | kradzież 50% | nasze |

Kradzieże leżą przy dużych stacjach, żeby dało się o nie walczyć. Własną talię można wczytać z pliku JSON, tak jak w Berku.

## 4. Ekrany i animacje

W filmie: granatowa koperta z wartością na tle promieni, biała kartka z treścią, linia gruba od żetonów, trójkąty i kwadraty
z rodzajami zadań, tabela „stacje / żetony”, na koniec wykres całej gry. **Niczego z tego nie kopiuję.** Pełnią te same role:

| Moment | Nasza wersja | Skąd |
|---|---|---|
| Stan sieci | pulpit dyspozytora: ciemny schemat linii, przy każdej stacji od 1 do 5 zapalonych lampek w kolorze drużyny | nowe |
| Zajęcie stacji | żeton wpada w kasownik, lampki zapalają się jedna po drugiej, a odcinek linii się rozświetla | nowe, z `PunchScene` |
| Przejęcie | tabliczka z nazwą stacji obraca się na kolor drużyny | nowe |
| Seria stacji w trasie | krótki błysk na mapie i cichy stuk, bez zatrzymywania gry | nowe |
| Nowe zadanie | na mapie wyskakuje semafor; tarcza pokazuje rodzaj: liczba, „?”, „×”, „⇄” | nowe |
| Treść na miejscu | bilet wysuwa się z automatu | jest: `ShowCardAsync` |
| Obstaw wynik | dźwignia nastawni: przesuwacie ją, a obok rośnie stos żetonów | nowe |
| Limit czasu | zegar dworcowy na dole ekranu, ostatnia minuta na czerwono | nowe, przyda się wszystkim grom |
| Udane zadanie | dziurkacz i licznik żetonów w górę | jest |
| Porażka | rogatka opada, na tabliczce nagroda skacze o połowę | jest: `BarrierScene` |
| Mnożnik | bębny licznika kręcą się do nowej wartości | nowe |
| Kradzież | zwrotnica przestawia się i wagonik z żetonami zmienia tor; rywal widzi to samo od swojej strony | nowe |
| Bankructwo | lampki gasną, a przy każdej mijanej stacji żetony spadają na tor rywala | nowe |
| Przerwa nocna | nocny tramwaj | jest |
| Koniec | **wykres ruchu**: linie obu drużyn rosną w czasie jak w kolejowym rozkładzie graficznym, z zaznaczonymi zadaniami | nowe |

Animacje mają trwać najwyżej półtorej sekundy, gracze są w biegu. Zajęcie stacji w trasie nigdy nie zasłania mapy.

**Ekrany:** mapa sieci z tabelą wyników, karta stacji z wyborem przewagi, karta zadania, kalkulator trasy, dziennik, wyniki.

## 5. Technika

### Części wspólne dla trzech nowych gier

Robi je pierwsza wdrażana gra, następne z nich korzystają.

| Część | Po co | Gdzie |
|---|---|---|
| **Drużyny** | role `team-1` i `team-2` wybierane przy dołączaniu; kilka telefonów w drużynie. Kreator i dołączanie już to obsługują. | moduł gry |
| **Wzajemna widoczność** | dwie reguły w `LocationSharingPolicy`, po jednej w każdą stronę. Serwer bez zmian. | moduł gry |
| **Wspólna oś zdarzeń** | patrz niżej | Core |
| **Karty zadań** | wspólny format JSON, teksty pl/en, limit czasu, liczba prób, rodzaj miejsca | Core |
| **Zegar i pasek zadania** | odliczanie na ekranie i w powiadomieniach | UI |

**Oś zdarzeń to najważniejsza decyzja techniczna.** W Berku i Chowanym o stanie decyduje zawsze jeden telefon. Tutaj obie drużyny
grają równocześnie i mogą położyć żetony na tej samej stacji, jedna z nich bez zasięgu. Gdyby każdy telefon stosował wiadomości w
kolejności dotarcia, stany by się rozjechały. Dlatego:

- stan gry powstaje z listy zdarzeń ułożonej według czasu, a przy równym czasie według identyfikatora;
- zdarzenie, które dotarło spóźnione, trafia na swoje miejsce i stan przelicza się od nowa;
- jeśli przez to czyjś ruch przestaje być możliwy (stacja była już droższa), jest odrzucany, żetony wracają, a drużyna dostaje komunikat;
- nowe zadania wynikają z tasowania ustalonego identyfikatorem gry, więc każdy telefon odsłania te same karty bez pytania o zgodę;
- telefony korygują swoje zegary o różnicę względem serwera. To jedyna zmiana na serwerze: podaje swój czas.

### Projekty i wiadomości

- `TransitGames.Games.StationControl` (zasady) i `.Maui` (ekrany), `tests/…StationControl.Tests`.
- `TransitGames.Geo`: przebieg linii z OpenStreetMap, sąsiedztwo stacji, najtańsza droga.
- Wiadomości: `sc.start`, `sc.claim`, `sc.challenge.open`, `sc.challenge.result`, `sc.toll` (przejazd na minus), `sc.adjust` (poprawka gospodarza).
- Nowy numer protokołu (dziś 5): starsza aplikacja nie zrozumie gry, więc serwer trzeba przebudować przed wydaniem.

## 6. Etapy prac

1. **Części wspólne:** oś zdarzeń z testem „dowolna kolejność dotarcia daje ten sam stan”, czas serwera, format kart.
2. **Sieć:** przebieg linii, sąsiedztwo, usuwanie skrótów, najtańsza droga. Sprawdzenie na prawdziwych danych dwóch miast i województwa.
3. **Zasady:** zajmowanie, przewaga, bankructwo, zadania, cztery rodzaje nagród, koniec i remis.
4. **Talia:** 30 kart pl/en, dobór miejsc, zadania rozgrywane lub sprawdzane w aplikacji (2, 4, 9, 10, 11, 19, 20, 25).
5. **Ekrany:** mapa, karta stacji, zadanie, kalkulator, automatyczne kładzenie żetonów.
6. **Animacje i dźwięki.**
7. **Balans:** symulator na prawdziwej sieci. Mierzy, ile stacji zostaje wolnych, ile razy zmienia się prowadzenie, jak często kradzież
   rozstrzyga grę i czy zamknięcie linii nie kończy gry za wcześnie. Wyniki pokażę przed zakończeniem.
8. **Dokumentacja i próba** na emulatorze z botami w obu drużynach, na końcu testy jednostkowe.

Po każdym etapie osobny commit na `main`.

## 7. Ryzyka

- **Dane o liniach bywają niepełne.** Dlatego gra ma tryb samych punktów, a gospodarz może poprawić sąsiedztwo na mapie.
- **GPS w metrze nie działa.** Lista następnych stacji zastępuje pozycję, a uczciwość widać w dzienniku.
- **Mała sieć może się zablokować.** Przy 40 stacjach jedna obsadzona linia odcina pół miasta. Stąd przewaga 3 zamiast 5 i symulacja.
- **Zadania terenowe zależą od pory i pogody.** Zamiast utkniętego zadania gospodarz może je wymienić za zgodą obu drużyn.
- **Wartości „Miasta” są obliczone,** nie sprawdzone w terenie. Potrzebna będzie próbna gra.

## 8. Decyzje

1. **Nazwa** „Stacja po stacji” (ang. *Station by Station*) — może być?
2. **Pozycje w obie strony.** W dotychczasowych grach ustaliliśmy widoczność jednostronną. Tu obie drużyny muszą się widzieć, bo na tym
   opiera się strategia. Proponuję włączyć ją tylko w nowych grach.
3. **Bankructwo:** jazda na minus z wypłatą dla rywala (proponuję, jak w filmie) czy twardy zakaz jazdy bez żetonów?
4. **Dwie drużyny** (proponuję, tak jest zbalansowana) czy od razu do czterech?
