"""Per-user desktop preferences. Reading preferences never creates files."""
import os
from pathlib import Path
import stat
import tempfile


_APP = Path(__file__).absolute().with_name("app.py")
_PACKAGE_APP = Path("/usr/share/quest-air-bridge/app.py")
_PACKAGE_LAUNCHER = Path("/usr/bin/quest-air-bridge")
_DESKTOP = Path("autostart/quest-air-bridge.desktop")
_LANGUAGE = Path("quest-air-bridge/language")
_LAST_START = Path("quest-air-bridge/last-autostart-mode")
_MODES = ("normal", "minimized")


def _config() -> Path:
    root = Path(os.environ.get("XDG_CONFIG_HOME", ""))
    if root.is_absolute():
        return root
    try:
        return Path.home() / ".config"
    except RuntimeError as error:
        raise OSError("Home directory unavailable") from error


def _directory(folder: Path, create=False) -> bool:
    # Do not let a symlink in a parent redirect our writes to a different tree.
    if ".." in folder.parts or not folder.is_absolute():
        raise ValueError("Invalid configuration path")
    for path in (*reversed(folder.parents), folder):
        try:
            info = path.lstat()
        except FileNotFoundError:
            if not create:
                return False
            path.mkdir(mode=0o700)
            info = path.lstat()
        if not stat.S_ISDIR(info.st_mode):
            raise ValueError("Unexpected configuration directory")
    return True


def _read(path: Path) -> bytes | None:
    if not _directory(path.parent):
        return None
    try:
        info = path.lstat()
    except FileNotFoundError:
        return None
    if (not stat.S_ISREG(info.st_mode) or info.st_nlink != 1
            or (hasattr(os, "geteuid") and info.st_uid != os.geteuid())):
        raise ValueError("Unexpected configuration file")
    flags = os.O_RDONLY | getattr(os, "O_NOFOLLOW", 0) | getattr(os, "O_NONBLOCK", 0)
    with os.fdopen(os.open(path, flags), "rb") as stream:
        if not os.path.samestat(info, os.fstat(stream.fileno())):
            raise OSError("Configuration file changed")
        # A longer file cannot match an entry created by this module.
        return stream.read(32768)


def _write(path: Path, old: bytes | None, data: bytes) -> None:
    if old == data:
        return
    _directory(path.parent, create=True)
    fd, temp = tempfile.mkstemp(prefix=".qab-", dir=path.parent)
    try:
        with os.fdopen(fd, "wb") as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        if _read(path) != old:
            raise OSError("Configuration file changed")
        if old is None:
            # Exclusive first publication: a concurrently created entry wins.
            if os.name == "nt":
                os.rename(temp, path)  # On Windows rename never replaces.
            else:
                os.link(temp, path)
        else:
            os.replace(temp, path)
    finally:
        Path(temp).unlink(missing_ok=True)


def load_language() -> str:
    try:
        return "en" if _read(_config() / _LANGUAGE) == b"en\n" else "de"
    except (OSError, ValueError):
        return "de"


def save_language(lang: str) -> None:
    if lang not in ("de", "en"):
        raise ValueError("Unsupported language")
    path = _config() / _LANGUAGE
    old = _read(path)
    if old not in (None, b"de\n", b"en\n"):
        raise ValueError("Unrecognized language file")
    _write(path, old, (lang + "\n").encode("ascii"))


def _package_entry(mode: str) -> bytes:
    # A missing launcher makes the entry inert after removal, even for users
    # who were logged out. Package management never edits their home folders.
    extra = " --minimized" if mode == "minimized" else ""
    return (
        "[Desktop Entry]\nType=Application\nName=Quest Air Bridge\n"
        "X-QuestAirBridge-Managed=1\nTerminal=false\n"
        f"TryExec={_PACKAGE_LAUNCHER}\nExec={_PACKAGE_LAUNCHER}{extra}\n"
    ).encode("utf-8")


def _entry(mode: str, *, legacy=False) -> bytes:
    if _APP == _PACKAGE_APP:
        return _package_entry(mode)
    # Earlier versions launched Python directly. Only recognize their exact
    # format for this installation, and use the validated launcher for new entries.
    command = "/usr/bin/python3 -B" if legacy else "/bin/sh"
    arg = str(_APP if legacy else _APP.with_name("start.sh"))
    if not _APP.is_absolute() or any(ord(c) < 32 or ord(c) == 127 for c in str(_APP)):
        raise ValueError("Invalid application path")
    # Desktop Entry Exec has two escaping layers, unlike shell quoting.
    arg = "".join("\\" + c if c in '\\"`$' else c for c in arg)
    arg = arg.replace("\\", "\\\\").replace("%", "%%")
    extra = " --minimized" if mode == "minimized" else ""
    return (
        "[Desktop Entry]\nType=Application\nName=Quest Air Bridge\n"
        "X-QuestAirBridge-Managed=1\nTerminal=false\n"
        f'Exec={command} "{arg}"{extra}\n'
    ).encode("utf-8")


def _current(path: Path) -> tuple[str, bytes | None]:
    data = _read(path)
    if data is not None:
        # Only an exact match for this installation belongs to us.
        for mode in _MODES:
            if data in (_entry(mode), _entry(mode, legacy=True)):
                return mode, data
        # A portable installation can reuse this slot on explicit opt-in
        # after package removal. Reading settings does not touch the entry.
        if data in (_package_entry("normal"), _package_entry("minimized")):
            try:
                _PACKAGE_LAUNCHER.lstat()
            except FileNotFoundError:
                return "off", data
        return "external", data
    # Do not shadow a system-wide entry of the same name.
    for root in (os.environ.get("XDG_CONFIG_DIRS") or "/etc/xdg").split(os.pathsep):
        if Path(root).is_absolute():
            try:
                (Path(root) / _DESKTOP).lstat()
            except FileNotFoundError:
                continue
            return "external", None
    return "off", None


def autostart_mode() -> str:
    try:
        return _current(_config() / _DESKTOP)[0]
    except (OSError, ValueError):
        return "external"


def last_autostart_mode() -> str:
    """Prefer the current entry, including installations predating the preference."""
    current = autostart_mode()
    if current in _MODES:
        return current
    try:
        return "minimized" if _read(_config() / _LAST_START) == b"minimized\n" else "normal"
    except (OSError, ValueError):
        return "normal"


def _remember_start(mode: str) -> None:
    # An unavailable preferences folder must not undo a successful registration
    # or replace a file we do not recognize.
    try:
        path = _config() / _LAST_START
        previous = _read(path)
        if previous in (None, b"normal\n", b"minimized\n"):
            _write(path, previous, (mode + "\n").encode("ascii"))
    except (OSError, ValueError):
        pass


def _unlink_entry(path: Path, expected: bytes) -> None:
    if _read(path) != expected:
        raise OSError("Autostart entry changed")
    path.unlink()


def remove_package_autostart() -> bool:
    """Allow a user to clean up their own exact entry even after apt removal."""
    path = _config() / _DESKTOP
    data = _read(path)
    if data not in (_package_entry("normal"), _package_entry("minimized")):
        return False
    _unlink_entry(path, data)
    return True


def set_autostart(mode: str) -> None:
    if mode not in ("off", *_MODES):
        raise ValueError("Unsupported autostart mode")
    path = _config() / _DESKTOP
    current, data = _current(path)
    if current == "external":
        raise ValueError("Autostart entry is managed externally")
    if mode == "off":
        if current == "off":
            return
        _unlink_entry(path, data)
    else:
        launcher = _PACKAGE_LAUNCHER if _APP == _PACKAGE_APP else _APP.with_name("start.sh")
        for source in (_APP, launcher):
            if not stat.S_ISREG(source.lstat().st_mode):
                raise ValueError("Unexpected application file")
        _write(path, data, _entry(mode))
        _remember_start(mode)
