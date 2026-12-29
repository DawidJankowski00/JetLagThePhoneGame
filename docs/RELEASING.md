# Wydawanie nowej wersji

Telefony z Androidem aktualizują się same z [wydań na GitHubie](../../../releases). Wydanie powstaje dopiero wtedy, gdy nadasz
numer wersji; zwykłe zmiany na `main` nie trafiają na telefony.

## Krok po kroku

1. Zmiany są na `main`, a CI jest zielone.
2. **Jeśli zmienił się protokół** (`OnlineProtocol.Version`), najpierw przebuduj serwer. Nowa aplikacja nie połączy się ze starym
   serwerem, a stara z nowym. Nie wydawaj takiej wersji w trakcie gry.
3. Nadaj numer. Tekst po `-m` gracze zobaczą jako „co nowego”:

   ```powershell
   git tag -a v0.3.0 -m "Co nowego w tej wersji"
   ```

   ```powershell
   git push origin v0.3.0
   ```

4. Po kilku minutach wydanie jest gotowe (zakładka Actions → „Release”).

Numer musi być wyższy od poprzedniego i mieć postać `v1.2.3` (dwie ostatnie liczby najwyżej 999). Uruchomienie „Release” ręcznie
w zakładce Actions to próba: buduje i podpisuje aplikację, ale niczego nie publikuje.

## Co widzi gracz

- Po otwarciu aplikacja sprawdza (najczęściej co 3 godziny), czy jest nowa wersja, i pobiera ją przez Wi-Fi. W trakcie gry o nic
  nie pyta.
- Pyta raz na wersję; potem na ekranie startowym zostaje przycisk „Nowa wersja”. Ustawienia mają wyłącznik i „Sprawdź aktualizacje”.
- Za pierwszym razem Android prosi o zgodę „Zezwalaj z tego źródła”.
- Google Play Protect może zapytać o przeskanowanie nieznanej aplikacji; trzeba się zgodzić, inaczej instalacja nie ruszy.
- Od Androida 12 instalacja idzie bez dalszych pytań, wcześniej pojawia się okno systemu. Aplikacja się zamyka, a powiadomienie
  pozwala otworzyć nową wersję. Gry i ustawienia zostają.
- **iPhone:** aplikacje nie mogą tam aktualizować się same (wymaga to App Store albo TestFlight), więc opcji nie widać.

Wydania są tylko dla telefonów 64-bitowych (arm64), czyli praktycznie wszystkich od około 2017 roku.

## Klucz podpisu

Android przyjmie aktualizację tylko z tym samym podpisem. Klucz jest w sekretach repozytorium (`ANDROID_KEYSTORE_BASE64`,
`ANDROID_KEYSTORE_PASSWORD`), a kopia w folderze `TransitGames-klucz` w katalogu użytkownika właściciela, poza repozytorium.

- **Utrata obu kopii** oznacza, że każdy musi odinstalować aplikację i zainstalować ją od nowa, tracąc zapisane gry.
- **Wyciek klucza razem z dostępem do repozytorium** pozwoliłby wydać fałszywą aktualizację. Dlatego nie dodawaj go do repo.

Aplikacja zbudowana lokalnie ma inny, testowy podpis. Zanim zainstalujesz na takim telefonie wydanie, odinstaluj ją.
