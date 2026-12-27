#!/bin/bash
# Bouwt dist/podbalk_<versie>_<commit>_all.deb. Installeren: sudo apt install ./dist/<bestand>
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")"
VERSION="$(python3 -c 'import json; print(json.load(open("extension/metadata.json"))["version-name"])')"
SOURCES=(podbalkd.py podbalk-app.py podbalk_teksten.py extension org.podbalk.App.svg README.md build-deb.sh)
# De commit in de naam moet precies zeggen wat erin zit, dus bouw alleen vastgelegde code.
if [ -n "$(git status --porcelain -- "${SOURCES[@]}")" ]; then
    echo "Er zijn wijzigingen die nog niet zijn gecommit. Commit ze eerst:" >&2
    git status --short -- "${SOURCES[@]}" >&2
    exit 1
fi
COMMIT="$(git log -1 --format=%h --abbrev=7 -- "${SOURCES[@]}")"
ROOT="$(mktemp -d)"
trap 'rm -rf "$ROOT"' EXIT
chmod 755 "$ROOT"
APP="$ROOT/usr/share/podbalk"
EXT="$ROOT/usr/share/gnome-shell/extensions/podbalk@podbalk.local"
UNITS="$ROOT/usr/lib/systemd/user"
ICONS="$ROOT/usr/share/icons/hicolor/scalable/apps"
umask 022
mkdir -p "$APP/icons" "$EXT/icons" "$ICONS" "$UNITS/graphical-session.target.wants" \
    "$ROOT/usr/bin" "$ROOT/usr/share/applications" "$ROOT/usr/share/doc/podbalk" "$ROOT/DEBIAN"

install -m 755 podbalkd.py podbalk-app.py "$APP/"
install -m 644 podbalk_teksten.py extension/{teksten,metadata}.json "$APP/"
install -m 644 extension/icons/*.svg "$APP/icons/"
install -m 644 extension/icons/*.svg "$EXT/icons/"
install -m 644 extension/{metadata.json,extension.js,stylesheet.css,teksten.json} "$EXT/"
install -m 644 org.podbalk.App.svg "$ICONS/"
install -m 644 README.md "$ROOT/usr/share/doc/podbalk/"
cat > "$ROOT/usr/share/doc/podbalk/copyright" <<'EOF'
Format: https://www.debian.org/doc/packaging-manuals/copyright-format/1.0/
Upstream-Name: Podbalk
Source: https://github.com/azalin1975/podbalk

Files: *
Copyright: 2026 Alex van Niel
License: GPL-3.0-or-later

License: GPL-3.0-or-later
 This program is free software: you can redistribute it and/or modify it under
 the terms of the GNU General Public License as published by the Free Software
 Foundation, either version 3 of the License, or (at your option) any later
 version. It is distributed WITHOUT ANY WARRANTY.
 .
 On Debian and Ubuntu systems, the full text of the GNU General Public License
 version 3 is in /usr/share/common-licenses/GPL-3.
Comment:
 This package contains no third-party libraries. It uses GTK, libadwaita,
 PyGObject and GNOME Shell from your system, each under its own licence.
 The name Podbalk and the logo are not covered by the GPL.
EOF
chmod 644 "$ROOT/usr/share/doc/podbalk/copyright"
ln -s ../share/podbalk/podbalk-app.py "$ROOT/usr/bin/podbalk"
ln -s ../podbalk.service "$UNITS/graphical-session.target.wants/podbalk.service"

cat > "$UNITS/podbalk.service" <<'EOF'
[Unit]
Description=Podbalk: AirPods-status
PartOf=graphical-session.target
After=graphical-session.target
[Service]
ExecStart=/usr/bin/python3 -W ignore::DeprecationWarning /usr/share/podbalk/podbalkd.py
Restart=on-failure
RestartSec=5
[Install]
WantedBy=graphical-session.target
EOF
cat > "$ROOT/usr/share/applications/org.podbalk.App.desktop" <<'EOF'
[Desktop Entry]
Type=Application
Name=Podbalk
Comment=Battery and controls for AirPods
Comment[nl]=Batterij en bediening van AirPods
Comment[de]=Akku und Steuerung für AirPods
Comment[fr]=Batterie et commandes des AirPods
Comment[es]=Batería y controles de los AirPods
Exec=/usr/bin/podbalk
Icon=org.podbalk.App
Categories=AudioVideo;Audio;
Keywords=AirPods;Bluetooth;battery;batterij;Akku;batterie;batería;
Actions=about;

[Desktop Action about]
Name=About Podbalk
Name[nl]=Over Podbalk
Name[de]=Über Podbalk
Name[fr]=À propos de Podbalk
Name[es]=Acerca de Podbalk
Exec=/usr/bin/podbalk --about
EOF
cat > "$ROOT/DEBIAN/control" <<EOF
Package: podbalk
Version: $VERSION
Architecture: all
Maintainer: azalin1975 <124817353+azalin1975@users.noreply.github.com>
Section: sound
Priority: optional
Depends: python3, python3-gi, gir1.2-gtk-4.0, gir1.2-adw-1 (>= 1.6), gnome-shell (>= 48), bluez, wireplumber
Installed-Size: $(du -sk "$ROOT/usr" | cut -f1)
Description: Battery and controls for AirPods in the top bar
 Shows the battery of AirPods and their charging case in the GNOME top bar,
 with estimated listening time, sound modes and device information.
 Available in English, Dutch, German, French and Spanish.
EOF
# Zonder herstart blijft na een update de oude dienst draaien, die nieuwe instellingen nog niet kent.
cat > "$ROOT/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
if [ "$1" = configure ] && [ -n "$2" ] && [ -d /run/systemd/system ]; then
    for id in $(systemctl list-units --no-legend --plain 'user@*.service' | sed -n 's/^user@\([0-9]*\)\.service.*/\1/p'); do
        systemctl --user --machine "$id@" daemon-reload || true
        systemctl --user --machine "$id@" try-restart podbalk.service || true
    done
fi
EOF
chmod 755 "$ROOT/DEBIAN/postinst"
mkdir -p dist
dpkg-deb --root-owner-group --build "$ROOT" "dist/podbalk_${VERSION}_${COMMIT}_all.deb"
