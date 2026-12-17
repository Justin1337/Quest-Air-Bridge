"""Use isolated XDG directories. No user settings or desktop session required."""
import os
from pathlib import Path, PurePosixPath
import stat
import tempfile
import unittest
from unittest.mock import patch

import preferences as prefs


class PreferenceTests(unittest.TestCase):
    def setUp(self):
        sandbox = tempfile.TemporaryDirectory(prefix="qab-prefs-")
        self.addCleanup(sandbox.cleanup)
        self.home = Path(sandbox.name)
        self.base = self.home / "config"
        self.system = self.home / "system"
        self.desktop = self.base / "autostart/quest-air-bridge.desktop"
        self.language = self.base / "quest-air-bridge/language"
        self.last = self.base / "quest-air-bridge/last-autostart-mode"
        self.app = self.home / "Test Folder 100% $app" / "app.py"
        self.app.parent.mkdir()
        self.app.touch()
        self.launcher = self.app.with_name("start.sh")
        self.launcher.touch()
        env = {"XDG_CONFIG_HOME": str(self.base), "XDG_CONFIG_DIRS": str(self.system)}
        for stub in (patch.dict(os.environ, env), patch.object(Path, "home", return_value=self.home),
                     patch.object(prefs, "_APP", self.app)):
            stub.start()
            self.addCleanup(stub.stop)

    def test_reads_and_off_do_not_create_files(self):
        self.assertEqual(prefs.load_language(), "de")
        self.assertEqual(prefs.autostart_mode(), "off")
        self.assertEqual(prefs.last_autostart_mode(), "normal")
        prefs.set_autostart("off")
        self.assertFalse(self.base.exists())

    def test_language_switch_and_permissions(self):
        for lang in ("en", "en", "de"):
            prefs.save_language(lang)
            self.assertEqual(prefs.load_language(), lang)
        if os.name == "posix":
            self.assertEqual(stat.S_IMODE(self.language.stat().st_mode), 0o600)
            self.assertEqual(stat.S_IMODE(self.language.parent.stat().st_mode), 0o700)
        self.assertFalse(self.desktop.exists())

    def test_invalid_inputs(self):
        for lang in ("EN", "fr", "de\n", None):
            with self.assertRaises(ValueError):
                prefs.save_language(lang)
        for mode in ("external", "yes", "normal\n", None):
            with self.assertRaises(ValueError):
                prefs.set_autostart(mode)
        self.assertFalse(self.base.exists())

    def test_relative_xdg_falls_back_to_home(self):
        with patch.dict(os.environ, XDG_CONFIG_HOME="relative"):
            prefs.save_language("en")
            self.assertEqual(prefs.load_language(), "en")
            self.assertTrue((self.home / ".config/quest-air-bridge/language").is_file())
        self.assertEqual(prefs.load_language(), "de")

    def test_no_home_directory(self):
        with patch.dict(os.environ, XDG_CONFIG_HOME=""), patch.object(Path, "home", side_effect=RuntimeError):
            self.assertEqual(prefs.load_language(), "de")
            self.assertEqual(prefs.autostart_mode(), "external")
            self.assertEqual(prefs.last_autostart_mode(), "normal")
            with self.assertRaises(OSError):
                prefs.save_language("en")
            with self.assertRaises(OSError):
                prefs.set_autostart("normal")

    def test_failed_replace_preserves_previous_language(self):
        prefs.save_language("de")
        with patch.object(os, "replace", side_effect=OSError("test")):
            with self.assertRaises(OSError):
                prefs.save_language("en")
        self.assertEqual(prefs.load_language(), "de")
        self.assertEqual(list(self.language.parent.iterdir()), [self.language])

    def test_autostart_lifecycle(self):
        for mode in ("normal", "minimized", "minimized", "normal"):
            prefs.set_autostart(mode)
            self.assertEqual(prefs.autostart_mode(), mode)
            data = self.desktop.read_text(encoding="utf-8")
            self.assertIn("X-QuestAirBridge-Managed=1\n", data)
            self.assertIn('Exec=/bin/sh "', data)
            self.assertIn('start.sh"', data)
            self.assertIn("Test Folder 100%% ", data)
            self.assertEqual(data.endswith('" --minimized\n'), mode == "minimized")
            if os.name == "posix":
                self.assertEqual(stat.S_IMODE(self.desktop.stat().st_mode), 0o600)
        prefs.set_autostart("off")
        self.assertFalse(self.desktop.exists())
        self.assertFalse(self.language.exists())

    def test_last_mode_survives_turning_autostart_off(self):
        for mode in ("minimized", "normal"):
            prefs.set_autostart(mode)
            self.assertEqual(prefs.last_autostart_mode(), mode)
            self.assertEqual(self.last.read_bytes(), (mode + "\n").encode())
            prefs.set_autostart("off")
            self.assertEqual(prefs.autostart_mode(), "off")
            self.assertEqual(prefs.last_autostart_mode(), mode)
            if os.name == "posix":
                self.assertEqual(stat.S_IMODE(self.last.stat().st_mode), 0o600)
            self.assertFalse(self.desktop.exists())

    def test_legacy_modes_are_read_only_until_changed(self):
        self.desktop.parent.mkdir(parents=True)
        for mode in ("normal", "minimized"):
            entry = prefs._entry(mode, legacy=True)
            self.assertIn(b'Exec=/usr/bin/python3 -B "', entry)
            self.assertIn(b'app.py"', entry)
            self.desktop.write_bytes(entry)
            self.assertEqual(prefs.autostart_mode(), mode)
            self.assertEqual(prefs.last_autostart_mode(), mode)
            self.assertEqual(self.desktop.read_bytes(), entry)
            self.assertFalse(self.last.exists())
            prefs.set_autostart("off")
            self.assertFalse(self.desktop.exists())

    def test_confirming_legacy_mode_upgrades_to_shell_launcher(self):
        self.desktop.parent.mkdir(parents=True)
        self.desktop.write_bytes(prefs._entry("minimized", legacy=True))
        prefs.set_autostart("minimized")
        self.assertEqual(self.desktop.read_bytes(), prefs._entry("minimized"))
        self.assertIn(b'start.sh" --minimized\n', self.desktop.read_bytes())
        prefs.set_autostart("off")
        self.assertEqual(prefs.last_autostart_mode(), "minimized")

    def test_edited_or_unrelated_legacy_entries_are_preserved(self):
        self.desktop.parent.mkdir(parents=True)
        with patch.object(prefs, "_APP", self.home / "other/app.py"):
            other = prefs._entry("normal", legacy=True)
        for entry in (other, prefs._entry("minimized", legacy=True) + b"Hidden=true\n"):
            self.desktop.write_bytes(entry)
            self.assert_external()
            self.assertEqual(self.desktop.read_bytes(), entry)
            self.assertFalse(self.last.exists())

    def test_missing_launcher_never_breaks_existing_registration(self):
        self.desktop.parent.mkdir(parents=True)
        entry = prefs._entry("normal", legacy=True)
        self.desktop.write_bytes(entry)
        self.launcher.unlink()
        with self.assertRaises(FileNotFoundError):
            prefs.set_autostart("minimized")
        self.assertEqual(self.desktop.read_bytes(), entry)
        self.assertFalse(self.last.exists())
        prefs.set_autostart("off")
        self.assertFalse(self.desktop.exists())

    def test_corrupt_last_mode_is_preserved(self):
        self.last.parent.mkdir(parents=True)
        self.last.write_bytes(b"foreign")
        self.assertEqual(prefs.last_autostart_mode(), "normal")
        prefs.set_autostart("minimized")
        self.assertEqual(prefs.last_autostart_mode(), "minimized")
        prefs.set_autostart("off")
        self.assertEqual(self.last.read_bytes(), b"foreign")
        self.assertEqual(prefs.last_autostart_mode(), "normal")

    def test_desktop_escaping(self):
        # Pure paths also exercise Linux filenames forbidden on Windows.
        app = PurePosixPath('/tmp/quest %U `test` "$name" \\file/app.py')
        with patch.object(prefs, "_APP", app):
            command = prefs._entry("normal").decode().splitlines()[-1]
            legacy = prefs._entry("normal", legacy=True).decode().splitlines()[-1]
        slash = "\\" * 2
        escaped = f'%%U {slash}`test{slash}` {slash}"{slash}$name{slash}" {slash}{slash}file'
        self.assertEqual(command, f'Exec=/bin/sh "/tmp/quest {escaped}/start.sh"')
        self.assertEqual(legacy, f'Exec=/usr/bin/python3 -B "/tmp/quest {escaped}/app.py"')
        for bad in ("./app.py", "/tmp/quest\nHidden=true/app.py"):
            with patch.object(prefs, "_APP", PurePosixPath(bad)), self.assertRaises(ValueError):
                prefs._entry("normal")

    def assert_external(self):
        self.assertEqual(prefs.autostart_mode(), "external")
        for mode in ("normal", "minimized", "off"):
            with self.assertRaises((ValueError, OSError)):
                prefs.set_autostart(mode)

    def test_foreign_or_modified_entry_is_preserved(self):
        self.desktop.parent.mkdir(parents=True)
        for content in (b"", b"\xff", b"[Desktop Entry]\nExec=other\n",
                        prefs._entry("normal") + b"Hidden=true\n"):
            self.desktop.write_bytes(content)
            self.assert_external()
            self.assertEqual(self.desktop.read_bytes(), content)

    def test_another_installation_is_external(self):
        prefs.set_autostart("normal")
        with patch.object(prefs, "_APP", self.home / "other/app.py"):
            self.assert_external()
        self.assertEqual(prefs.autostart_mode(), "normal")

    def test_system_wide_entry_is_not_shadowed(self):
        path = self.system / "autostart" / self.desktop.name
        path.parent.mkdir(parents=True)
        path.write_bytes(b"system")
        self.assert_external()
        self.assertEqual(path.read_bytes(), b"system")
        self.assertFalse(self.base.exists())

    def test_corrupt_language_file_is_preserved(self):
        self.language.parent.mkdir(parents=True)
        self.language.write_bytes(b"unknown")
        self.assertEqual(prefs.load_language(), "de")
        with self.assertRaises(ValueError):
            prefs.save_language("en")
        self.assertEqual(self.language.read_bytes(), b"unknown")

    def test_first_write_does_not_replace_an_incoming_entry(self):
        method = "rename" if os.name == "nt" else "link"
        publish = getattr(os, method)

        def another_writer(src, dst):
            Path(dst).write_bytes(b"external")
            publish(src, dst)

        with patch.object(os, method, another_writer), self.assertRaises(FileExistsError):
            prefs.set_autostart("normal")
        self.assertEqual(self.desktop.read_bytes(), b"external")
        self.assertEqual(list(self.desktop.parent.iterdir()), [self.desktop])

    def test_changed_during_update_or_disable(self):
        prefs.set_autostart("normal")
        original = prefs._current

        def changed(path):
            prior = original(path)
            path.write_bytes(b"external")
            return prior

        for mode in ("minimized", "off"):
            self.desktop.write_bytes(prefs._entry("normal"))
            with patch.object(prefs, "_current", changed), self.assertRaises(OSError):
                prefs.set_autostart(mode)
            self.assertEqual(self.desktop.read_bytes(), b"external")
            self.assertEqual(list(self.desktop.parent.iterdir()), [self.desktop])

    def test_hard_link_is_preserved(self):
        prefs.set_autostart("normal")
        original = Path.lstat

        def linked(path):
            info = original(path)
            if path != self.desktop:
                return info
            return os.stat_result((*info[:3], 2, *info[4:]))

        with patch.object(Path, "lstat", linked):
            self.assert_external()
        self.assertEqual(prefs.autostart_mode(), "normal")

    def test_symlink_is_preserved(self):
        self.desktop.parent.mkdir(parents=True)
        other = self.home / "other"
        other.write_bytes(prefs._entry("normal"))
        try:
            self.desktop.symlink_to(other)
        except OSError:
            # Some Windows test runners cannot create symlinks.
            with patch.object(Path, "lstat", self.symlink_lstat(self.desktop)):
                self.assert_external()
        else:
            self.assert_external()
            self.assertTrue(self.desktop.is_symlink())
        self.assertEqual(other.read_bytes(), prefs._entry("normal"))

    @staticmethod
    def symlink_lstat(target):
        original = Path.lstat

        def lstat(path):
            if path == target:
                return os.stat_result((stat.S_IFLNK,) + (0,) * 9)
            return original(path)
        return lstat

    def test_redirected_parent_is_rejected(self):
        with patch.object(Path, "lstat", self.symlink_lstat(self.base)):
            self.assert_external()
            self.assertEqual(prefs.load_language(), "de")
            with self.assertRaises(ValueError):
                prefs.save_language("en")
        self.assertFalse(self.base.exists())


if __name__ == "__main__":
    unittest.main()
