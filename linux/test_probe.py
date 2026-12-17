"""Synthetic sysfs and command output only. Run python -B -m unittest test_probe."""
from dataclasses import FrozenInstanceError
import errno
from pathlib import Path
import subprocess
import unittest
from unittest.mock import patch

import probe


USB = Path("/sys/bus/usb/devices/1-2")
PORT = USB / "1-2:1.0"
PHY = Path("/sys/class/ieee80211/phy3")
RF = Path("/sys/class/rfkill/rfkill3")
NET = Path("/sys/class/net/auxwifi")
PHY_CMD = "iw phy phy3 info"
INFO = "iw dev auxwifi info"
STA = "iw dev auxwifi station dump"
ADDR = "ip -4 addr show dev auxwifi"
V4, V6 = ("ip -" + family + " route show default" for family in ("4", "6"))
HEAD = "Wiphy phy3\n  Supported interface modes:\n    * AP\n  Frequencies:\n"
CLEAR = "* 5180 MHz [36] (23 dBm)"
DEVICE = "Interface auxwifi\n\tifindex 7\n\twiphy 3\n\tssid private-name\n"
ACTIVE = DEVICE + "\ttype AP\n\tchannel 36 (5180 MHz), width: 80 MHz"


class ProbeTests(unittest.TestCase):
    def setUp(self):
        self.dirs = {USB.parent: [USB], USB: [PORT], PHY.parent: [PHY],
                     RF.parent: [RF], NET.parent: [NET]}
        self.links = {PORT / "driver/module": Path("/sys/module/rtw89_8852au"),
                      PHY / "device": PORT, NET / "phy80211": PHY}
        self.files = {USB / "idVendor": "2001", USB / "idProduct": "3323",
                      USB / "devnum": "3", USB / "speed": "480",
                      RF / "name": "phy3", RF / "hard": "0", RF / "soft": "0",
                      NET / "operstate": "down", NET / "ifindex": "7", NET / "carrier": "0",
                      NET / "statistics/rx_bytes": "100", NET / "statistics/tx_bytes": "900"}
        self.commands = {PHY_CMD: HEAD + CLEAR, INFO: DEVICE + "\ttype managed",
                         "iw reg get": "global\ncountry 00: DFS-UNSET",
                         V4: "default via 192.0.2.1 dev eth0", V6: "",
                         STA: "Station 02:00:00:00:00:01 (on auxwifi)\n\t inactive time: 0 ms",
                         ADDR: "    inet 192.0.2.3/24 scope global auxwifi"}
        self.events = {}
        self.calls = []
        for mock in (patch.object(Path, "iterdir", lambda p: iter(self.dirs[p])),
                     patch.object(Path, "resolve", lambda p, **kw: self.resolve(p, **kw)),
                     patch.object(Path, "read_text", lambda p, **kw: self.read(p, **kw)),
                     patch.object(subprocess, "run", self.run_command)):
            mock.start()
            self.addCleanup(mock.stop)

    def resolve(self, path, *, strict):
        self.assertTrue(strict)
        if path in self.links:
            return self.links[path]
        if path in (USB, PHY):
            return path
        raise FileNotFoundError

    def read(self, path, **kwargs):
        if path not in self.files:
            raise FileNotFoundError
        if isinstance(self.files[path], Exception):
            raise self.files[path]
        return self.files[path] + "\n"

    def run_command(self, args, **kwargs):
        self.assertFalse(kwargs["shell"])
        self.assertTrue(kwargs["check"])
        self.assertLessEqual(kwargs["timeout"], 2)
        self.assertEqual(kwargs["env"]["LANG"], "C")
        self.assertEqual(kwargs["env"]["LC_ALL"], "C")
        cmd = " ".join(args)
        self.calls.append(cmd)
        text = self.commands[cmd]
        if cmd in self.events:
            self.events.pop(cmd)()
        if isinstance(text, Exception):
            raise text
        return subprocess.CompletedProcess(args, 0, stdout=text)

    def check(self, code, **fields):
        snap = probe.inspect()
        self.assertEqual(snap.code, code, snap)
        for key, value in fields.items():
            self.assertEqual(getattr(snap, key), value, key)
        for private in ("192.0.2.", "02:00:", "private-name", "phy3", "2001", "3323"):
            self.assertNotIn(private, repr(snap))
        return snap

    def active(self):
        self.commands[INFO] = ACTIVE
        self.files[NET / "carrier"] = "1"
        self.files[NET / "operstate"] = "up"

    def test_idle_usb2(self):
        snap = self.check(0, speed=480, interface="auxwifi", driver_bound=True, region="world",
                          uplink=True, channels=(36,), ap=False, rx_bytes=100, tx_bytes=900)
        with self.assertRaises(FrozenInstanceError):
            snap.speed = 0
        self.assertNotIn(STA, self.calls)

    def test_missing_and_unbound(self):
        self.files[USB / "idProduct"] = "3321"
        self.check(10, speed=0, interface="")
        self.files[USB / "idProduct"] = "3323"
        self.dirs[PHY.parent] = []
        self.check(12, speed=480, driver_bound=True)
        self.links.clear()
        self.check(12, driver_bound=False)
        self.assertFalse(self.calls)

    def test_incomplete_usb_identification(self):
        del self.files[USB / "idProduct"]
        self.check(21)
        self.files[USB / "idProduct"] = "3323"
        self.files[USB / "devnum"] = "0"
        self.check(21)
        self.assertFalse(self.calls)

    def test_optional_telemetry(self):
        self.files[USB / "speed"] = "5000"
        self.files[NET / "statistics/tx_bytes"] = "0"
        self.check(0, speed=5000, tx_bytes=0)
        self.files[USB / "speed"] = "unknown"
        self.files[NET / "statistics/tx_bytes"] = "invalid"
        del self.files[NET / "statistics/rx_bytes"]
        self.check(0, speed=0, rx_bytes=None, tx_bytes=None)

    def test_ambiguous_mappings(self):
        for folder in (USB.parent, PHY.parent, NET.parent):
            self.dirs[folder] *= 2
            self.check(11, ap=False)
            self.dirs[folder].pop()
        self.links[PHY / "device"] = USB.parent / "1-20:1.0"
        self.check(12)
        self.assertFalse(self.calls)

    def test_rfkill_must_be_readable_and_clear(self):
        for key, value in (("soft", "1"), ("hard", "unknown"), ("name", "phy4")):
            old = self.files[RF / key]
            self.files[RF / key] = value
            self.check(13)
            self.files[RF / key] = old
        del self.files[RF / "hard"]
        self.check(13)
        self.assertFalse(self.calls)

    def test_command_failures(self):
        for cmd, code in ((PHY_CMD, 14), (INFO, 14), ("iw reg get", 14), (V4, 17), (V6, 17)):
            old = self.commands[cmd]
            for error in (FileNotFoundError(), subprocess.TimeoutExpired(cmd, 1),
                          subprocess.CalledProcessError(1, cmd)):
                self.commands[cmd] = error
                self.check(code)
            self.commands[cmd] = old

    def test_other_radio_and_ap_vlan(self):
        self.commands[PHY_CMD] = HEAD.replace("phy3", "phy30") + CLEAR
        self.check(14)
        self.commands[PHY_CMD] += "\n" + HEAD.replace("* AP", "* AP/VLAN") + CLEAR
        self.check(15)

    def test_region_specific_to_radio(self):
        self.commands["iw reg get"] += "\nphy#30\ncountry 00: DFS-UNSET\nphy#3 (self-managed)\ncountry DE: DFS-ETSI"
        self.check(0, region="set")

    def test_unknown_region_never_offers_start(self):
        for uplink in (True, False):
            self.commands[V4] = "default dev eth0" if uplink else ""
            for value in (PermissionError(), "", "unrecognized", "global\ncountry ZZ-bad:",
                          "global\ncountry US: DFS-FCC\ncountry DE: DFS-ETSI",
                          "global\ncountry US: DFS-FCC\nphy#3 (self-managed)"):
                self.commands["iw reg get"] = value
                self.check(14, region="unknown", uplink=uplink)

    def test_channel_restrictions(self):
        for line, reason in ((CLEAR + " (radar detection, no IR)", "no_ir"),
                             ("* 5200 MHz [40] (disabled)", "disabled"),
                             (CLEAR + " (no IR)\n* 5200 MHz [40] (disabled)", "mixed"),
                             (CLEAR + " (no IRX)", "unknown"), (CLEAR + " (radar detection)", "unknown"),
                             ("* 5180 MHz [44] (20 dBm)", "unknown"),
                             ("* 5260 MHz [52] (20 dBm)", "unknown")):
            self.commands[PHY_CMD] = HEAD + line
            self.check(16, channels=(), reason=reason)

    def test_conflicting_frequency(self):
        blocked = "* 5180.0 MHz [36] (23 dBm) (no IR)"
        for rows in ([CLEAR, blocked], [blocked, CLEAR]):
            self.commands[PHY_CMD] = HEAD + "\n".join(rows)
            self.check(16, reason="unknown")
            self.commands[PHY_CMD] += "\n* 5240 MHz [48] (20 dBm)\n* 5220 MHz [44] (20.0 dBm)"
            self.check(0, channels=(44, 48), reason="")

    def test_routes(self):
        for route in ("", "default dev lo", "blackhole default dev eth0", "default dev eth0 dead",
                      "default dev eth0 linkdown", "unreachable default dev lo\n nexthop dev eth0"):
            self.commands[V4] = route
            self.check(19, uplink=False)
        self.commands[V6] = "unicast default dev eth0"
        self.check(0)
        self.commands[V6] = "default proto static\n nexthop dev auxwifi\n nexthop dev eth0"
        self.check(18, uplink=True)
        self.commands[V6] = "default dev auxwifi"
        self.check(18, uplink=False)

    def test_busy_or_unreadable(self):
        self.files[NET / "carrier"] = "1"
        self.check(20, ap=False)
        self.files[NET / "carrier"] = "0"
        self.files[NET / "operstate"] = "up"
        self.check(20, ap=False)
        del self.files[NET / "operstate"]
        self.check(20, ap=False)
        self.files[NET / "operstate"] = "down"
        self.commands[INFO] = ACTIVE
        self.check(20, ap=False)

    def test_no_route_cannot_hide_a_busy_adapter(self):
        self.commands[V4] = ""
        self.files[NET / "operstate"] = "up"
        self.check(20, ap=False, uplink=False)
        self.files[NET / "operstate"] = "down"
        for carrier in ("1", "unknown", PermissionError(), FileNotFoundError()):
            self.files[NET / "carrier"] = carrier
            self.check(20, ap=False, uplink=False)
        self.files[NET / "carrier"] = OSError(errno.EINVAL, "Interface is down")
        self.check(19, ap=False, uplink=False)
        self.commands[INFO] = DEVICE + "type monitor"
        self.check(20, ap=False, uplink=False)
        self.commands[INFO] = ACTIVE
        self.check(20, ap=False, uplink=False)
        self.assertNotIn(STA, self.calls)

    def test_active(self):
        self.active()
        self.check(20, ap=True, channel=36, clients=1, ipv4=True)
        self.commands[V4] = ""
        self.commands[STA] = ""
        self.commands[ADDR] = "inet 169.254.1.1/24"
        self.check(20, ap=True, clients=0, ipv4=False, uplink=False)
        self.commands[STA] = PermissionError()
        self.commands[ADDR] = PermissionError()
        self.check(20, ap=True, clients=None, ipv4=None)
        self.commands[STA] = "Station 02:00:00:00:00:01 (on other)"
        self.commands[ADDR] = "unexpected"
        self.check(20, clients=None, ipv4=None)

    def test_station_dump_without_privileges(self):
        self.active()
        self.commands[INFO] = ACTIVE.replace("\tssid private-name\n", "")
        partial = self.commands[STA]
        for failure in (subprocess.CalledProcessError(1, STA, output=partial),
                        subprocess.TimeoutExpired(STA, 1, output=partial),
                        PermissionError(), "unrecognized output"):
            self.commands[STA] = failure
            self.calls.clear()
            self.check(20, ap=True, channel=36, clients=None, ipv4=True)
            self.assertEqual(self.calls, [PHY_CMD, "iw reg get", INFO, V4, V6, STA, ADDR, INFO])

    def test_stop_during_sample(self):
        self.active()
        self.events[ADDR] = lambda: self.commands.update({INFO: DEVICE + "type managed"})
        self.check(21, ap=False, clients=None, ipv4=None)

    def test_invalid_or_foreign_session(self):
        self.active()
        for key, value in (("wiphy 3", "wiphy 30"), ("auxwifi", "other"), ("ifindex 7", "ifindex 8")):
            self.commands[INFO] = ACTIVE.replace(key, value)
            self.check(21, ap=False)
        for band in ("1 (2412 MHz)", "5 (5975 MHz)", "36 (5200 MHz)"):
            self.commands[INFO] = ACTIVE.replace("36 (5180 MHz)", band)
            self.check(20, ap=False, channel=0)
        self.commands[INFO] = ACTIVE + "\nchannel 40 (5200 MHz)"
        self.check(14, ap=False)

    def test_changes_during_probe(self):
        self.active()
        for file in (USB / "devnum", NET / "ifindex", NET / "carrier", RF / "soft"):
            old = self.files[file]
            self.events[STA] = lambda: self.files.update({file: "9"})
            self.check(13 if file.parent == RF else 21, ap=False)
            self.files[file] = old
        self.events[STA] = lambda: self.dirs[NET.parent].clear()
        self.check(21, ap=False)


if __name__ == "__main__":
    unittest.main()
