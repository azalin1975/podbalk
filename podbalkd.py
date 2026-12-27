#!/usr/bin/python3
"""Podbalk-dienst: praat met AirPods via Apple's accessoireprotocol (AAP, L2CAP PSM 0x1001)
en biedt de status aan op de sessiebus als org.podbalk.Daemon."""
import json
import locale
import logging
import os
import re
import socket
import subprocess
import threading
import time

import gi
gi.require_version("Gio", "2.0")
from gi.repository import Gio, GLib

from podbalk_teksten import TEXTS, _, number

BUS_NAME = "org.podbalk.Daemon"
PATH = "/org/podbalk/Daemon"
XML = f"""<node><interface name="{BUS_NAME}">
<method name="GetState"><arg name="state" type="a{{sv}}" direction="out"/></method>
<method name="Set"><arg name="key" type="s" direction="in"/><arg name="value" type="v" direction="in"/></method>
<method name="GetInfo"><arg name="sections" type="a(sa(ss))" direction="out"/></method>
<method name="GetKeys"><arg name="keys" type="s" direction="out"/></method>
<signal name="StateChanged"><arg name="state" type="a{{sv}}"/></signal>
</interface></node>"""

AAP_UUID = "74ec2172-0bad-4d01-8f77-997b2be0722a"
PSM = 0x1001
HEADER = b"\x04\x00\x04\x00"
HANDSHAKE = bytes.fromhex("00000400010002000000000000000000")
FEATURES = HEADER + bytes.fromhex("4d00ff00000000000000")
NOTIFY = HEADER + bytes.fromhex("0f00ffffffff")
# Vraagt soort 1 (herkent het wisselende Bluetooth-adres) en 4 (ontsleutelt de batterij in het signaal).
KEYS = HEADER + bytes.fromhex("30000500")
KEY_NAMES = {1: "irk", 4: "enc"}

OP_BATTERY, OP_EAR, OP_CONTROL, OP_INFO, OP_KEYS, OP_SPEECH = 0x04, 0x06, 0x09, 0x1D, 0x31, 0x4B
CTL_MODE, CTL_CONVERSATION, CTL_ADAPTIVE = 0x0D, 0x28, 0x2E
PODS = {0x04: "left", 0x02: "right", 0x08: "case"}
MODES = {1: "off", 2: "anc", 3: "transparency", 4: "adaptive"}
MODE_CODES = {v: k for k, v in MODES.items()}
LOW_LIMIT = 10              # standaardgrens voor de melding; 0 is geen melding
LOW_MARGIN = 5              # zoveel punten boven de grens mag er later weer een melding komen
POD_NAMES = {"left": "Links", "right": "Rechts", "case": "Doosje"}
MODE_NAMES = {"off": "Uit", "anc": "Ruisonderdrukking", "transparency": "Transparantie",
              "adaptive": "Adaptief"}
# Startwaarden in uren per volle lading. Apple geeft alleen cijfers met ruisonderdrukking en
# met alles uit; voor transparantie en adaptief nemen we voorzichtig het ANC-cijfer.
# Daarna leert Podbalk van het gemeten verbruik.
def hours_for(anc, off):
    return {"off": float(off), "anc": float(anc), "transparency": float(anc), "adaptive": float(anc)}


HOURS = hours_for(4, 6)
# Modelnummers volgens https://support.apple.com/en-us/109525:
# oortjes -> (naam, modelnummer doosje, uren per lading)
MODELS = {number: details for numbers, details in {
    ("A3531", "A3532", "A3533"): ("AirPods 5", "A3530", HOURS),
    ("A3439", "A3440", "A3441"): ("AirPods 5 met draadloos oplaaddoosje", "A3529", hours_for(5, 7)),
    ("A3050", "A3053", "A3054"): ("AirPods 4", "", HOURS),
    ("A3055", "A3056", "A3057"): ("AirPods 4 met ruisonderdrukking", "", HOURS),
    ("A3063", "A3064", "A3065"): ("AirPods Pro 3", "", HOURS),
    ("A3047", "A3048", "A3049"): ("AirPods Pro 2 (USB-C)", "", HOURS),
    ("A2698", "A2699", "A2931"): ("AirPods Pro 2 (Lightning)", "", HOURS),
}.items() for number in numbers}
INFO_FIELDS = ("name", "model", "maker", "serial", "firmware", "firmware2", "hardware",
               "updater", "serial_left", "serial_right")
CODECS = {0: "SBC", 2: "AAC"}
RESUME_WITHIN = 600         # seconden na het pauzeren; daarna begint de muziek niet meer vanzelf
LEARN_DROP = 5              # procentpunten verbruik per meting
MEMORY = os.path.join(GLib.get_user_state_dir(), "podbalk", "state.json")
SETTINGS = os.path.join(GLib.get_user_config_dir(), "podbalk", "settings.json")
log = logging.getLogger("podbalk")


def control(identifier, value):
    return HEADER + bytes([OP_CONTROL, 0, identifier, value, 0, 0, 0])


def parse(packet):
    """Vertaal een pakket naar (soort, gegevens), of None als het ons niet aangaat."""
    if len(packet) < 7 or packet[:4] != HEADER:
        return None
    op, data = packet[4] | packet[5] << 8, packet[6:]
    if op == OP_BATTERY:
        result = {}
        for i in range(data[0]):
            entry = data[1 + i * 5:6 + i * 5]
            if len(entry) == 5 and entry[0] in PODS:
                # status: 1 = laadt, 2 = laadt niet, 4 = niet bereikbaar
                result[PODS[entry[0]]] = (entry[2], entry[3])
        return "battery", result
    if op == OP_INFO and len(data) > 5:
        # 5 bytes kop, daarna teksten die elk met een nulbyte eindigen
        texts = data[5:].split(b"\0")
        return "info", {k: t.decode("utf-8", "replace") for k, t in zip(INFO_FIELDS, texts)}
    if op == OP_KEYS:
        # aantal, en per sleutel: soort, 0, lengte, 0 en de sleutel zelf
        keys, rest = {}, data[1:]
        for _i in range(data[0]):
            if len(rest) < 4 or len(rest) < 4 + rest[2]:
                break
            if rest[0] in KEY_NAMES and rest[2] == 16:
                keys[KEY_NAMES[rest[0]]] = rest[4:20].hex()
            rest = rest[4 + rest[2]:]
        return "keys", keys
    if op == OP_EAR and len(data) >= 2:
        return "ear", sum(b == 0 for b in data[:2])
    if op == OP_CONTROL and len(data) >= 2:
        return "control", (data[0], data[1])
    if op == OP_SPEECH and len(data) >= 4:
        return "speech", data[3]
    return None


def empty_state():
    state = {"connected": False, "name": "", "mode": "", "in_ear": -1,
             "conversation": False, "adaptive_level": -1, "case_seen": 0}
    for pod in PODS.values():
        # online=False met level>=0 betekent: laatst bekende waarde
        state.update({f"{pod}_level": -1, f"{pod}_charging": False, f"{pod}_online": False})
    return state


def load_json(path):
    try:
        with open(path) as f:
            data = json.load(f)
        return data if isinstance(data, dict) else {}
    except (OSError, ValueError):
        return {}


def save_json(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path + ".tmp", "w") as f:
        json.dump(data, f)
    os.replace(path + ".tmp", path)


class Usage:
    """Leert per geluidsmodus hoeveel uur een volle lading meegaat."""
    def __init__(self, hours=None):
        self.hours = {m: float(h) for m, h in (hours or {}).items()
                      if m in HOURS and isinstance(h, (int, float)) and 1 <= h <= 15}
        self.base = HOURS
        self.reset()

    def full(self, mode):
        return self.hours.get(mode, self.base[mode])

    def reset(self):
        self.last = self.start = None

    def sample(self, mode, levels, now):
        """Verwerk batterijstanden tijdens het luisteren; True als er iets geleerd is."""
        key = (mode, frozenset(levels))
        lowest = min(levels.values())
        if not self.last or self.last[0] != key or lowest > self.last[1]:
            self.start = None
            self.last = (key, lowest)
            return False
        if lowest == self.last[1]:
            return False
        self.last = (key, lowest)
        # Begin te meten op het moment dat de stand net een procent is gezakt.
        if not self.start:
            self.start = (now, lowest)
            return False
        elapsed, drop = now - self.start[0], self.start[1] - lowest
        if drop < LEARN_DROP:
            return False
        self.start = (now, lowest)
        measured = max(1.0, min(15.0, elapsed / 3600 * 100 / drop))
        old = self.full(mode)
        self.hours[mode] = round(old * 0.7 + measured * 0.3, 2)
        return True

    def minutes(self, mode, levels):
        if mode not in HOURS or not levels:
            return -1
        return round(min(levels.values()) / 100 * self.full(mode) * 60)


class LowBattery:
    """Meldt per oortje en voor het doosje één keer dat de batterij bijna leeg is."""
    def __init__(self, settings=None):
        settings = settings or {}
        self.enabled = settings.get("low_alert") is not False
        # Tot en met 1.5.0 hadden links en rechts een eigen grens; de hoogste telt, dan komt de melding nooit later.
        before = max(self.valid(settings.get("low_left")), self.valid(settings.get("low_right")))
        self.limits = {"pods": self.valid(settings.get("low_pods", before)), "case": self.valid(settings.get("low_case"))}
        self.warned = set()      # (adres, onderdeel); blijft staan als de verbinding even wegvalt

    @staticmethod
    def group(pod):
        """De oortjes delen een grens, maar melden zich elk apart."""
        return "case" if pod == "case" else "pods"

    @staticmethod
    def valid(limit):
        return limit if type(limit) is int and 0 <= limit <= 50 else LOW_LIMIT

    def settings(self):
        return {"low_alert": self.enabled, **{f"low_{group}": limit for group, limit in self.limits.items()}}

    def set(self, key, value):
        if key == "low_alert":
            self.enabled = bool(value)
            return
        group = key.removeprefix("low_")
        self.limits[group] = self.valid(value)
        self.warned = {entry for entry in self.warned if self.group(entry[1]) != group}

    def update(self, address, pods):
        """Neemt {onderdeel: (stand, laadt)} van wat nu bereikbaar is; geeft wat er gemeld moet worden."""
        low = {}
        for pod, (level, charging) in pods.items():
            entry, limit = (address, pod), self.limits[self.group(pod)]
            if level >= limit + LOW_MARGIN:
                self.warned.discard(entry)
            elif self.enabled and limit and level <= limit and not charging and entry not in self.warned:
                self.warned.add(entry)
                low[pod] = level
        return low


class Daemon:
    def __init__(self):
        self.system = Gio.bus_get_sync(Gio.BusType.SYSTEM)
        self.session = Gio.bus_get_sync(Gio.BusType.SESSION)
        self.state = empty_state()
        settings = load_json(SETTINGS)
        self.ear_pause = bool(settings.get("ear_pause", True))
        self.low = LowBattery(settings)
        memory = load_json(MEMORY)
        self.usage = Usage(memory.get("hours"))
        self.cases = memory.get("case", {})     # adres -> [percentage, tijdstip]
        self.address = None      # apparaat dat volgens BlueZ verbonden is
        self.name = ""
        self.info = {}           # apparaatgegevens; worden niet op schijf bewaard
        self.bluez = {}
        self.sock = None
        self.watch = self.retry = self.rescan = 0
        self.delay = 2
        self.generation = 0      # maakt verlopen verbindingspogingen herkenbaar
        self.paused, self.resume_at = [], 0   # blijft staan als de verbinding wegvalt, zoals in het doosje
        self.paused_at, self.paused_by = 0, None
        self.resuming = 0
        self.ducked = None
        self.key_requests = []   # wachtende aanvragen; de sleutels zelf bewaart de dienst niet

        node = Gio.DBusNodeInfo.new_for_xml(XML)
        self.session.register_object(PATH, node.interfaces[0], self.on_call, None, None)
        for signal in ("PropertiesChanged", "InterfacesAdded", "InterfacesRemoved"):
            self.system.signal_subscribe("org.bluez", None, signal, None, None,
                                         Gio.DBusSignalFlags.NONE, self.on_bluez)
        Gio.bus_watch_name_on_connection(self.system, "org.bluez", Gio.BusNameWatcherFlags.NONE,
                                         self.on_bluez, self.on_bluez)
        GLib.timeout_add_seconds(30, self.check_listening)
        self.scan()

    # --- instellingen ---------------------------------------------------
    def save_settings(self):
        save_json(SETTINGS, {"ear_pause": self.ear_pause, **self.low.settings()})

    def save_memory(self):
        save_json(MEMORY, {"hours": self.usage.hours, "case": self.cases})

    # --- D-Bus ----------------------------------------------------------
    def variant(self):
        state = {**self.state, "ear_pause": self.ear_pause, **self.low.settings(),
                 "minutes_left": self.usage.minutes(self.state["mode"], self.pod_levels())}
        def wrap(v):
            kind = "b" if isinstance(v, bool) else "i" if isinstance(v, int) else "s"
            return GLib.Variant(kind, v)
        return GLib.Variant("(a{sv})", ({k: wrap(v) for k, v in state.items()},))

    def publish(self):
        self.session.emit_signal(None, PATH, BUS_NAME, "StateChanged", self.variant())

    def on_call(self, _con, _sender, _path, _iface, method, params, invocation):
        if method == "GetState":
            invocation.return_value(self.variant())
            return
        if method == "GetInfo":
            invocation.return_value(GLib.Variant("(a(sa(ss)))", (self.info_sections(),)))
            return
        if method == "GetKeys":
            self.request_keys(invocation)
            return
        try:
            self.set(*params.unpack())
        except (KeyError, TypeError, ValueError, OSError) as e:
            invocation.return_dbus_error(BUS_NAME + ".Failed", str(e) or type(e).__name__)
        else:
            invocation.return_value(None)

    def set(self, key, value):
        if key == "ear_pause":
            self.ear_pause = bool(value)
            self.paused = []
            self.save_settings()
            self.publish()
            return
        if key in self.low.settings():
            self.low.set(key, value)
            self.save_settings()
            self.check_low(remembered=True)
            self.publish()
            return
        if key == "mode":
            packet = control(CTL_MODE, MODE_CODES[value])
        elif key == "conversation":
            packet = control(CTL_CONVERSATION, 1 if value else 2)
        elif key == "adaptive_level":
            packet = control(CTL_ADAPTIVE, max(0, min(100, int(value))))
        else:
            raise ValueError(f"onbekende instelling: {key}")
        if not self.sock:
            raise OSError(_("AirPods zijn niet verbonden"))
        self.sock.send(packet)
        # Een moduswissel bevestigen de AirPods zelf; de andere twee niet (getest op AirPods 5).
        if key != "mode":
            self.state[key] = packet[7] == 1 if key == "conversation" else packet[7]
            self.publish()

    def request_keys(self, invocation):
        try:
            if not self.sock:
                raise OSError(_("AirPods zijn niet verbonden"))
            self.sock.send(KEYS)
        except OSError as e:
            invocation.return_dbus_error(BUS_NAME + ".Failed", str(e))
            return
        self.key_requests.append(invocation)
        GLib.timeout_add_seconds(5, self.fail_keys, invocation)

    def fail_keys(self, invocation):
        if invocation in self.key_requests:
            self.key_requests.remove(invocation)
            invocation.return_dbus_error(BUS_NAME + ".Failed", _("Deze AirPods geven geen sleutel af"))
        return GLib.SOURCE_REMOVE

    def on_keys(self, keys):
        if keys.keys() != set(KEY_NAMES.values()):
            return
        requests, self.key_requests = self.key_requests, []
        for invocation in requests:
            invocation.return_value(GLib.Variant("(s)", (json.dumps({"podbalk_sleutel": 1, **keys}),)))

    # --- BlueZ ----------------------------------------------------------
    def on_bluez(self, *_args):
        if not self.rescan:
            self.rescan = GLib.timeout_add(500, self.scan)

    def scan(self):
        self.rescan = 0
        found = None
        try:
            objects = self.system.call_sync(
                "org.bluez", "/", "org.freedesktop.DBus.ObjectManager", "GetManagedObjects",
                None, None, Gio.DBusCallFlags.NO_AUTO_START, 3000, None).unpack()[0]
            for path, interfaces in objects.items():
                dev = interfaces.get("org.bluez.Device1", {})
                if dev.get("Connected") and dev.get("Paired") and AAP_UUID in dev.get("UUIDs", []):
                    found = dev["Address"]
                    self.name = dev.get("Alias", "AirPods")
                    codec = next((t["Codec"] for t in (o.get("org.bluez.MediaTransport1", {})
                                                       for o in objects.values())
                                  if t.get("Device") == path and "Codec" in t), None)
                    self.bluez = {"modalias": dev.get("Modalias", ""), "codec": codec}
                    break
        except GLib.Error as e:
            log.info("BlueZ niet bereikbaar: %s", e.message)
        if found != self.address:
            self.close()
            self.state = empty_state()
            self.address, self.delay = found, 2
            self.publish()
            if found:
                self.connect()
        return GLib.SOURCE_REMOVE

    # --- verbinding -----------------------------------------------------
    def connect(self):
        self.retry = 0
        self.generation += 1
        threading.Thread(target=self.connect_thread, daemon=True,
                         args=(self.address, self.generation)).start()
        return GLib.SOURCE_REMOVE

    def connect_thread(self, address, generation):
        sock = socket.socket(socket.AF_BLUETOOTH, socket.SOCK_SEQPACKET, socket.BTPROTO_L2CAP)
        try:
            sock.settimeout(10)
            sock.connect((address, PSM))
            sock.send(HANDSHAKE)
            sock.recv(2048)      # wacht op de bevestiging voordat we meer sturen
            sock.send(FEATURES)
            sock.send(NOTIFY)
            sock.setblocking(False)
        except OSError as e:
            sock.close()
            GLib.idle_add(self.connected, None, generation, e)
        else:
            GLib.idle_add(self.connected, sock, generation, None)

    def connected(self, sock, generation, error):
        if generation != self.generation:
            if sock:
                sock.close()
        elif error:
            log.warning("verbinden mislukt: %s", error)
            self.schedule_retry()
        else:
            log.info("verbonden met AirPods")
            self.sock, self.delay = sock, 2
            self.watch = GLib.io_add_watch(
                sock.fileno(), GLib.PRIORITY_DEFAULT,
                GLib.IOCondition.IN | GLib.IOCondition.HUP | GLib.IOCondition.ERR, self.on_data)
            self.state.update(connected=True, name=self.name)
            if self.address in self.cases:
                self.state["case_level"], self.state["case_seen"] = self.cases[self.address]
            self.publish()
        return GLib.SOURCE_REMOVE

    def schedule_retry(self):
        if self.address and not self.retry:
            self.retry = GLib.timeout_add_seconds(self.delay, self.connect)
            self.delay = min(self.delay * 2, 60)

    def close(self):
        self.generation += 1
        for source in (self.watch, self.retry):
            if source:
                GLib.source_remove(source)
        self.watch = self.retry = 0
        if self.sock:
            self.sock.close()
            self.sock = None
        self.usage.reset()
        self.info = {}
        self.ducked = None

    def on_data(self, _fd, _condition):
        try:
            packet = self.sock.recv(4096)
        except BlockingIOError:
            return GLib.SOURCE_CONTINUE
        except OSError:
            packet = b""
        if not packet:
            log.info("verbinding verbroken")
            self.watch = 0       # deze bron verwijderen we via de returnwaarde
            self.close()
            self.state = empty_state()
            self.publish()
            self.schedule_retry()
            return GLib.SOURCE_REMOVE
        event = parse(packet)
        if event:
            before = dict(self.state)
            getattr(self, "on_" + event[0])(event[1])
            if self.state != before:
                self.publish()
        return GLib.SOURCE_CONTINUE

    # --- apparaatinformatie ---------------------------------------------
    def info_sections(self):
        """Alle bekende gegevens als [(kop, [(label, waarde)])], klaar om te tonen."""
        state, info = self.state, self.info
        if not state["connected"]:
            return []
        name, case_model, _hours = MODELS.get(info.get("model"), ("", "", None))
        def level(pod):
            if state[f"{pod}_level"] < 0:
                return _("Nog niet gemeten")
            text = f"{state[f'{pod}_level']}%"
            return _("{} (laadt op)", text) if state[f"{pod}_charging"] else text
        def when(stamp):
            return time.strftime("%x %H:%M", time.localtime(stamp)) if stamp else ""
        mode = state["mode"]
        full = ""
        if mode in HOURS:
            source = "gemeten" if mode in self.usage.hours else "volgens Apple" \
                if name.startswith("AirPods 5") and mode in ("anc", "off") else "schatting"
            full = _("{} uur ({})", number(self.usage.full(mode)), _(source))
        product = re.search(r"p([0-9A-F]{4})", self.bluez.get("modalias", ""))
        codec = self.bluez.get("codec")
        firmware = info.get("firmware", "")
        second = info.get("firmware2", "")
        sections = [
            ("AirPods", [
                (_("Naam"), state["name"]),
                (_("Model"), _(name) if name in TEXTS else name),
                (_("Modelnummer"), info.get("model", "")),
                (_("Fabrikant"), info.get("maker", "")),
                (_("Serienummer"), info.get("serial", "")),
                (_("Serienummer links"), info.get("serial_left", "")),
                (_("Serienummer rechts"), info.get("serial_right", "")),
                ("Firmware", firmware),
                (_("Tweede firmwareversie"), second if second != firmware else ""),
                (_("Hardwareversie"), info.get("hardware", "")),
            ]),
            (_("Gebruik"), [
                (_("Batterij links"), level("left")),
                (_("Batterij rechts"), level("right")),
                (_("In je oren"), {0: _("Geen"), 1: _("Eén oortje"), 2: _("Beide oortjes")}.get(state["in_ear"], "")),
                (_("Geluidsmodus"), _(MODE_NAMES[mode]) if mode in MODE_NAMES else ""),
                (_("Volle lading in deze modus"), full),
            ]),
            (_("Oplaaddoosje"), [
                (_("Batterij"), level("case")),
                (_("Gemeten op"), when(state["case_seen"])),
                (_("Modelnummer"), case_model),
            ]),
            (_("Verbinding"), [
                (_("Bluetooth-adres"), self.address or ""),
                (_("Product-ID"), product[1] if product else ""),
                (_("Audiocodec"), "" if codec is None else CODECS.get(codec) or _("Overig")),
            ]),
        ]
        return [(title, [row for row in rows if row[1]]) for title, rows in sections]

    def on_info(self, info):
        self.info = info
        self.usage.base = MODELS.get(info.get("model"), ("", "", HOURS))[2]
        self.publish()

    # --- gebeurtenissen -------------------------------------------------
    def check_low(self, remembered=False):
        """Na een andere instelling telt ook de onthouden stand van het doosje: een nieuwe meting kan lang duren."""
        low = self.low.update(self.address, {
            pod: (self.state[f"{pod}_level"], self.state[f"{pod}_charging"]) for pod in PODS.values()
            if self.state[f"{pod}_online"] or remembered and pod == "case" and self.state["case_level"] >= 0})
        if low:
            self.notify(_("Batterij bijna leeg"), " · ".join(f"{_(POD_NAMES[pod])} {level}%" for pod, level in low.items()))

    def pod_levels(self):
        return {p: self.state[f"{p}_level"] for p in ("left", "right")
                if self.state[f"{p}_online"] and not self.state[f"{p}_charging"]}

    def check_listening(self):
        """Meet alleen verbruik zolang er echt geluisterd wordt."""
        if self.usage.last and not (self.state["in_ear"] > 0 and self.players("Playing")):
            self.usage.reset()
        return GLib.SOURCE_CONTINUE

    def on_battery(self, pods):
        for pod, (level, status) in pods.items():
            online = status in (1, 2) and level <= 100
            self.state[f"{pod}_online"] = online
            self.state[f"{pod}_charging"] = online and status == 1
            if online:
                self.state[f"{pod}_level"] = level
        if self.state["case_online"]:
            # Het doosje meldt zich alleen via een oortje dat erin ligt; bewaar de stand.
            now = int(time.time())
            if (self.cases.get(self.address) or [None])[0] != self.state["case_level"] \
                    or now - self.state["case_seen"] >= 60:
                self.state["case_seen"] = now
                self.cases[self.address] = [self.state["case_level"], now]
                self.save_memory()
        self.check_low()
        levels = self.pod_levels()
        if not levels:
            return
        if self.state["mode"] in HOURS and self.state["in_ear"] > 0 and self.players("Playing"):
            if self.usage.sample(self.state["mode"], levels, time.monotonic()):
                self.save_memory()

    def on_control(self, change):
        identifier, value = change
        if identifier == CTL_MODE and value in MODES:
            self.state["mode"] = MODES[value]
        elif identifier == CTL_CONVERSATION:
            self.state["conversation"] = value == 1
        elif identifier == CTL_ADAPTIVE:
            self.state["adaptive_level"] = value

    def on_ear(self, count):
        previous, self.state["in_ear"] = self.state["in_ear"], count
        if not self.ear_pause:
            return
        if count < previous:
            playing = self.players("Playing")
            if playing:
                self.paused, self.resume_at = playing, previous
                self.paused_at, self.paused_by = time.monotonic(), self.address
                self.media(playing, "Pause")
        elif previous >= 0:
            self.resume()
        elif not self.resuming:
            self.resume_on_airpods()

    def resume(self):
        """Speelt verder als er evenveel oortjes in zitten als voor het pauzeren."""
        if self.paused and self.can_resume():
            self.media(self.paused, "Play")
            self.paused = []

    def can_resume(self):
        if time.monotonic() - self.paused_at > RESUME_WITHIN or self.paused_by != self.address:
            self.paused = []
        return bool(self.paused) and self.state["in_ear"] >= self.resume_at

    def resume_on_airpods(self):
        """Net opnieuw verbonden: wacht tot het geluid weer naar de AirPods gaat, anders klinkt het door de luidsprekers."""
        self.resuming = 0
        if self.paused and self.can_resume():
            if self.address.replace(":", "_") in self.wpctl("inspect", "@DEFAULT_AUDIO_SINK@"):
                self.resume()
            else:
                self.resuming = GLib.timeout_add_seconds(1, self.resume_on_airpods)
        return GLib.SOURCE_REMOVE

    def on_speech(self, level):
        """Gespreksdetectie: zet het geluid zachter zolang de drager praat."""
        if level <= 2 and self.ducked is None:
            info = self.wpctl("inspect", "@DEFAULT_AUDIO_SINK@")
            volume = re.search(r"([\d.]+)", self.wpctl("get-volume", "@DEFAULT_AUDIO_SINK@"))
            sink = re.match(r"id (\d+)", info)
            if sink and volume and self.address.replace(":", "_") in info:
                self.ducked = (sink[1], volume[1])
                self.wpctl("set-volume", sink[1], f"{float(volume[1]) * 0.3:.2f}")
        elif level > 2 and self.ducked:
            self.wpctl("set-volume", *self.ducked)
            self.ducked = None

    @staticmethod
    def wpctl(*args):
        try:
            return subprocess.run(["wpctl", *args], capture_output=True, text=True, timeout=2).stdout
        except (OSError, subprocess.TimeoutExpired):
            return ""

    # --- mediaspelers en meldingen --------------------------------------
    def players(self, status):
        result = []
        try:
            names = self.session.call_sync(
                "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "ListNames",
                None, None, Gio.DBusCallFlags.NONE, 1000, None).unpack()[0]
        except GLib.Error:
            return result
        for name in names:
            if not name.startswith("org.mpris.MediaPlayer2."):
                continue
            try:
                value = self.session.call_sync(
                    name, "/org/mpris/MediaPlayer2", "org.freedesktop.DBus.Properties", "Get",
                    GLib.Variant("(ss)", ("org.mpris.MediaPlayer2.Player", "PlaybackStatus")),
                    None, Gio.DBusCallFlags.NONE, 500, None).unpack()[0]
                if value == status:
                    result.append(name)
            except GLib.Error:
                pass
        return result

    def media(self, players, action):
        for name in players:
            self.session.call(name, "/org/mpris/MediaPlayer2", "org.mpris.MediaPlayer2.Player",
                              action, None, None, Gio.DBusCallFlags.NO_AUTO_START, 1000, None, None)

    def notify(self, title, body):
        hints = {"suppress-sound": GLib.Variant("b", True), "desktop-entry": GLib.Variant("s", "org.podbalk.App")}
        self.session.call(
            "org.freedesktop.Notifications", "/org/freedesktop/Notifications",
            "org.freedesktop.Notifications", "Notify",
            GLib.Variant("(susssasa{sv}i)", ("Podbalk", 0, "battery-low-symbolic", title, body, [], hints, -1)),
            None, Gio.DBusCallFlags.NONE, 1000, None, None)


def main():
    logging.basicConfig(level=logging.INFO, format="%(message)s")
    try:
        locale.setlocale(locale.LC_TIME, "")   # datums zoals in de rest van het systeem
    except locale.Error as e:
        log.info("landinstelling onbekend: %s", e)
    loop = GLib.MainLoop()
    daemon = Daemon()
    lost = []

    def on_lost(*_args):
        log.error("busnaam niet beschikbaar; draait Podbalk al?")
        lost.append(True)
        loop.quit()

    Gio.bus_own_name_on_connection(daemon.session, BUS_NAME, Gio.BusNameOwnerFlags.NONE, None, on_lost)
    loop.run()
    return 1 if lost else 0


if __name__ == "__main__":
    raise SystemExit(main())
