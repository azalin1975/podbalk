import unittest
import ast, json, os, re, tempfile
from unittest import mock
import podbalk_teksten as t
t.language = "nl"
import podbalkd as p

BATTERY = bytes.fromhex("04000400040003020164020104016302010801000401")

def daemon():
    d = p.Daemon.__new__(p.Daemon)
    d.state, d.ear_pause, d.paused, d.low = p.empty_state(), True, [], p.LowBattery()
    d.paused_at, d.paused_by, d.resuming, d.resume_at = 0, None, 0, 0
    d.address, d.cases, d.usage = 'AA', {}, p.Usage()
    d.save_memory, d.publish = mock.Mock(), mock.Mock()
    d.info, d.bluez = {}, {"modalias": "bluetooth:v004Cp2030d215E", "codec": 2}
    d.notify, d.media = mock.Mock(), mock.Mock()
    d.players = mock.Mock(return_value=["speler"])
    return d

class Tests(unittest.TestCase):
    def test_battery(self):
        d = daemon(); d.on_battery(p.parse(BATTERY)[1])
        self.assertEqual((d.state["left_level"], d.state["right_level"]), (99, 100))
        self.assertEqual((d.state["case_level"], d.state["case_online"]), (-1, False))
    def test_case_remembers_last_level(self):
        d = daemon(); d.on_battery({"case": (60, 1)}); d.on_battery({"case": (0, 4)})
        self.assertEqual((d.state["case_level"], d.state["case_online"], d.state["case_charging"]), (60, False, False))
    def test_bad_packets(self):
        for n in range(len(BATTERY)): p.parse(BATTERY[:n])
        self.assertIsNone(p.parse(b"\x01\x00\x04\x00\x00\x00\x01\x00"))
    def test_low_battery_once_per_pod(self):
        d = daemon()
        for level in (25, 11, 10, 9, 11, 10): d.on_battery({"left": (level, 2), "right": (50, 2)})
        d.notify.assert_called_once_with("Batterij bijna leeg", "Links 10%")
        d.generation = d.watch = d.retry = 0; d.sock = None; d.close(); d.state = p.empty_state()
        d.on_battery({"left": (8, 2)}); self.assertEqual(d.notify.call_count, 1)   # ook niet na opnieuw verbinden
        d.on_battery({"left": (60, 1)}); d.on_battery({"left": (10, 2), "case": (7, 2)})
        d.notify.assert_called_with("Batterij bijna leeg", "Links 10% · Doosje 7%")
    def test_low_battery_ignores_charging_and_unreachable(self):
        d = daemon(); d.on_battery({"left": (5, 1), "right": (0, 4), "case": (3, 1)}); d.notify.assert_not_called()
    def test_low_battery_settings(self):
        d = daemon(); d.save_settings = mock.Mock()
        d.set("low_alert", False); d.on_battery({"left": (5, 2)}); d.notify.assert_not_called()
        d.set("low_alert", True); d.notify.assert_called_once_with("Batterij bijna leeg", "Links 5%"); d.notify.reset_mock()
        d.set("low_pods", 0); d.set("low_case", 40)
        d.on_battery({"left": (5, 2), "right": (11, 2), "case": (40, 2)})
        d.notify.assert_called_once_with("Batterij bijna leeg", "Doosje 40%")
        d.set("low_pods", 20); d.notify.assert_called_with("Batterij bijna leeg", "Links 5% · Rechts 11%"); d.on_battery({"left": (30, 2)})
        d.on_battery({"left": (20, 2), "right": (10, 2)}); d.notify.assert_called_with("Batterij bijna leeg", "Links 20%")
        saved = d.low.settings(); self.assertEqual(p.LowBattery(saved).settings(), saved)
        self.assertEqual(p.LowBattery({"low_pods": "x", "low_case": 99}).limits, {"pods": 10, "case": 10})
        for left, right, pods in ((25, 5, 25), (0, 40, 40), (0, 0, 0)):   # instellingen van 1.5.0
            self.assertEqual(p.LowBattery({"low_left": left, "low_right": right}).limits["pods"], pods)
    def test_low_battery_checks_known_levels_on_change(self):
        d = daemon(); d.save_settings = mock.Mock()
        d.on_battery({"left": (20, 2), "right": (60, 2), "case": (25, 2)}); d.on_battery({"case": (0, 4)})
        d.set("low_case", 20); d.notify.assert_not_called()
        d.set("low_case", 25); d.notify.assert_called_once_with("Batterij bijna leeg", "Doosje 25%")
        d.on_battery({"case": (24, 2)}); self.assertEqual(d.notify.call_count, 1)
        d.set("low_pods", 20); d.notify.assert_called_with("Batterij bijna leeg", "Links 20%")
        d.on_battery({"case": (24, 1)}); d.set("low_case", 30); self.assertEqual(d.notify.call_count, 2)   # laadt
    def test_ear_pause_and_resume(self):
        d = daemon()
        d.on_ear(2); d.media.assert_not_called()
        d.on_ear(1); d.media.assert_called_with(["speler"], "Pause")
        d.players.return_value = []
        d.on_ear(0); d.on_ear(1); self.assertEqual(d.media.call_count, 1)
        d.on_ear(2); d.media.assert_called_with(["speler"], "Play")
    def test_resume_after_case(self):
        """In het doosje valt de verbinding weg; daarna gaat de muziek pas verder als het geluid weer naar de AirPods gaat."""
        d = daemon(); d.generation = d.watch = d.retry = 0; d.sock = None
        d.wpctl = mock.Mock(return_value="id 5 luidsprekers")
        d.on_ear(2); d.on_ear(1); d.players.return_value = []; d.on_ear(0)
        d.close(); d.state = p.empty_state(); d.address = None; d.address = "AA"
        with mock.patch.object(p.GLib, "timeout_add_seconds", return_value=7) as later:
            d.on_ear(1); later.assert_not_called()
            d.close(); d.state = p.empty_state()
            d.on_ear(2); later.assert_called_once()
            self.assertEqual(d.media.call_count, 1)
            d.wpctl.return_value = "bluez_output.AA"
            d.resume_on_airpods(); d.media.assert_called_with(["speler"], "Play")
            d.resume_on_airpods(); self.assertEqual(d.media.call_count, 2)
    def test_no_resume_when_late_or_other_airpods(self):
        for change in ({"paused_at": -1e9}, {"paused_by": "BB"}):
            d = daemon(); d.on_ear(2); d.on_ear(1); d.__dict__.update(change)
            d.on_ear(2); self.assertEqual((d.media.call_count, d.paused), (1, []))
    def test_control(self):
        d = daemon(); d.on_control(p.parse(p.control(p.CTL_MODE, 2))[1])
        self.assertEqual(d.state["mode"], "anc")

    def test_case_is_saved(self):
        d = daemon(); d.on_battery({"case": (60, 2)})
        self.assertEqual(d.cases["AA"][0], 60); d.save_memory.assert_called_once()
        self.assertGreater(d.state["case_seen"], 0)
    def test_languages(self):
        self.assertEqual(t.pick(["nl_NL.UTF-8", "nl"]), "nl")
        self.assertEqual(t.pick(["it_IT", "it", "fr_FR", "C"]), "fr")
        self.assertEqual(t.pick(["C"]), "en")
        for text, translations in t.TEXTS.items():
            self.assertEqual(set(translations), {"en", "de", "fr", "es"}, text)
            for translation in translations.values():
                self.assertEqual(translation.count("{}"), text.count("{}"), text)
        with mock.patch.object(t, "language", "en"):
            self.assertEqual(t._("{} uur ({})", t.number(5.5), t._("volgens Apple")), "5.5 hours (according to Apple)")
    def test_translate_function_is_not_shadowed(self):
        """Een parameter of variabele met de naam _ zou de vertaalfunctie overschrijven."""
        for name in ("podbalkd.py", "podbalk-app.py"):
            with open(os.path.join(os.path.dirname(os.path.abspath(p.__file__)), name)) as f:
                tree = ast.parse(f.read())
            for node in ast.walk(tree):
                bound = node.arg if isinstance(node, ast.arg) else \
                    node.id if isinstance(node, ast.Name) and isinstance(node.ctx, ast.Store) else None
                self.assertNotEqual(bound, "_", f"{name}:{getattr(node, 'lineno', '?')}")
    def test_every_text_is_translated(self):
        used = set()
        for name in ("podbalkd.py", "podbalk-app.py", "extension/extension.js"):
            with open(os.path.join(os.path.dirname(os.path.abspath(p.__file__)), name)) as f:
                used |= {m[1] or m[2] for m in re.finditer(r"""\b_\((?:"([^"]+)"|'([^']+)')""", f.read())}
        self.assertGreater(len(used), 40)
        self.assertLessEqual(used, set(t.TEXTS))
    def test_widget_has_same_limits_as_app(self):
        found = [re.search(r"LIMITS = (\[.*?\])", open(os.path.join(os.path.dirname(os.path.abspath(__file__)), name)).read()).group(1)
                 for name in ("podbalk-app.py", "extension/extension.js")]
        self.assertEqual(found[0], found[1])

    def test_info(self):
        texts = ["Oortjes", "A3439", "Apple Inc.", "SERIE", "90.1", "90.1", "1.0.0", "x", "LINKS", "RECHTS", "9"]
        packet = p.HEADER + bytes.fromhex("1d0002d5000400") + b"\0".join(t.encode() for t in texts)
        d = daemon(); d.state.update(connected=True, name="AirPods", mode="anc")
        d.on_info(p.parse(packet)[1])
        rows = {title: dict(values) for title, values in d.info_sections()}
        self.assertEqual(rows["AirPods"]["Model"], "AirPods 5 met draadloos oplaaddoosje")
        self.assertEqual(rows["AirPods"]["Serienummer rechts"], "RECHTS")
        self.assertNotIn("Tweede firmwareversie", rows["AirPods"])
        self.assertEqual(rows["Gebruik"]["Volle lading in deze modus"], "5 uur (volgens Apple)")
        self.assertEqual(rows["Oplaaddoosje"], {"Batterij": "Nog niet gemeten", "Modelnummer": "A3529"})
        self.assertEqual(rows["Verbinding"], {"Bluetooth-adres": "AA", "Product-ID": "2030", "Audiocodec": "AAC"})
        d.state["connected"] = False; self.assertEqual(d.info_sections(), [])
        for n in range(len(packet)): p.parse(packet[:n])
    def test_keys(self):
        packet = p.HEADER + bytes.fromhex("31000201001000") + bytes(range(16)) + bytes.fromhex("04001000") + b"\xaa" * 16
        keys = {"irk": bytes(range(16)).hex(), "enc": "aa" * 16}
        self.assertEqual(p.parse(packet), ("keys", keys))
        for n in range(len(packet)): p.parse(packet[:n])
        d = daemon(); d.sock = mock.Mock(); ask = mock.Mock(); d.key_requests = []
        with mock.patch.object(p.GLib, "timeout_add_seconds"): d.request_keys(ask)
        d.sock.send.assert_called_once_with(p.KEYS)
        d.on_keys({"irk": "00"}); ask.return_value.assert_not_called()   # onvolledig antwoord telt niet
        d.on_keys(keys); self.assertEqual(json.loads(ask.return_value.call_args[0][0].unpack()[0]), {"podbalk_sleutel": 1, **keys})
        d.fail_keys(ask); ask.return_dbus_error.assert_not_called()
        late = mock.Mock(); d.key_requests = [late]; d.fail_keys(late); late.return_dbus_error.assert_called_once()
    def test_minutes(self):
        u = p.Usage()
        self.assertEqual(u.minutes("anc", {"left": 50, "right": 80}), 120)
        self.assertEqual(u.minutes("off", {"left": 100}), 360)
        self.assertEqual(u.minutes("", {"left": 100}), -1)
        self.assertEqual(u.minutes("anc", {}), -1)
    def test_learns_from_usage(self):
        u, now, learned = p.Usage(), 0, []
        for level in range(100, 40, -1):          # 1% per 3 min = 5 uur per lading
            learned.append(u.sample("anc", {"left": level}, now)); now += 180
        self.assertTrue(any(learned)); self.assertAlmostEqual(u.hours["anc"], 5, delta=0.1)
    def test_mode_switch_and_pause_restart_measurement(self):
        u = p.Usage()
        for i, level in enumerate((90, 89, 88)): u.sample("anc", {"left": level}, i * 100)
        u.sample("off", {"left": 80}, 400); self.assertIsNone(u.start)
        u.sample("off", {"left": 79}, 500); u.reset()
        self.assertFalse(u.sample("off", {"left": 60}, 600)); self.assertEqual(u.hours, {})
    def test_json_roundtrip_and_garbage(self):
        with tempfile.TemporaryDirectory() as t:
            f = os.path.join(t, "x", "s.json"); p.save_json(f, {"a": 1})
            self.assertEqual(p.load_json(f), {"a": 1})
            p.save_json(f, [1]); self.assertEqual(p.load_json(f), {})
            self.assertEqual(p.Usage({"anc": "x", "zz": 3, "off": 99}).hours, {})

unittest.main()
