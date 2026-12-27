#!/bin/bash
# Installeert Podbalk voor de huidige gebruiker (geen sudo). Verwijderen: ./install.sh --uninstall
set -euo pipefail
cd "$(dirname "$(readlink -f "$0")")"
DATA="${XDG_DATA_HOME:-$HOME/.local/share}"
APP="$DATA/podbalk"
EXT="$DATA/gnome-shell/extensions/podbalk@podbalk.local"
UNIT="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user/podbalk.service"
DESKTOP="$DATA/applications/org.podbalk.App.desktop"
ICON="$DATA/icons/hicolor/scalable/apps/org.podbalk.App.svg"

if [ "${1:-}" = "--uninstall" ]; then
    systemctl --user disable --now podbalk.service || true
    gnome-extensions disable podbalk@podbalk.local || true
    rm -rf "$APP" "$EXT"
    rm -f "$UNIT" "$DESKTOP" "$ICON"
    systemctl --user daemon-reload
    echo "Podbalk is verwijderd."
    exit
fi

mkdir -p "$APP" "$EXT/icons" "$APP/icons" "$(dirname "$UNIT")" "$(dirname "$DESKTOP")" "$(dirname "$ICON")"
install -m 755 podbalkd.py podbalk-app.py "$APP/"
install -m 644 podbalk_teksten.py extension/{teksten,metadata}.json "$APP/"
install -m 644 extension/{metadata.json,extension.js,stylesheet.css,teksten.json} "$EXT/"
install -m 644 extension/icons/*.svg "$EXT/icons/"
install -m 644 extension/icons/*.svg "$APP/icons/"
install -m 644 LICENSE "$APP/"
install -m 644 org.podbalk.App.svg "$ICON"
cat > "$UNIT" <<EOF
[Unit]
Description=Podbalk: AirPods-status
PartOf=graphical-session.target
After=graphical-session.target
[Service]
ExecStart=/usr/bin/python3 -W ignore::DeprecationWarning %h/${APP#"$HOME"/}/podbalkd.py
Restart=on-failure
RestartSec=5
[Install]
WantedBy=graphical-session.target
EOF
cat > "$DESKTOP" <<EOF
[Desktop Entry]
Type=Application
Name=Podbalk
Comment=Battery and controls for AirPods
Comment[nl]=Batterij en bediening van AirPods
Comment[de]=Akku und Steuerung für AirPods
Comment[fr]=Batterie et commandes des AirPods
Comment[es]=Batería y controles de los AirPods
Exec=/usr/bin/python3 "$APP/podbalk-app.py"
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
Exec=/usr/bin/python3 "$APP/podbalk-app.py" --about
EOF
systemctl --user daemon-reload
systemctl --user reenable podbalk.service
systemctl --user restart podbalk.service
# GNOME laadt een nieuwe extensie onder Wayland pas na opnieuw inloggen; zet hem nu vast aan.
python3 - <<'EOF'
from gi.repository import Gio
s = Gio.Settings.new("org.gnome.shell")
uuid = "podbalk@podbalk.local"
enabled = s.get_strv("enabled-extensions")
if uuid not in enabled:
    s.set_strv("enabled-extensions", [*enabled, uuid])
s.set_strv("disabled-extensions", [u for u in s.get_strv("disabled-extensions") if u != uuid])
Gio.Settings.sync()
EOF
echo "Klaar. Log uit en weer in om de (nieuwe) widget in de bovenbalk te zien."
