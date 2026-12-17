"""Reusable quick controls for Linux desktops with an embedded XEmbed icon."""
import gi
gi.require_version("Gtk", "3.0")
gi.require_version("Gdk", "3.0")
from gi.repository import Gdk, GdkPixbuf, Gtk, Pango

import preferences
from model import state_text
from widgets import box, button, equal_pair, label, pack, svg_pixbuf


def _position(area, work, vertical, width, height):
    """Keep the menu on the icon's monitor, including negative screen coordinates."""
    right = area.x + area.width // 2 >= work.x + work.width // 2
    bottom = area.y + area.height // 2 >= work.y + work.height // 2
    x = area.x + area.width - width if right else area.x
    y = area.y + area.height - height if bottom else area.y
    if vertical:
        x = area.x - width - 6 if right else area.x + area.width + 6
    else:
        y = area.y - height - 6 if bottom else area.y + area.height + 6
    return (max(work.x, min(x, work.x + work.width - width)),
            max(work.y, min(y, work.y + work.height - height)))


class QuickMenu(Gtk.Window):
    def __init__(self, owner):
        super().__init__(title="Quest Air Bridge")
        self.owner = owner
        self.set_name("bridge")
        self.set_decorated(False)
        self.set_resizable(False)
        self.set_default_size(328, 392)
        self.set_skip_taskbar_hint(True)
        self.set_skip_pager_hint(True)
        self.set_keep_above(True)
        self.set_icon(owner.icon)
        screen = self.get_screen()
        visual = screen.get_rgba_visual()
        if visual and screen.is_composited():
            self.set_visual(visual)
            self.get_style_context().add_class("quick-window")
        self.connect("focus-out-event", self._dismiss)
        self.connect("delete-event", self._dismiss)
        self.connect("key-press-event", self._key)

        self.mode = "off"
        self.last_mode = preferences.last_autostart_mode()
        self.error = ""
        self.panel = box(True, 0, "quick")
        self.add(self.panel)
        head = pack(self.panel, box(space=11, style="quick-head"))
        head.set_size_request(-1, 62)
        head.set_margin_bottom(7)
        pixbuf = owner.icon.scale_simple(36, 36, GdkPixbuf.InterpType.BILINEAR)
        pack(head, Gtk.Image.new_from_pixbuf(pixbuf))
        titles = pack(head, box(True, 3), True)
        titles.set_valign(Gtk.Align.CENTER)
        pack(titles, label("Quest Air Bridge", "quick-title"))
        line = pack(titles, box(space=7))
        self.led = pack(line, label("●", "led-small"))
        self.status = pack(line, label("", "small"), True)
        self.status.set_ellipsize(Pango.EllipsizeMode.END)
        self.status.set_max_width_chars(28)

        self.start = self._action("M5 3L13 8L5 13Z", owner.activate_radio)
        self.stop = self._action("M2.5 2.5H13.5V13.5H2.5Z", lambda: owner.submit("stop"))
        self.restore_button = self._action("M2 5H11V14H2ZM5 5V2H14V11H11", self._restore)
        self._divider()
        self.performance, self.boost, self.boost_id = self._switch(self._boost)
        self.startup_text, self.startup, self.startup_id = self._switch(self._startup)
        modes = pack(self.panel, equal_pair(2))
        modes.get_style_context().add_class("languages")
        modes.set_margin_start(11)
        modes.set_margin_end(11)
        modes.set_margin_top(3)
        self.normal = pack(modes, button("Normal", lambda: self._change("normal"), "pill"), True)
        self.mini = pack(modes, button("", lambda: self._change("minimized"), "pill"), True)
        self._divider()
        self.exit_button = self._action("M8 1V7M4.6 3.3A6 6 0 1 0 11.4 3.3", self._exit, True)

    def _action(self, path, callback, danger=False):
        control = pack(self.panel, Gtk.Button())
        control.get_style_context().add_class("quick-action")
        if danger:
            control.get_style_context().add_class("quick-exit")
        control.set_focus_on_click(False)
        control.connect("clicked", lambda *_: callback())
        row = box(space=14)
        control.add(row)
        colour = "#ff858a" if danger else "#edf5ff"
        svg = (f'<svg xmlns="http://www.w3.org/2000/svg" width="17" height="17" viewBox="0 0 16 16">'
               f'<path fill="none" stroke="{colour}" stroke-width="1.25" d="{path}"/></svg>')
        pack(row, Gtk.Image.new_from_pixbuf(svg_pixbuf(svg)))
        control.caption = pack(row, label(), True)
        return control

    def _divider(self):
        line = pack(self.panel, box(style="line"))
        line.set_margin_start(12)
        line.set_margin_end(12)
        line.set_margin_top(9)
        line.set_margin_bottom(9)

    def _switch(self, callback):
        row = pack(self.panel, box(space=8))
        row.set_size_request(-1, 36)
        row.set_margin_start(12)
        row.set_margin_end(12)
        title = pack(row, label(), True)
        switch = pack(row, Gtk.Switch())
        title.set_mnemonic_widget(switch)
        switch.set_valign(Gtk.Align.CENTER)
        return title, switch, switch.connect("state-set", callback)

    @staticmethod
    def _sync(switch, handler, enabled, value, title, hint):
        # Refreshes must never submit a new action or write a desktop entry.
        switch.handler_block(handler)
        try:
            switch.set_active(value)
            switch.set_state(value)
        finally:
            switch.handler_unblock(handler)
        switch.set_sensitive(enabled)
        switch.set_tooltip_text(hint)
        switch.get_accessible().set_name(title)

    def _boost(self, _, active):
        self.error = ""
        if active != self.owner.state.performance:
            self.owner.submit("boost", (bool(active),))
        return True

    def _startup(self, _, active):
        self._change(self.last_mode if active else "off")
        return True

    def _change(self, value):
        self.error = ""
        try:
            preferences.set_autostart(value)
        except (OSError, ValueError):
            self.error = self.owner.tr("Autostart nicht geändert", "Startup settings unchanged")
        self._read_mode()
        self.update()

    def _read_mode(self):
        self.mode = preferences.autostart_mode()
        if self.mode in ("normal", "minimized"):
            self.last_mode = self.mode

    def update(self):
        owner = self.owner
        t, state, op = owner.tr, owner.state, owner.effective_operation
        heading, detail, _ = state_text(state, t, op)
        active = state.online and op not in ("stop", "close")
        if active:
            count = state.probe.clients
            if count is not None:
                heading += " · " + (t("1 Gerät", "1 device") if count == 1 else
                                     t(f"{count} Geräte", f"{count} devices"))
        self.status.set_text(self.error or owner.note or heading)
        self.status.set_tooltip_text(self.error or owner.note or detail)
        led = self.led.get_style_context()
        led.remove_class("danger" if active else "accent")
        led.add_class("accent" if active else "danger")
        for control, text in (
                (self.start, t("Air Bridge starten", "Start Air Bridge")),
                (self.stop, t("Air Bridge stoppen", "Stop Air Bridge")),
                (self.restore_button, t("Fenster wiederherstellen", "Restore window")),
                (self.exit_button, t("Stoppen und beenden", "Stop and exit"))):
            control.caption.set_text(text)
            control.get_accessible().set_name(text)
        self.start.set_sensitive(owner.start.get_sensitive())
        self.stop.set_sensitive(owner.stop.get_sensitive())

        perf = t("Leistungsmodus", "Performance mode")
        self.performance.set_text(perf)
        available = state.can_boost or state.performance
        self._sync(self.boost, self.boost_id, available and not op, state.performance, perf,
                   t("Kann den Stromverbrauch erhöhen.", "May increase power consumption.") if available else
                   t("Kein Leistungsprofil verfügbar.", "No performance profile available."))
        external = self.mode == "external"
        enabled = self.mode in ("normal", "minimized")
        title = t("Autostart extern verwaltet", "Startup managed externally") if external else t(
            "Mit Linux starten", "Start with Linux")
        self.startup_text.set_text(title)
        self._sync(self.startup, self.startup_id, not external, enabled, title,
                   title if external else t("Bei Anmeldung nur die App starten. Das WLAN bleibt aus.",
                                            "Start only the app at login. Wi-Fi stays off."))
        self.mini.set_label(t("Minimiert", "Minimized"))
        for mode, control in (("normal", self.normal), ("minimized", self.mini)):
            control.set_sensitive(enabled)
            css = control.get_style_context()
            if self.mode == mode:
                css.add_class("selected")
            else:
                css.remove_class("selected")

    def open(self, icon=None):
        if icon is not None and (not self.owner.minimized or not icon.is_embedded()):
            self.hide()
            return
        self.error = ""
        self._read_mode()
        self.last_mode = preferences.last_autostart_mode()
        self.update()
        geometry = icon.get_geometry() if icon is not None else None
        anchored = geometry and geometry[0]
        self.set_position(Gtk.WindowPosition.NONE if anchored else Gtk.WindowPosition.CENTER)
        self.show_all()
        self.set_focus(None)
        self.present_with_time(Gtk.get_current_event_time())
        if anchored:
            _, screen, area, orientation = geometry
            monitor = screen.get_display().get_monitor_at_point(area.x, area.y)
            if monitor:
                x, y = _position(area, monitor.get_workarea(),
                                 orientation == Gtk.Orientation.VERTICAL, *self.get_size())
                self.move(x, y)

    def _restore(self):
        self.hide()
        self.owner.restore()

    def _exit(self):
        self.hide()
        self.owner.close_request()

    def _dismiss(self, *_):
        self.hide()
        return True

    def _key(self, _, event):
        return self._dismiss() if event.keyval == Gdk.KEY_Escape else False
