#!/usr/bin/env python3
"""Quest Air Bridge for Linux. On launch only read status and user preferences."""
import argparse
from concurrent.futures import ThreadPoolExecutor
from dataclasses import replace
from pathlib import Path
import signal
import time

import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import Gdk, GdkPixbuf, Gio, GLib, Gtk
try:
    gi.require_version("GLibUnix", "2.0")
    from gi.repository import GLibUnix
    add_signal = GLibUnix.signal_add
except (ImportError, AttributeError, ValueError):
    add_signal = GLib.unix_signal_add  # Older PyGObject releases

from controller import Controller
from details import Details
from model import State, Traffic, credentials_error, new_key, state_text
import preferences
from panel import Panel
from probe import Snapshot
from tray import QuickMenu
from widgets import box, button, equal_pair, label, pack, wifi_graphic

HERE = Path(__file__).resolve().parent


class Window(Gtk.Window):
    def __init__(self, controller=None, minimized=False):
        super().__init__(title="Quest Air Bridge")
        self.set_name("bridge")
        self.set_decorated(False)
        self.set_default_size(1000, 660)
        self.set_position(Gtk.WindowPosition.CENTER)
        self.set_role("quest-air-bridge")
        # Older GTK loaders cannot read compressed PNG frames inside Windows icons.
        self.icon = GdkPixbuf.Pixbuf.new_from_file(str(HERE/"quest-48.png"))
        self.set_icon(self.icon)
        css = Gtk.CssProvider()
        css.load_from_path(str(HERE/"style.css"))
        Gtk.StyleContext.add_provider_for_screen(self.get_screen(), css,
                                                  Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION)
        self.pictures = [wifi_graphic(False), wifi_graphic(True)]
        self.controller = controller or Controller()
        self.pool = ThreadPoolExecutor(max_workers=1, thread_name_prefix="bridge")
        self.state = State(Snapshot(-1))
        self.traffic = Traffic()
        self.lang = preferences.load_language()
        self.pending = None
        self.operation = self.note = ""
        self.last = self.notice_until = 0
        self.secret_until = 0
        self.closing = self.closed = self.minimized = False
        self.drawer = None
        self.tray = self.quick = self.panel = None
        self.fallback = 0
        self.is_x11 = self.get_display().__gtype__.name == "GdkX11Display"
        self.css = css
        self.build("Quest-AirBridge", new_key())
        self.connect("delete-event", self.close_request)
        self.connect("key-press-event", self.key_pressed)
        self.connect("focus-out-event", self.hide_secrets)
        self.connect("window-state-event", self.window_changed)
        self.connect("destroy", self.finished)
        self.timer = GLib.timeout_add(1000, self.tick)
        self.submit("refresh")
        if minimized:
            self.minimize()
        else:
            self.show()

    def tr(self, de, en):
        return en if self.lang == "en" else de

    def build(self, ssid, password):
        t = self.tr
        self.content = box(True)
        self.add(self.content)
        title = pack(self.content, Gtk.EventBox())
        row = box(space=5, style="titlebar-area")
        title.add(row)
        title.set_size_request(-1, 40)
        title.connect("button-press-event", self.drag)
        self.menu_button = pack(row, button("☰", self.toggle_details, "chrome", t("Hilfe & Details", "Help & details")))
        icon = Gtk.Image.new_from_pixbuf(self.icon.scale_simple(22, 22, GdkPixbuf.InterpType.BILINEAR))
        icon.set_margin_start(4)
        icon.set_margin_end(4)
        pack(row, icon)
        pack(row, label("Quest Air Bridge", "strong"), True)
        languages = pack(row, box(style="languages"))
        languages.set_valign(Gtk.Align.CENTER)
        languages.set_margin_end(10)
        self.languages = {}
        for lang in ("de", "en"):
            self.languages[lang] = pack(languages, button(lang.upper(), lambda name=lang: self.translate(name),
                                                        "pill selected" if lang == self.lang else "pill"))
        pack(row, button("−", self.minimize, "chrome", t("Minimieren", "Minimize")))
        pack(row, button("□", self.toggle_max, "chrome window-control", t("Fenstergröße", "Window size")))
        pack(row, button("×", self.close_request, "chrome close", t("Beenden", "Exit")))
        self.layer = pack(self.content, Gtk.Overlay(), True)
        self.page = box(True)
        self.layer.add(self.page)
        body = pack(self.page, box(True, 12), True)
        body.set_margin_start(30)
        body.set_margin_end(30)
        body.set_margin_top(34)
        body.set_margin_bottom(34)
        hero = pack(body, box(space=12, style="hero"))
        hero.set_size_request(-1, 90)
        brand = pack(hero, box(True, 1), True)
        brand.set_valign(Gtk.Align.CENTER)
        pack(brand, label("D-LINK DWA-F18", "kicker"))
        pack(brand, label("Quest Air Bridge", "title"))
        pack(brand, label(t("5-GHz-WLAN zwischen PC und Quest 3", "5 GHz Wi-Fi between PC and Quest 3"), "small"))
        self.wifi = pack(hero, Gtk.Image.new_from_pixbuf(self.pictures[0]))
        cards = pack(body, equal_pair(12), True)
        left = pack(cards, box(True, 11, "card"), True)
        pack(left, label("STATUS", "section"))
        line = pack(left, box(space=9))
        line.set_margin_top(4)
        self.led = pack(line, label("●", "led"))
        self.heading = pack(line, label("", "headline", True), True)
        self.message = pack(left, label("", "body", True))
        self.message.set_lines(6)
        self.message.set_line_wrap_mode(2)
        self.live = pack(left, label("", "accent", True))
        pack(left, box(), True)
        facts = pack(left, equal_pair(10))
        facts.set_margin_bottom(9)
        facts.set_size_request(-1, 68)
        facts.get_style_context().add_class("tint")
        a = pack(facts, box(True, 4), True)
        b = pack(facts, box(True, 4), True)
        pack(a, label(t("Air-Bridge-Adapter", "Air Bridge adapter"), "caption"))
        self.adapter = pack(a, label("", "small", True))
        pack(b, label(t("Internet am PC", "PC internet"), "caption"))
        self.route = pack(b, label("", "small", True))
        self.rates = pack(left, box(True, 3, "tint"))
        self.rates.set_no_show_all(True)
        pack(self.rates, label(t("AKTUELLE DATENRATE", "CURRENT DATA RATE"), "caption"))
        self.rate = pack(self.rates, label("", "strong"))
        for item in self.rates.get_children():
            item.show()
        right = pack(cards, box(True, 9, "card"), True)
        section = pack(right, label(t("DEIN 5-GHZ-WLAN", "YOUR 5 GHZ WI-FI"), "section"))
        section.set_margin_bottom(5)
        self.ssid = self.field(right, t("WLAN-Name", "Wi-Fi name"), ssid, 32)
        self.password = self.field(right, t("WLAN-Passwort", "Wi-Fi password"), password, 63, True)
        actions = pack(right, box(space=9))
        self.reveal = pack(actions, Gtk.CheckButton.new_with_label(t("Passwort zeigen", "Show password")))
        self.reveal.connect("toggled", self.toggle_password)
        self.generate = pack(actions, button(t("Neues Passwort", "New password"), lambda: self.password.set_text(new_key())))
        self.copy = pack(actions, button(t("Kopieren", "Copy"), self.copy_key))
        pack(right, label(t("Passwort nur im Speicher. Kopieren nutzt die Zwischenablage.",
                            "Password held in memory. Copy uses the clipboard."), "caption", True))
        pack(right, label(t("Ein vorhandener Internetzugang wird beim Start geteilt.",
                            "Starting shares any available internet connection."), "caption", True))
        guide = pack(right, box(style="tint"))
        pack(guide, label(t("1 Starten  ·  2 Quest mit WLAN verbinden  ·  3 Streaming-App öffnen",
                            "1 Start  ·  2 Connect Quest to Wi-Fi  ·  3 Open your streaming app"), "small", True), True)
        pack(right, box(), True)
        foot = pack(self.page, box(True, 7, "footer"))
        flags = pack(foot, box(space=8))
        self.foot_led = pack(flags, label("●", "led-small"))
        self.footer = pack(flags, label("", "small strong", True), True)
        self.retry = pack(flags, button(t("Erneut prüfen", "Refresh"), lambda: self.submit("refresh"), "refresh"))
        pair = pack(foot, equal_pair(14))
        self.start = pack(pair, button(t("⏻  Starten", "⏻  Start"), self.activate_radio, "primary action"), True)
        self.stop = pack(pair, button(t("⏻  Stoppen", "⏻  Stop"), lambda: self.submit("stop"), "stop action"), True)
        self.ssid.connect("changed", self.render)
        self.password.connect("changed", self.render)
        self.password.connect("changed", self.password_edited)
        self.content.show_all()
        self.set_focus(None)
        self.render()

    def field(self, parent, title, value, length, hidden=False):
        column = pack(parent, box(True, 3))
        caption = pack(column, label(title, "caption"))
        entry = pack(column, Gtk.Entry())
        entry.set_max_length(length)
        entry.set_visibility(not hidden)
        if hidden:
            entry.set_input_purpose(Gtk.InputPurpose.PASSWORD)
            hints = Gtk.InputHints
            entry.set_input_hints(hints.NO_SPELLCHECK | getattr(hints, "PRIVATE", hints.NONE))
        entry.set_text(value)
        caption.set_mnemonic_widget(entry)
        entry.get_accessible().set_name(title)
        return entry

    def translate(self, lang):
        if self.lang == lang:
            return
        self.hide_secrets()
        values = (self.ssid.get_text(), self.password.get_text())
        self.hide_details()
        if self.quick:
            self.quick.destroy()
            self.quick = None
        self.lang = lang
        self.note = ""
        self.content.destroy()
        self.build(*values)
        try:
            preferences.save_language(lang)
        except (OSError, ValueError):
            self.notify_user("Sprache nur für diese Sitzung geändert.", "Language changed for this session only.")

    def copy_key(self):
        self.hide_secrets()
        Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD).set_text(self.password.get_text(), -1)
        self.notify_user("Passwort kopiert", "Password copied")

    def toggle_password(self, toggle):
        visible = toggle.get_active()
        self.password.set_visibility(visible)
        self.secret_until = time.monotonic() + 60 if visible else 0

    def password_edited(self, *_):
        if self.reveal.get_active():
            self.secret_until = time.monotonic() + 60

    def hide_secrets(self, *_):
        # Auch der QR-Code enthält das Passwort. Nach einem Fensterwechsel
        # darf ihn eine Statusaktualisierung nicht wieder einblenden.
        if not self.closed:
            self.reveal.set_active(False)
            if self.drawer and self.drawer.matrix is not None:
                self.drawer.go_home()
        self.secret_until = 0
        return False

    def notify_user(self, de, en):
        self.note = self.tr(de, en)
        self.notice_until = time.monotonic() + 5
        self.render()

    @property
    def effective_operation(self):
        return self.pending[0] if self.pending else self.operation

    def render(self, *_):
        if self.closed:
            return
        t, state, p = self.tr, self.state, self.state.probe
        invalid = credentials_error(self.ssid.get_text(), self.password.get_text())
        effective = self.effective_operation
        heading, text, tone = state_text(state, t, effective, invalid)
        self.heading.set_text(heading)
        self.message.set_text(text)
        self.footer.set_text(self.note or heading)
        for led in (self.led, self.foot_led):
            context = led.get_style_context()
            for old in ("accent", "warning"):
                context.remove_class(old)
            context.add_class(tone)
        active = state.online and effective not in ("stop", "close")
        self.wifi.set_from_pixbuf(self.pictures[int(active)])
        self.wifi.get_accessible().set_name(t("Eigener Sender aktiv", "Own radio active") if active else
                                            t("Kein eigener Sender bestätigt", "No confirmed radio of our own"))
        self.adapter.set_text("D-Link DWA-F18 VR Air Bridge" if p.interface or p.code == 12 else
                              (t("Nicht erkannt", "Not detected") if p.code == 10 else "—"))
        self.route.set_text(t("Separate Route vorhanden", "Separate route available") if p.uplink else
                            (t("Keine Route", "No route") if p.code == 19 else t("Nicht bestätigt", "Unconfirmed")))
        detail = ""
        if p.ap:
            count = "?" if p.clients is None else str(p.clients)
            detail = t(f"Kanal {p.channel}  ·  Geräte {count}", f"Channel {p.channel}  ·  Devices {count}")
            if p.ipv4 is True:
                detail += t("  ·  Lokale IP vorhanden", "  ·  Local IP assigned")
        self.live.set_text(detail)
        recent = self.traffic.current()
        self.rates.set_visible(active and recent is not None)
        if active and recent is not None:
            tx, rx = recent
            value = f"↑ {tx:.1f} Mbit/s    ↓ {rx:.1f} Mbit/s"
            self.rate.set_text(value.replace(".", ",") if self.lang == "de" else value)
        locked = state.own or self.operation in ("start", "stop", "close")
        # Den Namen und das sichtbare Passwort auch während der Sitzung
        # markieren können. Ändern darf man beides erst wieder nach dem Stopp.
        for field in (self.ssid, self.password):
            field.set_editable(not locked)
        self.generate.set_sensitive(not locked)
        self.copy.set_sensitive(bool(self.password.get_text()))
        self.start.set_sensitive(state.ready and not self.operation and not invalid and not self.closing)
        self.stop.set_sensitive((state.own or self.operation == "start") and
                                self.operation not in ("stop", "close") and not self.pending)
        self.retry.set_sensitive(not self.operation)
        if self.drawer:
            self.drawer.update()
        if self.quick and self.quick.get_visible():
            self.quick.update()
        if self.tray:
            self.tray.set_tooltip_text("Quest Air Bridge · " + heading)

    def activate_radio(self):
        if not self.start.get_sensitive():
            return
        self.hide_secrets()
        p = self.state.probe
        self.submit("start", (p.interface, self.ssid.get_text(), self.password.get_text(), p.channels[0]))

    def tick(self):
        if self.closed:
            return False
        if self.secret_until and time.monotonic() >= self.secret_until:
            self.hide_secrets()
        if self.note and time.monotonic() >= self.notice_until:
            self.note = ""
            self.render()
        # Bei einer langsamen Treiberantwort keine alte Rate als aktuell zeigen.
        if self.rates.get_visible() and self.traffic.current() is None:
            self.rates.hide()
        if self.drawer and self.drawer.stack.get_visible_child_name() == "traffic":
            self.drawer.traffic.update()
        interval = 3 if self.state.own else (45 if self.minimized else 12)
        if not self.operation and not self.closing and time.monotonic() - self.last >= interval:
            self.submit("poll")
        return True

    def submit(self, op, args=()):
        if self.closed or (self.closing and op != "close"):
            return
        if self.operation:
            # Stop and close outrank a queued click, especially during startup.
            if op == "close" or (op == "stop" and not self.closing):
                self.pending = (op, args)
            elif self.operation == "poll" and not self.pending and op != "poll":
                self.pending = (op, args)
            self.render()
            return
        self.operation = op
        if op != "poll":
            self.note = ""
        self.render()
        future = self.pool.submit(self.controller.run, op, args)
        future.add_done_callback(lambda f: GLib.idle_add(self.completed, f))

    def completed(self, future):
        if self.closed:
            return False
        op = self.operation
        self.operation = ""
        self.last = time.monotonic()
        try:
            state, warning = future.result()
        except Exception:
            # Never render an exception that may contain connection data.
            state = replace(self.state, probe=Snapshot(21), confirmed=False, failure="unavailable")
            warning = ""
        if op == "close":
            self.destroy()
            return False
        if state.own and not self.state.own:
            self.traffic = Traffic()
        self.state = state
        if state.online:
            self.traffic.update(state.probe)
        elif state.own:
            self.traffic.mark_gap()
        if warning == "boost":
            self.notify_user("Leistungsprofil nicht bestätigt.", "Power profile not confirmed.")
        if self.pending:
            (queued, args), self.pending = self.pending, None
            self.submit(queued, args)
        else:
            self.render()
        return False

    def toggle_details(self):
        self.hide_secrets()
        if self.drawer:
            self.hide_details()
        else:
            self.drawer = Details(self)
            self.page.set_sensitive(False)
            self.layer.add_overlay(self.drawer.shade)
            self.drawer.shade.show_all()
            self.drawer.update()
            self.drawer.dismiss.grab_focus()

    def hide_details(self):
        if self.drawer:
            self.hide_secrets()
            self.drawer.shade.destroy()
            self.drawer = None
            self.page.set_sensitive(True)
            self.set_focus(None)

    def key_pressed(self, _, event):
        if event.keyval == Gdk.KEY_Escape and self.drawer:
            self.hide_details()
            return True
        if event.keyval == Gdk.KEY_Escape and self.reveal.get_active():
            self.hide_secrets()
            return True
        if event.keyval == Gdk.KEY_F5:
            self.submit("refresh")
            return True
        return False

    def drag(self, _, event):
        if event.button != 1:
            return False
        if event.type == Gdk.EventType.DOUBLE_BUTTON_PRESS:
            self.toggle_max()
        else:
            self.begin_move_drag(1, int(event.x_root), int(event.y_root), event.time)
        return True

    def toggle_max(self):
        self.unmaximize() if self.is_maximized() else self.maximize()

    def window_changed(self, _, event):
        if event.changed_mask & Gdk.WindowState.ICONIFIED:
            if event.new_window_state & Gdk.WindowState.ICONIFIED:
                if not self.minimized:
                    self.minimize()
            elif self.get_visible() and self.minimized:
                self.end_minimize()

    def minimize(self):
        if self.minimized or self.closing:
            return
        self.minimized = True
        self.reveal.set_active(False)
        self.hide_details()
        if self.get_visible():
            self.iconify()
        self.panel = Panel(self)
        self.panel.start()
        if self.is_x11:
            GLib.timeout_add(450, self.x11_fallback, self.panel)
        if not self.get_visible():
            # At login allow the panel to start before mapping a fallback window.
            self.fallback = GLib.timeout_add(1600, self.show_fallback)

    def x11_fallback(self, panel):
        if self.minimized and not self.closing and self.panel is panel and not panel.attached:
            if not self.tray:
                self.tray = Gtk.StatusIcon.new_from_pixbuf(self.icon)
                self.tray.connect("notify::embedded", self.tray_changed)
                self.tray.connect("activate", self.tray_actions)
                self.tray.connect("popup-menu", self.tray_actions)
            self.tray.set_visible(True)
            self.tray_changed(self.tray, None)
        return False

    def show_fallback(self):
        self.fallback = 0
        embedded = self.tray and self.tray.is_embedded()
        attached = self.panel and self.panel.attached
        if self.minimized and not (self.closing or self.closed or attached or embedded):
            self.iconify()
            self.show()
        return False

    def panel_changed(self, panel):
        if panel is self.panel:
            if self.is_x11:
                if panel.attached and self.tray:
                    self.tray.set_visible(False)
                elif not panel.attached:
                    self.x11_fallback(panel)
                    return
            self.embedding_changed(panel.attached)

    def tray_changed(self, icon, _property):
        if not (self.panel and self.panel.attached):
            self.embedding_changed(icon.is_embedded())

    def embedding_changed(self, connected):
        if not self.minimized or self.closing or self.closed:
            return
        if connected:
            self.hide()
        elif not self.get_visible() and not self.fallback:
            if self.quick:
                self.quick.hide()
            self.iconify()
            self.show()

    def end_minimize(self):
        self.minimized = False
        if self.fallback:
            GLib.source_remove(self.fallback)
            self.fallback = 0
        if self.panel:
            self.panel.stop()
            self.panel = None
        if self.quick:
            self.quick.hide()
        if self.tray:
            self.tray.set_visible(False)

    def restore(self):
        if self.closing or self.closed:
            return
        self.end_minimize()
        self.show()
        self.deiconify()
        self.present()
        if not self.operation and time.monotonic() - self.last >= 12:
            self.submit("poll")

    def tray_actions(self, icon, *_):
        if not self.minimized or self.closing:
            return
        if self.quick is None:
            self.quick = QuickMenu(self)
        if self.quick.get_visible():
            self.quick.hide()
        else:
            self.quick.open(icon)

    def close_request(self, *_):
        if not self.closing:
            self.closing = True
            if self.quick:
                self.quick.hide()
            self.hide_details()
            self.reveal.set_active(False)
            self.submit("close")
        return True

    def finished(self, *_):
        self.closed = True
        self.end_minimize()
        Gtk.StyleContext.remove_provider_for_screen(self.get_screen(), self.css)
        if self.quick:
            self.quick.destroy()
            self.quick = None
        if self.tray:
            self.tray.set_visible(False)
        GLib.source_remove(self.timer)
        self.pool.shutdown(wait=False, cancel_futures=True)
        if Gtk.main_level():
            Gtk.main_quit()


def main():
    parser = argparse.ArgumentParser(description="Quest Air Bridge")
    parser.add_argument("--minimized", action="store_true")
    args = parser.parse_args()
    if not Gtk.init_check()[0]:
        raise SystemExit("Keine grafische Sitzung verfügbar. / No graphical session available.")
    GLib.set_prgname("quest-air-bridge")
    app = Gio.Application(application_id="io.github.Justin1337.QuestAirBridge")
    app.register(None)
    if app.get_is_remote() and args.minimized:
        return
    window = None

    def activate(application):
        nonlocal window
        if window is not None:
            window.restore()
            return
        window = Window(minimized=args.minimized)
        application.hold()
        window.connect("destroy", lambda *_: application.release())
        for signum in (signal.SIGINT, signal.SIGTERM):
            add_signal(GLib.PRIORITY_DEFAULT, signum, window.close_request)

    # GApplication forwards a second launch and flushes the session bus on exit.
    app.connect("activate", activate)
    raise SystemExit(app.run(["quest-air-bridge"]))


if __name__ == "__main__":
    main()
