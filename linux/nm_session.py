"""Single-owner, volatile DWA-F18 hotspot. Call from one serialized worker.

Poll is_active() while owns_session() is true, including during activation.
No nmcli, shell, files, password caching or calls that disconnect a device.
"""
from __future__ import annotations

import json
import os
import re
import threading
import time
import uuid
from dataclasses import dataclass

import probe

_NM = "org.freedesktop.NetworkManager"
_ROOT = "/org/freedesktop/NetworkManager"
_DEVICE = _NM + ".Device"
_ACTIVE = _NM + ".Connection.Active"
_PROPS = "org.freedesktop.DBus.Properties"
_WIFI = "802-11-wireless"
_CHANNELS = (36, 40, 44, 48)
_START_SECONDS = 35
_STOP_SECONDS = 9


class SessionError(Exception):
    """Only these short codes cross the UI boundary, never transport output."""
    def __init__(self, code: str):
        self.code = code
        super().__init__(code)


def _radio(interface: str) -> probe._Device:
    """Identify by USB and PHY, including hotplug changes and duplicate matches."""
    if not isinstance(interface, str) or not re.fullmatch(r"[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,14}", interface):
        raise SessionError("adapter")
    try:
        dev = probe._identify()
        if not isinstance(dev, probe._Device) or dev.name != interface:
            raise SessionError("adapter")
        if not probe._unblocked(dev.radio.name):
            raise SessionError("radio")
        return dev
    except (OSError, ValueError, RuntimeError):
        raise SessionError("adapter") from None


def _routes_free(interface):
    # Include policy tables and multipath routes. No external gateway is required.
    for family in ("-4", "-6"):
        try:
            routes = json.loads(probe._run("ip", "-j", family, "route", "show", "table", "all", "default"))
            if not isinstance(routes, list):
                raise ValueError
            for row in routes:
                if row.get("dst") not in ("default", "0.0.0.0/0", "::/0"):
                    raise ValueError
                hops = row.get("nexthops", [])
                if not isinstance(hops, list):
                    raise ValueError
                for hop in [row, *hops]:
                    if hop.get("dev") == interface or ("nhid" in hop and not hop.get("dev")):
                        raise SessionError("route")
        except (ValueError, TypeError, AttributeError):
            raise SessionError("route") from None


def _idle_link(dev):
    if not probe._idle(probe._NET / dev.name):
        raise SessionError("busy")


def _ensure_free(dev, channel):
    mode, _ = probe._mode(dev)
    if mode:
        raise SessionError("radio" if mode in (14, 21) else "busy")
    _idle_link(dev)
    _routes_free(dev.name)
    phy = dev.radio.name
    if probe._region(probe._run("iw", "reg", "get") or "", phy) == "unknown":
        raise SessionError("radio")
    info = probe._run("iw", "phy", phy, "info")
    if not info:
        raise SessionError("radio")
    code, allowed, _ = probe._radio(info, phy)
    if code or channel not in allowed:
        raise SessionError("channel")


def _settings(v, interface, ssid, password, channel, uid):
    """Keep the supplied key in the volatile profile. NOT_SAVED asks an agent again."""
    return {
        "connection": {
            "id": v("s", "Quest Air Bridge"), "uuid": v("s", uid),
            "type": v("s", _WIFI), "interface-name": v("s", interface),
            "autoconnect": v("b", False),
        },
        _WIFI: {
            "ssid": v("ay", list(ssid.encode("utf-8"))),
            "mode": v("s", "ap"), "band": v("s", "a"), "channel": v("u", channel),
        },
        _WIFI + "-security": {
            "key-mgmt": v("s", "wpa-psk"), "proto": v("as", ["rsn"]),
            "pairwise": v("as", ["ccmp"]), "group": v("as", ["ccmp"]),
            "psk": v("s", password), "psk-flags": v("u", 0),
        },
        "ipv4": {"method": v("s", "shared"), "never-default": v("b", True), "may-fail": v("b", False)},
        "ipv6": {"method": v("s", "disabled"), "never-default": v("b", True)},
    }


class _Bus:
    """A dedicated system-bus sender. Closing it releases only this activation."""
    def __init__(self):
        # GDBus message debugging can dump arguments before an exception is handled.
        if os.environ.get("G_DBUS_DEBUG"):
            raise SessionError("unavailable")
        from gi.repository import Gio, GLib
        self.gio, self.variant = Gio, GLib.Variant
        flags = Gio.DBusConnectionFlags.AUTHENTICATION_CLIENT | Gio.DBusConnectionFlags.MESSAGE_BUS_CONNECTION
        cancel = Gio.Cancellable.new()
        timer = threading.Timer(5, cancel.cancel)
        timer.daemon = True
        timer.start()
        try:
            address = Gio.dbus_address_get_for_bus_sync(Gio.BusType.SYSTEM, cancel)
            self.link = Gio.DBusConnection.new_for_address_sync(address, flags, None, cancel)
        finally:
            timer.cancel()
        self.link.set_exit_on_close(False)
        try:
            # Pin the unique NM owner so object paths cannot be reused after a daemon restart.
            self.owner = self.link.call_sync(
                "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus",
                "GetNameOwner", GLib.Variant("(s)", (_NM,)), GLib.VariantType.new("(s)"),
                Gio.DBusCallFlags.NO_AUTO_START, 3000, None,
            ).unpack()[0]
        except Exception:
            self.close()
            raise SessionError("unavailable") from None

    def close(self):
        if not self.link.is_closed():
            self.link.close_sync(None)

    def call(self, path, iface, method, params=None):
        wait_ms = {"AddAndActivateConnection2": 12000, "DeactivateConnection": 8000}.get(method, 3000)
        try:
            return self.link.call_sync(
                self.owner, path, iface, method, params, None, self.gio.DBusCallFlags.NO_AUTO_START,
                wait_ms, None,
            ).unpack()
        except Exception as error:
            remote = self.gio.DBusError.get_remote_error(error) or ""
            if remote.endswith((".PermissionDenied", ".AccessDenied", ".NotAuthorized")):
                raise SessionError("permission") from None
            if (remote.endswith((".NoReply", ".Timeout")) or
                    error.matches(self.gio.io_error_quark(), self.gio.IOErrorEnum.TIMED_OUT)):
                raise SessionError("timeout") from None
            if remote.endswith((".UnknownObject", ".UnknownConnection", ".ConnectionNotActive")):
                raise SessionError("lost") from None
            if remote.endswith(".UnknownDevice"):
                raise SessionError("adapter") from None
            if remote.endswith((".UnknownMethod", ".NameHasNoOwner", ".ServiceUnknown")):
                raise SessionError("unavailable") from None
            raise SessionError("activation") from None

    def props(self, path, interface):
        return self.call(path, _PROPS, "GetAll", self.variant("(s)", (interface,)))[0]

    def prop(self, path, interface, name):
        return self.call(path, _PROPS, "Get", self.variant("(ss)", (interface, name)))[0]

    def device(self, interface):
        return self.call(_ROOT, _NM, "GetDeviceByIpIface", self.variant("(s)", (interface,)))[0]

    def activate(self, device, interface, ssid, password, channel, uid):
        v = self.variant
        values = _settings(v, interface, ssid, password, channel, uid)
        options = {"persist": v("s", "volatile"), "bind-activation": v("s", "dbus-client")}
        return self.call(_ROOT, _NM, "AddAndActivateConnection2",
                         v("(a{sa{sv}}ooa{sv})", (values, device, "/", options)))[:2]

    def deactivate(self, active):
        self.call(_ROOT, _NM, "DeactivateConnection", self.variant("(o)", (active,)))


@dataclass
class _Lease:
    bus: _Bus
    radio: probe._Device
    channel: int
    uid: str
    device: str
    profile: str
    active: str
    deadline: float
    verified: bool = False
    stopping: bool = False

    def belongs(self, info):
        return (info.get("Uuid") == self.uid and info.get("Connection") == self.profile
                and info.get("Type") == _WIFI and info.get("Devices") == [self.device])

    def active_info(self):
        try:
            return self.bus.props(self.active, _ACTIVE)
        except SessionError as exc:
            # NM can report UnknownMethod after removing a volatile object.
            # Verify disappearance on the same daemon before accepting it.
            if exc.code == "unavailable" and self.active not in self.bus.prop(_ROOT, _NM, "ActiveConnections"):
                raise SessionError("lost") from None
            raise

    def wait_for_removal(self, deadline):
        # A USB adapter can take several seconds to leave AP mode. The reply
        # to DeactivateConnection alone does not confirm that NM has finished.
        delay = .1
        while True:
            try:
                paths = self.bus.prop(_ROOT, _NM, "ActiveConnections")
                if isinstance(paths, list) and self.active not in paths:
                    return
            except SessionError as exc:
                if exc.code != "timeout":
                    raise
            remaining = deadline - time.monotonic()
            if remaining <= 0:
                raise SessionError("stop")
            time.sleep(min(delay, remaining))
            delay = min(.5, delay * 1.5)


def _check_device(bus, device, interface):
    props = bus.props(device, _DEVICE)
    if props.get("Interface") != interface or props.get("DeviceType") != 2:
        raise SessionError("adapter")
    if (props.get("Managed") is not True or props.get("State") != 30 or
            props.get("ActiveConnection") != "/" or props.get("IpInterface") not in ("", interface)):
        raise SessionError("busy")


def _confirm_radio(lease):
    # Confirm the channel with iw on the first active transition only. Later polls
    # read NM and sysfs without creating subprocesses. The UI samples radio details.
    if lease.bus.prop(lease.device, _DEVICE + ".Wireless", "Mode") != 3:
        raise SessionError("activation")
    if not lease.verified:
        mode, channel = probe._mode(lease.radio)
        if mode != 20 or not channel:
            raise SessionError("activation")
        if channel != lease.channel:
            raise SessionError("channel")
    elif probe._read(probe._NET / lease.radio.name / "carrier") != "1":
        raise SessionError("lost")


def _release(bus):
    try:
        bus.close()
    except Exception:
        raise SessionError("stop") from None


class BridgeSession:
    def __init__(self):
        self._lease: _Lease | None = None

    def owns_session(self) -> bool:
        """Local ownership includes an accepted request still being activated."""
        return self._lease is not None

    def start(self, interface: str, ssid: str, password: str, channel: int) -> None:
        if self.owns_session():
            raise SessionError("busy")
        if type(channel) is not int or channel not in _CHANNELS:
            raise SessionError("channel")
        if (not isinstance(ssid, str) or not ssid.strip() or not ssid.isprintable()
                or len(ssid.encode("utf-8")) > 32 or not isinstance(password, str)
                or not re.fullmatch(r"[ -~]{8,63}", password)):
            raise SessionError("credentials")
        radio = _radio(interface)
        bus = None
        try:
            bus = _Bus()
            device = bus.device(interface)
            _check_device(bus, device, interface)
            _ensure_free(radio, channel)
            uid = str(uuid.uuid4())
            # NM can queue multiple activations before ActiveConnection changes.
            for path in bus.prop(_ROOT, _NM, "ActiveConnections"):
                if device in bus.prop(path, _ACTIVE, "Devices"):
                    raise SessionError("busy")
            # Recheck after the external probes. Never disconnect or repurpose a busy radio.
            if _radio(interface) != radio or bus.device(interface) != device:
                raise SessionError("adapter")
            _idle_link(radio)
            _check_device(bus, device, interface)
            profile, active = bus.activate(device, interface, ssid, password, channel, uid)
            if not (re.fullmatch(_ROOT + r"/Settings/[0-9]+", profile)
                    and re.fullmatch(_ROOT + r"/ActiveConnection/[0-9]+", active)):
                raise SessionError("activation")
            self._lease = _Lease(bus, radio, channel, uid, device, profile, active,
                                 time.monotonic() + _START_SECONDS)
        except SessionError:
            raise
        except Exception:
            raise SessionError("unavailable" if bus is None else "activation") from None
        finally:
            # Even an uncertain AddAndActivate reply is bound to this private sender.
            if bus is not None and self._lease is None:
                _release(bus)

    def is_active(self) -> bool:
        """Confirm the NM activation, its exact radio, channel and carrier."""
        lease = self._lease
        if lease is None:
            return False
        if lease.stopping:
            self.stop()
            return False
        try:
            info = lease.active_info()
            if not lease.belongs(info):
                raise SessionError("lost")
            if info.get("State") == 1 and not lease.verified:
                if time.monotonic() >= lease.deadline:
                    raise SessionError("timeout")
                return False
            if info.get("State") != 2:
                raise SessionError("lost" if lease.verified else "activation")
            if info.get("Default") is not False or info.get("Default6") is not False:
                raise SessionError("route")
            if not info.get("Ip4Config") or info["Ip4Config"] == "/":
                raise SessionError("activation")
            device = lease.bus.props(lease.device, _DEVICE)
            if (device.get("State") != 100 or device.get("ActiveConnection") != lease.active
                    or device.get("Interface") != lease.radio.name or device.get("DeviceType") != 2):
                raise SessionError("lost")
            if _radio(lease.radio.name) != lease.radio:
                raise SessionError("adapter")
            _confirm_radio(lease)
            lease.verified = True
            return True
        except SessionError as exc:
            code = exc.code
        except Exception:
            code = "activation"
        self.stop()
        raise SessionError(code)

    def stop(self) -> None:
        """Only target the original active path while UUID, profile and device match."""
        lease = self._lease
        if lease is None:
            return
        lease.stopping = True
        try:
            info = lease.active_info()
            if lease.belongs(info) and info.get("State") in (1, 2, 3):
                deadline = time.monotonic() + _STOP_SECONDS
                if info["State"] != 3:
                    try:
                        lease.bus.deactivate(lease.active)
                    except SessionError as exc:
                        if exc.code not in ("timeout", "lost"):
                            raise
                lease.wait_for_removal(deadline)
        except SessionError as exc:
            if exc.code != "lost":
                raise SessionError("stop") from None
        except Exception:
            raise SessionError("stop") from None
        finally:
            # Keep the private handle for retry if even closing the sender failed.
            _release(lease.bus)
            self._lease = None
