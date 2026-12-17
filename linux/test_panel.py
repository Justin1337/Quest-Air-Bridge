"""Exercise the status icon protocol without a display, D-Bus service or radio."""
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

try:
    import gi
except ImportError:
    gi = None
else:
    import panel


@unittest.skipIf(gi is None, "Requires PyGObject")
class PanelTests(unittest.TestCase):
    def setUp(self):
        self.owner = SimpleNamespace(
            tr=lambda de, en: en, minimized=True, closing=False,
            tray_actions=Mock(), restore=Mock(), panel_changed=Mock())
        self.icon = panel.Panel(self.owner)
        self.icon.attached = True
        self.addCleanup(self.icon.stop)

    def test_menu_exposes_no_radio_controls(self):
        reply = self.icon._reply(panel._MENU, "GetLayout", (0, -1, []))
        version, (_, _, children) = reply.unpack()
        self.assertEqual(version, 1)
        self.assertEqual([row[1]["label"] for row in children],
                         ["Open quick menu", "Restore window"])
        self.assertEqual(self.icon._reply(panel._MENU, "GetLayout", (0, 0, [])).unpack()[1][2], [])

    def test_actions_are_limited_to_windows(self):
        with patch.object(panel.GLib, "idle_add", lambda action, arg: action(arg)):
            self.icon._reply(panel._ITEM, "Activate", (0, 0))
            self.icon._reply(panel._MENU, "Event", (2, "clicked", 0, 0))
            self.icon._reply(panel._MENU, "Event", (2, "hovered", 0, 0))
            self.icon._reply(panel._MENU, "Event", (3, "clicked", 0, 0))
        self.owner.tray_actions.assert_called_once_with(None)
        self.owner.restore.assert_called_once_with()

    def test_late_clicks_are_ignored(self):
        self.owner.minimized = False
        self.icon._action(1)
        self.owner.minimized = self.owner.closing = True
        self.icon._action(2)
        self.owner.closing = False
        self.icon.stop()
        self.icon._action(1)
        self.owner.tray_actions.assert_not_called()
        self.owner.restore.assert_not_called()

    def test_watcher_without_panel_cannot_hide_window(self):
        self.icon.host = ":1.31"
        self.icon.registered = True
        link = Mock()
        link.call_finish.return_value.unpack.return_value = (False,)
        self.icon._checked(link, None, self.icon.revision)
        self.assertFalse(self.icon.attached)
        self.owner.panel_changed.assert_called_once_with(self.icon)
        link.call_finish.return_value.unpack.return_value = (True,)
        self.icon._vanished()
        self.icon._checked(link, None, self.icon.revision - 1)
        self.assertFalse(self.icon.attached)

    def test_network_order_and_padded_rows(self):
        pixbuf = Mock()
        pixbuf.get_width.return_value = 1
        pixbuf.get_height.return_value = 2
        pixbuf.get_n_channels.return_value = 3
        pixbuf.get_rowstride.return_value = 4
        pixbuf.get_pixels.return_value = bytes([1, 2, 3, 0, 4, 5, 6])
        width, height, data = panel._pixmap(pixbuf).unpack()[0]
        self.assertEqual((width, height), (1, 2))
        self.assertEqual(bytes(data), bytes([255, 1, 2, 3, 255, 4, 5, 6]))
