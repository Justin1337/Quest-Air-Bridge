"""Inspect isolated builds and simulated user profiles. Never install a package."""
from email.parser import BytesParser
import gzip
import hashlib
import io
import os
from pathlib import Path, PurePosixPath
import shutil
import subprocess
import sys
import tarfile
import tempfile
import unittest
from unittest.mock import Mock, patch

import build_deb
import install
import preferences


def _archives(package):
    """Parse common ar independently of the builder, including odd-size padding."""
    data = io.BytesIO(package)
    if data.read(8) != b"!<arch>\n":
        raise ValueError("ar magic")
    entries = {}
    while header := data.read(60):
        if len(header) != 60 or header[58:] != b"\x60\n":
            raise ValueError("ar header")
        name, _, uid, gid, mode, size = header[:58].split()
        if name in entries or int(uid) or int(gid) or int(mode, 8) != 0o100644:
            raise ValueError("ar metadata")
        entries[name] = data.read(int(size))
        if len(entries[name]) != int(size) or (int(size) % 2 and data.read(1) != b"\n"):
            raise ValueError("ar length")
    return entries


class PackageTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        folder = tempfile.TemporaryDirectory(prefix="qab-deb-")
        cls.addClassCleanup(folder.cleanup)
        cls.root = Path(folder.name)
        cls.package = build_deb.build(cls.root)
        cls.members = _archives(cls.package.read_bytes())

    def contents(self, archive=b"data.tar.gz"):
        files = {}
        with tarfile.open(fileobj=io.BytesIO(self.members[archive]), mode="r:gz") as stream:
            seen = set()
            for entry in stream:
                self.assertTrue(entry.name.startswith("./"))
                name = entry.name[2:]
                self.assertNotIn(name, seen)
                self.assertNotIn("..", PurePosixPath(name).parts)
                self.assertFalse(PurePosixPath(name).is_absolute())
                seen.add(name)
                self.assertEqual((entry.uid, entry.gid), (0, 0))
                self.assertTrue(entry.isdir() or entry.isfile())
                executable = entry.isdir() or name == "usr/bin/quest-air-bridge"
                self.assertEqual(entry.mode, 0o755 if executable else 0o644)
                if entry.isfile():
                    files[name] = stream.extractfile(entry).read()
        return files

    def test_release_identity_and_control(self):
        self.assertEqual(list(self.members), [b"debian-binary", b"control.tar.gz", b"data.tar.gz"])
        self.assertEqual(self.members[b"debian-binary"], b"2.0\n")
        control = self.contents(b"control.tar.gz")
        self.assertEqual(set(control), {"control", "md5sums"})
        fields = BytesParser().parsebytes(control["control"])
        self.assertEqual(fields["Package"], "quest-air-bridge")
        self.assertEqual(fields["Architecture"], "all")
        self.assertEqual(self.package.name, f"quest-air-bridge_{fields['Version']}_all.deb")
        self.assertIn(f"VERSION={fields['Version']}\n", build_deb._read("start.sh").decode())
        self.assertGreater(int(fields["Installed-Size"]), 0)
        self.assertEqual(fields["Recommends"], "python3-qrcode")
        self.assertEqual(set(fields["Depends"].split(", ")), {
            "python3 (>= 3.10)", "python3-gi", "gir1.2-gtk-3.0", "gir1.2-gdkpixbuf-2.0",
            "librsvg2-common", "iproute2", "iw", "network-manager", "wpasupplicant", "dnsmasq-base",
        })
        expected = [f"{hashlib.md5(data, usedforsecurity=False).hexdigest()}  {name}"
                    for name, data in sorted(self.contents().items())]
        self.assertEqual(control["md5sums"].decode().splitlines(), expected)

    def test_only_runtime_files_and_documentation(self):
        files = self.contents()
        for path in files:
            self.assertTrue(path.startswith(("usr/share/", "usr/bin/")))
            self.assertNotIn(b"\r", files[path] if path.endswith((".py", ".sh", ".desktop")) else b"")
        installed = {name.split("/")[-1] for name in files if name.startswith("usr/share/quest-air-bridge/")}
        self.assertEqual(installed, {
            "app.py", "controller.py", "details.py", "model.py", "nm_session.py", "panel.py",
            "performance.py", "preferences.py", "probe.py", "quest-48.png", "start.sh", "style.css",
            "traffic_view.py", "tray.py", "widgets.py",
        })
        self.assertEqual(files["usr/share/doc/quest-air-bridge/copyright"], build_deb._read("LICENSE"))
        self.assertTrue(gzip.decompress(files["usr/share/doc/quest-air-bridge/changelog.gz"]))
        self.assertTrue(gzip.decompress(files["usr/share/man/man1/quest-air-bridge.1.gz"]))
        for path, data in files.items():
            if path.endswith(".py") or path.startswith("usr/bin/"):
                compile(data, path, "exec")

    def test_menu_command_and_icons(self):
        files = self.contents()
        menu = files["usr/share/applications/io.github.Justin1337.QuestAirBridge.desktop"].decode()
        self.assertIn("Comment[de]=", menu)
        self.assertIn("Comment=", menu)
        self.assertIn("Exec=/usr/bin/quest-air-bridge", menu.splitlines())
        self.assertIn("Icon=quest-air-bridge", menu.splitlines())
        for size in (48, 256):
            image = files[f"usr/share/icons/hicolor/{size}x{size}/apps/quest-air-bridge.png"]
            self.assertEqual(image, build_deb._read(f"quest-{size}.png"))
            self.assertEqual(image[16:24], size.to_bytes(4, "big") * 2)

    def test_portable_source_crlf_and_unrelated_files_do_not_change_package(self):
        source = self.root / "source copy"
        source.mkdir()
        for name in (*build_deb.RUNTIME, "quest-256.png", "LICENSE"):
            data = build_deb._read(name)
            (source / name).write_bytes(data if name.endswith(".png") else data.replace(b"\n", b"\r\n"))
        (source / "private.txt").write_bytes(b"exclude")
        with patch.object(build_deb, "ROOT", source):
            other = build_deb.build(self.root / "second")
            self.assertEqual(other.read_bytes(), self.package.read_bytes())
            (source / "start.sh").write_bytes(b"VERSION=unknown\n")
            with self.assertRaises(ValueError):
                build_deb.build(other.parent)
            self.assertEqual(other.read_bytes(), self.package.read_bytes())

    def test_system_validators_if_available(self):
        if shutil.which("dpkg-deb"):
            fields = subprocess.check_output(["dpkg-deb", "-f", self.package, "Package"], text=True)
            self.assertEqual(fields.strip(), "quest-air-bridge")
            subprocess.run(["dpkg-deb", "-c", self.package], check=True, stdout=subprocess.DEVNULL)
        if shutil.which("desktop-file-validate"):
            menu = self.root / Path(build_deb.DESKTOP).name
            menu.write_bytes(self.contents()[build_deb.DESKTOP])
            subprocess.run(["desktop-file-validate", menu], check=True)

    def test_launcher_without_gui_or_user_data(self):
        source = self.contents()["usr/bin/quest-air-bridge"]
        self.assertTrue(source.startswith(b"#!/usr/bin/python3 -IB\n"))
        app, prefs = Mock(), Mock()
        for uid, args, expected in (
                (0, ["--help"], 0), (0, ["--version"], 0), (0, [], 1),
                (0, ["--remove-autostart"], 1), (1000, ["--remove-autostart"], 0),
                (1000, ["--minimized"], None)):
            with (self.subTest(uid=uid, args=args), patch("builtins.print"),
                  patch.dict(sys.modules, {"app": app, "preferences": prefs}),
                  patch.object(sys, "path", list(sys.path)),
                  patch.object(sys, "argv", ["quest-air-bridge", *args]),
                  patch.object(os, "geteuid", return_value=uid, create=True)):
                app.reset_mock()
                prefs.reset_mock()
                if expected is None:
                    exec(source, {})
                    app.main.assert_called_once_with()
                else:
                    with self.assertRaises(SystemExit) as result:
                        exec(source, {})
                    self.assertEqual(bool(result.exception.code), bool(expected))
                    app.main.assert_not_called()
                self.assertEqual(prefs.remove_package_autostart.called, uid > 0 and args == ["--remove-autostart"])


class CoexistenceTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory(prefix="qab-switch-")
        self.addCleanup(folder.cleanup)
        home = Path(folder.name)
        self.path = home / "config/autostart/quest-air-bridge.desktop"
        self.package = home / "system/app.py"
        self.launcher = home / "system/quest-air-bridge"
        self.portable = home / "portable/app.py"
        for path in (self.package, self.portable, self.launcher, self.portable.with_name("start.sh")):
            path.parent.mkdir(exist_ok=True)
            path.touch()
        for stub in (patch.dict(os.environ, XDG_CONFIG_HOME=str(home / "config"),
                                XDG_CONFIG_DIRS=str(home / "etc"), XDG_DATA_HOME=str(home / "data")),
                     patch.object(preferences, "_PACKAGE_APP", self.package),
                     patch.object(preferences, "_PACKAGE_LAUNCHER", self.launcher),
                     patch.object(preferences, "_APP", self.package)):
            stub.start()
            self.addCleanup(stub.stop)

    def test_package_access_and_removal(self):
        preferences.save_language("en")
        for mode in ("normal", "minimized"):
            preferences.set_autostart(mode)
            entry = self.path.read_text(encoding="utf-8")
            self.assertIn(f"TryExec={self.launcher}\n", entry)
            self.assertEqual(entry.endswith(" --minimized\n"), mode == "minimized")
            self.assertEqual(preferences.autostart_mode(), mode)
            self.assertTrue(preferences.remove_package_autostart())
            self.assertFalse(self.path.exists())
            self.assertFalse(preferences.remove_package_autostart())
            self.assertEqual(preferences.last_autostart_mode(), mode)
            self.assertEqual(preferences.load_language(), "en")

    def test_foreign_portable_and_modified_entries_are_never_removed(self):
        with patch.object(preferences, "_APP", self.portable):
            preferences.set_autostart("minimized")
        for entry in (self.path.read_bytes(), b"foreign", preferences._entry("normal") + b"Hidden=true\n"):
            self.path.write_bytes(entry)
            self.assertEqual(preferences.autostart_mode(), "external")
            with self.assertRaises(ValueError):
                preferences.set_autostart("normal")
            self.assertFalse(preferences.remove_package_autostart())
            self.assertEqual(self.path.read_bytes(), entry)

    def test_switch_after_removal_does_not_duplicate_login(self):
        preferences.set_autostart("normal")
        original = self.path.read_bytes()
        with patch.object(preferences, "_APP", self.portable):
            self.assertEqual(preferences.autostart_mode(), "external")
            self.assertFalse(install.register(remove=True))
            self.launcher.unlink()
            self.assertEqual(preferences.autostart_mode(), "off")
            self.assertEqual(self.path.read_bytes(), original)
            preferences.set_autostart("minimized")
            self.assertEqual(preferences.autostart_mode(), "minimized")
            self.assertNotIn(b"TryExec=", self.path.read_bytes())
        self.launcher.touch()
        self.assertEqual(preferences.autostart_mode(), "external")
        self.assertFalse(preferences.remove_package_autostart())

    def test_cleanup_after_package_removal(self):
        preferences.set_autostart("minimized")
        self.launcher.unlink()
        with (patch.object(preferences, "_APP", self.portable), patch.object(sys, "platform", "linux"),
              patch.object(sys, "argv", ["install.py", "--remove-package-autostart"]),
              patch.object(install, "os", Mock(geteuid=lambda: 1000)), patch("builtins.print")):
            self.assertEqual(install.main(), 0)
        self.assertFalse(self.path.exists())


if __name__ == "__main__":
    unittest.main()
