# Afspraken voor Podbalk

Leg elke nieuwe afspraak met de gebruiker meteen in dit bestand vast. Vervalt of verandert een afspraak,
pas hem hier dan aan in plaats van er een tweede naast te zetten.

## Taal en weergave

- Alle versies (Android, Ubuntu, Windows, winkelvermelding en website) zijn er in het Nederlands, Engels, Duits, Frans en Spaans.
  Voeg een nieuwe tekst altijd in alle vijf de talen toe. Andere talen vallen terug op Engels.
  - Android: `android/app/src/main/res/values*/strings.xml`, met Engels als basis.
  - Ubuntu: `extension/teksten.json`, met de Nederlandse tekst als sleutel.
  - Windows: `windows/Podbalk/Core/teksten.json`.
- De documentatie voor ontwikkeling en de code-uitleg zijn Nederlands. Uitzondering: `README.md` is Engels, met dezelfde inhoud
  in het Nederlands in `README.nl.md`. Houd ze gelijk.
- De website is er in het Nederlands, Engels, Duits, Frans en Spaans. Houd de talen gelijk bij elke wijziging,
  ook in de privacyverklaring. Nederlands staat op de hoofdadressen, zodat `/privacy/` voor Google Play gelijk blijft.
- De bovenbalk in Ubuntu toont altijd links en rechts met percentage (`L 80%  R 75%`), ook als beide gelijk
  zijn of er één ontbreekt, en in elke taal. Een wisselende weergave is onrustig.
- In de widget op Ubuntu staan alle instellingen, "Podbalk openen" en "Over Podbalk" (onder "Alle informatie") direct in het
  menu, zonder submenu met instellingen; alleen "Alle informatie" klapt uit. De grenzen staan direct onder de melding zodra die aanstaat.
  De melding is in de widget én in de app in te stellen, met dezelfde keuzes (besloten op 27 december 2026).
- De apps op Android, Ubuntu en Windows houden dezelfde indeling, volgorde en teksten; Android is het voorbeeld (besloten op
  27 december 2026). Van boven naar beneden: naam met status, ringen, luistertijd, geluidsmodi met pictogram, niveau bij Adaptief,
  het kopje "Instellingen" met elke schakelaar in een eigen vak, de grenzen direct onder de melding, "Alle informatie" (ingeklapt), de
  sleutel voor Windows en onderaan "Over Podbalk". Pas een wijziging in de indeling in alle drie toe. Alleen de vormgeving van het systeem
  zelf en wat echt bij één systeem hoort, zoals de driver op Windows, mag afwijken.
- De Android-app heeft widgets van 4x2 en 3x1. Houd in de 4x2 ruimte tussen de ringen.
- Alle versies hebben een scherm "Over Podbalk" met het versienummer, de maker en koppelingen naar de website, de
  privacyverklaring en de meldingenpagina, in de taal van de gebruiker. Op Android is het ook bereikbaar voordat je
  toestemming geeft. Het staat onderaan in het venster zelf, ook zonder verbonden AirPods, en niet in een
  menu of achter een pictogram (besloten op 27 december 2026). Het versienummer op Ubuntu staat alleen in `extension/metadata.json`, op
  Windows alleen in `windows/Podbalk/Podbalk.csproj`.
- Podbalk heeft op Ubuntu en Windows hetzelfde icoon als op Android: wit op blauw (#0073E5), in `org.podbalk.App.svg`.
- Toon de stand van het doosje met het tijdstip van de meting: die komt alleen binnen als er een oortje in ligt.
- Alle versies melden dat een batterij bijna leeg is. De gebruiker kan dat aan- en uitzetten en kiest één grens voor beide
  oortjes en één voor het doosje; standaard 10%. Links, rechts en het doosje melden zich elk apart (besloten op
  27 december 2026). Houd de melding subtiel maar zichtbaar: hij komt kort in beeld en gaat op
  Android niet op in de vaste melding van Podbalk, zonder geluid, één keer per keer leeglopen, niet tijdens het laden, en alleen voor
  de eigen AirPods. Vergelijk na een andere instelling meteen met de stand op het scherm, ook met de laatst bekende van het doosje.
  Houd de regels gelijk in `podbalkd.py`, `LowBattery.kt` en `LowBattery.cs`.
- "Sleutel voor Windows opslaan" is een geavanceerde functie: hij staat onder "Alle informatie", vlak boven
  "Over Podbalk", en niet tussen de instellingen (besloten op 27 december 2026).
- Keuzes op Android zien eruit als een keuzelijst, met een rand en een pijltje.

## Android-uitvoeringen

| Uitvoering | App-ID | Verbinding |
|---|---|---|
| `play` | `nl.podbalk` | volledig: ook rechtstreeks, via een verborgen Android-functie. Eerste keus voor Google Play |
| `beperkt` | `nl.podbalk` | alleen officiële Android-functies. Reserve als Google Play `play` afkeurt |
| `volledig` | `nl.podbalk.volledig` | gelijk aan `play`, voor de website |

- De gebruiker biedt het liefst de volledige versie aan in Google Play en neemt het risico op afkeuring (besloten op
  25 december 2026).
- De app-ID `nl.podbalk` ligt vast na de eerste upload naar Google Play. Wijzig hem niet.
- De verborgen functie en haar bibliotheek horen alleen in `play` en `volledig`, via `android/app/src/direct`. Verberg
  het gebruik ervan nooit voor Google.
- Verbind op geen enkel platform zelf met AirPods die niet al met dat apparaat verbonden zijn, en laat los zodra het geluid
  naar een ander apparaat gaat. Op Android bewaakt `AudioLink.kt` dat; een eigen poging haalt ze bij het andere apparaat weg.
- `targetSdk` blijft 36 zolang gespreksdetectie het geluid vanaf de achtergrond moet kunnen dempen, tenzij
  Google Play een hogere versie eist.

## Windows 11

- De gebruiker wil op Windows het liefst alles wat op Ubuntu kan, maar zonder Secure Boot uit te zetten (besloten op
  25 december 2026). Windows laat gewone programma's geen L2CAP-verbinding maken: geluidsmodi en gespreksdetectie
  vragen een eigen driver.
- Er is één Windows-versie: `Podbalk.exe`, met de experimentele driver erin. Wie hem niet installeert, houdt de gewone
  app; die moet altijd zonder driver blijven werken en is de aanbevolen keuze (besloten op 25 december 2026).
- Podbalk zet nooit zelf Secure Boot uit of de testmodus aan. Wie de driver wil, doet dat zelf. Noem overal waar de driver
  staat dat beide nodig zijn, dat de pc daardoor minder goed beschermd is, en hoe je het terugdraait. Ook met Secure
  Boot uit laadt Windows de driver niet zonder testmodus.
- De app leest alleen het Bluetooth-signaal: per 10%, of per 1% met de sleutel van de AirPods. Podbalk op Ubuntu en
  Android haalt die op en slaat hem als bestand op; op de AirPods 5 blijft hij gelijk na opnieuw koppelen (getest op 25 december 2026).
- Zet een sleutel nooit in de repo, een logboek of een schermafbeelding. Windows bewaart hem versleuteld (DPAPI) en de
  Ubuntu-dienst en de Android-app bewaren hem niet.
- Op verzoek van de gebruiker (25 december 2026) is er een experimentele driver in `windows/Driver`. Hij opent alleen
  het ene L2CAP-kanaal naar de AirPods en geeft pakketten door; alle logica zit in de app. Vindt de app geen driver, dan
  toont hij de bediening niet en werkt hij zoals altijd.
- De driver heeft een testhandtekening met een sleutel die per build wordt gemaakt en weggegooid. Bewaar die nooit: met
  zo'n sleutel kan iemand anders drivers maken die deze pc's vertrouwen. Zonder testmodus aanbieden kan pas als Microsoft
  hem ondertekent: dat vraagt een EV-certificaat en een account bij het Windows Hardware Developer Program.
- Probeer elke nieuwe driver eerst in de test-VM (`windows/Driver/test-vm.sh`), nooit eerst op een gewone pc.
- Laat de driver nooit zelf een ander adres of kanaal kiezen op verzoek van een programma.
- De driver laat alleen `C:\Program Files\Podbalk\Podbalk.exe` binnen; het installeren van de driver zet Podbalk daar neer.
  Dat houdt andere programma's tegen, maar niet schadelijke software die zich op Podbalk zelf richt en het proces van
  Podbalk misbruikt. Beloof dus niet dat niemand anders bij de AirPods kan.
- Het testcertificaat is 20 jaar geldig. Dat kan alleen omdat de sleutel na elke build verdwijnt.
- `.github/workflows/windows.yml` bouwt en test de app op een Windows-machine van GitHub. De exe uit die run is het
  releasebestand; daar komen ook de schermafbeeldingen vandaan (`Podbalk.exe --beelden map`).
- De branch `windows-app` op GitHub is alleen de startknop voor die bouw en bestaat niet blijvend. Push ernaartoe om te
  bouwen en te testen (`git push origin HEAD:windows-app`) en verwijder hem na het uitbrengen, als alles in `main` zit.
  Staat de commit al op `main`, dan start die push niets; gebruik dan daarna `gh workflow run windows.yml --ref windows-app`.
- Verwijder ook andere branches zodra ze in `main` zitten (besloten op 26 december 2026).

## Releasebestanden

Zet in de naam van elk releasebestand altijd de versie en de korte commit-hash (7 tekens), zodat er nooit
per ongeluk een verkeerde versie wordt geüpload:

- AAB voor Google Play: `podbalk-play-<versie>-<commit>.aab`, of `podbalk-beperkt-<versie>-<commit>.aab`
- APK: `podbalk-<uitvoering>-<versie>-<commit>.apk`
- Ubuntu: `podbalk_<versie>_<commit>_all.deb`, gebouwd met `build-deb.sh`
- Windows: `podbalk-windows-<versie>-<commit>.exe`, uit de GitHub-run

Verder geldt:

- Bouw een releasebestand alleen van gecommitte code, anders klopt de hash niet.
- Releasebestanden komen in `dist/`. AAB's, APK's en exe's gaan niet in git; het .deb-pakket wel.
- `android/onderteken.sh` regelt de naam van de AAB en de APK en stopt bij niet-gecommitte wijzigingen in `android/`.
  Behoud dat als je het script aanpast.
- Verhoog `versionCode` voor elke nieuwe upload naar Google Play.
- De Play Console waarschuwt dat foutopsporingssymbolen voor native code ontbreken. Dat gaat alleen over
  `libandroidx.graphics.path.so`, een onderdeel van Jetpack Compose dat Google zonder symbolen levert; Podbalk heeft zelf geen native
  code. De waarschuwing houdt niets tegen (nagekeken op 27 december 2026). Laat het bestand erin: Android 12 en 13 kunnen het nodig
  hebben. Kijk bij een volgende release of er andere `.so`-bestanden in de AAB zitten; pas dan is er iets te doen.
- Noem bij het opleveren altijd de volledige bestandsnaam.
- Maakt de gebruiker een nieuwe Google Play-release of vraagt die erom, lever dan ook release-opmerkingen voor de
  Play Store in alle talen waarin de app beschikbaar is: `nl-NL`, `en-US`, `de-DE`, `fr-FR` en `es-ES`. Kijk bij elke
  release of er in `android/app/src/main/res/values*` talen bij zijn gekomen. Schrijf voor gebruikers wat er nieuw is
  in de uitvoering die wordt geüpload, en blijf per taal binnen 500 tekens. Bewaar ze in `store/google-play/teksten/`.
  Lever ze in het formaat van de Play Console: `<nl-NL>`, de tekst, `</nl-NL>`.
- De gebruiker typt het wachtwoord van de uploadsleutel zelf in en uploadt zelf naar Google Play.

## Website

- Simple Analytics staat op elke pagina in alle talen: het telscript en de zichtbare badge in de footer. De badge is
  verplicht.
- Gebruik geen paars en geen verloopjes.
- Op elke pagina staan de datum en tijd waarop haar inhoud voor het laatst is gewijzigd, in Nederlandse tijd. Dat
  staat bovenaan de pagina, onder de inleiding; alleen op de homepage staat het onderaan. De privacypagina heeft geen
  versienummer of "geldig vanaf"-datum (besloten op 25 december 2026).
- Wijzigt er iets aan de website, werk dan ook de datum en tijd van "Laatst gewijzigd" bij op elke pagina die is aangepast,
  in alle talen. Pagina's die niet zijn gewijzigd, houden hun eigen datum en tijd (besloten op 25 december 2026).
- Elke nieuwe versie krijgt een stukje op de pagina "Wijzigingen", in vijf talen, tegelijk met de download. De privacypagina
  bevat geen versienieuws, alleen wat er voor de gegevens van de gebruiker verandert (besloten op 25 december 2026).

## Downloads op de website

- De website biedt de APK en het .deb-pakket aan, met versie en commit in de bestandsnaam en een SHA-256-controlegetal.
- De APK op de website is de uitvoering `volledig` (`android/onderteken.sh apk`). Vermeld daar en in de
  privacyverklaring dat die een verborgen Android-functie gebruikt en op welk toestel hij is getest.
- Volgorde bij een release: bouwen, online zetten (AAB in Google Play, APK op de website) en daarna kijken of het werkt. Testen doen
  de bètatesters, en de gebruiker met de versie uit Google Play. Vraag de gebruiker nooit om vooraf een APK te testen (besloten op
  27 december 2026).
- Bovenaan de downloadpagina staat één melding dat Podbalk beperkt getest is en dat problemen via GitHub of per e-mail gemeld kunnen
  worden. Vermeld verder nergens op de website per versie of onderdeel wat er niet getest is (besloten op 27 december 2026).
- Zet nooit een test-APK (debug) op de website, alleen een APK die met de sleutel van de gebruiker is ondertekend.

## Git en privacy

- De repo `podbalk` is openbaar en valt onder GPL-3.0-or-later (besloten op 26 december 2026). Behandel alles wat erin
  komt, ook commitberichten en bouwlogboeken, als openbaar. De website staat in de aparte repo `podbalk-public`.
- Commit en push alleen als de gebruiker daarom vraagt.
- Zet nooit sleutels, wachtwoorden, serienummers, Bluetooth-adressen of privé-e-mailadressen in de repo.
  Gebruik voor commits het noreply-adres van GitHub dat in deze repo is ingesteld.
- Uitzondering: op de openbare website mag het Gmail-adres van de gebruiker als contactadres staan
  (besloten op 25 december 2026). Voor commits blijft het noreply-adres gelden.
- Gebruik in tests en schermafbeeldingen verzonnen gegevens.

## Herkomst

De protocolkennis komt van LibrePods (GPL-3.0). Het idee is van de gebruiker en de code is met AI geschreven; dat mag openlijk
worden gezegd. Noem elke geraadpleegde bron in beide README's.

- Neem geen code over die niet met GPL-3 samengaat, zoals de drivervoorbeelden van Microsoft (MS-PL). Controleer bij elke
  nieuwe bibliotheek de licentie.
- De naam Podbalk en het logo vallen niet onder de GPL.
- De licentie, een link naar de broncode en de licenties van de gebruikte bibliotheken staan in "Over Podbalk" en in elk pakket:
  `build-deb.sh` (copyright), `android/app/src/main/assets/licenses/` en `windows/Podbalk/licenties/`. Werk die teksten bij als
  er een bibliotheek bij komt of verandert.
