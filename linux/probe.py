"""Passive DWA-F18 checks. No scans, network traffic or configuration changes."""
from dataclasses import dataclass, replace
import errno
from ipaddress import IPv4Interface
from pathlib import Path
import re
import subprocess


@dataclass(frozen=True)
class Snapshot:
    code: int
    interface: str = ""
    speed: int = 0
    channels: tuple[int, ...] = ()
    region: str = "unknown"
    reason: str = ""
    uplink: bool = False
    ap: bool = False
    channel: int = 0
    clients: int | None = None
    ipv4: bool | None = None
    driver_bound: bool = False
    rx_bytes: int | None = None
    tx_bytes: int | None = None


_SYS = Path("/sys")
_NET = _SYS / "class/net"


def _run(*args):
    """Keep stderr, SSIDs and addresses out of the GUI and its logs."""
    try:
        return subprocess.run(
            args, shell=False, check=True, timeout=1.5,
            env={"PATH": "/usr/sbin:/usr/bin:/sbin:/bin", "LC_ALL": "C", "LANG": "C"},
            stdin=subprocess.DEVNULL, stderr=subprocess.DEVNULL, stdout=subprocess.PIPE,
            encoding="utf-8", errors="replace",
        ).stdout
    except (OSError, subprocess.SubprocessError):
        return None


def _read(path):
    try:
        return path.read_text(encoding="ascii").strip()
    except (OSError, UnicodeError):
        return None


def _number(path):
    value = _read(path) or ""
    return int(value) if re.fullmatch(r"[0-9]{1,20}", value) else None


def _target(path):
    try:
        return path.resolve(strict=True)
    except FileNotFoundError:
        return None


@dataclass(frozen=True)
class _Device:
    usb: Path
    devnum: int
    radio: Path
    name: str
    index: int
    speed: int
    bound: bool


def _identify() -> _Device | Snapshot:
    try:
        return _discover()
    except (OSError, UnicodeError, RuntimeError):
        # A disappearing entry or a broken symlink invalidates the whole sample.
        return Snapshot(21)


def _discover():
    # Match the USB device first, never infer it from the Wi-Fi interface name.
    matches = []
    for path in (_SYS / "bus/usb/devices").iterdir():
        if ":" in path.name:  # Skip USB interfaces.
            continue
        vendor = (path / "idVendor").read_text(encoding="ascii").strip()
        if vendor == "2001" and (path / "idProduct").read_text(encoding="ascii").strip() == "3323":
            matches.append(path.resolve(strict=True))
    if len(matches) != 1:
        return Snapshot(11 if matches else 10)
    usb = matches[0]
    number = _number(usb / "devnum")
    if not number:
        return Snapshot(21)
    speed = _number(usb / "speed")
    if speed not in (12, 480, 5000, 10000, 20000):
        speed = 0
    ports = [p for p in usb.iterdir() if p.name.startswith(usb.name + ":")]
    drivers = [_target(p / "driver/module") or _target(p / "driver") for p in ports]
    bound = any(d and d.name == "rtw89_8852au" for d in drivers)
    missing = Snapshot(12, speed=speed, driver_bound=bound)
    try:
        radios = [p.resolve(strict=True) for p in (_SYS / "class/ieee80211").iterdir()
                  if _target(p / "device") in (usb, *ports)]
    except FileNotFoundError:
        return missing
    if len(radios) != 1:
        return Snapshot(11) if radios else missing
    radio = radios[0]
    interfaces = [p for p in _NET.iterdir() if _target(p / "phy80211") == radio]
    if len(interfaces) != 1:
        return Snapshot(11) if interfaces else missing
    net = interfaces[0]
    index = _number(net / "ifindex")
    if not index or not re.fullmatch(r"phy[0-9]+", radio.name):
        return Snapshot(21)
    return _Device(usb, number, radio, net.name, index, speed, bound)


def _unblocked(phy):
    try:
        switches = [p for p in (_SYS / "class/rfkill").iterdir() if _read(p / "name") == phy]
        return bool(switches) and all(_read(p / key) == "0" for p in switches for key in ("hard", "soft"))
    except OSError:
        return False


def _radio(text, phy):
    """Only plain 20 MHz candidates count. A conflicting row vetoes its channel."""
    seen = selected = modes = ap = False
    clear, blocked, flags = set(), set(), set()
    for row in text.splitlines():
        line = " ".join(row.split())
        if line.startswith("Wiphy "):
            selected = line == "Wiphy " + phy
            seen |= selected
            modes = False
        elif selected and line:
            if not line.startswith("* "):
                modes = line == "Supported interface modes:"
                continue
            ap |= modes and line == "* AP"
            match = re.fullmatch(r"\* (5180|5200|5220|5240)(?:\.0+)? MHz(.*)", line)
            if not match:
                continue
            ch = (int(match[1]) - 5000) // 5
            if re.fullmatch(rf" \[{ch}\] \([0-9]+(?:\.[0-9]+)? dBm\)", match[2]):
                clear.add(ch)
            else:
                blocked.add(ch)
                flags.update(re.findall(r"[(,] *(no IR|disabled) *(?=[,)])", match[2]))
    if not seen or not ap:
        return (15 if seen else 14), (), ""
    channels = tuple(sorted(clear - blocked))
    if channels:
        return 0, channels, ""
    if clear or not flags:  # Contradictory or unreadable channel information.
        return 16, (), "unknown"
    if len(flags) == 2:
        return 16, (), "mixed"
    return 16, (), "no_ir" if "no IR" in flags else "disabled"


def _region(text, phy):
    # A self-managed radio can have a different domain from the global one.
    domains = {}
    section = None
    for row in text.splitlines():
        line = row.strip()
        if line == "global" or line.startswith("phy#"):
            section = line.split()[0]
            domains.setdefault(section, [])
        elif section and line.startswith("country "):
            domains[section].append(line.split()[1])
    codes = domains.get("phy#" + phy[3:], domains.get("global", []))
    if codes == ["00:"]:
        return "world"
    return "set" if len(codes) == 1 and re.fullmatch("[A-Z]{2}:", codes[0]) else "unknown"


def _routes(text):
    # A multipath route can continue on several indented nexthop lines.
    valid = False
    for line in text.splitlines():
        words = line.split()
        if words[:1] != ["nexthop"]:
            dest = words[1:2] if words[:1] == ["unicast"] else words[:1]
            valid = bool(dest) and dest[0] in ("default", "::/0", "0.0.0.0/0")
        if valid and not {"linkdown", "dead"}.intersection(words):
            for key, name in zip(words, words[1:]):
                if key == "dev" and name != "lo":
                    yield name


def _mode(dev):
    text = _run("iw", "dev", dev.name, "info") or ""
    fields = {}
    for line in text.splitlines():
        key, _, value = " ".join(line.split()).partition(" ")
        if key in ("Interface", "ifindex", "wiphy", "type", "channel"):
            if key in fields:
                return 14, 0
            fields[key] = value
    expected = {"Interface": dev.name, "ifindex": str(dev.index), "wiphy": dev.radio.name[3:]}
    if not fields.get("type") or not expected.keys() <= fields.keys():
        return 14, 0
    if any(fields[k] != v for k, v in expected.items()):
        return 21, 0
    if fields["type"] != "AP":
        return (0 if fields["type"] == "managed" else 20), 0
    channel = re.fullmatch(r"([1-9][0-9]{0,2}) \(([0-9]{4}) MHz\)(?:,.*)?", fields.get("channel", ""))
    if channel and 5000 + 5 * int(channel[1]) == int(channel[2]) < 5925:
        if _read(_NET / dev.name / "carrier") == "1":
            return 20, int(channel[1])
    return 20, 0


def _clients(name):
    # Driver support varies. Never request elevation or count a failed dump as zero.
    text = _run("iw", "dev", name, "station", "dump")
    if text is None:
        return None
    if not text.strip():
        return 0
    rows = [line.strip() for line in text.splitlines() if line.strip().startswith("Station ")]
    header = rf"Station (?:[0-9a-fA-F]{{2}}:){{5}}[0-9a-fA-F]{{2}} \(on {re.escape(name)}\)"
    return len(rows) if rows and all(re.fullmatch(header, row) for row in rows) else None


def _ipv4(name):
    text = _run("ip", "-4", "addr", "show", "dev", name)
    if text is None:
        return None
    known = not text.strip()
    for line in text.splitlines():
        words = line.split()
        if words and re.fullmatch(r"[0-9]+:", words[0]):
            if words[1:2] != [name + ":"]:
                return None
            known = True
        if words[:1] == ["inet"]:
            try:
                address = IPv4Interface(words[1]).ip
            except (IndexError, ValueError):
                return None
            known = True
            if not (address.packed[0] in (0, 127) or address.is_link_local
                    or address.is_multicast or address.is_reserved):
                return True
    return False if known else None


def _idle(net):
    if _read(net / "operstate") != "down":
        return False
    try:
        return (net / "carrier").read_text(encoding="ascii").strip() == "0"
    except OSError as error:
        # A powered-down interface normally reports EINVAL for carrier.
        return error.errno == errno.EINVAL
    except UnicodeError:
        return False


def _status(dev, base):
    phy = dev.radio.name
    code, channels, reason = _radio(_run("iw", "phy", phy, "info") or "", phy)
    region = _region(_run("iw", "reg", "get") or "", phy)
    status = replace(base, code=code, channels=channels, reason=reason, region=region)
    if code in (14, 15):
        return status
    mode, channel = _mode(dev)
    if mode in (14, 21):
        return replace(base, code=mode)
    routes = set()
    for family in ("-4", "-6"):
        text = _run("ip", family, "route", "show", "default")
        if text is None:
            return replace(status, code=code or 17)
        routes.update(_routes(text))
    uplink = bool(routes - {dev.name})
    net = _NET / dev.name
    if channel:
        clients = _clients(dev.name)
        ipv4 = _ipv4(dev.name)
        # A concurrent stop or channel change invalidates both measurements.
        if _mode(dev) != (mode, channel):
            return Snapshot(21)
        status = replace(status, ap=True, channel=channel, clients=clients, ipv4=ipv4)
    # Both 0 and 19 can offer Start. Check all blockers before either result.
    if code == 0:
        if dev.name in routes:
            code = 18
        elif mode or not _idle(net):
            code = 20
        elif region == "unknown":
            code = 14
        elif not uplink:
            code = 19
    return replace(status, code=code, uplink=uplink,
                   rx_bytes=_number(net / "statistics/rx_bytes"),
                   tx_bytes=_number(net / "statistics/tx_bytes"))


def inspect() -> Snapshot:
    """One read-only sample. Recheck device identity and rfkill after subprocesses."""
    dev = _identify()
    if isinstance(dev, Snapshot):
        return dev
    base = Snapshot(13, interface=dev.name, speed=dev.speed, driver_bound=dev.bound)
    if not _unblocked(dev.radio.name):
        return base
    status = _status(dev, base)
    if status.code == 21 or _identify() != dev:
        return Snapshot(21)
    return status if _unblocked(dev.radio.name) else base
