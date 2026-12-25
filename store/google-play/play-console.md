# Invullen in de Play Console

Teksten staan per taal in `teksten/<taal>/`, afbeeldingen in `beelden/<taal>/`. Voeg in de console de vertalingen toe
voor `nl-NL`, `en-US`, `de-DE`, `fr-FR` en `es-ES`. Alles gaat over de `play`-uitvoering, met rechtstreekse verbinding.

## Hoofdvermelding in de winkel

| Veld | Waarde |
|---|---|
| Standaardtaal | Nederlands (`nl-NL`) |
| App-naam | `titel.txt` |
| Korte beschrijving | `korte-beschrijving.txt` |
| Volledige beschrijving | `volledige-beschrijving.txt` |
| App-icoon | `beelden/icoon-512.png`, voor alle talen |
| Functieafbeelding | `functieafbeelding-1024x500.png` |
| Schermafbeeldingen telefoon | `schermafbeelding-1` t/m `-4`, in die volgorde |

Alternatieve tekst (Nederlands; vertaal per taal als je hem invult):

1. Batterij van beide oortjes en het doosje, luistertijd en geluidsmodi met ANC gekozen
2. Widgets van 4x2 en 3x1 met de batterij van links, rechts en het doosje
3. Adaptieve modus met keuze voor omgevingsgeluid en gespreksdetectie aan, donkere modus
4. Widgets van 4x2 en 3x1 in donkere modus
5. Functieafbeelding: Podbalk-logo met de widget van 4x2

## Winkelinstellingen

| Veld | Waarde |
|---|---|
| App of game | App |
| Categorie | Tools |
| Gratis of betaald | Gratis (kan later niet meer betaald worden) |
| E-mailadres | hetzelfde contactadres als op de website |
| Website | https://azalin1975.github.io/podbalk-public/ |
| Landen | Eigen keuze; de app is er in vijf talen en valt voor andere talen terug op Engels |

## App-content

| Onderdeel | Antwoord |
|---|---|
| Privacybeleid | https://azalin1975.github.io/podbalk-public/privacy/ |
| Advertenties | Nee, de app bevat geen advertenties |
| Inloggegevens (Sign-in details, eerder App-toegang) | Geen account nodig. Zie de toelichting hieronder |
| Doelgroep | Voorstel: 13 jaar en ouder. De app is niet gericht op kinderen |
| Advertentie-ID | Nee, de app gebruikt geen advertentie-ID |
| Nieuwsapp, overheidsapp | Nee |
| Financiële functies, gezondheid | Geen |

Toelichting voor de beoordelaars (Engels). Er is geen los berichtveld. De verborgen functie staat daarom in de verklaring
over de voorgronddienst hieronder. Biedt "Inloggegevens" een veld "Any other instructions", zet daar dan ook dit:

> No account is needed. Podbalk shows the battery level that nearby AirPods broadcast over Bluetooth. Without
> AirPods nearby, the app shows "Searching for AirPods…". Allow "Nearby devices" on first start.
>
> When AirPods are connected to the phone, Podbalk opens a Bluetooth L2CAP channel to them to read the battery and set
> the noise control mode. Android has no public API for this channel, so the app calls the non-SDK method
> `BluetoothDevice.createL2capSocket` through the open source library AndroidHiddenApiBypass. The app has no internet
> permission and collects no data.

Die laatste alinea noemt de verborgen functie open en eerlijk. Wijst Google de app daarom af, upload dan de `beperkt`-AAB.

## Voorgronddienst

De app gebruikt `FOREGROUND_SERVICE_CONNECTED_DEVICE`. De console vraagt daarvoor een verklaring en een link naar een video.

- Taak: verbinding met een extern apparaat via Bluetooth (connected device).
- Beschrijving van de functie:

> Podbalk keeps a Bluetooth connection open to the user's AirPods while they are connected to the phone. It shows the live
> battery level, switches noise control modes from the notification, lowers the volume when the AirPods report that
> the user is speaking, and pauses playback when an earbud is taken out. The service starts when AirPods connect and stops when they disconnect. Android has no public API
> for this L2CAP channel, so the app calls the non-SDK method BluetoothDevice.createL2capSocket through the open source
> library AndroidHiddenApiBypass. The app has no internet permission and collects no data.

- Gevolg als de taak wordt uitgesteld of onderbroken:

> The Bluetooth connection to the AirPods closes. The battery level in the notification stops updating, and the noise
> control buttons and conversation detection stop working until the AirPods reconnect.

- Video (zelf opnemen, ongeveer 30 seconden): AirPods verbinden, de melding tonen, van modus wisselen via de melding,
  AirPods opbergen en laten zien dat de melding verdwijnt. Zet hem bijvoorbeeld als niet-vermelde video op YouTube.

## Gegevensveiligheid

- Verzamelt of deelt de app vereiste typen gebruikersgegevens? **Nee.**

De app heeft geen internetrecht en stuurt niets van het toestel. Serienummers van de AirPods staan alleen in het
werkgeheugen zolang ze verbonden zijn. De laatste batterijstand en de geleerde batterijduur
per geluidsmodus blijven in de eigen opslag van de app; gegevens die alleen op het toestel worden verwerkt, tellen voor Google niet als verzamelen.

## Classificatie van content

Categorie: hulpprogramma's en overige apps. Alle vragen over geweld, seks, taalgebruik, drugs, gokken, contact tussen
gebruikers, delen van locatie en aankopen: **Nee**.
