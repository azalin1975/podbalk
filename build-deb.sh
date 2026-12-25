#!/bin/bash
# Bouwt dist/podbalk_<versie>_all.deb. Installeren: sudo apt install ./dist/podbalk_<versie>_all.deb
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")"
VERSION="${1:-1.1.0}"
ROOT="$(mktemp -d)"
trap 'rm -rf "$ROOT"' EXIT
chmod 755 "$ROOT"
APP="$ROOT/usr/share/podbalk"
EXT="$ROOT/usr/share/gnome-shell/extensions/podbalk@podbalk.local"
UNITS="$ROOT/usr/lib/systemd/user"
umask 022
mkdir -p "$APP/icons" "$EXT/icons" "$UNITS/graphical-session.target.wants" \
    "$ROOT/usr/bin" "$ROOT/usr/share/applications" "$ROOT/usr/share/doc/podbalk" "$ROOT/DEBIAN"

install -m 755 podbalkd.py podbalk-app.py "$APP/"
install -m 644 extension/icons/*.svg "$APP/icons/"
install -m 644 extension/icons/*.svg "$EXT/icons/"
install -m 644 extension/{metadata.json,extension.js,stylesheet.css} "$EXT/"
install -m 644 README.md "$ROOT/usr/share/doc/podbalk/"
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
Comment=Batterij en bediening van AirPods
Exec=/usr/bin/podbalk
Icon=audio-headphones
Categories=AudioVideo;Audio;
Keywords=AirPods;Bluetooth;batterij;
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
Description: Batterij en bediening van AirPods in de bovenbalk
 Toont de batterij van AirPods en het oplaaddoosje in de bovenbalk van GNOME,
 met geschatte luistertijd, geluidsmodi en apparaatinformatie.
EOF
mkdir -p dist
dpkg-deb --root-owner-group --build "$ROOT" "dist/podbalk_${VERSION}_all.deb"
