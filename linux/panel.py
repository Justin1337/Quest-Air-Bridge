"""Desktop status item. Only show windows through D-Bus, never control the radio."""
from gi.repository import Gio, GLib


_WATCH = "org.kde.StatusNotifierWatcher"
_ITEM = "org.kde.StatusNotifierItem"
_MENU = "com.canonical.dbusmenu"
_OBJECT = "/StatusNotifierItem"
_ACTIONS = "/Menu"
_V = GLib.Variant


def _interface(name, methods, properties):
    """Keep introspection and wire types together."""
    data = [f'<node><interface name="{name}">']
    for method, (inputs, outputs) in methods.items():
        data.append(f'<method name="{method}">')
        for direction, args in (("in", inputs), ("out", outputs)):
            data.extend(f'<arg direction="{direction}" type="{kind}"/>' for kind in args)
        data.append('</method>')
    for key, value in properties.items():
        data.append(f'<property name="{key}" access="read" type="{value.get_type_string()}"/>')
    return Gio.DBusNodeInfo.new_for_xml("".join(data) + '</interface></node>')


def _pixmap(icon):
    """The panel expects network-order ARGB. GdkPixbuf supplies RGBA."""
    width, height = icon.get_width(), icon.get_height()
    stride, count = icon.get_rowstride(), icon.get_n_channels()
    pixels = icon.get_pixels()
    argb = bytearray()
    for row in range(height):
        for col in range(width):
            pos = row * stride + col * count
            argb.append(pixels[pos+3] if count == 4 else 255)
            argb.extend(pixels[pos:pos+3])
    return _V("a(iiay)", [(width, height, bytes(argb))])


class Panel:
    """Use a private session-bus connection so closing it unregisters the item."""
    def __init__(self, owner):
        self.owner = owner
        self.link = None
        self.watch = 0
        self.signals = []
        self.revision = 0
        self.host = ""
        self.registered = False
        self.attached = False
        self.disposed = False
        self.exports = []
        self.interfaces = []
        self.pending = Gio.Cancellable.new()
        self.labels = {
            1: owner.tr("Kurzmenü öffnen", "Open quick menu"),
            2: owner.tr("Fenster wiederherstellen", "Restore window"),
        }

    def start(self):
        try:
            address = Gio.dbus_address_get_for_bus_sync(Gio.BusType.SESSION, None)
            flags = Gio.DBusConnectionFlags.AUTHENTICATION_CLIENT | Gio.DBusConnectionFlags.MESSAGE_BUS_CONNECTION
            Gio.DBusConnection.new_for_address(address, flags, None, self.pending, self._connected)
        except GLib.Error:
            self.stop()

    def _connected(self, _, result):
        try:
            link = Gio.DBusConnection.new_for_address_finish(result)
            link.set_exit_on_close(False)
            if self.disposed:
                link.close(None, None)
                return
            self.link = link
            link.connect("closed", self._closed)
            self._export(_OBJECT, _ITEM, {
                "Activate": ("ii", ""), "SecondaryActivate": ("ii", ""),
                "ContextMenu": ("ii", ""), "Scroll": ("is", ""),
            }, {
                "Id": _V("s", "quest-air-bridge"), "Title": _V("s", "Quest Air Bridge"),
                "Status": _V("s", "Active"), "Category": _V("s", "ApplicationStatus"),
                "IconName": _V("s", ""), "IconPixmap": _pixmap(self.owner.icon),
                "WindowId": _V("i", 0), "Menu": _V("o", _ACTIONS), "ItemIsMenu": _V("b", False),
            })
            self._export(_ACTIONS, _MENU, {
                "GetLayout": (["i", "i", "as"], ["u", "(ia{sv}av)"]),
                "GetGroupProperties": (["ai", "as"], ["a(ia{sv})"]),
                "GetProperty": ("is", "v"), "Event": ("isvu", ""),
                "EventGroup": (["a(isvu)"], ["ai"]), "AboutToShow": ("i", "b"),
                "AboutToShowGroup": (["ai"], ["ai", "ai"]),
            }, {
                "Version": _V("u", 3), "TextDirection": _V("s", "ltr"),
                "Status": _V("s", "normal"), "IconThemePath": _V("as", []),
            })
            self.watch = Gio.bus_watch_name_on_connection(link, _WATCH, Gio.BusNameWatcherFlags.NONE,
                                                         self._appeared, self._vanished)
        except (GLib.Error, TypeError, ValueError):
            self.stop()

    def _export(self, path, name, methods, properties):
        info = _interface(name, methods, properties)
        self.interfaces.append(info)
        self.exports.append(self.link.register_object(
            path, info.interfaces[0], self._call, lambda *args: properties.get(args[-1]), None))

    def _appeared(self, link, name, host):
        if self.disposed:
            return
        self.host = host
        for signal in ("StatusNotifierHostRegistered", "StatusNotifierHostUnregistered"):
            self.signals.append(link.signal_subscribe(
                host, name, signal, "/StatusNotifierWatcher", None,
                Gio.DBusSignalFlags.NONE, self._check_host))
        link.call(host, "/StatusNotifierWatcher", name, "RegisterStatusNotifierItem",
                  _V("(s)", (link.get_unique_name(),)), None, Gio.DBusCallFlags.NONE, 4000,
                  self.pending, self._registered, host)

    def _registered(self, link, result, host):
        try:
            link.call_finish(result)
        except GLib.Error:
            return
        if self.disposed or host != self.host:
            return
        self.registered = True
        self._check_host()

    def _check_host(self, *_):
        # A running watcher alone doesn't mean a panel can show our icon.
        if self.disposed or not self.registered:
            return
        self.revision += 1
        self.link.call(self.host, "/StatusNotifierWatcher", "org.freedesktop.DBus.Properties",
                       "Get", _V("(ss)", (_WATCH, "IsStatusNotifierHostRegistered")),
                       None, Gio.DBusCallFlags.NONE, 3000, self.pending, self._checked, self.revision)

    def _checked(self, link, result, revision):
        try:
            ready = link.call_finish(result).unpack()[0] is True
        except GLib.Error:
            ready = False
        if not self.disposed and self.host and revision == self.revision and ready != self.attached:
            self.attached = ready
            self.owner.panel_changed(self)

    def _unsubscribe(self):
        self.revision += 1
        for record in self.signals:
            self.link.signal_unsubscribe(record)
        self.signals.clear()

    def _vanished(self, *_):
        self.host = ""
        self.registered = False
        self._unsubscribe()
        if self.attached and not self.disposed:
            self.attached = False
            self.owner.panel_changed(self)

    def _closed(self, *_):
        self._vanished()
        self.stop()

    def stop(self):
        if self.disposed:
            return
        self.disposed = True
        self.pending.cancel()
        if self.watch:
            Gio.bus_unwatch_name(self.watch)
        if self.link:
            self._unsubscribe()
            for record in self.exports:
                self.link.unregister_object(record)
            if not self.link.is_closed():
                # Restore can be requested by the panel itself. Deliver the
                # menu reply before disconnecting, without blocking GTK.
                self.link.flush(None, self._flushed)
            self.link = None
        self.owner = None

    @staticmethod
    def _flushed(link, result):
        try:
            link.flush_finish(result)
        except GLib.Error:
            pass
        if not link.is_closed():
            link.close(None, None)

    def _properties(self, item, keys=()):
        if item == 0:
            return {"children-display": _V("s", "submenu")}
        props = {"label": _V("s", self.labels[item]), "enabled": _V("b", True), "visible": _V("b", True)}
        return {k:v for k,v in props.items() if not keys or k in keys}

    def _action(self, item):
        if not self.disposed and self.attached and self.owner.minimized and not self.owner.closing:
            if item == 1:
                self.owner.tray_actions(None)
            elif item == 2:
                self.owner.restore()
        return False

    def _call(self, link, sender, path, interface, method, params, invocation):
        try:
            reply = self._reply(interface, method, params.unpack())
            invocation.return_value(reply or _V("()", ()))
        except (KeyError, ValueError, TypeError, IndexError):
            invocation.return_dbus_error("org.freedesktop.DBus.Error.InvalidArgs", "Invalid menu request")

    def _reply(self, interface, method, args):
        if interface == _ITEM:
            if method in ("Activate", "SecondaryActivate", "ContextMenu"):
                GLib.idle_add(self._action, 2 if method == "SecondaryActivate" else 1)
            return
        if method == "GetLayout":
            root, depth, keys = args
            items = self.labels if root == 0 and depth != 0 else ()
            rows = [_V("(ia{sv}av)", (i, self._properties(i, keys), [])) for i in items]
            return _V("(u(ia{sv}av))", (1, (root, self._properties(root, keys), rows)))
        if method == "GetGroupProperties":
            ids, keys = args
            rows = [(i,self._properties(i,keys)) for i in (0,1,2) if not ids or i in ids]
            return _V("(a(ia{sv}))", (rows,))
        if method == "GetProperty":
            return _V("(v)", (self._properties(args[0])[args[1]],))
        if method == "AboutToShow":
            return _V("(b)", (False,))
        if method == "AboutToShowGroup":
            return _V("(aiai)", ([], []))
        if method in ("Event", "EventGroup"):
            for item, event, _, _ in ([args] if method == "Event" else args[0]):
                if event == "clicked" and item in self.labels:
                    GLib.idle_add(self._action, item)
                    break
            if method == "EventGroup":
                return _V("(ai)", ([],))
