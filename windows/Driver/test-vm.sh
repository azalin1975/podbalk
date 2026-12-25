#!/bin/bash
# Aparte VM om de driver te testen: een volledige kopie van podbalk-win11, maar zonder Secure Boot.
# De gewone VM verandert niet en houdt Secure Boot.
#   ./test-vm.sh maak        kopie maken (de gewone VM moet uit staan)
#   ./test-vm.sh bluetooth   Bluetooth van deze laptop aan de test-VM geven (vraagt je sudo-wachtwoord)
#   ./test-vm.sh terug       Bluetooth terug naar Ubuntu
#   ./test-vm.sh xml         alleen tonen hoe de test-VM eruit komt te zien
set -euo pipefail
export LIBVIRT_DEFAULT_URI=qemu:///system LC_ALL=C
BRON=podbalk-win11
VM=podbalk-driver
POOL_MAP=/var/lib/libvirt/images
HIER="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
USB="$HIER/../../bluetooth-usb.xml"

xml() {
  virsh dumpxml --inactive "$BRON" | python3 -c '
import sys, xml.etree.ElementTree as T
vm, disk = sys.argv[1:]
root = T.parse(sys.stdin).getroot()
root.find("name").text = vm
root.remove(root.find("uuid"))
os = root.find("os")
for name in ("firmware", "loader", "nvram"):
    for item in os.findall(name): os.remove(item)
firmware = T.Element("firmware")
for feature in ("enrolled-keys", "secure-boot"): T.SubElement(firmware, "feature", enabled="no", name=feature)
os.insert(1, firmware)
devices = root.find("devices")
for item in devices.findall("disk"):
    if item.get("device") == "disk": item.find("source").set("file", disk)
for item in devices.findall("interface"):
    for mac in item.findall("mac"): item.remove(mac)
for item in devices.findall("hostdev"): devices.remove(item)
print(T.tostring(root, encoding="unicode"))' "$VM" "$POOL_MAP/$VM.qcow2"
}
los() { if virsh dumpxml "$VM" | grep -q "id='0x0026'"; then virsh detach-device "$VM" "$USB" --live; fi; }

case "${1:-}" in
  xml) xml ;;
  maak)
    [ "$(virsh domstate "$BRON")" = "shut off" ] || { echo "Zet $BRON eerst uit."; exit 1; }
    if virsh dominfo "$VM" >/dev/null 2>&1; then echo "$VM bestaat al; niets gewijzigd."; exit 1; fi
    POOL="$(virsh vol-pool "$POOL_MAP/$BRON.qcow2")"
    echo "Schijf kopiëren; dat duurt even..."
    virsh vol-clone --pool "$POOL" "$BRON.qcow2" "$VM.qcow2"
    T="$(mktemp)"; trap 'rm -f "$T"' EXIT
    xml > "$T"
    virsh define --validate "$T"
    echo "== KLAAR: start hem met: virsh -c qemu:///system start $VM ==" ;;
  bluetooth)
    sudo modprobe -r btusb
    los; sleep 2
    virsh attach-device "$VM" "$USB" --live
    echo "== Bluetooth is bij $VM ==" ;;
  terug)
    los
    sudo modprobe btusb
    echo "== Bluetooth is terug in Ubuntu ==" ;;
  *) sed -n '2,9s/^# \?//p' "$0"; exit 2 ;;
esac
