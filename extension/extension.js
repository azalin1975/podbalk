import Clutter from 'gi://Clutter';
import Gio from 'gi://Gio';
import GLib from 'gi://GLib';
import GObject from 'gi://GObject';
import Shell from 'gi://Shell';
import St from 'gi://St';

import {Extension} from 'resource:///org/gnome/shell/extensions/extension.js';
import * as Main from 'resource:///org/gnome/shell/ui/main.js';
import * as PanelMenu from 'resource:///org/gnome/shell/ui/panelMenu.js';
import * as PopupMenu from 'resource:///org/gnome/shell/ui/popupMenu.js';

const BUS = 'org.podbalk.Daemon';
const PATH = '/org/podbalk/Daemon';
const LOW = 20;
// De eerste taal van de gebruiker die we kennen, anders Engels; de sleutels zijn de Nederlandse teksten.
const LANGUAGE = GLib.get_language_names().map(name => name.slice(0, 2))
    .find(name => ['nl', 'en', 'de', 'fr', 'es'].includes(name)) ?? 'en';
let texts = null;

function _(text, ...values) {
    const translated = LANGUAGE === 'nl' ? text : texts?.[text]?.[LANGUAGE] ?? text;
    return values.reduce((result, value) => result.replace('{}', () => value), translated);
}

const PODS = ['left', 'right', 'case'];
const POD_NAMES = {left: 'Links', right: 'Rechts', case: 'Doosje'};
const MODES = [
    ['off', 'Uit', 'Uit'],
    ['anc', 'ANC', 'Ruisonderdrukking'],
    ['transparency', 'Transparantie', 'Transparantie'],
    ['adaptive', 'Adaptief', 'Adaptief'],
];
const LIMITS = [0, 5, 10, 15, 20, 25, 30, 40, 50];     // gelijk aan de app
const LIMIT_DELAY = 1000;
const LEVELS = [[100, 'Minder omgevingsgeluid'], [50, 'Standaard'], [0, 'Meer omgevingsgeluid']];

function formatMinutes(minutes) {
    const rounded = Math.max(5, Math.round(minutes / 5) * 5);
    const hours = Math.floor(rounded / 60);
    const rest = rounded % 60;
    if (hours && rest)
        return _('{} en {}', _('{} uur', hours), _('{} min', rest));
    return hours ? _('{} uur', hours) : _('{} min', rest);
}

function formatAge(seconds) {
    if (seconds < 120)
        return _('zojuist');
    if (seconds < 3600)
        return _('{} min geleden', Math.floor(seconds / 60));
    if (seconds < 86400)
        return _('{} uur geleden', Math.floor(seconds / 3600));
    const days = Math.floor(seconds / 86400);
    return days === 1 ? _('1 dag geleden') : _('{} dagen geleden', days);
}

function toggleClass(actor, name, on) {
    if (on)
        actor.add_style_class_name(name);
    else
        actor.remove_style_class_name(name);
}

const Ring = GObject.registerClass(
class PodbalkRing extends St.DrawingArea {
    _init() {
        super._init({style_class: 'podbalk-ring'});
        this._level = -1;
    }

    setLevel(level) {
        this._level = level;
        this.queue_repaint();
    }

    vfunc_repaint() {
        const cr = this.get_context();
        const [width, height] = this.get_surface_size();
        const line = width * 0.075;
        const radius = (Math.min(width, height) - line) / 2;
        const color = this.get_theme_node().get_foreground_color();
        const rgb = [color.red / 255, color.green / 255, color.blue / 255];
        cr.setLineWidth(line);
        cr.setLineCap(1);
        cr.setSourceRGBA(...rgb, 0.25);
        cr.arc(width / 2, height / 2, radius, 0, 2 * Math.PI);
        cr.stroke();
        if (this._level > 0) {
            const start = -Math.PI / 2;
            cr.setSourceRGBA(...rgb, 1);
            cr.arc(width / 2, height / 2, radius, start, start + 2 * Math.PI * this._level / 100);
            cr.stroke();
        }
        cr.$dispose();
    }
});

const Pod = GObject.registerClass(
class PodbalkPod extends St.BoxLayout {
    _init(name, gicon) {
        super._init({
            style_class: 'podbalk-pod',
            orientation: Clutter.Orientation.VERTICAL,
        });
        this._name = name;
        this._ring = new Ring();
        const stack = new St.Widget({
            layout_manager: new Clutter.BinLayout(),
            x_align: Clutter.ActorAlign.CENTER,
        });
        stack.add_child(this._ring);
        stack.add_child(new St.Icon({
            gicon,
            style_class: 'podbalk-pod-icon',
            x_align: Clutter.ActorAlign.CENTER,
            y_align: Clutter.ActorAlign.CENTER,
            x_expand: true,
            y_expand: true,
        }));
        this.add_child(stack);

        const row = new St.BoxLayout({x_align: Clutter.ActorAlign.CENTER});
        this._bolt = new St.Label({text: '⚡', y_align: Clutter.ActorAlign.CENTER});
        this._text = new St.Label({style_class: 'podbalk-level'});
        row.add_child(this._bolt);
        row.add_child(this._text);
        this.add_child(row);
        this.add_child(new St.Label({
            text: name,
            style_class: 'podbalk-dim',
            opacity: 170,
            x_align: Clutter.ActorAlign.CENTER,
        }));
    }

    update(level, charging, online) {
        this._ring.setLevel(level);
        toggleClass(this._ring, 'charging', charging);
        toggleClass(this._ring, 'low', !charging && level >= 0 && level <= LOW);
        this._ring.opacity = online ? 255 : 140;
        this._bolt.visible = charging;
        this._text.text = level < 0 ? '–' : `${level}%`;
        this.accessible_name = `${this._name}: ${charging ? _('{}, laadt op', this._text.text) : this._text.text}`;
    }
});

const Indicator = GObject.registerClass(
class PodbalkIndicator extends PanelMenu.Button {
    _init(extension) {
        super._init(0.5, 'Podbalk');
        this._state = null;
        const icon = name => Gio.icon_new_for_string(`${extension.path}/icons/${name}-symbolic.svg`);

        const box = new St.BoxLayout({style_class: 'panel-status-menu-box'});
        box.add_child(new St.Icon({gicon: icon('podbalk'), style_class: 'system-status-icon'}));
        this._label = new St.Label({
            style_class: 'podbalk-label',
            y_align: Clutter.ActorAlign.CENTER,
        });
        box.add_child(this._label);
        this.add_child(box);

        const card = new St.BoxLayout({
            style_class: 'podbalk-card',
            orientation: Clutter.Orientation.VERTICAL,
        });
        const header = new St.BoxLayout({style_class: 'podbalk-header'});
        header.add_child(new St.Bin({
            style_class: 'podbalk-badge',
            child: new St.Icon({gicon: icon('podbalk')}),
        }));
        this._title = new St.Label({
            style_class: 'podbalk-title',
            y_align: Clutter.ActorAlign.CENTER,
        });
        header.add_child(this._title);
        card.add_child(header);

        const pods = new St.BoxLayout({
            style_class: 'podbalk-pods',
            x_align: Clutter.ActorAlign.CENTER,
        });
        this._pods = {};
        for (const key of PODS) {
            this._pods[key] = new Pod(_(POD_NAMES[key]), icon(`podbalk-${key}`));
            pods.add_child(this._pods[key]);
        }
        card.add_child(pods);

        const details = new St.BoxLayout({orientation: Clutter.Orientation.VERTICAL});
        this._time = new St.Label({x_align: Clutter.ActorAlign.CENTER});
        this._caseInfo = new St.Label({
            style_class: 'podbalk-dim',
            opacity: 170,
            x_align: Clutter.ActorAlign.CENTER,
        });
        details.add_child(this._time);
        details.add_child(this._caseInfo);
        card.add_child(details);
        card.add_child(new St.Widget({style_class: 'podbalk-line', x_expand: true}));

        const modes = new St.Widget({
            style_class: 'podbalk-modes',
            layout_manager: new Clutter.BoxLayout({homogeneous: true, spacing: 6}),
            x_expand: true,
        });
        this._modes = {};
        for (const [key, name, fullName] of MODES) {
            const content = new St.BoxLayout({
                style_class: 'podbalk-mode-content',
                orientation: Clutter.Orientation.VERTICAL,
            });
            content.add_child(new St.Icon({
                gicon: icon(`podbalk-mode-${key}`),
                x_align: Clutter.ActorAlign.CENTER,
            }));
            content.add_child(new St.Label({text: name === 'ANC' ? name : _(name), x_align: Clutter.ActorAlign.CENTER}));
            const button = new St.Button({
                style_class: 'podbalk-mode',
                child: content,
                can_focus: true,
                x_expand: true,
                accessible_name: _(fullName),
            });
            button.connect('clicked', () => this._set('mode', new GLib.Variant('s', key)));
            modes.add_child(button);
            this._modes[key] = button;
        }
        card.add_child(modes);
        this.menu.box.add_child(card);
        this._cardEnd = new PopupMenu.PopupSeparatorMenuItem();
        this.menu.addMenuItem(this._cardEnd);

        this._levelTitle = new PopupMenu.PopupSeparatorMenuItem(_('Adaptief niveau'));
        this.menu.addMenuItem(this._levelTitle);
        this._levels = LEVELS.map(([value, name]) => {
            const item = new PopupMenu.PopupMenuItem(_(name));
            item.connect('activate',
                () => this._set('adaptive_level', new GLib.Variant('i', value)));
            this.menu.addMenuItem(item);
            return [value, item];
        });
        this._levelEnd = new PopupMenu.PopupSeparatorMenuItem();
        this.menu.addMenuItem(this._levelEnd);
        this._conversation = this._switch(this.menu, _('Gespreksdetectie'), 'conversation',
            'audio-input-microphone-symbolic');
        this._earPause = this._switch(this.menu, _('Pauzeren bij uitdoen'), 'ear_pause',
            'media-playback-pause-symbolic');
        this._addLowBattery();

        this._info = new PopupMenu.PopupSubMenuMenuItem(_('Alle informatie'), true);
        this._info.icon.icon_name = 'help-about-symbolic';
        // GNOME opent geen leeg submenu; de inhoud laden we zodra de widget opengaat.
        this._info.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem(_('Laden…')));
        this.menu.addMenuItem(this._info);
        this.menu.addAction(_('Over Podbalk'), () => {
            this.menu.close();
            Shell.AppSystem.get_default().lookup_app('org.podbalk.App.desktop')?.get_app_info()
                .launch_action('about', global.create_app_launch_context(0, -1));
        }, 'dialog-question-symbolic');
        this.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem());
        this.menu.addAction(_('Podbalk openen'), () => {
            this.menu.close();
            Shell.AppSystem.get_default().lookup_app('org.podbalk.App.desktop')?.activate();
        }, icon('podbalk'));

        this.menu.connect('open-state-changed', (_menu, open) => {
            if (open) {
                this._updateCaseInfo();
                this._loadInfo();
            } else {
                this._saveLimits();
            }
        });
        this._cancellable = new Gio.Cancellable();
        this.connect('destroy', () => {
            this._saveLimits();
            this._cancellable.cancel();
        });
        this.update(null);
    }

    /** De melding bij een bijna lege batterij, met dezelfde keuzes als in de app. */
    _addLowBattery() {
        this._lowAlert = this._switch(this.menu, _('Melding bij bijna lege batterij'), 'low_alert',
            'preferences-system-notifications-symbolic');
        const low = new PopupMenu.PopupSubMenuMenuItem(_('Instellingen voor de melding'), true);
        low.icon.icon_name = 'battery-level-50-symbolic';
        this.menu.addMenuItem(low);
        this._lowLimits = low;
        this._newLimits = {};       // gekozen, maar nog niet opgeslagen
        this._limits = [['low_pods', _('Oortjes')], ['low_case', _('Doosje')]].map(([key, name]) => {
            const item = new PopupMenu.PopupBaseMenuItem({activate: false, hover: false, can_focus: false});
            item.add_child(new St.Label({text: name, x_expand: true, y_align: Clutter.ActorAlign.CENTER}));
            const value = new St.Label({style_class: 'podbalk-limit', y_align: Clutter.ActorAlign.CENTER});
            const button = (iconName, label, step) => {
                const result = new St.Button({
                    style_class: 'podbalk-step',
                    child: new St.Icon({icon_name: iconName}),
                    can_focus: true,
                    accessible_name: `${name}: ${label}`,
                });
                result.connect('clicked', () => this._stepLimit(key, step));
                return result;
            };
            const less = button('list-remove-symbolic', _('grens verlagen'), -1);
            const more = button('list-add-symbolic', _('grens verhogen'), 1);
            item.add_child(less);
            item.add_child(value);
            item.add_child(more);
            low.menu.addMenuItem(item);
            return {key, value, less, more};
        });
    }

    _limit(key) {
        return this._newLimits[key] ?? this._state[key];
    }

    _stepLimit(key, step) {
        const now = this._limit(key);
        const next = step > 0 ? LIMITS.find(limit => limit > now) : LIMITS.findLast(limit => limit < now);
        if (next === undefined)
            return;
        this._newLimits[key] = next;
        this._showLimits();
        // Pas opslaan als het klikken stopt: de dienst vergelijkt meteen, en een tussenstand mag geen melding geven.
        if (this._limitTimer)
            GLib.source_remove(this._limitTimer);
        this._limitTimer = GLib.timeout_add(GLib.PRIORITY_DEFAULT, LIMIT_DELAY, () => {
            this._limitTimer = 0;
            this._saveLimits();
            return GLib.SOURCE_REMOVE;
        });
    }

    _saveLimits() {
        if (this._limitTimer)
            GLib.source_remove(this._limitTimer);
        this._limitTimer = 0;
        for (const [key, limit] of Object.entries(this._newLimits))
            this._set(key, new GLib.Variant('i', limit));
        this._newLimits = {};
    }

    _showLimits() {
        this._lowLimits.visible = this._state.low_alert;
        if (!this._state.low_alert)
            this._lowLimits.menu.close(false);
        for (const {key, value, less, more} of this._limits) {
            const limit = this._limit(key);
            value.text = limit ? _('{}% of lager', limit) : _('Uit');
            for (const [button, on] of [[less, limit > LIMITS[0]], [more, limit < LIMITS.at(-1)]]) {
                button.reactive = on;
                button.opacity = on ? 255 : 90;
            }
        }
    }

    _switch(menu, name, key, iconName = null) {
        const item = new PopupMenu.PopupSwitchMenuItem(name, false);
        if (iconName)
            item.insert_child_below(new St.Icon({icon_name: iconName, style_class: 'popup-menu-icon'}), item.label);
        item.activate = () => item.toggle();        // laat de widget open; GNOME sluit hem anders
        item.connect('toggled', (_item, on) => {
            // Ook setToggleState() geeft dit signaal; stuur alleen door wat de gebruiker zelf omzet.
            if (on !== this._state?.[key])
                this._set(key, new GLib.Variant('b', on));
        });
        menu.addMenuItem(item);
        return item;
    }

    _set(key, value) {
        Gio.DBus.session.call(BUS, PATH, BUS, 'Set', new GLib.Variant('(sv)', [key, value]),
            null, Gio.DBusCallFlags.NONE, 3000, null, (connection, result) => {
                try {
                    connection.call_finish(result);
                } catch (e) {
                    Main.notifyError('Podbalk', e.message);
                }
            });
    }

    _loadInfo() {
        Gio.DBus.session.call(BUS, PATH, BUS, 'GetInfo', null, null, Gio.DBusCallFlags.NONE,
            3000, this._cancellable, (connection, result) => {
                try {
                    this._showInfo(connection.call_finish(result).recursiveUnpack()[0]);
                } catch (e) {
                    if (!e.matches?.(Gio.IOErrorEnum, Gio.IOErrorEnum.CANCELLED))
                        Main.notifyError('Podbalk', e.message);
                }
            });
    }

    _showInfo(sections) {
        const text = JSON.stringify(sections);
        if (text === this._infoText)
            return;
        this._infoText = text;
        this._info.menu.removeAll();
        for (const [title, rows] of sections) {
            this._info.menu.addMenuItem(new PopupMenu.PopupSeparatorMenuItem(title));
            for (const [name, value] of rows) {
                const item = new PopupMenu.PopupBaseMenuItem({
                    activate: false,
                    hover: false,
                    style_class: 'podbalk-info-row',
                });
                item.accessible_name = `${name}: ${value}`;
                item.add_child(new St.Label({text: name, opacity: 170, x_expand: true}));
                item.add_child(new St.Label({text: value}));
                this._info.menu.addMenuItem(item);
            }
        }
    }

    _updateCaseInfo() {
        const state = this._state;
        if (!state)
            return;
        if (state.case_level < 0)
            this._caseInfo.text = _('Doosje: leg er even een oortje in om de stand te meten');
        else
            this._caseInfo.text = _('Doosje gemeten: {}', formatAge(Date.now() / 1000 - state.case_seen));
        this._caseInfo.visible = !state.case_online;
    }

    update(state) {
        this._state = state?.connected ? state : null;
        this.visible = this._state !== null;
        if (!this.visible) {
            this.menu.close();
            return;
        }
        this._title.text = state.name;
        for (const key of PODS) {
            this._pods[key].update(state[`${key}_level`], state[`${key}_charging`],
                state[`${key}_online`]);
        }

        const pods = ['left', 'right'].filter(key => state[`${key}_online`]);
        // Altijd dezelfde opbouw, zodat de bovenbalk niet verspringt.
        const level = key => state[`${key}_online`] ? `${state[`${key}_level`]}%` : '–';
        this._label.text = `L ${level('left')}  R ${level('right')}`;
        toggleClass(this._label, 'podbalk-low', pods.some(
            key => state[`${key}_level`] <= LOW && !state[`${key}_charging`]));

        this._time.visible = state.minutes_left >= 0;
        this._time.text = _('Nog ongeveer {} luisteren', formatMinutes(state.minutes_left));
        this._updateCaseInfo();

        for (const [key] of MODES)
            this._modes[key].checked = key === state.mode;
        const adaptive = state.mode === 'adaptive';
        this._cardEnd.visible = !adaptive;      // het kopje van het niveau heeft zelf al een lijn
        this._levelTitle.visible = adaptive;
        this._levelEnd.visible = adaptive;
        for (const [value, item] of this._levels) {
            item.visible = adaptive;
            item.setOrnament(value === state.adaptive_level
                ? PopupMenu.Ornament.DOT : PopupMenu.Ornament.NO_DOT);
        }
        this._lowAlert.setToggleState(state.low_alert);
        this._showLimits();
        this._conversation.setToggleState(state.conversation);
        this._earPause.setToggleState(state.ear_pause);
        if (this.menu.isOpen)
            this._loadInfo();
    }
});

export default class PodbalkExtension extends Extension {
    enable() {
        const [, bytes] = GLib.file_get_contents(`${this.path}/teksten.json`);
        texts = JSON.parse(new TextDecoder().decode(bytes));
        this._indicator = new Indicator(this);
        Main.panel.addToStatusArea('podbalk', this._indicator);
        this._cancellable = new Gio.Cancellable();
        this._signal = Gio.DBus.session.signal_subscribe(BUS, BUS, 'StateChanged', PATH, null,
            Gio.DBusSignalFlags.NONE,
            (_con, _sender, _path, _iface, _name, params) => this._update(params));
        this._watch = Gio.bus_watch_name(Gio.BusType.SESSION, BUS, Gio.BusNameWatcherFlags.NONE,
            () => this._fetch(), () => this._indicator?.update(null));
    }

    _fetch() {
        Gio.DBus.session.call(BUS, PATH, BUS, 'GetState', null, null, Gio.DBusCallFlags.NONE,
            3000, this._cancellable, (connection, result) => {
                try {
                    this._update(connection.call_finish(result));
                } catch (e) {
                    if (!e.matches(Gio.IOErrorEnum, Gio.IOErrorEnum.CANCELLED))
                        console.warn(`Podbalk: ${e.message}`);
                }
            });
    }

    _update(params) {
        this._indicator?.update(params.recursiveUnpack()[0]);
    }

    disable() {
        this._cancellable.cancel();
        this._cancellable = null;
        Gio.bus_unwatch_name(this._watch);
        Gio.DBus.session.signal_unsubscribe(this._signal);
        this._indicator.destroy();
        this._indicator = null;
        texts = null;
    }
}
