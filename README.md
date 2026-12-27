# Podbalk

*[Nederlands](README.nl.md)*

Battery status and controls for AirPods on Ubuntu (GNOME), Android and Windows 11.

Downloads and more information: [azalin1975.github.io/podbalk-public](https://azalin1975.github.io/podbalk-public/en/).
The apps are available in English, Dutch, German, French and Spanish. The code comments and most developer
documentation are in Dutch.

## What it does

- Battery of the left and right earbud and the charging case
- Estimated listening time, which adapts to the measured usage in each sound mode
- Choose a sound mode: off, noise cancellation, transparency or adaptive
- Conversation detection, and pausing when you take out an earbud
- Silent notification when a battery is almost empty, for each earbud and the case, with one limit for the earbuds and
  one for the case (10% by default)
- All device information: model, serial numbers, firmware and connection

Not every platform can do everything; see the sections on Windows and Android. The level of the case only comes in while an
earbud is inside it. Podbalk remembers the last reading.

## Ubuntu

### With the .deb package (recommended)

```bash
./build-deb.sh
sudo apt install ./dist/podbalk_<version>_<commit>_all.deb
```

Log out and back in, open Podbalk and turn on the widget for the top bar.
To remove it: `sudo apt remove podbalk`. Do not use `install.sh` at the same time.

### From source

You need GNOME Shell 48 or later, BlueZ, WirePlumber (`wpctl`), and Python 3 with PyGObject, GTK 4 and libadwaita.
Pair your AirPods in the Bluetooth settings first.

```bash
./install.sh
```

Then log out and back in. No `sudo` is needed. To remove it:

```bash
./install.sh --uninstall
```

## Windows 11

`windows/` contains an app that lives next to the clock. It picks up the Bluetooth signal of the AirPods and shows the battery
in steps of 10%, whether they are charging, whether they are in your ears, what they are doing (music, call), whether the lid
is open, and an estimate of the listening time. Sound modes and conversation detection need the driver described below,
because Windows does not let ordinary programs connect to the AirPods directly.

Music pauses when you take out an earbud and resumes if you put it back in within ten minutes. This works with players that
respond to the media keys, and only when the AirPods are the audio output of Windows. While music is playing, Podbalk listens
to the signal continuously for this; otherwise a few seconds every half minute.

The battery level in steps of 1% is encrypted in the signal. Podbalk on Ubuntu and Android can save the key for it as a file;
open that file in Podbalk on Windows. The app then also recognises your own AirPods and ignores others. On Android, the phone
must be connected to the AirPods directly for this.

The low battery notification works without the driver too. Without the key, Podbalk only shows it while the sound of Windows goes
to your AirPods, because the signal could otherwise come from someone else's.

### Experimental driver

`Podbalk.exe` also contains an experimental driver (`windows/Driver`). With it, the app can control the sound modes and
conversation detection on Windows and read the battery directly. You install and remove it in the app, under
**Sound modes on Windows (experimental)**.

> [!WARNING]
> The driver is not signed by Microsoft. Windows only loads it with Secure Boot off **and** test mode on, which makes your PC
> less protected against malicious software. Do not do this on a work PC or one with sensitive data. A fault in a driver can
> crash Windows. For most people we recommend Podbalk without the driver.

To undo it, remove the driver in the app, run `bcdedit /set testsigning off` in Terminal as administrator, restart Windows and
turn Secure Boot back on. Installing the driver also puts Podbalk in `C:\Program Files\Podbalk`, because the driver does
not admit other programs. It does not stop malicious software that abuses Podbalk itself.

### Building

The app is a single file that does not need to be installed. GitHub builds and tests it (`.github/workflows/windows.yml`).
You can also build it on Ubuntu, without the driver, using Microsoft's .NET 10 SDK (Ubuntu's own lacks the Windows parts):

```bash
dotnet run --project windows/Tests                          # tests
dotnet publish windows/Podbalk -c Release -o <folder>       # Podbalk.exe
```

## Android

`android/` contains an app with widgets for Android 12 and later. Without a direct connection it picks up the Bluetooth signal
of the AirPods and shows the battery in steps of 10%. There are three flavours:

- **play**: for Google Play. Connects directly to the AirPods for sound modes, conversation detection and the battery in steps
  of 1%. This is only possible through a hidden Android function.
- **beperkt** (limited): fallback for Google Play, with official Android functions only and the battery in steps of 10%.
- **volledig** (full): the same as play, with its own app ID for the download on the website.

With a direct connection, the app learns how long a full charge lasts in each sound mode, just like on Ubuntu. Music then also
pauses when you take out an earbud and resumes if you put it back in within ten minutes, with players that respond to the
media keys.

```bash
cd android
./gradlew testPlayDebugUnitTest testBeperktDebugUnitTest    # tests
./gradlew assembleVolledigDebug                             # APK to try yourself
```

You need JDK 21 and the Android SDK, with `JAVA_HOME` and `ANDROID_HOME` set. `onderteken.sh` builds and signs the
release files.

## Structure

| File | Role |
|---|---|
| `podbalkd.py` | Background service on Ubuntu: talks to the AirPods and offers their status over D-Bus (`org.podbalk.Daemon`) |
| `extension/` | GNOME extension with the widget in the top bar |
| `podbalk-app.py` | App window (GTK 4 / libadwaita) |
| `build-deb.sh` | Builds the `.deb` package |
| `install.sh` | Installs everything for the current user |
| `test_podbalkd.py` | Tests: `python3 test_podbalkd.py` |
| `android/` | Android app with widgets |
| `windows/` | Windows app, its tests and the experimental driver |
| `store/` | Texts and images for Google Play |

Log of the Ubuntu service: `journalctl --user -u podbalk`.

## Tested with

AirPods 5 with wireless charging case (A3439). Other models have not been tested.

- Ubuntu 26.04 with GNOME 50
- Samsung Galaxy S23+ with Android 17
- Windows 11 in a virtual machine; the driver has not been tested on a regular PC

## Made with AI, open to your ideas

The idea for Podbalk is mine; the code was written with AI (Claude). If you take it further, I hope you make something
beautiful out of it, and I would love to hear about it. Who knows, your version may well be better! Let me know through an
[issue](https://github.com/azalin1975/podbalk-public/issues), where you can also report problems.

## Credits

The knowledge of the AirPods protocol comes from the documentation and source code of
[LibrePods](https://github.com/librepods-org/librepods) (GPL-3.0). These projects were also consulted:

- [CAPod](https://github.com/d4rken-org/capod) (GPL-3.0)
- [EarPort](https://github.com/Anoryth/earport) (GPL-3.0)
- [librepods-windows](https://github.com/raab-ing/librepods-windows) (GPL-3.0)
- Microsoft's [Windows driver samples](https://github.com/microsoft/Windows-driver-samples) (MS-PL), to learn how a Bluetooth driver works

The Android flavours play and volledig use [AndroidHiddenApiBypass](https://github.com/LSPosed/AndroidHiddenApiBypass)
(Apache-2.0). The Android app also uses Kotlin, AndroidX and Jetpack Compose (Apache-2.0). The Windows app contains
.NET and WPF (MIT) and Microsoft's Windows SDK projection for .NET (Windows SDK licence). All licence texts are in the apps,
under **About Podbalk**. Model numbers and battery life figures come from Apple.

## License

Copyright (C) 2026 Alex van Niel

Podbalk is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License as
published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. It is
distributed without any warranty. See [LICENSE](LICENSE) for the full text.

The license does not cover the name Podbalk and its logo. Please give your own version a different name and icon, so that
people can tell them apart.

Podbalk is not an Apple product and is not affiliated with Apple. AirPods is a trademark of Apple Inc.
