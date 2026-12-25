#!/bin/bash
# Bouwt de AAB voor Google Play en ondertekent hem met jouw uploadsleutel.
# Het bestand komt in dist/ met versie en commit in de naam: podbalk-play-<versie>-<commit>.aab
# De eerste keer wordt die sleutel gemaakt. Het wachtwoord typ je zelf in; het wordt nergens bewaard.
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")"
export JAVA_HOME="${JAVA_HOME:-$HOME/Android/jdk-21}" ANDROID_HOME="${ANDROID_HOME:-$HOME/Android/Sdk}"
KEY="${PODBALK_KEYSTORE:-$HOME/Android/podbalk-upload.jks}"
UNSIGNED="$PWD/app/build/outputs/bundle/playRelease/app-play-release.aab"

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
OUT="$DIST/podbalk-play-$VERSION-$COMMIT.aab"

if [ ! -f "$KEY" ]; then
    echo "Er is nog geen uploadsleutel. Ik maak hem in: $KEY"
    echo "Kies een sterk wachtwoord en bewaar dat samen met een kopie van dit bestand op een veilige plek."
    "$JAVA_HOME/bin/keytool" -genkeypair -keystore "$KEY" -alias upload \
        -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Podbalk"
    chmod 600 "$KEY"
fi
./gradlew -q bundlePlayRelease
mkdir -p "$DIST"
"$JAVA_HOME/bin/jarsigner" -keystore "$KEY" -sigalg SHA256withRSA -digestalg SHA-256 \
    -signedjar "$OUT" "$UNSIGNED" upload
"$JAVA_HOME/bin/jarsigner" -verify "$OUT" | grep -q "jar verified"
rm -f "$UNSIGNED"   # zodat je niet per ongeluk het niet-ondertekende bestand uploadt
echo "Klaar om te uploaden: $OUT"
