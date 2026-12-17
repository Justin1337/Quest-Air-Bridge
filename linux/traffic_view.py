"""Thirty seconds of local traffic counters, drawn only when the drawer is open."""
import math
import time

import gi
gi.require_version("Gtk", "3.0")
from gi.repository import Gtk

from model import Traffic
from widgets import box, button, equal_pair, label, pack, svg_pixbuf


_SPAN = Traffic.SPAN
_COLOURS = ("#49e8c8", "#8bbbff")


def _ceiling(intervals):
    peak = max((max(tx, rx) for _, _, tx, rx in intervals), default=0)
    step = 1 if peak < 10 else 5 if peak < 100 else 25
    return max(1, math.ceil(peak / step) * step)


def _plot(intervals, gaps, limit):
    """Fixed geometry and numeric coordinates only. No external SVG assets."""
    parts = ['<svg xmlns="http://www.w3.org/2000/svg" width="450" height="110" viewBox="0 0 450 110">',
             '<path stroke="#30455e" d="M0 .5H450M0 55.5H450M0 109.5H450"/>']
    for left, right in gaps:
        # A reset during a quick refresh should still be visible.
        width = max(3, 450 * (right - left) / _SPAN)
        x = min(450 - width, 450 * left / _SPAN)
        parts.append(f'<rect x="{x:.2f}" width="{width:.2f}" '
                     'height="110" fill="#ffc44f" fill-opacity="0.32"/>')
    for column, colour in enumerate(_COLOURS, start=2):
        steps = []
        previous = None
        for interval in intervals:
            left, right = interval[:2]
            y = 108 - 106 * interval[column] / limit
            if left == previous:
                steps.append(f"V{y:.2f}")
            else:
                steps.append(f"M{450*left/_SPAN:.2f} {y:.2f}")
            steps.append(f"H{450*right/_SPAN:.2f}")
            previous = right
        if steps:
            parts.append(f'<path d="{"".join(steps)}" fill="none" stroke="{colour}" '
                         'stroke-width="2" stroke-linejoin="round"/>')
    return "".join(parts) + "</svg>"


class TrafficView(Gtk.Box):
    def __init__(self, owner, back):
        super().__init__(orientation=Gtk.Orientation.VERTICAL, spacing=13)
        self.set_valign(Gtk.Align.CENTER)
        self.owner = owner
        t = owner.tr
        heading = pack(self, box(space=10))
        pack(heading, label(t("Datenverlauf", "Traffic history"), "headline"), True)
        self.count = pack(heading, label("", "caption"))

        cards = pack(self, equal_pair(10))
        self.rates = []
        for style, name in (("traffic-out", t("↑ PC sendet", "↑ PC sends")),
                            ("traffic-in", t("↓ PC empfängt", "↓ PC receives"))):
            card = pack(cards, box(True, 4, style), True)
            pack(card, label(name, "small strong traffic-key"))
            current = pack(card, label("", "headline"))
            average = pack(card, label("", "caption"))
            self.rates.append((current, average))

        plot = pack(self, box(True, 5, "traffic-plot"))
        legend = pack(plot, box(space=9))
        self.scale = pack(legend, label("", "caption"))
        pack(legend, label("■", "warning"))
        pack(legend, label(t("Messlücke", "Missing samples"), "caption"))
        area = pack(plot, Gtk.Overlay(), True)
        self.graph = Gtk.Image()
        self.last_frame = None
        area.add(self.graph)
        self.empty = label("", "body")
        self.empty.set_halign(Gtk.Align.CENTER)
        area.add_overlay(self.empty)
        axis = pack(plot, box())
        pack(axis, label(t("Vor 30 s", "30 s ago"), "caption"), True)
        self.right = pack(axis, label("", "caption"))

        pack(self, label(t(
            "Gelbe Bereiche zeigen fehlende Messwerte. Sie zählen nicht zum Durchschnitt. "
            "Eine Messlücke allein belegt keinen WLAN-Abbruch.",
            "Yellow areas mark missing samples. These are excluded from the average. "
            "A gap alone does not mean Wi-Fi disconnected."), "body", True))
        pack(self, button(t("Zurück zum Menü", "Back to menu"), back)).set_size_request(-1, 35)
        self.update()

    def _rate(self, value):
        if value is None:
            return "— Mbit/s"
        number = f"{value:.1f}"
        return self.owner.tr(number.replace(".", ","), number) + " Mbit/s"

    def update(self):
        t, state, data = self.owner.tr, self.owner.state, self.owner.traffic
        clients = state.probe.clients
        self.count.set_text(t("Geräte", "Devices") + "  " + ("—" if clients is None else str(clients)))
        live = getattr(state, "online", True)
        now = time.monotonic()
        intervals, gaps, means = data.window(now, live=live)
        rates = data.current(now) if live else None
        limit = _ceiling(intervals)
        self.right.set_text(t("Jetzt", "Now") if live else t("Letzte Messung", "Last sample"))
        self.scale.set_text(f"0 – {limit} Mbit/s" if intervals else "— Mbit/s")
        message = t("Warte auf Messwerte …", "Waiting for samples…") if live else t(
            "Keine Messwerte", "No samples")
        self.empty.set_text("" if intervals else message)
        for column, (current, average) in enumerate(self.rates):
            current.set_text(self._rate(rates[column] if rates else None))
            average.set_text(t("Ø  ", "Avg  ") + self._rate(means[column]))
        self.graph.get_accessible().set_name(t(
            f"Letzte 30 Sekunden, Messlücken {len(gaps)}",
            f"Last 30 seconds, gaps {len(gaps)}"))
        if self.last_frame != (intervals, gaps):
            self.graph.set_from_pixbuf(svg_pixbuf(_plot(intervals, gaps, limit)))
            self.last_frame = (intervals, gaps)
