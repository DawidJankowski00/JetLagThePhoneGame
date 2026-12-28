# Plan: nowy Chowany (zaakceptowany)

Zaakceptowany 2026-12-29 z propozycjami w sekcji 9: zastąpić w całości, tylko online, zdjęcia i dźwięk przez aplikację. Źródło: cztery odcinki (pełne napisy, plansze z zasadami, menu
pytań, tabela klątw) i obecny moduł `HideAndSeek`. Bez finału, którego nie było wśród plików.

Oznaczenia: **[film]** — powiedziane lub pokazane wprost, **[wniosek]** — wynika z przebiegu, **[nasze]** — moja propozycja.

## 1. Zasady docelowe

1. **Gracze i rundy.** Jeden ukrywający, reszta szuka razem. Po znalezieniu ukrywa się następna osoba z kolejki,
   startując z miejsca znalezienia. Wygrywa **najdłuższe pojedyncze ukrycie** w całej grze. [film]
   Gra kończy się wcześniej, gdy nikt nie zdąży już pobić lidera. [film]
2. **Czas na ukrycie:** 2 h 30 min. Potem rusza zegar ukrycia i szukający. [film]
3. **Strefa:** koło o promieniu 800 m (pół mili) wokół miejsca, w którym ukrywający był na koniec czasu ukrycia. Musi w
   niej być stacja. [film] Dziś w aplikacji środkiem jest stacja — to się zmienia.
4. **Pytania** kupują szukający z menu 76 pozycji. Monety dostaje ukrywający. Odpowiedź musi być prawdziwa. [film]
   Każde pytanie można zadać raz na rundę [film: zadane szarzeją]. Monety zaczynają się od zera w każdej rundzie. [wniosek]
5. **Przerwa:** 30 min na kategorię. [film] Precyzyjne jej nie mają. [wniosek: zadawali je co kilka minut]
6. **Czas odpowiedzi:** 5 min, na zdjęcie 20 min. [film] Po przekroczeniu zegar ukrywającego stoi do odpowiedzi. [nasze]
7. **Końcówka:** gdy szukający wejdą do strefy, ukrywający musi być w ostatecznej kryjówce i nie może się ruszyć.
   Zdjęć i zadań nie da się wtedy wykonać — odpowiada „nie mogę”, co zdradza, że są w strefie. [film]
8. **Zakłócenia:** 50 monet za kostkę, dowolna liczba kostek, suma oczek wskazuje pozycję w tabeli; im wyżej, tym gorzej
   dla szukających. [film] Zakłócenie „przed następnym pytaniem” blokuje tylko pytania, nie szukanie. [film]
9. **Lokalizacja:** ukrywający widzi szukających na żywo. [film, tak jest już teraz] Pozycja ukrywającego nigdy nie
   opuszcza jego telefonu; wychodzą tylko odpowiedzi.
10. **Bez Street View** do rozpoznawania zdjęć (zasada honorowa). [film]
11. **Przerwa nocna** 17:30–7:30, wszystkie zegary stoją. [film]

### Dwa zestawy

| | Wyprawa (wartości z filmu) | Miasto [nasze] |
|---|---|---|
| Czas gry | 4 dni | 6 h |
| Czas na ukrycie | 2 h 30 min | 45 min |
| Promień strefy | 800 m | 400 m |
| Przerwa kategorii | 30 min | 10 min |
| Odpowiedź / zdjęcie | 5 / 20 min | 5 / 10 min |
| Przerwa nocna | 17:30–7:30 | brak |
| Zmiana kryjówki | 45 min | 15 min |
| Ceny pytań i kostek | bez zmian | bez zmian |

Ceny są te same w obu zestawach, bo o balansie decyduje liczba pytań przypadająca na kostkę, a nie długość gry.
W filmie ukrywający zarabiali ok. 125–240 monet, zanim ich otoczono, czyli 2–4 kostki. Krótsza przerwa w Mieście
ma dać podobną liczbę pytań w krótszej rundzie. Sprawdzę to symulacją (etap 7).

## 2. Menu pytań (76)

Ceny i liczebność kategorii zostają dokładnie takie jak w filmie, bo to rdzeń balansu.
**Mapa** = aplikacja liczy odpowiedź i sama szarzeje obszar; **Podp.** = aplikacja podpowiada odpowiedź;
**Ręcznie** = ukrywający odpowiada sam. Ukrywający zawsze zatwierdza odpowiedź.

### Porównanie — 16 pytań, 40 monet

| # | Pytanie | Sposób | Względem filmu |
|---|---|---|---|
| 1 | Jesteś na północ czy na południe od nas? | Mapa | zostaje |
| 2 | Jesteś na wschód czy na zachód od nas? | Mapa | zostaje |
| 3 | Jesteś wyżej czy niżej n.p.m.? | Podp. | zostaje |
| 4 | To samo województwo? (Miasto: ta sama dzielnica) | Mapa | kanton → województwo |
| 5 | Ten sam powiat? (Miasto: to samo osiedle) | Mapa | przerobione |
| 6 | Ta sama kraina geograficzna? | Ręcznie | zostaje |
| 7 | To samo najbliższe lotnisko pasażerskie? | Mapa | zostaje |
| 8 | To samo najbliższe duże miasto? (Miasto: ten sam szpital) | Mapa | przerobione |
| 9 | Bliżej czy dalej od granicy państwa? (Miasto: od środka obszaru) | Mapa | nasze |
| 10 | Bliżej czy dalej od najbliższej dużej wody? | Mapa | nasze |
| 11 | Ten sam brzeg głównej rzeki? | Podp. | nasze, zamiast partii politycznej |
| 12 | Twoja miejscowość ma więcej czy mniej mieszkańców? | Ręcznie | zostaje |
| 13 | Jest u ciebie cieplej czy zimniej? | Ręcznie | zostaje |
| 14 | Ta sama pierwsza cyfra kodu pocztowego? (Miasto: dwie cyfry) | Ręcznie | przerobione |
| 15 | Nazwa twojej stacji jest dłuższa czy krótsza niż naszej? | Mapa (stacje) | przerobione |
| 16 | Nazwa twojej stacji jest w alfabecie przed naszą czy po niej? | Mapa (stacje) | nasze |

Rezygnuję z pytania o wyniki wyborów: wymaga corocznie aktualizowanych danych i wprowadza politykę do gry.

### Radar — 10 pytań, 30 monet (wszystkie: Mapa)

- Wyprawa: 30 m, 150 m, 800 m, 1,5 km, 5 km, 8 km, 16 km, 40 km, 80 km, dowolny. To promienie z filmu po przeliczeniu mil.
- Miasto: 30 m, 100 m, 250 m, 500 m, 1 km, 2 km, 3 km, 5 km, 10 km, dowolny.

### Zdjęcie — 14 pytań, 15 monet (Ręcznie)

Każde ma warunek minimalny, żeby nie dało się wysłać nic niemówiącego kadru.

| # | Zdjęcie | Warunek | Względem filmu |
|---|---|---|---|
| 1 | Najbliższa stacja | wycinek 1,5 × 1,5 m, 3 różne elementy poza ścianą | zostaje |
| 2 | Co najmniej pięć budynków w kadrze | widać ich więcej niż same dachy | zostaje |
| 3 | Największa woda w strefie | jeśli się da, 30 m szerokości | zostaje |
| 4 | Najwyższy punkt na horyzoncie | widać linię horyzontu | góra → horyzont |
| 5 | Kościół lub inna świątynia | wejście albo wieża | zostaje |
| 6 | Urząd lub ratusz | wejście | zostaje |
| 7 | Lokal sieciowej gastronomii | okno lub szyld bez adresu | bez nazwy marki |
| 8 | Sklep spożywczy | półka lub wejście | zostaje |
| 9 | Pomnik lub tablica pamiątkowa | co najmniej połowa obiektu | nasze |
| 10 | Pojazd komunikacji zbiorowej | widać numer lub kolor | nasze |
| 11 | Szkoła lub plac zabaw — bez ludzi | ogrodzenie lub budynek | nasze |
| 12 | Najszersza ulica w strefie | obie krawędzie | nasze |
| 13 | Drzewo lub zieleń przy stacji | cała korona | nasze |
| 14 | Coś, czego nie ma w innych miejscowościach | wybór ukrywającego | nasze |

### Zadanie — 12 pytań, 10 monet (Ręcznie)

1. Pięć słów, jedno rymuje się z nazwą twojej miejscowości (Miasto: stacji). *Zostaje — najmocniejsze pytanie filmu.*
2. 30 sekund dźwięku ze stacji. *Zostaje.*
3. Ślad spaceru 800 m po ulicach z co najmniej 6 zakrętami, bez mapy w tle. *Zostaje; ślad robi aplikacja.*
4. Rozmowa wideo do chwili, gdy pokażesz ptaka. *Zostaje; rozmowa poza aplikacją.*
5. Liczba peronów i torów na najbliższej stacji.
6. Godzina najbliższego odjazdu z twojej stacji, bez kierunku.
7. Wyślij rysunek widoku przed tobą zrobiony w 3 minuty.
8. Opisz miejsce trzema przymiotnikami, z których jeden jest nieprawdziwy.
9. Podaj trzy litery z nazwy twojej stacji w dowolnej kolejności.
10. Kup coś lokalnego i pokaż to bez etykiety.
11. Policz pojazdy, które miną cię przez 5 minut.
12. Podaj temat jednego plakatu lub ogłoszenia w zasięgu wzroku.

### Precyzyjne — 24 pytania, 10 monet, bez przerwy

| Pytanie | Sposób | | Pytanie | Sposób |
|---|---|---|---|---|
| 1. Pierwsza litera najbliższej ulicy | Podp. | | 13. Ile kroków do najbliższych schodów? | Ręcznie |
| 2. Kierunek najbliższej ulicy | Podp. | | 14. Czy słyszysz pociąg lub tramwaj? | Ręcznie |
| 3. Ile metrów do najbliższej drogi? | Podp. | | 15. Czy masz nad głową dach? | Ręcznie |
| 4. Ile metrów do skrzyżowania? | Podp. | | 16. Na czym stoisz (nawierzchnia)? | Ręcznie |
| 5. Czy jesteś przy tej samej ulicy co my? | Podp. | | 17. Ile osób widzisz? | Ręcznie |
| 6. Ile minut pieszo do stacji? | Podp. | | 18. Czy widzisz wodę? | Ręcznie |
| 7. Zdjęcie prosto w górę, bez ruszania się | Ręcznie | | 19. Czy widzisz stację? | Ręcznie |
| 8. Zdjęcie twojej twarzy | Ręcznie | | 20. Cena noclegu w najbliższym hotelu, do 50 zł | Ręcznie |
| 9. Zdjęcie ziemi pod nogami | Ręcznie | | 21. Rodzaj kuchni w najbliższej restauracji | Ręcznie |
| 10. Ile pięter ma najbliższy budynek? | Ręcznie | | 22. Najbliższa szkoła: podstawowa czy inna? | Ręcznie |
| 11. Kolor najbliższych drzwi | Ręcznie | | 23. Jesteś wyżej czy niżej niż my? | Podp. |
| 12. Numer domu: parzysty czy nie? | Ręcznie | | 24. Czy widzisz nas teraz? | Ręcznie |

Z filmu zostają 1–8 i 20, pozostałe są nasze: tamtych ikon w menu nikt nie wyjaśnił.

## 3. Zakłócenia i kostki

Szanse zależą od liczby kostek (policzone dokładnie):

| Kostki | Koszt | Średnia suma | Szansa na 17+ | Szansa na 21+ |
|---|---|---|---|---|
| 1 | 50 | 3,5 | 0% | 0% |
| 2 | 100 | 7 | 0% | 0% |
| 3 | 150 | 10,5 | 2% | 0% |
| 4 | 200 | 14 | 24% | 3% |
| 5 | 250 | 17,5 | 60% | 22% |
| 6 | 300 | 21 | 85% | 55% |

W filmie padają zdania, że groźnie robi się „około 17”, a przy 300 monetach szansa na zmianę kryjówki to 50%.
Pasuje do tego próg **21+**. [wniosek; na planszy widać ją przy sumie 24]

| Suma | Zakłócenie (nasza nazwa) | Co muszą zrobić szukający | Względem filmu |
|---|---|---|---|
| 1 | Zgubiony bilet | Przed pytaniem znajdźcie i sfotografujcie kasownik lub biletomat. | nasze |
| 2 | Kontrola | Przed pytaniem 3 min stójcie w miejscu. | nasze |
| 3 | Punktualny odjazd | Jedna osoba włącza stoper, druga klaszcze po 15 s (±0,5 s). Pudło: 10 min przerwy. | to samo wyzwanie |
| 4 | Zapowiedź | Nagrajcie zapowiedź dworcową z nazwą trzech stacji bez pomyłki. | nasze |
| 5 | Wieża z bagażu | Ustawcie wieżę z 5 swoich rzeczy, która stoi 30 s. | nasze |
| 6 | Zły peron | Następne pytanie tylko z innej stacji lub przystanku. | nasze |
| 7 | Rzut na peron | Traficie z 4,5 m papierową kulką w czapkę. Pudło: 5 min przerwy. | bezpieczniejsza wersja rzutu |
| 8 | Toczący się bagaż | Jednym ruchem potoczcie okrągły przedmiot na 9 m. | ta sama trudność |
| 9 | Prowiant | Kupcie lokalny produkt i ułóżcie z niego nazwę stacji. | podobny czas (ok. 10 min) |
| 10 | Punkt widokowy | Następne pytanie tylko sprzed zabytku. | zamek → zabytek |
| 11 | Mapa z pamięci | Narysujcie linię z 6 stacjami w kolejności bez podglądania. | nasze |
| 12 | Cisza w wagonie | 20 min bez pytań. | nasze |
| 13 | Rynek | Następne pytanie tylko z targowiska lub rynku. | jarmark → rynek, działa cały rok |
| 14 | Remont | Najbliższy przejazd innym środkiem transportu niż ostatni. | nasze |
| 15 | Objazd | Przed pytaniem przejedźcie przystanek w przeciwną stronę. | mamy już dziś |
| 16 | Zerwany kabel | Przez 30 min bez zdjęć i radaru. | nasze |
| 17 | Awaria mapy | 45 min bez podglądu mapy w aplikacji. | nasze |
| 18 | Podwójna taryfa | Następne 3 pytania dają podwójne monety. | nasze |
| 19 | Strajk | 45 min tylko pieszo. | nasze |
| 20 | Zamknięta kasa | 60 min bez pytań, precyzyjne też. | nasze |
| 21+ | **Zmiana kryjówki** | Ukrywający ma 45 min na przeniesienie się; szukający w tym czasie nie pytają. | to samo działanie |

Czasy 12, 16, 17, 19 i 20 w Mieście trwają jedną trzecią. Szczegóły zmiany kryjówki są nasze: zegar ukrycia wtedy stoi, a odpowiedzi
sprzed przenosin zostają na liście, ale przestają szarzyć mapę. Aplikacja egzekwuje blokady pytań, kategorii, mapy i
podwójne monety; reszta jest honorowa, z przyciskiem „Wykonane”.

## 4. Co zostaje z obecnego Chowanego, a co znika

| Zostaje i jest używane dalej | Znika |
|---|---|
| silnik szarzenia mapy, radar, „ta sama dzielnica / najbliższe miejsce” | talia kart i dobieranie za odpowiedzi |
| kategorie miejsc z OpenStreetMap | premie czasowe i karta weto |
| podpowiadanie odpowiedzi z GPS | termometr i macki |
| ukrywający widzi szukających, nie odwrotnie | stałe role i jedna runda na grę |
| | tryb offline (patrz decyzja 2) |

Zapisane gry otwierają się w historii tylko do odczytu, jak w Berku.

## 5. Ekrany i animacje

W filmie: korkowa tablica z żółtymi karteczkami i czerwoną nitką, list gończy, zdjęcia z ramką, scyzoryk z czaszką,
fioletowe kostki, czerwony pasek menu, tabela miejsc. **Niczego z tego nie kopiuję.** Pełnią te same role:

| Moment | Nasza wersja |
|---|---|
| Menu pytań | rozkład jazdy: kategorie to linie w różnych kolorach, wykorzystane pytania „odjechały” |
| Odpowiedź | tablica odjazdów z klapkami przewraca się na odpowiedź |
| Szarzenie mapy | cień przesuwa się przez wykluczoną część, licznik stacji spada |
| Radar | impuls rozchodzi się od szukających i zatrzymuje na promieniu |
| Zdjęcie | wysuwa się ze skrytki bagażowej |
| Kostki | toczą się po peronie, suma wskazuje miejsce na skali 1–21+ |
| Zakłócenie | pomarańczowa plansza z pasami, wspólna z Berkiem |
| Końcówka | światła peronu gasną, zostaje krąg latarki; widzi to tylko ukrywający |
| Nowa runda | obrotnica lokomotywowni zamienia role |
| Tabela wyników | perony 1, 2, 3 z czasami; obecny czas goni rekord na żywo |
| Przerwa nocna i zwycięzca | wspólne z Berkiem |

Dodatkowo „Notatnik szukających”: wszystkie odpowiedzi i zdjęcia w kolejności, z możliwością ręcznego skreślania stacji.

## 6. Dane, zdjęcia, prywatność

- **Zdjęcia i dźwięk w aplikacji.** Serwer dostaje osobne wysyłanie plików (do 2 MB, tylko uczestnicy gry, kasowane z grą).
- **Usuwanie danych zdjęcia.** Telefon zmniejsza zdjęcie i usuwa z niego współrzędne GPS oraz inne dane (EXIF), zanim je wyśle.
  Bez tego zdjęcie zdradzałoby kryjówkę.
- **Końcówkę wykrywa telefon ukrywającego** z pozycji szukających. Serwer i szukający się o tym nie dowiadują.
- **Granice, lotniska, woda, ulice** z OpenStreetMap, pobierane przed startem i trzymane w pamięci. Zapytania dotyczą całego
  obszaru gry, nigdy okolicy kryjówki.
- **Twarze:** aplikacja przypomina, by nie fotografować obcych osób, a szczególnie dzieci.

## 7. Etapy prac

1. **Części wspólne.** Przerwa nocna, animacje i licznik monet przeniesione z Berka do modułów wspólnych. Berek działa jak dotąd.
2. **Serwer, protokół 5.** Wysyłanie plików. Aktualizacja `SignalR.Common`, w której zgłoszono poważną lukę.
3. **Zasady.** Rundy i kolejka, strefa od pozycji, monety, przerwy, limity, końcówka, wyniki, migracja starych gier.
4. **Pytania.** 76 pozycji w pliku JSON (pl/en), nowe porównania na mapie.
5. **Kostki i zakłócenia.** Tabela w JSON, egzekwowanie blokad, zmiana kryjówki.
6. **Ekrany i animacje.**
7. **Balans.** Symulacja kilku tysięcy rund: ile monet i kostek na rundę, jak często 17+ i 21+, jak szybko maleje liczba stacji.
   Wyniki i ewentualne korekty pokażę przed zakończeniem.
8. **Dokumentacja, próba na emulatorze** z botami jako szukający i jako ukrywający, na końcu testy jednostkowe.

Po każdym etapie osobny commit na `main`.

## 8. Ryzyka

- **Cały kraj w OpenStreetMap:** publiczne serwery bywają przeciążone, przy ostatniej próbie nie oddały stacji nawet dla fragmentu
  Warszawy. Pobieram dane kafelkami z ponawianiem; w razie porażki gra działa, tylko z ręczną odpowiedzią.
- **Wysokość z GPS** myli się o kilkanaście metrów, dlatego nie szarzy mapy.
- **Limity czasu przy braku zasięgu:** liczy się chwila odpowiedzi na telefonie, nie dotarcia na serwer.
- **Wartości „Miasta”** są obliczone, nie sprawdzone w terenie. Potrzebna będzie próbna gra.

## 9. Decyzje

1. Zastąpić obecnego Chowanego w całości (proponuję) czy dodać nowy obok?
2. Tylko online (proponuję) czy zachować grę offline? Rundy, monety i zdjęcia wymagają wspólnego stanu telefonów.
3. Zdjęcia i dźwięk przez aplikację (proponuję) czy nadal przez komunikator?
