#!/usr/bin/python3
"""Podbalk-venster: toont en bedient dezelfde gegevens als de widget in de bovenbalk."""
import json
import math
import os
import sys
import time

import gi
gi.require_version("Gtk", "4.0")
gi.require_version("Adw", "1")
from gi.repository import Adw, Gdk, Gio, GLib, Graphene, Gsk, Gtk

from podbalk_teksten import _, language

BUS, PATH = "org.podbalk.Daemon", "/org/podbalk/Daemon"
HERE = os.path.dirname(os.path.realpath(__file__))
ICONS = next(d for d in (os.path.join(HERE, "icons"), os.path.join(HERE, "extension", "icons"))
             if os.path.isdir(d))
with open(next(f for f in (os.path.join(HERE, "metadata.json"), os.path.join(HERE, "extension", "metadata.json"))
               if os.path.exists(f)), encoding="utf-8") as f:
    VERSION = json.load(f)["version-name"]
WEBSITE = "https://azalin1975.github.io/podbalk-public/" + ("" if language == "nl" else f"{language}/")
SOURCE = "https://github.com/azalin1975/podbalk"
ISSUES = "https://github.com/azalin1975/podbalk-public/issues"
LOW = 20
EXTENSION = "podbalk@podbalk.local"
PODS = [("left", _("Links")), ("right", _("Rechts")), ("case", _("Doosje"))]
MODES = [("off", _("Uit"), _("Uit")), ("anc", "ANC", _("Ruisonderdrukking")),
         ("transparency", _("Transparant"), _("Transparantie")), ("adaptive", _("Adaptief"), _("Adaptief"))]
LIMITS = [0, 5, 10, 15, 20, 25, 30, 40, 50]
LEVELS = [(100, _("Minder")), (50, _("Standaard")), (0, _("Meer"))]
CSS = """
.pod-badge { background: var(--accent-bg-color); color: var(--accent-fg-color);
             border-radius: 99px; padding: 11px; }
.pod-mode { border-radius: 14px; padding: 12px 2px; }
.pod-mode:checked { background: var(--accent-bg-color); color: var(--accent-fg-color); }
.pod-mode label { font-size: 0.88em; }
"""


def icon(name, size):
    file = Gio.File.new_for_path(os.path.join(ICONS, f"{name}-symbolic.svg"))
    return Gtk.Image(gicon=Gio.FileIcon.new(file), pixel_size=size)


def format_minutes(minutes):
    hours, rest = divmod(max(5, (minutes + 2) // 5 * 5), 60)
    if hours and rest:
        return _("{} en {}", _("{} uur", hours), _("{} min", rest))
    return _("{} uur", hours) if hours else _("{} min", rest)


def format_age(seconds):
    if seconds < 120:
        return _("zojuist")
    if seconds < 3600:
        return _("{} min geleden", int(seconds // 60))
    if seconds < 86400:
        return _("{} uur geleden", int(seconds // 3600))
    days = int(seconds // 86400)
    return _("1 dag geleden") if days == 1 else _("{} dagen geleden", days)


class Ring(Gtk.Widget):
    __gtype_name__ = "PodbalkRing"
    SIZE = 84

    def __init__(self):
        super().__init__(halign=Gtk.Align.CENTER)
        self.level, self.color = -1, None

    def show(self, level, color):
        self.level, self.color = level, color
        self.queue_draw()

    def do_measure(self, _orientation, _for_size):
        return self.SIZE, self.SIZE, -1, -1

    def do_snapshot(self, snapshot):
        color = Gdk.RGBA()
        if self.color:
            color.parse(self.color)
        else:
            color = Adw.StyleManager.get_default().get_accent_color_rgba()
        line = self.SIZE * 0.075
        middle, radius = self.SIZE / 2, (self.SIZE - line) / 2
        stroke = Gsk.Stroke.new(line)
        stroke.set_line_cap(Gsk.LineCap.ROUND)
        circle = Gsk.PathBuilder.new()
        circle.add_circle(Graphene.Point().init(middle, middle), radius)
        circle = circle.to_path()
        faded = color.copy()
        faded.alpha = 0.25
        snapshot.append_stroke(circle, stroke, faded)
        if self.level >= 100:
            snapshot.append_stroke(circle, stroke, color)
        elif self.level > 0:
            angle = 2 * math.pi * self.level / 100
            x, y = middle + radius * math.sin(angle), middle - radius * math.cos(angle)
            path = Gsk.Path.parse(f"M {middle:.3f} {middle - radius:.3f} A {radius:.3f} {radius:.3f} "
                                  f"0 {int(self.level > 50)} 1 {x:.3f} {y:.3f}")
            snapshot.append_stroke(path, stroke, color)


class Pod(Gtk.Box):
    def __init__(self, key, name):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=4, width_request=96)
        self.ring = Ring()
        overlay = Gtk.Overlay(child=self.ring, halign=Gtk.Align.CENTER, margin_bottom=4)
        overlay.add_overlay(icon(f"podbalk-{key}", 28))
        self.append(overlay)
        self.level = Gtk.Label(css_classes=["heading", "numeric"])
        self.append(self.level)
        self.append(Gtk.Label(label=name, css_classes=["dim-label"]))

    def update(self, level, charging, online):
        low = 0 <= level <= LOW
        self.ring.show(level, "#2ec27e" if charging else "#ff7b63" if low else None)
        self.ring.set_opacity(1 if online else 0.55)
        self.level.set_label(("⚡ " if charging else "") + ("–" if level < 0 else f"{level}%"))


class App(Adw.Application):
    def __init__(self):
        super().__init__(application_id="org.podbalk.App", flags=Gio.ApplicationFlags.HANDLES_COMMAND_LINE)
        self.window = None
        self.updating = False
        self.state = None

    def do_startup(self):
        Adw.Application.do_startup(self)
        about = Gio.SimpleAction(name="about")
        about.connect("activate", lambda *_args: self.show_about())
        self.add_action(about)

    def do_command_line(self, command_line):
        self.activate()
        if "--about" in command_line.get_arguments():
            self.show_about()
        return 0

    def show_about(self):
        """Versie, maker en koppelingen; de vaste opschriften vertaalt GNOME zelf."""
        about = Adw.AboutDialog(
            application_name="Podbalk", application_icon="org.podbalk.App", version=VERSION,
            developer_name="Alex van Niel", copyright="© 2026 Alex van Niel",
            website=WEBSITE, issue_url=ISSUES, license_type=Gtk.License.GPL_3_0,
            comments="\n\n".join((
                _("Batterij en bediening van AirPods"),
                _("Podbalk is geen product van Apple en is niet aan Apple verbonden. AirPods is een handelsmerk van Apple Inc."))))
        about.add_link(_("Privacyverklaring"), WEBSITE + "privacy/")
        about.add_link(_("Broncode"), SOURCE)
        about.add_acknowledgement_section(_("Met dank aan"), ["LibrePods https://github.com/librepods-org/librepods"])
        about.present(self.window)

    def do_activate(self):
        if self.window:
            self.window.present()
            return
        self.bus = Gio.bus_get_sync(Gio.BusType.SESSION)
        self.build()
        self.bus.signal_subscribe(BUS, BUS, "StateChanged", PATH, None, Gio.DBusSignalFlags.NONE,
                                  lambda *a: self.update(a[5].unpack()[0]))
        Gio.bus_watch_name_on_connection(
            self.bus, BUS, Gio.BusNameWatcherFlags.NONE,
            lambda *_args: self.bus.call(BUS, PATH, BUS, "GetState", None, None,
                                     Gio.DBusCallFlags.NONE, 3000, None, self.on_state),
            lambda *_args: self.show_empty(_("Podbalk-dienst draait niet"),
                                       _("Start hem met: {}", "systemctl --user start podbalk")))
        GLib.timeout_add_seconds(30, self.update_case_info)
        self.window.present()

    def build(self):
        css = Gtk.CssProvider()
        css.load_from_string(CSS)
        Gtk.StyleContext.add_provider_for_display(
            Gdk.Display.get_default(), css, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.window = Adw.ApplicationWindow(application=self, title="Podbalk",
                                            default_width=440, default_height=860)
        content = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=12, margin_top=12,
                          margin_bottom=24, margin_start=18, margin_end=18)

        header = Gtk.Box(spacing=16)
        badge = Gtk.Box(css_classes=["pod-badge"])
        badge.append(icon("podbalk", 26))
        header.append(badge)
        names = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, valign=Gtk.Align.CENTER)
        self.title = Gtk.Label(css_classes=["title-1"], xalign=0, ellipsize=3)
        names.append(self.title)
        names.append(Gtk.Label(label=_("Verbonden"), css_classes=["dim-label"], xalign=0))
        header.append(names)
        content.append(header)

        row = Gtk.Box(spacing=20, halign=Gtk.Align.CENTER, margin_top=10)
        self.pods = {}
        for key, name in PODS:
            self.pods[key] = Pod(key, name)
            row.append(self.pods[key])
        content.append(row)

        details = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=4, margin_top=6, margin_bottom=10)
        self.time = Gtk.Label()
        self.case_info = Gtk.Label(css_classes=["dim-label", "caption"], wrap=True, justify=2)
        details.append(self.time)
        details.append(self.case_info)
        content.append(details)

        row = Gtk.Box(spacing=8, homogeneous=True)
        self.modes = {}
        for key, name, full_name in MODES:
            inner = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=6)
            inner.append(icon(f"podbalk-mode-{key}", 20))
            inner.append(Gtk.Label(label=name))
            button = Gtk.ToggleButton(child=inner, css_classes=["pod-mode"], tooltip_text=full_name)
            button.connect("clicked", self.on_mode, key)
            row.append(button)
            self.modes[key] = button
        content.append(row)

        self.adaptive = Gtk.Box(orientation=Gtk.Orientation.VERTICAL, spacing=8)
        self.adaptive.append(Gtk.Label(label=_("Omgevingsgeluid bij Adaptief"), css_classes=["dim-label"], xalign=0))
        row = Gtk.Box(spacing=8, homogeneous=True)
        self.levels = {}
        for value, name in LEVELS:
            button = Gtk.ToggleButton(child=Gtk.Label(label=name), css_classes=["pod-mode"])
            button.connect("clicked", self.on_level, value)
            row.append(button)
            self.levels[value] = button
        self.adaptive.append(row)
        content.append(self.adaptive)

        # Dezelfde volgorde en losse vakken als in de app op Android.
        def card(*rows):
            group = Adw.PreferencesGroup()
            for row in rows:
                group.add(row)
            content.append(group)
        content.append(Gtk.Label(label=_("Instellingen"), css_classes=["heading"], xalign=0, margin_top=6))
        self.conversation = self.switch(_("Gespreksdetectie"), _("Geluid zachter zodra je praat"), "conversation")
        card(self.conversation)
        self.ear_pause = self.switch(_("Pauzeren bij uitdoen"), _("Speelt verder als je ze weer indoet"), "ear_pause")
        card(self.ear_pause)
        card(*self.low_battery())

        self.info = Adw.ExpanderRow(title=_("Alle informatie"))
        self.info.connect("notify::expanded", lambda r, _p: r.get_expanded() and self.load_info())
        self.info_rows = []
        self.info_shape = None
        card(self.info)

        row = Adw.ActionRow(title=_("Sleutel voor Windows opslaan"), activatable=True,
                            subtitle=_("Daarmee toont Podbalk op Windows de batterij per 1%"))
        row.add_suffix(Gtk.Image(icon_name="document-save-symbolic"))
        row.connect("activated", lambda _r: self.explain_key())
        card(row)
        row = Adw.ActionRow(title=_("Over Podbalk"), activatable=True)
        row.add_suffix(Gtk.Image(icon_name="go-next-symbolic"))
        row.connect("activated", lambda _r: self.show_about())
        card(row)

        page = Gtk.ScrolledWindow(child=Adw.Clamp(child=content, maximum_size=480),
                                  hscrollbar_policy=Gtk.PolicyType.NEVER)
        # Zonder AirPods is de lijst met instellingen er niet; dan staat de knop hier.
        self.empty = Adw.StatusPage(icon_name="audio-headphones-symbolic", child=Gtk.Button(
            label=_("Over Podbalk"), action_name="app.about", halign=Gtk.Align.CENTER, css_classes=["pill"]))
        self.stack = Gtk.Stack()
        self.stack.add_named(self.empty, "empty")
        self.stack.add_named(page, "page")
        self.toasts = Adw.ToastOverlay(child=self.stack)
        view = Adw.ToolbarView(content=self.toasts)
        view.add_top_bar(Adw.HeaderBar())
        view.add_top_bar(self.widget_banner())
        self.window.set_content(view)
        Adw.StyleManager.get_default().connect(
            "notify::accent-color", lambda *_args: [p.ring.queue_draw() for p in self.pods.values()])
        self.show_empty(_("Verbinden…"), "")

    def widget_banner(self):
        """Na installatie via het .deb-pakket staat de extensie nog uit; bied aan hem aan te zetten."""
        banner = Adw.Banner(title=_("De widget in de bovenbalk staat nog uit"), button_label=_("Aanzetten"))
        source = Gio.SettingsSchemaSource.get_default()
        installed = any(os.path.isdir(os.path.join(d, "gnome-shell", "extensions", EXTENSION))
                        for d in [GLib.get_user_data_dir(), *GLib.get_system_data_dirs()])
        if not installed or not source or not source.lookup("org.gnome.shell", True):
            return banner
        settings = Gio.Settings.new("org.gnome.shell")
        enabled = settings.get_strv("enabled-extensions")
        disabled = settings.get_strv("disabled-extensions")
        def enable(_banner):
            settings.set_strv("disabled-extensions", [u for u in disabled if u != EXTENSION])
            settings.set_strv("enabled-extensions", [*(u for u in enabled if u != EXTENSION), EXTENSION])
            banner.set_title(_("Zie je de widget nog niet? Log dan uit en weer in"))
            banner.set_button_label(None)
        banner.connect("button-clicked", enable)
        banner.set_revealed(EXTENSION not in enabled or EXTENSION in disabled)
        return banner

    def load_info(self):
        def done(bus, result):
            try:
                self.show_info(bus.call_finish(result).unpack()[0])
            except GLib.Error as e:
                self.toasts.add_toast(Adw.Toast(title=e.message, use_markup=False))
        self.bus.call(BUS, PATH, BUS, "GetInfo", None, None, Gio.DBusCallFlags.NONE, 3000, None, done)

    def explain_key(self):
        dialog = Adw.AlertDialog(
            heading=_("Sleutel van je AirPods opslaan?"),
            body="\n\n".join((
                _("Open het bestand daarna in Podbalk op Windows. Dat hoeft maar één keer."),
                _("Deel het met niemand: wie het heeft, kan je AirPods in de buurt herkennen en hun batterij aflezen. Verwijder het bestand als je het hebt overgezet."))))
        dialog.add_response("cancel", _("Annuleren"))
        dialog.add_response("save", _("Opslaan"))
        dialog.set_response_appearance("save", Adw.ResponseAppearance.SUGGESTED)
        dialog.set_close_response("cancel")
        dialog.connect("response::save", lambda *_args: self.fetch_key())
        dialog.present(self.window)

    def fetch_key(self):
        def done(bus, result):
            try:
                key = bus.call_finish(result).unpack()[0]
            except GLib.Error as e:
                text = e.message.removeprefix(f"GDBus.Error:{BUS}.Failed: ")
                self.toasts.add_toast(Adw.Toast(title=text, use_markup=False))
                return
            Gtk.FileDialog(initial_name="podbalk-sleutel.json").save(
                self.window, None, lambda dialog, answer: self.save_key(dialog, answer, key))
        self.bus.call(BUS, PATH, BUS, "GetKeys", None, None, Gio.DBusCallFlags.NONE, 8000, None, done)

    def save_key(self, dialog, answer, key):
        try:
            # PRIVATE: alleen de gebruiker zelf mag het bestand lezen.
            dialog.save_finish(answer).replace_contents(
                key.encode(), None, False, Gio.FileCreateFlags.PRIVATE | Gio.FileCreateFlags.REPLACE_DESTINATION, None)
        except GLib.Error as e:
            if not e.matches(Gtk.dialog_error_quark(), Gtk.DialogError.DISMISSED):
                self.toasts.add_toast(Adw.Toast(title=e.message, use_markup=False))
            return
        self.toasts.add_toast(Adw.Toast(title=_("Sleutel opgeslagen")))

    def show_info(self, sections):
        """Vult het uitklapbare onderdeel; bij dezelfde regels veranderen alleen de waarden."""
        shape = [(title, [name for name, _value in rows]) for title, rows in sections]
        values = [value for _title, rows in sections for _name, value in rows]
        if shape != self.info_shape:
            self.info_shape = shape
            for row in self.info_rows:
                self.info.remove(row)
            self.info_rows = []
            for title, names in shape:
                self.info_rows.append(Adw.PreferencesRow(activatable=False, title=title, child=Gtk.Label(
                    label=title, css_classes=["heading"], xalign=0, margin_top=14, margin_bottom=6, margin_start=12)))
                for name in names:
                    row = Adw.ActionRow(title=name, use_markup=False, subtitle_selectable=True, css_classes=["property"])
                    copy = Gtk.Button(icon_name="edit-copy-symbolic", valign=Gtk.Align.CENTER,
                                      tooltip_text=_("{} kopiëren", name), css_classes=["flat"])
                    copy.connect("clicked", lambda button, row: self.copy(button, row.get_subtitle()), row)
                    row.add_suffix(copy)
                    self.info_rows.append(row)
            for row in self.info_rows:
                self.info.add_row(row)
        for row, value in zip((r for r in self.info_rows if isinstance(r, Adw.ActionRow)), values):
            row.set_subtitle(value)

    def copy(self, button, value):
        button.get_clipboard().set(value)
        button.set_icon_name("object-select-symbolic")
        GLib.timeout_add(1200, lambda: button.set_icon_name("edit-copy-symbolic"))

    def switch(self, title, subtitle, key):
        row = Adw.SwitchRow(title=title, subtitle=subtitle)
        row.connect("notify::active", lambda r, _p: self.set(key, GLib.Variant("b", r.get_active())))
        return row

    def low_battery(self):
        """De melding bij een bijna lege batterij, met één grens voor beide oortjes en één voor het doosje."""
        self.low_alert = self.switch(_("Melding bij bijna lege batterij"),
                                     _("Eén melding zonder geluid, per oortje en voor het doosje"), "low_alert")
        self.limits = {}
        for key, name in (("pods", _("Oortjes")), ("case", _("Doosje"))):
            row = Adw.ComboRow(title=name, model=Gtk.StringList.new(
                [_("{}% of lager", limit) if limit else _("Uit") for limit in LIMITS]))
            row.connect("notify::selected", lambda r, _p, key: r.get_selected() < len(LIMITS) and
                        self.set(f"low_{key}", GLib.Variant("i", LIMITS[r.get_selected()])), key)
            self.limits[key] = row
        return self.low_alert, *self.limits.values()

    def on_mode(self, _button, key):
        self.show_mode()         # de knop springt pas om als de AirPods bevestigen
        self.set("mode", GLib.Variant("s", key))

    def on_level(self, _button, value):
        self.show_mode()
        self.set("adaptive_level", GLib.Variant("i", value))

    def show_mode(self):
        for key, button in self.modes.items():
            button.set_active(key == self.state["mode"])
        for value, button in self.levels.items():
            button.set_active(value == self.state["adaptive_level"])
        self.adaptive.set_visible(self.state["mode"] == "adaptive")

    def set(self, key, value):
        if self.updating:
            return
        def done(bus, result):
            try:
                bus.call_finish(result)
            except GLib.Error as e:
                self.toasts.add_toast(Adw.Toast(title=e.message, use_markup=False))
        self.bus.call(BUS, PATH, BUS, "Set", GLib.Variant("(sv)", (key, value)), None,
                      Gio.DBusCallFlags.NONE, 3000, None, done)

    def show_empty(self, title, description):
        self.empty.set_title(title)
        self.empty.set_description(description)
        self.stack.set_visible_child_name("empty")

    def on_state(self, bus, result):
        try:
            self.update(bus.call_finish(result).unpack()[0])
        except GLib.Error as e:
            self.show_empty(_("Geen gegevens"), GLib.markup_escape_text(e.message))

    def update_case_info(self):
        state = self.state
        if state:
            self.case_info.set_visible(not state["case_online"])
            self.case_info.set_label(
                _("Doosje: leg er even een oortje in om de stand te meten") if state["case_level"] < 0
                else _("Doosje gemeten: {}", format_age(time.time() - state["case_seen"])))
        return GLib.SOURCE_CONTINUE

    def update(self, state):
        if not state["connected"]:
            self.show_empty(_("AirPods niet verbonden"), _("Verbind ze via de Bluetooth-instellingen."))
            return
        self.state = state
        self.updating = True
        self.title.set_label(state["name"])
        for key, pod in self.pods.items():
            pod.update(state[f"{key}_level"], state[f"{key}_charging"], state[f"{key}_online"])
        self.time.set_visible(state["minutes_left"] >= 0)
        self.time.set_label(_("Nog ongeveer {} luisteren", format_minutes(state["minutes_left"])))
        self.update_case_info()
        self.show_mode()
        self.conversation.set_active(state["conversation"])
        self.ear_pause.set_active(state["ear_pause"])
        self.low_alert.set_active(state["low_alert"])
        for key, row in self.limits.items():
            limit = state[f"low_{key}"]
            row.set_selected(LIMITS.index(limit) if limit in LIMITS else Gtk.INVALID_LIST_POSITION)
            row.set_visible(state["low_alert"])
        self.updating = False
        if self.info.get_expanded():
            self.load_info()
        self.stack.set_visible_child_name("page")


if __name__ == "__main__":
    raise SystemExit(App().run(sys.argv))
