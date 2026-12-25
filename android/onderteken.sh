#!/bin/bash
# Bouwt een releasebestand en ondertekent het met jouw sleutel. Het komt in dist/ met versie en commit in de naam:
#   ./onderteken.sh           podbalk-play-<versie>-<commit>.aab      voor Google Play
#   ./onderteken.sh beperkt   podbalk-beperkt-<versie>-<commit>.aab   reserve, als Google Play de eerste afkeurt
#   ./onderteken.sh apk       podbalk-volledig-<versie>-<commit>.apk  voor de website
# De eerste keer wordt de sleutel gemaakt. Het wachtwoord typ je zelf in; het wordt nergens bewaard.
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")"
export JAVA_HOME="${JAVA_HOME:-$HOME/Android/jdk-21}" ANDROID_HOME="${ANDROID_HOME:-$HOME/Android/Sdk}"
export PATH="$JAVA_HOME/bin:$PATH"
KEY="${PODBALK_KEYSTORE:-$HOME/Android/podbalk-upload.jks}"

case "${1:-play}" in
    play) TASK=bundlePlayRelease; NAME=play; TYPE=aab
         UNSIGNED="$PWD/app/build/outputs/bundle/playRelease/app-play-release.aab" ;;
    beperkt) TASK=bundleBeperktRelease; NAME=beperkt; TYPE=aab
         UNSIGNED="$PWD/app/build/outputs/bundle/beperktRelease/app-beperkt-release.aab" ;;
    apk) TASK=assembleVolledigRelease; NAME=volledig; TYPE=apk
         UNSIGNED="$PWD/app/build/outputs/apk/volledig/release/app-volledig-release-unsigned.apk" ;;
    *) echo "Gebruik: $0 [play|beperkt|apk]" >&2; exit 2 ;;
esac

# De commit in de naam moet precies zeggen wat erin zit, dus bouw alleen vastgelegde code.
if [ -n "$(git status --porcelain -- .)" ]; then
    echo "Er zijn wijzigingen in android/ die nog niet zijn gecommit. Commit ze eerst:" >&2
    git status --short -- . >&2
    exit 1
fi
VERSION="$(sed -nE 's/^ *versionName = "([^"]+)".*/\1/p' app/build.gradle.kts)"
[ -n "$VERSION" ] || { echo "Geen versionName gevonden in app/build.gradle.kts" >&2; exit 1; }
COMMIT="$(git rev-parse --short=7 HEAD)"
DIST="$(cd .. && pwd)/dist"
OUT="$DIST/podbalk-$NAME-$VERSION-$COMMIT.$TYPE"

if [ ! -f "$KEY" ]; then
    echo "Er is nog geen uploadsleutel. Ik maak hem in: $KEY"
    echo "Kies een sterk wachtwoord en bewaar dat samen met een kopie van dit bestand op een veilige plek."
    keytool -genkeypair -keystore "$KEY" -storetype PKCS12 -alias upload \
        -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Podbalk"
    chmod 600 "$KEY"
fi
./gradlew -q "$TASK"
mkdir -p "$DIST"
if [ "$TYPE" = aab ]; then
    jarsigner -keystore "$KEY" -sigalg SHA256withRSA -digestalg SHA-256 -signedjar "$OUT" "$UNSIGNED" upload
    jarsigner -verify "$OUT" | grep -q "jar verified"
    echo "Klaar om te uploaden: $OUT"
else
    TOOLS="$(ls -d "$ANDROID_HOME"/build-tools/* | sort -V | tail -1)"
    "$TOOLS/zipalign" -c -P 16 4 "$UNSIGNED"
    "$TOOLS/apksigner" sign --ks "$KEY" --ks-key-alias upload --v4-signing-enabled false --out "$OUT" "$UNSIGNED"
    "$TOOLS/apksigner" verify "$OUT"
    echo "Klaar voor de website: $OUT"
    sha256sum "$OUT" | sed 's/ .*//; s/^/SHA-256: /'
fi
rm -f "$UNSIGNED"   # zodat je niet per ongeluk het niet-ondertekende bestand gebruikt
