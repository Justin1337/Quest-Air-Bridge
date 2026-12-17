#!/usr/bin/env python3
"""Build a reproducible Debian binary package on any Python 3.10+ host."""
import argparse
from datetime import datetime, timezone
from email.utils import format_datetime
import gzip
import hashlib
import io
import os
from pathlib import Path, PurePosixPath
import re
import stat
import struct
import tarfile
import tempfile


ROOT = Path(__file__).resolve().parent
PACKAGE = "quest-air-bridge"
PROJECT = "https://github.com/Justin1337/Quest-Air-Bridge"
# Issue reports go to the project's tracker. No personal address in releases.
MAINTAINER = "Quest Air Bridge contributors <noreply@quest-air-bridge.invalid>"
RELEASE = datetime(2026, 12, 17, tzinfo=timezone.utc)
EPOCH = int(RELEASE.timestamp())
BIN = f"usr/bin/{PACKAGE}"
DOC = f"usr/share/doc/{PACKAGE}"
APP = f"usr/share/{PACKAGE}"
DESKTOP = "usr/share/applications/io.github.Justin1337.QuestAirBridge.desktop"
# Never recurse into the working copy. Only runtime sources belong in the package.
RUNTIME = (
    "app.py", "controller.py", "details.py", "model.py", "nm_session.py",
    "panel.py", "performance.py", "preferences.py", "probe.py", "quest.ico",
    "start.sh", "style.css", "traffic_view.py", "tray.py", "widgets.py",
)

MENU = """[Desktop Entry]
Type=Application
Name=Quest Air Bridge
GenericName=5 GHz hotspot
GenericName[de]=5-GHz-Hotspot
Comment=Manage the D-Link DWA-F18 hotspot for your headset
Comment[de]=WLAN der D-Link DWA-F18 für dein Headset verwalten
Keywords=Wi-Fi;VR;Quest;D-Link;
Keywords[de]=WLAN;VR;Quest;D-Link;
TryExec=/usr/bin/quest-air-bridge
Exec=/usr/bin/quest-air-bridge
Icon=quest-air-bridge
Terminal=false
Categories=Network;
StartupWMClass=quest-air-bridge
"""

LAUNCHER = """#!/usr/bin/python3 -IB
import os
import sys

if sys.argv[1:] in (["-h"], ["--help"]):
    print("Quest Air Bridge @VERSION@")
    print("quest-air-bridge [--minimized | --remove-autostart | --version | --help]")
    print("  --minimized         Minimiert starten / Start minimized")
    print("  --remove-autostart  Eigenen Paket-Autostart entfernen / Remove your package login entry")
    sys.exit(0)
if sys.argv[1:] in (["-V"], ["--version"]):
    print("Quest Air Bridge @VERSION@")
    sys.exit(0)
if os.geteuid() == 0:
    sys.exit("Bitte ohne sudo starten. / Run this command as a regular user.")

sys.path.insert(0, "/usr/share/quest-air-bridge")
if sys.argv[1:] == ["--remove-autostart"]:
    import preferences
    try:
        removed = preferences.remove_package_autostart()
    except (OSError, ValueError):
        sys.exit("Autostart prüfen. / Check the login entry.")
    print("Autostart entfernt. / Login entry removed." if removed else
          "Keine Änderung nötig. / No changes needed.")
    sys.exit(0)

from app import main
main()
"""

MAN = r""".TH QUEST-AIR-BRIDGE 1
.SH NAME
quest-air-bridge \- manage a 5 GHz D-Link DWA-F18 hotspot
.SH SYNOPSIS
.B quest-air-bridge
.RB [ \-\-minimized " | " \-\-remove\-autostart " | " \-\-version " | " \-\-help ]
.SH DESCRIPTION
Launch the GTK application as a regular user.
Starting the application does not start the hotspot.
Use Start in the window to share a connection via NetworkManager.
.SH OPTIONS
.TP
.B \-\-minimized
Start minimized at login or from a terminal.
.TP
.B \-\-remove\-autostart
Remove the current user's matching package login entry, leaving other entries alone.
.TP
.B \-\-version
Show the application version.
.TP
.B \-\-help
Show command help.
"""


def _read(name: str) -> bytes:
    path = ROOT / name
    if not stat.S_ISREG(path.lstat().st_mode):
        raise ValueError(f"Expected a regular file: {name}")
    if name == "quest.ico":
        return path.read_bytes()
    return path.read_text(encoding="utf-8").encode("utf-8")  # Normalize CRLF.


def _png(icon: bytes, size: int) -> bytes:
    """Reuse the original PNG frames of the multi-resolution application icon."""
    reserved, kind, count = struct.unpack_from("<HHH", icon)
    if (reserved, kind) == (0, 1):
        for index in range(count):
            w, h, length, offset = struct.unpack_from("<BB6xII", icon, 6 + 16 * index)
            if (w or 256, h or 256) == (size, size):
                image = icon[offset:offset + length]
                if (len(image) == length and image.startswith(b"\x89PNG\r\n\x1a\n")
                        and image[16:24] == struct.pack(">II", size, size)):
                    return image
    raise ValueError(f"Missing {size}px PNG in quest.ico")


def _gzip(data: bytes) -> bytes:
    output = io.BytesIO()
    with gzip.GzipFile(fileobj=output, mode="wb", filename="", mtime=0, compresslevel=9) as stream:
        stream.write(data)
    return output.getvalue()


def _payload(version: str) -> dict[str, bytes]:
    files = {f"{APP}/{name}": _read(name) for name in RUNTIME}
    files[BIN] = LAUNCHER.replace("@VERSION@", version).encode()
    files[DESKTOP] = MENU.encode()
    for size in (48, 256):
        path = f"usr/share/icons/hicolor/{size}x{size}/apps/{PACKAGE}.png"
        files[path] = _png(files[f"{APP}/quest.ico"], size)
    files[f"{DOC}/copyright"] = _read("LICENSE")
    files[f"{DOC}/changelog.gz"] = _gzip((
        f"{PACKAGE} ({version}) stable; urgency=medium\n\n"
        "  * Package the Linux desktop application and per-user startup controls.\n\n"
        f" -- {MAINTAINER}  {format_datetime(RELEASE)}\n"
    ).encode())
    files[f"usr/share/man/man1/{PACKAGE}.1.gz"] = _gzip(MAN.encode())
    return files


def _folders(files: dict[str, bytes]) -> set[str]:
    return {str(folder) for name in files for folder in PurePosixPath(name).parents
            if folder != PurePosixPath(".")}


def _control(version: str, files: dict[str, bytes]) -> dict[str, bytes]:
    size = len(_folders(files)) + sum((len(data) + 1023) // 1024 for data in files.values())
    control = f"""Package: {PACKAGE}
Version: {version}
Section: net
Priority: optional
Architecture: all
Installed-Size: {size}
Maintainer: {MAINTAINER}
Homepage: {PROJECT}
Bugs: {PROJECT}/issues
Depends: python3 (>= 3.10), python3-gi, gir1.2-gtk-3.0, gir1.2-gdkpixbuf-2.0, librsvg2-common, iw, iproute2, network-manager, wpasupplicant, dnsmasq-base
Recommends: python3-qrcode
Suggests: power-profiles-daemon
Description: desktop control for a D-Link DWA-F18 wireless hotspot
 Create a temporary 5 GHz connection to a headset via NetworkManager.
 The German and English interface includes diagnostics, traffic history
 and optional startup at login. Streaming software is installed separately.
"""
    # dpkg uses MD5 for its local file inventory, not for download validation.
    checksums = "".join(
        f"{hashlib.md5(data, usedforsecurity=False).hexdigest()}  {name}\n"
        for name, data in sorted(files.items()))
    return {"control": control.encode(), "md5sums": checksums.encode()}


def _tar(files: dict[str, bytes]) -> bytes:
    raw = io.BytesIO()
    with tarfile.open(fileobj=raw, mode="w", format=tarfile.USTAR_FORMAT) as archive:
        for name in sorted(_folders(files) | files.keys()):
            info = tarfile.TarInfo("./" + name)
            info.uname = info.gname = "root"
            info.mtime = EPOCH
            if name in files:
                info.mode = 0o755 if name == BIN else 0o644
                info.size = len(files[name])
                archive.addfile(info, io.BytesIO(files[name]))
            else:
                info.type = tarfile.DIRTYPE
                info.mode = 0o755
                archive.addfile(info)
    return _gzip(raw.getvalue())


def _member(name: str, data: bytes) -> bytes:
    # deb(5) uses the common ar format with even alignment and 60-byte headers.
    header = f"{name:<16}{EPOCH:<12}{0:<6}{0:<6}{'100644':<8}{len(data):<10}\x60\n"
    return header.encode("ascii") + data + (b"\n" if len(data) % 2 else b"")


def build(output: Path) -> Path:
    versions = re.findall(rb"^VERSION=(\d+\.\d+\.\d+)$", _read("start.sh"), re.MULTILINE)
    if len(versions) != 1:
        raise ValueError("Expected one VERSION=x.y.z in start.sh")
    version = versions[0].decode("ascii")
    files = _payload(version)
    data = (b"!<arch>\n" + _member("debian-binary", b"2.0\n")
            + _member("control.tar.gz", _tar(_control(version, files)))
            + _member("data.tar.gz", _tar(files)))
    output.mkdir(parents=True, exist_ok=True)
    target = output / f"{PACKAGE}_{version}_all.deb"
    fd, temp = tempfile.mkstemp(dir=output, suffix=".deb.tmp")
    try:
        with os.fdopen(fd, "wb") as stream:
            stream.write(data)
        if os.name == "posix":
            os.chmod(temp, 0o644)
        os.replace(temp, target)
    finally:
        Path(temp).unlink(missing_ok=True)
    return target


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / "publish", help="Output directory")
    package = build(parser.parse_args().output)
    print(f"{hashlib.sha256(package.read_bytes()).hexdigest()}  {package.name}")
