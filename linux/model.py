"""UI state without GTK. No network names or passwords in diagnostics."""
from collections import deque
from dataclasses import dataclass
from math import isfinite
import re
import secrets
import time

from probe import Snapshot

_CHANNELS = (36, 40, 44, 48)


def ap_confirmed(p):
    # A running AP legitimately appears occupied (20) to the passive check.
    return bool(p.code in (0, 19, 20) and p.ap and p.interface and p.ipv4 is True
                and p.channel in _CHANNELS and p.channel in p.channels)


def new_key():
    alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789"
    return "".join(secrets.choice(alphabet) for _ in range(20))


def credentials_error(ssid, password):
    if not ssid.strip() or not ssid.isprintable() or len(ssid.encode("utf-8")) > 32:
        return "ssid"
    return "" if re.fullmatch(r"[ -~]{8,63}", password) else "password"


def wifi_code(ssid, password):
    def escape(value):
        return re.sub(r'([\\;,":])', r'\\\1', value)
    if credentials_error(ssid, password):
        raise ValueError("credentials")
    return f"WIFI:T:WPA;S:{escape(ssid)};P:{escape(password)};;"


@dataclass(frozen=True)
class State:
    probe: Snapshot
    own: bool = False
    confirmed: bool = False
    failure: str = ""
    performance: bool = False
    can_boost: bool = False

    @property
    def online(self):
        return self.own and self.confirmed and not self.failure and ap_confirmed(self.probe)

    @property
    def ready(self):
        p = self.probe
        return bool(not self.own and not p.ap and self.failure != "stop" and p.code in (0, 19)
                    and p.channels and p.channels[0] in _CHANNELS and p.interface
                    and p.region in ("set", "world"))


class Traffic:
    """Rates in Mbit/s. Times use the same monotonic clock as the sampler."""
    SPAN = 30
    MAX_PAUSE = 6

    def __init__(self):
        self.samples = deque(maxlen=60)
        self.times = deque(maxlen=60)
        # A burst of manual refreshes can fit more than 60 samples in 30 s.
        self._intervals = deque(maxlen=151)
        self._first = self._at = None
        self._gap = False
        self.last = None

    def add_interval(self, start, end, tx, rx):
        """Append a completed interval, leaving any unobserved time blank."""
        if (not all(map(isfinite, (start, end, tx, rx))) or start >= end or min(tx, rx) < 0
                or (self._at is not None and start < self._at)):
            raise ValueError("Invalid traffic interval")
        if self._first is None:
            self._first = start
        self._at, self._gap, self.last = end, False, None
        self.samples.append((tx, rx))
        self.times.append(end)
        self._intervals.append((start, end, tx, rx))
        while self._intervals[0][1] <= end - self.SPAN:
            self._intervals.popleft()

    def mark_gap(self, now=None):
        now = time.monotonic() if now is None else now
        if self._at is not None and now < self._at:
            return
        if self._first is None:
            self._first = now
        self._at, self._gap, self.last = now, True, None

    def current(self, now=None):
        now = time.monotonic() if now is None else now
        if self.times and not self._gap and 0 <= now - self.times[-1] <= self.MAX_PAUSE:
            return self.samples[-1]
        return None

    def update(self, snapshot, now=None):
        now = time.monotonic() if now is None else now
        if self._at is not None and now < self._at:
            return
        counters = (snapshot.tx_bytes, snapshot.rx_bytes)
        if None in counters or min(counters) < 0 or not snapshot.ap:
            self.mark_gap(now)
            return
        if self.last:
            previous, first, second, interface = self.last
            seconds = now - previous
            # Even a quick recheck can reveal a reset. Never span one.
            if (interface != snapshot.interface or seconds > self.MAX_PAUSE
                    or counters[0] < first or counters[1] < second):
                self.mark_gap(now)
            elif seconds < .2:
                return
            else:
                factor = 8 / (seconds * 1_000_000)
                self.add_interval(previous, now, (counters[0]-first)*factor, (counters[1]-second)*factor)
        elif self._at is not None:
            self.mark_gap(now)  # First counter after a gap is only a baseline.
        if self._first is None:
            self._first = now
        self._at = now
        self.last = (now, *counters, snapshot.interface)

    def window(self, now=None, *, live=True):
        """Clip each interval to the chart, then weight by measured seconds only."""
        if self._at is None:
            return [], [], (None, None)
        now = time.monotonic() if now is None else now
        end = max(now, self._at) if live else self._at
        left = end - self.SPAN
        cursor = max(left, self._first)
        intervals, gaps = [], []
        seconds = sent = received = 0.0
        for start, stop, tx, rx in self._intervals:
            if stop <= left:
                continue
            start = max(start, left)
            if start > cursor:
                gaps.append((cursor - left, start - left))
            intervals.append((start - left, stop - left, tx, rx))
            duration = stop - start
            sent += tx * duration
            received += rx * duration
            seconds += duration
            cursor = stop
        if cursor < end and (self._gap or end - cursor > self.MAX_PAUSE):
            gaps.append((cursor - left, self.SPAN))
        mean = (sent / seconds, received / seconds) if seconds else (None, None)
        return intervals, gaps, mean


def state_text(state, tr, operation="", invalid=""):
    """The AP indicator, IP availability and client count mean different things."""
    p = state.probe
    if operation in ("start", "stop", "close"):
        if operation == "start":
            return tr("Start läuft", "Starting"), tr("NetworkManager prüft die Freigabe und aktiviert den Sender.",
                                                      "NetworkManager is checking permissions and starting the radio."), "warning"
        return tr("Wird beendet", "Stopping"), tr("Die eigene Sitzung wird beendet.", "Stopping this session."), "warning"
    if state.online:
        title = tr("Air Bridge aktiv", "Air Bridge active")
        if p.clients is None:
            msg = tr("Gerätezahl nicht verfügbar.", "Device count unavailable.")
        elif p.clients == 0:
            msg = tr("Wähle das WLAN auf der Quest und gib das Passwort ein.",
                     "Choose this network on your Quest and enter the password.")
        else:
            msg = tr("Prüfe die IP-Adresse auf der Quest und öffne deine Streaming-App.",
                     "Check the IP address on your Quest and open your streaming app.")
        return title, msg, "accent"
    if state.own and not state.failure:
        return tr("Verbindung wird geprüft", "Checking connection"), tr(
            "Warte auf 5-GHz-Sender und lokale IP-Adresse.", "Waiting for a 5 GHz access point and a local IP address."), "warning"
    if state.failure:
        messages = {
            "adapter": ("Die Air Bridge wurde entfernt oder hat sich geändert.", "The adapter was removed or changed."),
            "radio": ("Prüfe Funkfreigabe und Treiber.", "Check radio permissions and driver."),
            "permission": ("NetworkManager hat die Freigabe abgelehnt. Prüfe die Benutzerrechte.",
                           "NetworkManager denied access. Check user permissions."),
            "unavailable": ("NetworkManager ist nicht erreichbar. Prüfe Dienst und Systembus.",
                            "NetworkManager is unavailable. Check the service and system bus."),
            "busy": ("Der Adapter ist schon belegt. Prüfe die WLAN-Verbindungen.",
                     "The adapter is busy. Check existing connections."),
            "route": ("Die Standardroute führt über die Air Bridge oder lässt sich nicht sicher prüfen.",
                      "The default route uses the Air Bridge or could not be verified."),
            "activation": ("NetworkManager konnte den Hotspot nicht bestätigen. Prüfe WLAN und Freigabe.",
                           "NetworkManager could not confirm the hotspot. Check Wi-Fi and sharing."),
            "ipv4": ("Die lokale IPv4-Adresse wurde nicht bestätigt. Prüfe die Freigabe in NetworkManager.",
                     "The local IPv4 address was not confirmed. Check sharing in NetworkManager."),
            "channel": ("Der gewählte Kanal ist nicht mehr verfügbar.", "The selected channel is no longer available."),
            "timeout": ("Der Start hat zu lange gedauert. Prüfe den Adapter erneut.",
                        "Startup timed out. Check the adapter again."),
            "lost": ("Die Verbindung wurde unterbrochen. Prüfe die Air Bridge erneut.",
                     "The connection was interrupted. Check the Air Bridge again."),
            "credentials": ("Prüfe WLAN-Name und Passwort.", "Check the network name and password."),
            "stop": ("Stopp nicht bestätigt. Prüfe die Netzwerkverbindungen in Linux.",
                     "Stop not confirmed. Check your Linux network settings."),
        }
        return tr("Sitzung prüfen", "Check session"), tr(*messages.get(state.failure, (
            "Start nicht bestätigt. Prüfe die Verbindung in NetworkManager.",
            "Startup not confirmed. Check the connection in NetworkManager."))), "warning"
    if p.ap:
        return tr("Anderer Hotspot aktiv", "Another hotspot is active"), tr(
            "Beende ihn in der App, die ihn gestartet hat.", "Stop it in the application that started it."), "warning"
    if state.ready:
        if invalid == "ssid":
            return tr("WLAN-Name prüfen", "Check Wi-Fi name"), tr(
                "Verwende einen sichtbaren Namen mit höchstens 32 UTF-8-Bytes.",
                "Use a visible name of at most 32 UTF-8 bytes."), "warning"
        if invalid:
            return tr("Passwort prüfen", "Check password"), tr(
                "Verwende 8 bis 63 druckbare ASCII-Zeichen.", "Use 8 to 63 printable ASCII characters."), "warning"
        if p.code == 19:
            return tr("Lokaler Start möglich", "Local start available"), tr(
                "Keine zweite Standardroute erkannt. Ein Internetzugang ist derzeit nicht zu erwarten.",
                "No separate default route detected. Internet access may be unavailable."), "warning"
        return tr("Bereit zum Start", "Ready to start"), tr(
            "Die Air Bridge ist frei. Beim Start prüft NetworkManager die Freigabe und aktiviert das 5-GHz-WLAN.",
            "The Air Bridge is available. NetworkManager will check permissions and start 5 GHz Wi-Fi."), "accent"
    if p.code == 16 and p.region == "world" and p.reason in ("no_ir", "mixed"):
        return tr("Funkregion prüfen", "Check wireless region"), tr(
            "Linux verwendet die Weltregion 00. Auf den markierten Kanälen ist kein Sendestart erlaubt. Prüfe die tatsächliche Landeskennung.",
            "Linux is using the world domain 00. Starting a network is restricted on the flagged channels. Check your actual country setting."), "warning"
    hints = {
        -1: ("Prüfung läuft", "Checking adapter", "USB und Funk werden geprüft.", "Checking USB and wireless support."),
        10: ("Air Bridge fehlt", "Air Bridge not found", "Stecke die DWA-F18 ein. In VMware muss der USB-Stick dem Linux-Gast zugeordnet sein.",
             "Plug in the DWA-F18. In VMware, connect the USB device to the Linux guest."),
        11: ("Zuordnung unklar", "Ambiguous setup", "Prüfe doppelte Adapter oder WLAN-Schnittstellen.",
             "Check for duplicate adapters or Wi-Fi interfaces."),
        12: ("WLAN-Gerät fehlt", "Wi-Fi interface missing", "USB ist sichtbar. Prüfe die Firmware und den Treiber rtw89_8852au.",
             "USB is visible. Check firmware and the rtw89_8852au driver."),
        13: ("Funk gesperrt", "Wireless unavailable", "Prüfe Flugmodus und rfkill.", "Check airplane mode and rfkill."),
        14: ("Funkdaten fehlen", "Missing radio data", "Prüfe das Paket iw und die Leserechte.", "Check the iw package and read permissions."),
        15: ("AP-Modus fehlt", "No AP mode", "Der Treiber meldet keinen Zugangspunkt-Modus.", "The driver did not report AP support."),
        16: ("Kein freier Kanal", "No eligible channel", "Prüfe die erlaubten Kanäle 36 bis 48 und die Funkregion.",
             "Check permitted channels 36 to 48 and the wireless region."),
        17: ("Routing unklar", "Routing unavailable", "Prüfe iproute2 und die Netzwerkverbindungen.", "Check iproute2 and network connections."),
        18: ("Adapter belegt", "Adapter in use", "Die DWA-F18 hat eine Standardroute. Sichere erst einen anderen Internetweg.",
             "The DWA-F18 has a default route. Establish another internet connection first."),
        20: ("Adapter belegt", "Adapter in use", "Trenne nur die Verbindung der DWA-F18, sobald ein anderer Internetweg bereitsteht.",
             "Disconnect only the DWA-F18 once you have another internet connection."),
        21: ("Gerät geändert", "Device changed", "Prüfe die Verbindung erneut.", "Check the connection again."),
    }
    one,two,three,four = hints.get(p.code, hints[14])
    return tr(one,two),tr(three,four),"warning"
