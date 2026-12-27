# Podbalk

*[English](README.md)*

Batterijstatus en bediening van AirPods op Ubuntu (GNOME), Android en Windows 11.
Downloads en uitleg: [azalin1975.github.io/podbalk-public](https://azalin1975.github.io/podbalk-public/).

## Wat het doet

- Batterij van het linker- en rechteroortje en het oplaaddoosje
- Geschatte luistertijd, die zich per geluidsmodus aanpast aan het gemeten verbruik
- Geluidsmodus kiezen: uit, ruisonderdrukking, transparantie of adaptief
- Gespreksdetectie, en pauzeren als je een oortje uitdoet
- Melding zonder geluid als een batterij bijna leeg is, per oortje en voor het doosje, met één grens voor de oortjes en één voor het doosje
  (standaard 10%)
- Alle apparaatinformatie: model, serienummers, firmware en verbinding

De stand van het doosje komt alleen binnen als er een oortje in ligt. Podbalk onthoudt de laatste meting.

## Installeren

### Met het .deb-pakket (aanbevolen)

```bash
./build-deb.sh
sudo apt install ./dist/podbalk_<versie>_<commit>_all.deb
```

Log uit en weer in, open Podbalk en klik op **Aanzetten** om de widget te tonen.
Verwijderen: `sudo apt remove podbalk`. Gebruik niet tegelijk ook `install.sh`.

### Vanuit de broncode

Nodig: GNOME Shell 48 of nieuwer, BlueZ, WirePlumber (`wpctl`), Python 3 met PyGObject, GTK 4 en libadwaita.
Koppel de AirPods eerst via de Bluetooth-instellingen.

```bash
./install.sh
```

Log daarna uit en weer in. Er is geen `sudo` nodig. Verwijderen:

```bash
./install.sh --uninstall
```

## Windows 11

In `windows/` staat een app die bij de klok staat. Die vangt het Bluetooth-signaal van de AirPods op en toont de
batterij per 10%, of ze opladen, of ze in je oor zitten, wat ze doen (muziek, gesprek), of het deksel open is en een
schatting van de luistertijd. Geluidsmodi en gespreksdetectie kunnen alleen met de driver hieronder:
Windows laat gewone programma's niet rechtstreeks met de AirPods verbinden.

De muziek pauzeert als je een oortje uitdoet en speelt verder als je het binnen tien minuten weer indoet. Dat werkt met
spelers die op de mediatoetsen reageren, en alleen als de AirPods de geluidsuitgang van Windows zijn. Zolang er muziek
speelt, luistert Podbalk daarvoor continu naar het signaal, anders een paar seconden per halve minuut.

De batterij per 1% staat versleuteld in het signaal. Podbalk op Ubuntu en Android kan de sleutel daarvoor opslaan
als bestand (**Sleutel voor Windows opslaan**); open dat in Podbalk op Windows. Daarna herkent de app ook je eigen
AirPods en negeert hij andere. Op Android moet de telefoon daarvoor rechtstreeks met de AirPods verbonden zijn.

De melding bij een bijna lege batterij werkt ook zonder driver. Zonder sleutel komt die alleen als het geluid van Windows naar je
AirPods gaat, want anders kan het signaal van andermans AirPods zijn.

In `Podbalk.exe` zit ook een experimentele driver (`windows/Driver`). Daarmee kan de app op Windows de geluidsmodi en
gespreksdetectie bedienen en meet hij de batterij rechtstreeks. Je installeert en verwijdert hem in de app, via
**Geluidsmodi op Windows (experimenteel)**. De driver heeft geen handtekening van Microsoft. Windows laadt hem daarom alleen
met Secure Boot uit én de testmodus aan, en dan is je pc minder goed beschermd. Bij het installeren van de driver komt
Podbalk ook in `C:\Program Files\Podbalk`, want de driver laat andere programma's niet toe. Zonder driver werkt de app gewoon.

De app is één bestand en hoeft niet te worden geïnstalleerd. GitHub bouwt en test hem (`.github/workflows/windows.yml`).
Op Ubuntu kan het ook, met de .NET 10-SDK van Microsoft (die van Ubuntu mist de Windows-onderdelen):

```bash
dotnet run --project windows/Tests                          # tests
dotnet publish windows/Podbalk -c Release -o <map>          # Podbalk.exe
```

## Android

Met een rechtstreekse verbinding leert de app net als op Ubuntu per geluidsmodus hoelang een volle lading meegaat.
De muziek pauzeert dan ook als je een oortje uitdoet en speelt verder als je het binnen tien minuten weer indoet. Dat werkt
met spelers die op de mediatoetsen reageren.

In `android/` staat een aparte app met widget voor Android 12 en nieuwer. Die vangt het Bluetooth-signaal van
de AirPods op en toont de batterij per 10%. Er zijn drie uitvoeringen:

- **play**: voor Google Play. Verbindt rechtstreeks met de AirPods voor geluidsmodi, gespreksdetectie en de batterij
  per 1%. Dat kan alleen via een verborgen Android-functie.
- **beperkt**: reserve voor Google Play, met alleen officiële Android-functies en de batterij per 10%.
- **volledig**: gelijk aan play, met een eigen app-ID voor de download op de website.

```bash
cd android
./gradlew testPlayDebugUnitTest testBeperktDebugUnitTest   # tests
./onderteken.sh           # AAB voor Google Play: dist/podbalk-play-<versie>-<commit>.aab
./onderteken.sh beperkt   # reserve-AAB:          dist/podbalk-beperkt-<versie>-<commit>.aab
./onderteken.sh apk       # APK voor de website:  dist/podbalk-volledig-<versie>-<commit>.apk
```

Nodig: JDK 21 en de Android SDK, met `JAVA_HOME` en `ANDROID_HOME` ingesteld.

## Opbouw

| Bestand | Rol |
|---|---|
| `podbalkd.py` | Achtergronddienst: praat met de AirPods en biedt de status aan via D-Bus (`org.podbalk.Daemon`) |
| `extension/` | GNOME-extensie met de widget in de bovenbalk |
| `podbalk-app.py` | App-venster (GTK 4 / libadwaita) |
| `build-deb.sh` | Bouwt het `.deb`-pakket |
| `install.sh` | Installeert alles voor de huidige gebruiker |
| `test_podbalkd.py` | Tests: `python3 test_podbalkd.py` |

Logboek van de dienst: `journalctl --user -u podbalk`.

## Getest met

AirPods 5 met draadloos oplaaddoosje (A3439). Andere modellen zijn niet getest.

- Ubuntu 26.04 met GNOME 50
- Samsung Galaxy S23+ met Android 17
- Windows 11 in een virtuele machine; de driver is niet op een gewone pc getest

## Gemaakt met AI, en jouw ideeën zijn welkom

Het idee voor Podbalk is van mij; de code is geschreven met AI (Claude). Ga je ermee verder, dan hoop ik dat je er iets moois
van maakt, en ik hoor het graag. Wie weet is jouw versie wel beter! Laat het weten via een
[melding](https://github.com/azalin1975/podbalk-public/issues); daar kun je ook problemen melden.

## Dank en bronnen

De kennis van het AirPods-protocol komt uit de documentatie en broncode van
[LibrePods](https://github.com/librepods-org/librepods) (GPL-3.0). Ook deze projecten zijn geraadpleegd:

- [CAPod](https://github.com/d4rken-org/capod) (GPL-3.0)
- [EarPort](https://github.com/Anoryth/earport) (GPL-3.0)
- [librepods-windows](https://github.com/raab-ing/librepods-windows) (GPL-3.0)
- de [drivervoorbeelden](https://github.com/microsoft/Windows-driver-samples) van Microsoft (MS-PL), om te leren hoe een Bluetooth-driver werkt

De Android-uitvoeringen play en volledig gebruiken [AndroidHiddenApiBypass](https://github.com/LSPosed/AndroidHiddenApiBypass)
(Apache-2.0). De Android-app gebruikt verder Kotlin, AndroidX en Jetpack Compose (Apache-2.0). De Windows-app bevat .NET en
WPF (MIT) en de Windows SDK-koppeling voor .NET van Microsoft (licentie van de Windows SDK). Alle licentieteksten staan in de
apps, onder **Over Podbalk**. Modelnummers en batterijduur komen van Apple.

## Licentie

Copyright (C) 2026 Alex van Niel

Podbalk is vrije software: je mag het verspreiden en aanpassen onder de voorwaarden van de GNU General Public License,
versie 3 of, naar keuze, een latere versie. Er is geen enkele garantie. De volledige tekst staat in [LICENSE](LICENSE);
die Engelse tekst geldt.

De naam Podbalk en het logo vallen niet onder de licentie. Geef je eigen versie een andere naam en een ander icoon, zodat
mensen ze uit elkaar kunnen houden.

Podbalk is geen product van Apple en is niet aan Apple verbonden. AirPods is een handelsmerk van Apple Inc.
