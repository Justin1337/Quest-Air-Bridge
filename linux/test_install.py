"""Use only synthetic applications and private temporary XDG locations."""
import os
from pathlib import Path, PurePosixPath
import stat
import sys
import tempfile
import unittest
from unittest.mock import patch

import install
import preferences


class MenuTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="qab-menu-")
        self.addCleanup(temp.cleanup)
        self.home = Path(temp.name)
        self.data = self.home / "data"
        self.config = self.home / "cfg"
        self.system = self.home / "system"
        self.app = self.home / "VR 100% $test" / "app.py"
        self.app.parent.mkdir()
        for name in ("app.py", "start.sh", "quest-48.png", "quest-256.png"):
            self.app.with_name(name).write_bytes(b"fixture")
        self.menu = self.data / install.ENTRY
        self.auto = self.config / "autostart/quest-air-bridge.desktop"
        env = dict(XDG_CONFIG_HOME=str(self.config), XDG_CONFIG_DIRS=str(self.system),
                   XDG_DATA_HOME=str(self.data), XDG_DATA_DIRS=str(self.system))
        for context in (patch.dict(os.environ, env), patch.object(Path, "home", return_value=self.home),
                        patch.object(preferences, "_APP", self.app)):
            context.start()
            self.addCleanup(context.stop)

    def test_round_trip_and_idempotence(self):
        self.assertTrue(install.register())
        entry = self.menu.read_text(encoding="utf-8")
        self.assertIn("Name=Quest Air Bridge\n", entry)
        self.assertIn('Exec=/bin/sh "', entry)
        self.assertIn("100%% ", entry)
        self.assertIn('start.sh"\n', entry)
        self.assertFalse(self.config.exists())
        self.assertFalse(install.register())
        self.assertTrue(install.register(remove=True))
        self.assertFalse(install.register(remove=True))
        self.assertFalse(self.menu.exists())
        self.assertEqual(self.app.read_bytes(), b"fixture")

    def test_migrate_matching_icon_only(self):
        self.menu.parent.mkdir(parents=True)
        self.menu.write_bytes(install.menu_entry("quest.ico"))
        self.assertTrue(install.register())
        self.assertEqual(self.menu.read_bytes(), install.menu_entry())
        self.assertFalse(install.register())

    def test_autostart_kept_on_install_and_removed_on_request(self):
        for mode in ("normal", "minimized"):
            preferences.save_language("en")
            preferences.set_autostart(mode)
            before = self.auto.read_bytes()
            install.register()
            self.assertEqual(self.auto.read_bytes(), before)
            install.register(remove=True)
            self.assertFalse(self.auto.exists())
            self.assertEqual(preferences.load_language(), "en")

    def test_removal_without_menu_and_without_any_entries(self):
        self.assertFalse(install.register(remove=True))
        self.assertFalse(self.config.exists() or self.data.exists())
        preferences.set_autostart("minimized")
        self.assertTrue(install.register(remove=True))
        self.assertFalse(self.auto.exists())

    def test_foreign_autostart_survives(self):
        self.auto.parent.mkdir(parents=True)
        self.auto.write_bytes(b"from another package")
        install.register()
        install.register(remove=True)
        self.assertEqual(self.auto.read_bytes(), b"from another package")

    def test_edited_or_other_installation_survives(self):
        self.menu.parent.mkdir(parents=True)
        with patch.object(preferences, "_APP", self.home / "elsewhere/app.py"):
            other = install.menu_entry()
        for data in (b"", b"\xff", other, install.menu_entry() + b"Hidden=true\n"):
            self.menu.write_bytes(data)
            for remove in (False, True):
                with self.assertRaises(ValueError):
                    install.register(remove)
                self.assertEqual(self.menu.read_bytes(), data)

    def test_system_entry_not_shadowed(self):
        entry = self.system / install.ENTRY
        entry.parent.mkdir(parents=True)
        entry.write_bytes(b"system")
        with self.assertRaises(ValueError):
            install.register()
        self.assertFalse(self.menu.exists())
        self.assertEqual(entry.read_bytes(), b"system")

    def test_relative_xdg_defaults_to_home(self):
        for value in ("", "relative"):
            with patch.dict(os.environ, XDG_DATA_HOME=value):
                self.assertEqual(install.menu_path(), self.home / ".local/share" / install.ENTRY)
        with patch.dict(os.environ, XDG_DATA_HOME=str(self.home / ".." / "invalid")):
            with self.assertRaises(ValueError):
                install.register()

    def test_escape_exec_but_keep_icon_literal(self):
        app = PurePosixPath('/tmp/a %U "$test" `here` \\ b/app.py')
        with patch.object(preferences, "_APP", app):
            lines = install.menu_entry().decode().splitlines()
        self.assertIn('Icon=/tmp/a %U "$test" `here` \\\\ b/quest-256.png', lines)
        self.assertIn('Exec=/bin/sh "/tmp/a %%U \\\\"\\\\$test\\\\" \\\\`here\\\\` \\\\\\\\ b/start.sh"', lines)
        for bad in ("./app.py", "/tmp/bad\nExec=wrong/app.py"):
            with patch.object(preferences, "_APP", PurePosixPath(bad)), self.assertRaises(ValueError):
                install.menu_entry()

    def test_missing_source_preserves_menu_directory(self):
        self.app.with_name("start.sh").unlink()
        with self.assertRaises(FileNotFoundError):
            install.register()
        self.assertFalse(self.data.exists())

    def test_entry_changed_before_removal(self):
        install.register()
        original = preferences._read

        def changed(path):
            result = original(path)
            if path == self.menu:
                path.write_bytes(b"changed")
            return result

        with patch.object(preferences, "_read", changed), self.assertRaises(OSError):
            install.register(remove=True)
        self.assertEqual(self.menu.read_bytes(), b"changed")

    def test_symlink_preserved(self):
        self.menu.parent.mkdir(parents=True)
        target = self.home / "foreign"
        target.write_bytes(install.menu_entry())
        try:
            self.menu.symlink_to(target)
        except OSError:
            # Windows runners may lack the permission to create actual links.
            original = Path.lstat

            def linked(path):
                if path == self.menu:
                    return os.stat_result((stat.S_IFLNK,) + (0,) * 9)
                return original(path)

            stub = patch.object(Path, "lstat", linked)
            stub.start()
            self.addCleanup(stub.stop)
        for remove in (False, True):
            with self.assertRaises(ValueError):
                install.register(remove)
        self.assertTrue(stat.S_ISLNK(self.menu.lstat().st_mode))
        self.assertEqual(target.read_bytes(), install.menu_entry())

    def test_incoming_entry_survives_first_write(self):
        publish = preferences._write

        def changed(path, old, data):
            path.parent.mkdir(parents=True)
            path.write_bytes(b"arrived")
            publish(path, old, data)

        with patch.object(preferences, "_write", changed), self.assertRaises(OSError):
            install.register()
        self.assertEqual(self.menu.read_bytes(), b"arrived")

    def test_root_cli_rejected_before_registration(self):
        with (patch.object(sys, "platform", "linux"), patch.object(sys, "argv", ["install.py"]),
              patch.object(os, "geteuid", return_value=0, create=True),
              patch.object(install, "register") as register, patch("builtins.print")):
            self.assertEqual(install.main(), 2)
            register.assert_not_called()


if __name__ == "__main__":
    unittest.main()
