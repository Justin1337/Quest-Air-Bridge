#!/usr/bin/env python3
"""GTK integration test. Run with xvfb-run, without a radio or root access."""
from dataclasses import replace
import os
from pathlib import Path
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

from app import Window
from gi.repository import Gdk, Gtk
from model import State
from probe import Snapshot
import details


class Fixture:
    """Keep all operations in memory, including delayed start and stop."""
    def __init__(self):
        self.off = Snapshot(0, "test0", 5000, (36,), "set", uplink=True, driver_bound=True)
        self.on = replace(self.off, code=20, ap=True, ipv4=True, channel=36, clients=1)
        self.events = []

    def run(self, action, _args=()):
        self.events.append(action)
        if action == "start":
            time.sleep(.04)
            return State(self.on, own=True, confirmed=True), ""
        return State(self.off), ""


class Desktop(unittest.TestCase):
    def setUp(self):
        # A failed GTK callback normally only logs an error. Make it fail the test.
        self.errors = []
        self.enter_patch(patch.object(sys, "excepthook",
                                      lambda kind, *_: self.errors.append(kind.__name__)))
        config = tempfile.TemporaryDirectory()
        self.addCleanup(config.cleanup)
        self.enter_patch(patch.dict(os.environ, XDG_CONFIG_HOME=config.name,
                                   XDG_CONFIG_DIRS=str(Path(config.name) / "system")))
        self.backend = Fixture()
        self.window = Window(self.backend)
        self.addCleanup(self.close_window)
        self.idle()

    def enter_patch(self, context):
        context.start()
        self.addCleanup(context.stop)

    def idle(self):
        end = time.monotonic() + 10
        while time.monotonic() < end:
            while Gtk.events_pending():
                Gtk.main_iteration_do(False)
            self.assertFalse(self.errors)
            if not self.window.operation or self.window.closed:
                return
            time.sleep(.01)
        self.fail("Window did not return to idle")

    def close_window(self):
        if not self.window.closed:
            self.window.close_request()
            self.idle()
        self.assertTrue(self.window.closed)

    def test_language_and_mask(self):
        w = self.window
        self.assertEqual((w.icon.get_width(), w.icon.get_height()), (48, 48))
        self.assertEqual(w.lang, "de")
        self.assertTrue(w.start.get_sensitive())
        w.reveal.set_active(True)
        self.assertTrue(w.password.get_visibility())
        event = Gdk.Event.new(Gdk.EventType.KEY_PRESS)
        event.keyval = Gdk.KEY_Escape
        w.key_pressed(None, event)
        self.assertFalse(w.password.get_visibility())
        w.reveal.set_active(True)
        w.secret_until = time.monotonic() - 1
        w.tick()
        self.assertFalse(w.password.get_visibility())
        original = w.password.get_text()
        for language in ("en", "de"):
            w.reveal.set_active(True)
            w.languages[language].clicked()
            self.idle()
            self.assertEqual(w.lang, language)
            self.assertFalse(w.password.get_visibility())
            self.assertTrue(w.password.get_text() == original)
        w.reveal.set_active(True)
        w.menu_button.clicked()
        self.assertFalse(w.password.get_visibility())
        self.assertFalse(w.drawer.qr.get_sensitive())

    def test_confirmed_only(self):
        w = self.window
        w.start.clicked()
        self.idle()
        self.assertTrue(w.state.online)
        self.assertFalse(w.ssid.get_editable())
        self.assertFalse(w.password.get_editable())
        w.menu_button.clicked()
        d = w.drawer
        if details.qrcode:
            d.qr.clicked()
            self.assertIsNotNone(d.canvas.get_pixbuf())
            w.hide_secrets()
            self.assertIsNone(d.canvas.get_pixbuf())
            d.qr.clicked()
            w.secret_until = time.monotonic() - 1
            w.tick()
            self.assertIsNone(d.matrix)
            d.qr.clicked()
        w.state = replace(w.state, confirmed=False)
        w.render()
        self.assertIsNone(d.matrix)
        self.assertFalse(d.qr.get_sensitive())
        w.hide_details()
        w.stop.clicked()
        self.idle()
        self.assertTrue(w.start.get_sensitive() and w.ssid.get_editable())

    def test_stop_and_close_take_priority(self):
        w = self.window
        w.start.clicked()
        w.stop.clicked()
        self.idle()
        self.assertEqual(self.backend.events[-2:], ["start", "stop"])
        self.assertFalse(w.state.own)
        w.start.clicked()
        w.close_request()
        self.idle()
        self.assertTrue(w.closed)
        self.assertEqual(self.backend.events[-2:], ["start", "close"])


if __name__ == "__main__":
    unittest.main()
