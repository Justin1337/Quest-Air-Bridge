"""The drawer presents Linux capabilities without impersonating Windows settings."""

import time

import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import Gdk, GdkPixbuf, GLib, Gtk

import preferences
from traffic_view import TrafficView
from model import state_text, wifi_code
from widgets import box, button, equal_pair, label, pack

try:
    import qrcode
except ImportError:
    qrcode = None


class Details:
    def __init__(self, owner):
        self.owner = owner
        self.tr = t = owner.tr
        self.shade = Gtk.EventBox()
        self.shade.get_style_context().add_class("dim")
        self.shade.connect("button-press-event", self.outside)
        shield = Gtk.EventBox()
        shield.set_halign(Gtk.Align.END)
        shield.set_valign(Gtk.Align.FILL)
        shield.set_margin_top(12)
        shield.set_margin_end(12)
        shield.set_margin_bottom(12)
        shield.connect("button-press-event", lambda *_: True)
        self.shade.add(shield)
        self.panel = box(True, 13, "drawer")
        self.panel.set_size_request(520, -1)
        shield.add(self.panel)
        header = pack(self.panel, box())
        header.set_size_request(-1, 43)
        self.title = pack(header, label(t("Hilfe & Details", "Help & details"), "headline"), True)
        self.dismiss = pack(header, button("×", owner.hide_details, "chrome", t("Schließen", "Close")))
        self.nav = pack(self.panel, box(space=10))
        self.diagnose = pack(self.nav, button(t("Probleme erkennen", "Troubleshoot"),
                             lambda: self.open("checks"), "primary menu-action"), True)
        self.qr = pack(self.nav, button(t("WLAN-QR-Code", "Wi-Fi QR code"),
                           lambda: self.open("qr"), "menu-action"))
        self.chart = pack(self.nav, button(t("Datenverlauf", "Traffic"),
                              lambda: self.open("traffic"), "menu-action"))
        self.stack = pack(self.panel, Gtk.Stack(), True)
        self.stack.set_homogeneous(False)
        self.stack.set_transition_type(Gtk.StackTransitionType.NONE)
        self.matrix = None
        self.home_content()
        self.diagnostics()
        self.qr_content()
        self.traffic = None
        self.home = pack(self.panel, button(t("Zurück zum Menü", "Back to menu"), self.go_home, "menu-action"))
        self.note = pack(self.panel, label("", "caption", True))
        self.stack.set_visible_child_name("home")

    def outside(self, *_):
        self.owner.hide_details()
        return True

    def go_home(self):
        self.open("home")

    def open(self, page):
        if page == "traffic" and self.traffic is None:
            self.traffic = TrafficView(self.owner, self.go_home)
            self.stack.add_named(self.traffic, "traffic")
            self.traffic.show_all()
        if page == "qr":
            if not self.owner.state.online or not qrcode or self.owner.effective_operation in ("stop", "close"):
                return
            code = qrcode.QRCode(error_correction=qrcode.constants.ERROR_CORRECT_M, border=4)
            code.add_data(wifi_code(self.owner.ssid.get_text(), self.owner.password.get_text()), optimize=0)
            code.make(fit=True)
            self.matrix = code.get_matrix()
            self.canvas.set_from_pixbuf(qr_pixbuf(self.matrix))
            self.owner.secret_until = time.monotonic() + 60
        else:
            self.matrix = None
            self.canvas.clear()
            self.owner.secret_until = 0
        self.stack.set_visible_child_name(page)
        self.update()
        if page == "checks":
            self.owner.submit("refresh")

    def home_content(self):
        t = self.tr
        body = box(True, 12)
        self.stack.add_named(body, "home")
        perf = pack(body, box(space=12, style="tint"))
        hints = pack(perf, box(True, 5), True)
        pack(hints, label(t("Leistungsmodus", "Performance mode"), "strong"))
        self.perf_hint = pack(hints, label("", "caption", True))
        self.boost = pack(perf, Gtk.Switch())
        self.boost.set_valign(Gtk.Align.CENTER)
        self.boost.get_accessible().set_name(t("Leistungsmodus", "Performance mode"))
        self.switch_handler = self.boost.connect("state-set", self.set_boost)
        pack(body, label(t("VERBINDUNG", "CONNECTION"), "section"))
        facts = pack(body, equal_pair(14))
        driver = pack(facts, box(True, 4), True)
        pack(driver, label(t("Treiber", "Driver"), "caption"))
        self.driver = pack(driver, label("", "small"))
        pack(driver, label(t("USB-Verbindung", "USB connection"), "caption"))
        self.speed = pack(driver, label("", "small"))
        pack(driver, label(t("Funkkanäle", "Wireless channels"), "caption"))
        self.channels = pack(driver, label("", "small"))
        steps = pack(facts, box(True, 4), True)
        pack(steps, label(t("Sitzung", "Session"), "caption"))
        self.summary = pack(steps, label("", "small", True))
        pack(steps, label(t("SO VERBINDEST DU DIE QUEST", "CONNECT YOUR QUEST"), "caption"))
        pack(steps, label(t("Starte die Air Bridge. Wähle das WLAN auf der Quest und gib das Passwort ein. "
                            "Prüfe die IP-Adresse und öffne deine Streaming-App.",
                            "Start Air Bridge. Choose the network on your Quest and enter the password. "
                            "Check the IP address and open your streaming app."), "small", True))
        pack(body, label(t("MIT LINUX STARTEN", "START WITH LINUX"), "section"))
        auto = pack(body, equal_pair(6))
        self.autobuttons = {}
        self.autostart = preferences.autostart_mode()
        for value, text in [("off", t("Aus", "Off")), ("normal", "Normal"),
                            ("minimized", t("Minimiert", "Minimized"))]:
            self.autobuttons[value] = pack(auto, button(text, lambda v=value: self.change_autostart(v)), True)
        self.autohint = pack(body, label("", "caption", True))
        self.render_auto()
        pack(body, label(t("TREIBER & FIRMWARE", "DRIVER & FIRMWARE"), "section"))
        self.support = pack(body, label("", "caption", True))
        pack(body, label(t("Beim Schließen beendet die App ihre eigene Sitzung und gibt das Leistungsprofil frei.",
                           "Closing the app stops its own session and releases its power profile."), "caption", True))

    def set_boost(self, _, active):
        if bool(active) != self.owner.state.performance:
            self.owner.submit("boost", (bool(active),))
        return True

    def render_auto(self):
        for value, btn in self.autobuttons.items():
            btn.set_sensitive(self.autostart != "external")
            css = btn.get_style_context()
            if self.autostart == value:
                css.add_class("selected")
            else:
                css.remove_class("selected")
        self.autohint.set_text(self.tr("Vorhandener externer Eintrag bleibt erhalten.",
                                      "An external startup entry will be preserved.")
                               if self.autostart == "external" else
                               self.tr("Startet bei der Anmeldung nur das Fenster. Das WLAN bleibt aus.",
                                       "Starts only the app at login. Wi-Fi stays off."))

    def change_autostart(self, value):
        try:
            preferences.set_autostart(value)
            self.autostart = preferences.autostart_mode()
            self.render_auto()
        except (OSError, ValueError):
            self.autohint.set_text(self.tr("Autostart konnte nicht geändert werden.", "Could not change startup settings."))

    def diagnostics(self):
        t = self.tr
        body = box(True, 9)
        self.stack.add_named(body, "checks")
        self.finding = pack(body, label("", "body", True))
        self.rows = []
        for title in [t("USB-Verbindung", "USB connection"), t("WLAN-Treiber", "Wireless driver"),
                      t("Funkregion", "Wireless region"), t("Kanalprüfung", "Channel check"),
                      t("Sender", "Access point"), t("Lokale IPv4-Adresse", "Local IPv4 address"),
                      t("Geräte am Sender", "Connected devices"), t("Zweiter Internetweg", "Separate uplink")]:
            pair = pack(body, equal_pair(8))
            pack(pair, label(title, "caption"), True)
            self.rows.append(pack(pair, label("", "strong", True), True))
        pack(body, label(t("Die IP-Anzeige betrifft den PC. Prüfe die Adresse des Headsets direkt auf der Quest.",
                           "This is the PC's IP status. Check the headset address on your Quest."), "caption", True))
        self.fix = pack(body, label("", "warning", True))
        actions = pack(body, equal_pair(10))
        self.retry = pack(actions, button(t("Erneut prüfen", "Refresh"), lambda: self.owner.submit("refresh"), "primary menu-action"), True)
        pack(actions, button(t("Kurzbericht kopieren", "Copy short report"), self.copy_report, "menu-action"), True)

    def copy_report(self):
        # Only the on-screen check values, never credentials, SSIDs or interface IDs.
        lines = ["Quest Air Bridge · Linux", self.finding.get_text()]
        for row in self.rows:
            title = row.get_parent().get_children()[0]
            lines.append(title.get_text() + " · " + row.get_text())
        Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD).set_text("\n".join(lines), -1)
        self.owner.notify_user("Kurzbericht kopiert", "Short report copied")

    def update_checks(self, state):
        p, t = state.probe, self.tr
        unknown = t("Unbekannt", "Unknown")
        yes, no = t("Ja", "Yes"), t("Nein", "No")
        heading, message, _ = state_text(state, t)
        self.finding.set_text(heading + " · " + message)
        for row, value in zip(self.rows, [
                f"{p.speed} Mbit/s" if p.speed else unknown,
                "rtw89_8852au" if p.driver_bound else t("Nicht bestätigt", "Unconfirmed"),
                {"set": t("Gesetzt", "Set"), "world": t("Weltweit · 00", "Worldwide · 00")}.get(p.region, unknown),
                ", ".join(map(str, p.channels)) or {"no_ir":"no IR", "disabled":t("Gesperrt","Disabled"),
                                                    "mixed":t("Eingeschränkt","Restricted")}.get(p.reason, "—"),
                t(f"5 GHz · Kanal {p.channel}", f"5 GHz · Channel {p.channel}") if p.ap else t("Nicht bestätigt", "Unconfirmed"),
                unknown if p.ipv4 is None else yes if p.ipv4 else no,
                unknown if p.clients is None else str(p.clients),
                t("Route vorhanden", "Route available") if p.uplink else t("Nicht bestätigt", "Unconfirmed")]):
            row.set_text(value)
        self.fix.set_text(t("Bei „no IR“ darf der Adapter dort kein eigenes Netz starten. Prüfe am Standort die Funkregion mit iw reg get.",
                            "With “no IR” the adapter cannot start its own network there. Check the current country setting with iw reg get.")
                          if p.code == 16 else "")
        self.retry.set_sensitive(not self.owner.operation)

    def qr_content(self):
        body = box(True, 14)
        self.stack.add_named(body, "qr")
        self.canvas = pack(body, Gtk.Image(), True)
        self.canvas.get_accessible().set_name(self.tr("WLAN-QR-Code", "Wi-Fi QR code"))
        pack(body, label(self.tr("Nur für Geräte mit WLAN-QR-Scanner. Der Code enthält das Passwort. "
                                "Auf der Quest kannst du es von Hand eingeben.",
                                "For devices with a Wi-Fi QR scanner. The code includes the password. "
                                "You can type it manually on your Quest."), "body", True))

    def update(self):
        t, state, p = self.tr, self.owner.state, self.owner.state.probe
        page = self.stack.get_visible_child_name()
        online = state.online and self.owner.effective_operation not in ("stop", "close")
        if page == "qr" and not online:
            self.open("home")
            return
        self.home.set_visible(page in ("checks", "qr"))
        self.nav.set_visible(page == "home")
        self.qr.set_sensitive(online and bool(qrcode) and page != "qr")
        self.chart.set_sensitive((state.online or bool(self.owner.traffic.samples)) and page != "traffic")
        self.note.set_visible(page == "home" or bool(self.owner.note))
        self.note.set_text(self.owner.note or (
            t("Für QR fehlt das optionale Paket python3-qrcode.", "Install the optional python3-qrcode package to show QR codes.")
            if not qrcode else t("Der QR-Code ist verfügbar, sobald die eigene Air Bridge aktiv ist.",
                                  "The QR code is available once your Air Bridge is active.") if not online else
            t("Die Air Bridge ist aktiv.", "Air Bridge is active.")))
        self.boost.handler_block(self.switch_handler)
        self.boost.set_active(state.performance)
        self.boost.set_state(state.performance)
        self.boost.handler_unblock(self.switch_handler)
        self.boost.set_sensitive((state.can_boost or state.performance) and not self.owner.operation)
        self.perf_hint.set_text(t("Fordert vorübergehend mehr Leistung an. Kann den Stromverbrauch erhöhen.",
                                  "Requests a temporary performance profile. May increase power consumption.")
                                if state.can_boost or state.performance else
                                t("Linux bietet derzeit kein unterstütztes Leistungsprofil an.",
                                  "Linux is not offering a supported performance profile."))
        self.summary.set_text(state_text(state, t, self.owner.effective_operation)[0])
        self.driver.set_text("rtw89_8852au" if p.driver_bound else t("Nicht bestätigt", "Unconfirmed"))
        if p.driver_bound:
            self.support.set_text(t("Das Linux-Modul ist geladen. Unter „Probleme erkennen“ findest du die Funkregion und die erlaubten Kanäle.",
                                    "The Linux module is loaded. Select Troubleshoot to check the wireless region and allowed channels."))
        elif p.code == 10:
            self.support.set_text(t("Prüfe zuerst den USB-Anschluss. Linux kann den Treiber erst nach dem Einstecken zuordnen.",
                                    "Check the USB connection first. Linux can identify the driver once the adapter is connected."))
        else:
            self.support.set_text(t("Prüfe Kernel und WLAN-Firmware über die Paketverwaltung deiner Distribution. Das passende Modul heißt rtw89_8852au.",
                                    "Check the kernel and wireless firmware in your distribution's package manager. The matching module is rtw89_8852au."))
        self.speed.set_text(f"{p.speed} Mbit/s" if p.speed else "—")
        self.channels.set_text(", ".join(map(str, p.channels)) or "—")
        if page == "checks":
            self.update_checks(state)
        elif page == "traffic":
            self.traffic.update()


def qr_pixbuf(matrix):
    """Integer pixel modules with a four-module quiet zone. Never write a file."""
    width = len(matrix)
    scale = max(1, 352 // width)
    size = scale * width
    black, white = b"\x05\x0f\x1c" * scale, b"\xff\xff\xff" * scale
    raw = b"".join(b"".join(black if bit else white for bit in row) * scale for row in matrix)
    return GdkPixbuf.Pixbuf.new_from_bytes(GLib.Bytes.new(raw), GdkPixbuf.Colorspace.RGB,
                                           False, 8, size, size, size * 3)
