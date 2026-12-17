"""Offline tests. No system bus, Wi-Fi, shell, files or elevated privileges."""
from dataclasses import replace
import errno
from pathlib import Path
import unittest
from unittest.mock import patch

import nm_session as nm
import probe


DEVICE = nm._ROOT + "/Devices/7"
PROFILE = nm._ROOT + "/Settings/8"
ACTIVE = nm._ROOT + "/ActiveConnection/9"
ARGS = ("wltest", "Quest-Test", "OnlyForTests", 36)
PHY = """Wiphy phy4
  Supported interface modes:
    * managed
    * AP
  Frequencies:
    * 5180 MHz [36] (23.0 dBm)
    * 5200 MHz [40] (23.0 dBm) (no IR)
    * 5220 MHz [44] (disabled)
    * 5240 MHz [48] (23.0 dBm)
"""
DEV = probe._Device(Path("usb-test"), 7, Path("phy4"), ARGS[0], 15, 480, True)


class FakeBus(nm._Bus):
    """Use real request construction with unwrapped values and an in-memory responder."""
    def __init__(self):
        self.variant = lambda signature, value: value
        self.closed = False
        self.activated = []
        self.deactivated = []
        self.state = {
            "Interface": ARGS[0], "IpInterface": "", "DeviceType": 2, "State": 30,
            "Managed": True, "ActiveConnection": "/",
        }
        self.info = {
            "Connection": PROFILE, "Devices": [DEVICE], "Type": "802-11-wireless",
            "State": 1, "Default": False, "Default6": False, "Ip4Config": "/",
        }
        self.mode = 3
        self.activate_error = None
        self.device_checks = 0
        self.takeover = False
        self.deactivate_error = None
        self.pending_devices = []
        self.close_error = False

    def complete(self):
        self.info.update(State=2, Ip4Config=nm._ROOT + "/IP4Config/1")
        self.state.update(State=100, ActiveConnection=ACTIVE)

    def call(self, path, iface, method, params=None):
        assert not self.closed
        if method == "GetDeviceByIpIface" and params == (ARGS[0],):
            return (DEVICE,)
        if method == "GetAll" and path == DEVICE:
            self.device_checks += 1
            if self.takeover and self.device_checks > 1:
                self.state.update(State=40)
            return (self.state,)
        if method == "GetAll" and path == ACTIVE:
            return (self.info,)
        if method == "Get" and path == DEVICE and params[1] == "Mode":
            return (self.mode,)
        if method == "Get" and path == nm._ROOT and params[1] == "ActiveConnections":
            return (["/queued"] if self.pending_devices else [],)
        if method == "Get" and path == "/queued" and params[1] == "Devices":
            return (self.pending_devices,)
        if method == "AddAndActivateConnection2":
            self.activated.append(params)
            if self.activate_error:
                raise self.activate_error
            self.info["Uuid"] = params[0]["connection"]["uuid"]
            return PROFILE, ACTIVE, {}
        if method == "DeactivateConnection":
            self.deactivated.append(params[0])
            if self.deactivate_error:
                raise self.deactivate_error
            return ()
        raise AssertionError("Unexpected call")

    def close(self):
        if self.close_error:
            raise OSError()
        self.closed = True


class NetFiles:
    """Only implement the two sysfs entries used by probe._idle and _mode."""
    def __init__(self, data, name="net"):
        self.data, self.name = data, name

    def __truediv__(self, name):
        return NetFiles(self.data, name)

    def read_text(self, encoding):
        value = self.data[self.name]
        if isinstance(value, OSError):
            raise value
        return value


class SessionTests(unittest.TestCase):
    def setUp(self):
        self.bus = FakeBus()
        self.session = nm.BridgeSession()
        self.interface_mode = "managed"
        self.frequency = "36 (5180 MHz)"
        self.routes = {"-4": "[]", "-6": "[]"}
        self.phy = PHY
        self.region = "global\ncountry DE: DFS-ETSI\n"
        self.sysfs = {"carrier": "0", "operstate": "down"}
        self.new_bus = self.mock(nm, "_Bus", return_value=self.bus)
        self.identify = self.mock(probe, "_identify", return_value=DEV)
        self.rfkill = self.mock(probe, "_unblocked", return_value=True)
        self.tool = self.mock(probe, "_run", side_effect=self.read_tool)
        self.mock(probe, "_read", side_effect=lambda path: self.sysfs[path.name])
        net = patch.object(probe, "_NET", NetFiles(self.sysfs))
        self.addCleanup(net.stop)
        net.start()

    def mock(self, module, name, **options):
        stub = patch.object(module, name, **options)
        self.addCleanup(stub.stop)
        return stub.start()

    def read_tool(self, *args):
        if args[:2] == ("ip", "-j"):
            self.assertEqual(args[3:], ("route", "show", "table", "all", "default"))
            return self.routes[args[2]]
        if args == ("iw", "phy", "phy4", "info"):
            return self.phy
        if args == ("iw", "reg", "get"):
            return self.region
        if args == ("iw", "dev", "wltest", "info"):
            return (f"Interface wltest\n ifindex 15\n wiphy 4\n type {self.interface_mode}\n"
                    f" channel {self.frequency}, width: 20 MHz\n")
        raise AssertionError("Unexpected external command")

    def error(self, code, function, *args):
        with self.assertRaises(nm.SessionError) as raised:
            function(*args)
        self.assertEqual(raised.exception.code, code)
        self.assertEqual(str(raised.exception), code)
        self.assertNotIn(ARGS[2], repr(raised.exception))

    def fail_start(self, code, args=ARGS):
        self.error(code, self.session.start, *args)
        self.assertFalse(self.session.owns_session())
        self.assertEqual(self.bus.activated, [])
        self.assertEqual(self.bus.deactivated, [])

    def activate(self):
        self.session.start(*ARGS)
        self.bus.complete()
        self.interface_mode = "AP"
        self.sysfs["carrier"] = "1"

    def test_idle(self):
        self.assertFalse(self.session.owns_session())
        self.assertFalse(self.session.is_active())
        self.session.stop()
        self.new_bus.assert_not_called()

    def test_removed_volatile_profile_is_not_a_failed_stop(self):
        self.activate()
        self.mock(self.bus, "props", side_effect=nm.SessionError("unavailable"))
        self.error("lost", self.session.is_active)
        self.assertFalse(self.session.owns_session())
        self.assertFalse(self.bus.deactivated)

    def test_missing_properties_for_listed_path_do_not_imply_stop(self):
        self.activate()
        self.mock(self.bus, "props", side_effect=nm.SessionError("unavailable"))
        self.mock(self.bus, "prop", return_value=[ACTIVE])
        self.error("stop", self.session.stop)
        self.assertFalse(self.bus.deactivated)

    def test_async_lifecycle_and_low_overhead(self):
        self.session.start(*ARGS)
        self.assertTrue(self.session.owns_session())
        self.assertFalse(self.session.is_active())
        self.error("busy", self.session.start, *ARGS)
        self.bus.complete()
        self.interface_mode = "AP"
        self.sysfs["carrier"] = "1"
        self.assertTrue(self.session.is_active())
        self.tool.reset_mock()
        for _ in range(10):
            self.assertTrue(self.session.is_active())
        self.tool.assert_not_called()
        self.session.stop()
        self.session.stop()
        self.assertFalse(self.session.owns_session())
        self.assertTrue(self.bus.closed)
        self.assertEqual(self.bus.deactivated, [ACTIVE])

    def test_settings(self):
        self.session.start(*ARGS)
        settings, dev, ap, options = self.bus.activated[0]
        self.assertEqual((dev, ap), (DEVICE, "/"))
        self.assertEqual(options, {"persist": "volatile", "bind-activation": "dbus-client"})
        self.assertFalse(settings["connection"]["autoconnect"])
        self.assertEqual(settings["connection"]["interface-name"], ARGS[0])
        self.assertEqual(settings[nm._WIFI], dict(ssid=list(ARGS[1].encode()), mode="ap", band="a", channel=36))
        self.assertEqual(settings[nm._WIFI + "-security"], {
            "key-mgmt": "wpa-psk", "pairwise": ["ccmp"], "group": ["ccmp"],
            "proto": ["rsn"], "psk": ARGS[2], "psk-flags": 0,
        })
        self.assertTrue(all(settings[family]["never-default"] for family in ("ipv4", "ipv6")))
        self.assertEqual(settings["ipv4"]["method"], "shared")
        self.assertNotIn(ARGS[2], repr(self.tool.call_args_list))
        self.assertNotIn(ARGS[2], repr(self.session._lease))

    def test_missing_or_ambiguous(self):
        for code in (10, 11, 12, 21):
            self.identify.return_value = probe.Snapshot(code)
            self.fail_start("adapter")
        self.new_bus.assert_not_called()

    def test_different_name(self):
        self.fail_start("adapter", ("other0", *ARGS[1:]))
        self.fail_start("adapter", ("../../anything", *ARGS[1:]))

    def test_blocked(self):
        self.rfkill.return_value = False
        self.fail_start("radio")

    def test_hot_unplug_during_precheck(self):
        self.identify.side_effect = [DEV, replace(DEV, devnum=9)]
        self.fail_start("adapter")
        self.assertTrue(self.bus.closed)

    def test_busy_before_activation(self):
        self.bus.takeover = True
        self.fail_start("busy")

    def test_foreign_connection(self):
        self.bus.state["ActiveConnection"] = "/foreign"
        self.fail_start("busy")

    def test_unmanaged(self):
        self.bus.state["Managed"] = False
        self.fail_start("busy")

    def test_foreign_ap(self):
        self.interface_mode = "AP"
        self.fail_start("busy")

    def test_wrong_bus_target(self):
        self.bus.state["Interface"] = "other0"
        self.fail_start("adapter")

    def test_ipv4_default(self):
        self.routes["-4"] = '[{"dst":"default","dev":"wltest","table":17}]'
        self.fail_start("route")

    def test_ipv6_multipath(self):
        self.routes["-6"] = '[{"dst":"::/0","nexthops":[{"dev":"other"},{"dev":"wltest"}]}]'
        self.fail_start("route")

    def test_incomplete_routes(self):
        self.routes["-6"] = None
        self.fail_start("route")

    def test_occupied_link(self):
        self.sysfs["operstate"] = "up"
        self.fail_start("busy")

    def test_carrier_vetoes_stale_down_state(self):
        self.sysfs["carrier"] = "1"
        self.fail_start("busy")

    def test_down_link_with_expected_ioctl_error(self):
        self.sysfs["carrier"] = OSError(errno.EINVAL, "link down")
        self.session.start(*ARGS)
        self.assertTrue(self.session.owns_session())

    def test_missing_carrier_vetoes_start(self):
        self.sysfs["carrier"] = OSError(errno.ENOENT, "removed")
        self.fail_start("busy")

    def test_unknown_regulatory_status(self):
        self.region = None
        self.fail_start("radio")

    def test_carrier_changes_during_precheck(self):
        def find_radio():
            if self.identify.call_count == 2:
                self.sysfs["carrier"] = "1"
            return DEV
        self.identify.side_effect = find_radio
        self.fail_start("busy")

    def test_pending_foreign_activation(self):
        self.bus.pending_devices = [DEVICE]
        self.fail_start("busy")

    def test_other_interface_can_remain_connected(self):
        self.bus.pending_devices = ["/other"]
        self.session.start(*ARGS)
        self.assertTrue(self.session.owns_session())

    def test_channel_rules(self):
        for channel in (1, 52, 149, 36.0, False):
            self.fail_start("channel", (*ARGS[:3], channel))
        self.fail_start("channel", (*ARGS[:3], 40))

    def test_disagreeing_capabilities(self):
        self.phy += "    * 5180 MHz [36] (disabled)\n"
        self.fail_start("channel")

    def test_names_and_passwords(self):
        for name, key in (("x", "short"), ("", "abcdefgh"), ("x", "z" * 64),
                          ("é" * 17, "abcdefgh"), ("x", "abcde\nfghi"), ("a\x00b", "abcdefgh")):
            self.fail_start("credentials", (ARGS[0], name, key, 36))
        self.new_bus.assert_not_called()

    def test_pending_cancel(self):
        self.session.start(*ARGS)
        self.session.stop()
        self.assertTrue(self.bus.closed)
        self.assertEqual(self.bus.deactivated, [ACTIVE])

    def test_pending_timeout(self):
        self.session.start(*ARGS)
        self.session._lease.deadline = 0
        self.error("timeout", self.session.is_active)
        self.assertFalse(self.session.owns_session())
        self.assertTrue(self.bus.closed)
        self.assertEqual(self.bus.deactivated, [ACTIVE])

    def test_redact_transport_error(self):
        self.bus.activate_error = RuntimeError(ARGS[2])
        self.error("activation", self.session.start, *ARGS)
        self.assertTrue(self.bus.closed)

    def test_permission_denied(self):
        self.bus.activate_error = nm.SessionError("permission")
        self.error("permission", self.session.start, *ARGS)
        self.assertTrue(self.bus.closed)

    def test_no_default_even_after_start(self):
        self.activate()
        self.bus.info["Default6"] = True
        self.error("route", self.session.is_active)

    def test_failed_or_wrong_channel(self):
        self.activate()
        self.frequency = "40 (5200 MHz)"
        self.error("channel", self.session.is_active)

    def test_no_confirmation_without_ipv4(self):
        self.activate()
        self.bus.info["Ip4Config"] = "/"
        self.error("activation", self.session.is_active)

    def test_no_confirmation_without_ap(self):
        self.activate()
        self.bus.mode = 2
        self.error("activation", self.session.is_active)

    def test_lost_carrier(self):
        self.activate()
        self.assertTrue(self.session.is_active())
        self.sysfs["carrier"] = "0"
        self.error("lost", self.session.is_active)
        self.assertTrue(self.bus.closed)
        self.assertEqual(self.bus.deactivated, [ACTIVE])

    def test_foreign_replacement_during_poll(self):
        self.activate()
        self.bus.info["Connection"] = "/another"
        self.error("lost", self.session.is_active)
        self.assertEqual(self.bus.deactivated, [])

    def test_foreign_replacement_during_stop(self):
        self.activate()
        self.bus.info["Uuid"] = "different"
        self.session.stop()
        self.assertEqual(self.bus.deactivated, [])
        self.assertTrue(self.bus.closed)

    def test_stop_denied_drops_private_bus(self):
        self.activate()
        self.bus.deactivate_error = nm.SessionError("permission")
        self.error("stop", self.session.stop)
        self.assertTrue(self.bus.closed)

    def test_slow_driver_does_not_repeat_deactivation(self):
        self.activate()
        self.bus.deactivate_error = nm.SessionError("timeout")
        self.mock(self.bus, "prop", side_effect=[nm.SessionError("timeout"), [ACTIVE], ["/other"]])
        self.mock(nm.time, "sleep")
        self.mock(nm.time, "monotonic", side_effect=[0, 3.2, 5.2])
        self.session.stop()
        self.assertEqual(self.bus.deactivated, [ACTIVE])
        self.assertTrue(self.bus.closed)

    def test_timeout_without_confirmation_still_warns(self):
        self.activate()
        self.mock(self.bus, "prop", return_value=[ACTIVE])
        self.mock(nm.time, "monotonic", side_effect=[0, 12])
        self.error("stop", self.session.stop)
        self.assertTrue(self.bus.closed)
        self.assertEqual(self.bus.deactivated, [ACTIVE])

    def test_close_failure_keeps_stopping_handle_for_retry(self):
        self.activate()
        self.bus.close_error = True
        self.error("stop", self.session.stop)
        self.assertTrue(self.session.owns_session())
        self.bus.close_error = False
        self.bus.info["State"] = 3
        self.assertFalse(self.session.is_active())
        self.assertFalse(self.session.owns_session())
        self.assertTrue(self.bus.closed)
        self.assertEqual(self.bus.deactivated, [ACTIVE])


class VariantTests(unittest.TestCase):
    def test_real_glib_wire_format_if_installed(self):
        # Also works in an offline Ubuntu guest with no adapter or NetworkManager service.
        try:
            from gi.repository import GLib
        except ImportError:
            self.skipTest("PyGObject is optional for offline tests")
        bus = FakeBus()
        bus.variant = GLib.Variant
        with patch.object(bus, "call", return_value=(PROFILE, ACTIVE, {})) as call:
            bus.activate(DEVICE, *ARGS, "12345678-1234-1234-1234-123456789abc")
        packet = call.call_args.args[3]
        self.assertEqual(packet.get_type_string(), "(a{sa{sv}}ooa{sv})")
        settings, device, target, options = packet.unpack()
        self.assertEqual((device, target), (DEVICE, "/"))
        self.assertEqual(options["bind-activation"], "dbus-client")
        self.assertEqual(bytes(settings[nm._WIFI]["ssid"]), ARGS[1].encode())


if __name__ == "__main__":
    unittest.main()
