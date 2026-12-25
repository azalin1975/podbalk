#!/bin/bash
# Bouwt de AAB voor Google Play en ondertekent hem met jouw uploadsleutel.
# De eerste keer wordt die sleutel gemaakt. Het wachtwoord typ je zelf in; het wordt nergens bewaard.
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")"
export JAVA_HOME="${JAVA_HOME:-$HOME/Android/jdk-21}" ANDROID_HOME="${ANDROID_HOME:-$HOME/Android/Sdk}"
KEY="${PODBALK_KEYSTORE:-$HOME/Android/podbalk-upload.jks}"
OUT="$PWD/app/build/outputs/bundle/playRelease/podbalk-play.aab"

if [ ! -f "$KEY" ]; then
    echo "Er is nog geen uploadsleutel. Ik maak hem in: $KEY"
    echo "Kies een sterk wachtwoord en bewaar dat samen met een kopie van dit bestand op een veilige plek."
    "$JAVA_HOME/bin/keytool" -genkeypair -keystore "$KEY" -alias upload \
        -keyalg RSA -keysize 4096 -validity 10000 -dname "CN=Podbalk"
    chmod 600 "$KEY"
fi
./gradlew -q bundlePlayRelease
"$JAVA_HOME/bin/jarsigner" -keystore "$KEY" -sigalg SHA256withRSA -digestalg SHA-256 \
    -signedjar "$OUT" app/build/outputs/bundle/playRelease/app-play-release.aab upload
"$JAVA_HOME/bin/jarsigner" -verify "$OUT" | grep -q "jar verified"
echo "Klaar om te uploaden: $OUT"
