#!/usr/bin/env python3
"""Register this folder in the current user's application menu."""
import argparse
import os
from pathlib import Path
import stat
import sys

import preferences

ENTRY = Path("applications/quest-air-bridge.desktop")


def menu_path() -> Path:
    data = Path(os.environ.get("XDG_DATA_HOME", ""))
    if not data.is_absolute():
        data = Path.home() / ".local/share"
    return data / ENTRY


def menu_entry(icon_name="quest-256.png") -> bytes:
    folder = preferences._APP.parent
    if not folder.is_absolute() or any(ord(c) < 32 or ord(c) == 127 for c in str(folder)):
        raise ValueError("Invalid launcher path")
    # Exec is parsed twice by the desktop. Icon is a plain string.
    script = str(folder / "start.sh")
    arg = "".join("\\" + c if c in '\\"`$' else c for c in script)
    arg = arg.replace("\\", "\\\\").replace("%", "%%")
    icon = str(folder / icon_name).replace("\\", "\\\\")
    return (
        "[Desktop Entry]\nType=Application\nName=Quest Air Bridge\n"
        "Comment=Manage the D-Link DWA-F18 hotspot\n"
        "Comment[de]=Hotspot der D-Link DWA-F18 verwalten\n"
        "X-QuestAirBridge-Managed=1\nTerminal=false\nCategories=Network;\n"
        f'Icon={icon}\nExec=/bin/sh "{arg}"\n'
    ).encode("utf-8")


def register(remove=False) -> bool:
    path = menu_path()
    expected = menu_entry()
    current = preferences._read(path)
    # Only migrate an exact match for our previous launcher in this folder.
    if current not in (None, expected, menu_entry("quest.ico")):
        raise ValueError("Another launcher already exists")

    if remove:
        # Autostart is independent of the menu. Leave other installations alone.
        ours = preferences.autostart_mode() in ("normal", "minimized")
        if ours:
            preferences.set_autostart("off")
        if current is not None:
            if preferences._read(path) != current:
                raise OSError("Launcher changed")
            path.unlink()
        return ours or current is not None

    if current == expected:
        return False
    for name in ("app.py", "start.sh", "quest-48.png", "quest-256.png"):
        if not stat.S_ISREG(preferences._APP.with_name(name).lstat().st_mode):
            raise ValueError("Unexpected application file")
    # Avoid hiding a system launcher with the same desktop ID.
    for base in (os.environ.get("XDG_DATA_DIRS") or "/usr/local/share:/usr/share").split(os.pathsep):
        if Path(base).is_absolute():
            try:
                (Path(base) / ENTRY).lstat()
            except FileNotFoundError:
                continue
            raise ValueError("A system launcher already exists")
    preferences._write(path, current, expected)
    return True


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    actions = parser.add_mutually_exclusive_group()
    actions.add_argument("--remove", action="store_true",
                         help="Remove this folder's menu and autostart entries")
    actions.add_argument("--remove-package-autostart", action="store_true",
                         help="Remove only this user's Debian package autostart entry")
    args = parser.parse_args()
    if sys.platform != "linux" or os.geteuid() == 0:
        print("Bitte unter Linux ohne sudo ausführen. / Run on Linux without sudo.", file=sys.stderr)
        return 2
    try:
        changed = (preferences.remove_package_autostart() if args.remove_package_autostart
                   else register(args.remove))
    except (OSError, ValueError, RuntimeError) as error:
        print("Menüeintrag prüfen. / Check the menu entry.", error, file=sys.stderr)
        return 1
    if not changed:
        print("Keine Änderung nötig. / No changes needed.")
    elif args.remove_package_autostart:
        print("Paket-Autostart entfernt. / Removed the package's autostart entry.")
    elif args.remove:
        print("Eigene Einträge entfernt. / Removed this folder's entries.")
    else:
        print("Quest Air Bridge im Menü verfügbar. Diesen Ordner behalten.")
        print("Quest Air Bridge is in the menu. Keep this folder in place.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
