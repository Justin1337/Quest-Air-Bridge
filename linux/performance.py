"""Temporary power-profiles-daemon hold, independent of the NetworkManager client.

Reference: https://upower.pages.freedesktop.org/power-profiles-daemon/gdbus-org.freedesktop.UPower.PowerProfiles.html
Call from one worker. The daemon releases a hold when its requesting client exits.
"""
from __future__ import annotations

import threading

_SERVICE = "org.freedesktop.UPower.PowerProfiles"
_PATH = "/org/freedesktop/UPower/PowerProfiles"
_PROPS = "org.freedesktop.DBus.Properties"
_APP = "quest-air-bridge"
_REASON = "Quest Air Bridge · PC VR"
_PROFILE = "performance"


class _Client:
    """One private bus sender and one daemon owner per request, including release."""
    def __init__(self):
        from gi.repository import Gio, GLib

        self._gio, self._variant = Gio, GLib.Variant
        self.released = threading.Event()
        self._watch = None
        cancel = Gio.Cancellable.new()
        timer = threading.Timer(3, cancel.cancel)
        timer.daemon = True
        timer.start()
        try:
            flags = Gio.DBusConnectionFlags.AUTHENTICATION_CLIENT | Gio.DBusConnectionFlags.MESSAGE_BUS_CONNECTION
            address = Gio.dbus_address_get_for_bus_sync(Gio.BusType.SYSTEM, cancel)
            self._link = Gio.DBusConnection.new_for_address_sync(address, flags, None, cancel)
        finally:
            timer.cancel()
        try:
            self._link.set_exit_on_close(False)
            # Never send an old cookie to a replacement daemon.
            self._owner = self._link.call_sync(
                "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetNameOwner",
                GLib.Variant("(s)", (_SERVICE,)), GLib.VariantType.new("(s)"),
                Gio.DBusCallFlags.NO_AUTO_START, 1800, None,
            ).unpack()[0]
        except Exception:
            self.close()
            raise

    def _call(self, interface, method, signature, args):
        return self._link.call_sync(
            self._owner, _PATH, interface, method, self._variant(signature, args), None,
            self._gio.DBusCallFlags.NO_AUTO_START, 1800, None,
        ).unpack()

    def properties(self):
        return self._call(_PROPS, "GetAll", "(s)", (_SERVICE,))[0]

    def hold(self):
        # ProfileReleased is unicast. This bus client requests only a single hold.
        self._watch = self._link.signal_subscribe(
            self._owner, _SERVICE, "ProfileReleased", _PATH, None, self._gio.DBusSignalFlags.NONE,
            lambda *_: self.released.set(),
        )
        return self._call(_SERVICE, "HoldProfile", "(sss)", (_PROFILE, _REASON, _APP))[0]

    def release(self, cookie):
        self._call(_SERVICE, "ReleaseProfile", "(u)", (cookie,))

    def close(self):
        try:
            if self._watch is not None:
                self._link.signal_unsubscribe(self._watch)
                self._watch = None
        finally:
            if not self._link.is_closed():
                self._link.close_sync(None)


def _supported(props):
    return (any(row.get("Profile") == _PROFILE for row in props["Profiles"])
            and isinstance(props["ActiveProfileHolds"], list)
            and props["ActiveProfile"] in ("balanced", "power-saver", _PROFILE)
            and not props.get("PerformanceInhibited")
            and not props.get("PerformanceDegraded"))


def _listed(props):
    # The public list contains no cookies. It is only a confirmation for our own request.
    return any(row.get("ApplicationId") == _APP and row.get("Reason") == _REASON
               and row.get("Profile") == _PROFILE for row in props["ActiveProfileHolds"])


def _close(client):
    try:
        if client is not None:
            client.close()
        return True
    except Exception:
        return False


class PerformanceMode:
    """A user click can acquire a hold. Polls never reapply one after a manual switch."""
    def __init__(self):
        self._client = None
        self._cookie = None

    def supported(self) -> bool:
        """Read-only capability check. A local policy may still deny a request."""
        probe = None
        try:
            if self._client is not None:
                return _supported(self._client.properties())
            probe = _Client()
            return _supported(probe.properties())
        except Exception:
            return False
        finally:
            _close(probe)

    def enable(self) -> bool:
        if self._client is not None:
            return self.active()
        client = None
        try:
            client = _Client()
            props = client.properties()
            if not _supported(props) or _listed(props):
                return False
            if any(row.get("Profile") == "power-saver" for row in props["ActiveProfileHolds"]):
                return False
            cookie = client.hold()
            if type(cookie) is not int or not 0 <= cookie <= 0xFFFFFFFF:
                return False
            self._client, self._cookie = client, cookie
            client = None
            return self.active()
        except Exception:
            return False
        finally:
            # A timeout may happen after acquisition. Closing the private sender
            # also releases a request whose reply never reached this process.
            _close(client)

    def active(self) -> bool:
        client = self._client
        if client is None:
            return False
        try:
            props = client.properties()
            if (_supported(props) and props["ActiveProfile"] == _PROFILE
                    and _listed(props) and not client.released.is_set()):
                return True
        except Exception:
            pass
        # A conflicting power-saver hold wins. Do not silently resume later.
        self.disable()
        return False

    def disable(self) -> bool:
        """True when already off or successfully released. Never write ActiveProfile."""
        client, cookie = self._client, self._cookie
        if client is None:
            return True
        self._client = self._cookie = None
        ok = True
        try:
            # A user change can arrive while GetAll is in flight.
            listed = not client.released.is_set() and _listed(client.properties())
            if listed and not client.released.is_set():
                client.release(cookie)
        except Exception:
            ok = False
        return _close(client) and ok
