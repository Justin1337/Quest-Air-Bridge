"""Deterministic, offline lease tests. Every D-Bus operation uses a fake client."""
import threading
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, patch

import performance as perf


class FakeClient(perf._Client):
    """Use the real method names, signatures, signal handling and close routine."""
    def __init__(self):
        self._owner = ":1.43"
        self._watch = None
        self._link = Mock()
        self._link.is_closed.return_value = False
        self._link.signal_subscribe.return_value = 23
        self._gio = SimpleNamespace(DBusSignalFlags=SimpleNamespace(NONE=0))
        self.released = threading.Event()
        self.props = {
            "Profiles": [{"Profile": "balanced"}, {"Profile": "performance"}],
            "ActiveProfile": "balanced", "ActiveProfileHolds": [], "PerformanceDegraded": "",
        }
        self.calls = []
        self.cookie = 71
        self.change_profile = True
        self.failure = None

    def _call(self, interface, method, signature, args):
        self.calls.append((method, signature, args))
        if self.failure == method:
            raise OSError("offline")
        if method == "GetAll" and interface == perf._PROPS:
            return (self.props,)
        assert interface == perf._SERVICE
        if method == "HoldProfile":
            profile, reason, app = args
            if self.change_profile:
                self.props["ActiveProfile"] = profile
            self.props["ActiveProfileHolds"].append(
                {"Profile": profile, "Reason": reason, "ApplicationId": app})
            return (self.cookie,)
        if method == "ReleaseProfile":
            self.props["ActiveProfileHolds"].clear()
            return ()
        raise AssertionError("Unexpected write")

    def calls_for(self, name):
        return [row for row in self.calls if row[0] == name]

    def manual_switch(self):
        self._link.signal_subscribe.call_args.args[-1]()


class PerformanceTests(unittest.TestCase):
    def setUp(self):
        self.client = FakeClient()
        factory = patch.object(perf, "_Client", return_value=self.client)
        self.factory = factory.start()
        self.addCleanup(factory.stop)
        self.mode = perf.PerformanceMode()

    def tearDown(self):
        self.assertTrue(all(method in {"GetAll", "HoldProfile", "ReleaseProfile"}
                            for method, *_ in self.client.calls))

    def test_idle_without_bus(self):
        self.assertFalse(self.mode.active())
        self.assertTrue(self.mode.disable())
        self.factory.assert_not_called()

    def test_missing_service(self):
        self.factory.side_effect = OSError()
        self.assertFalse(self.mode.supported())
        self.assertFalse(self.mode.enable())
        self.assertFalse(self.mode.active())

    def test_capability_is_read_only(self):
        self.assertTrue(self.mode.supported())
        self.assertEqual(self.client.calls, [("GetAll", "(s)", (perf._SERVICE,))])
        self.client._link.close_sync.assert_called_once()

    def test_missing_performance(self):
        self.client.props["Profiles"] = [{"Profile": "balanced"}]
        self.assertFalse(self.mode.enable())
        self.assertFalse(self.client.calls_for("HoldProfile"))

    def test_unsupported_properties(self):
        del self.client.props["ActiveProfileHolds"]
        self.assertFalse(self.mode.supported())

    def test_performance_without_our_hold_is_off(self):
        self.client.props["ActiveProfile"] = "performance"
        self.assertFalse(self.mode.active())
        self.assertTrue(self.mode.disable())
        self.factory.assert_not_called()

    def test_idempotent_lifecycle(self):
        self.assertTrue(self.mode.enable())
        self.assertTrue(self.mode.active())
        self.assertTrue(self.mode.supported())
        self.assertTrue(self.mode.enable())
        self.assertEqual(self.client.calls_for("HoldProfile"), [
            ("HoldProfile", "(sss)", ("performance", perf._REASON, "quest-air-bridge"))])
        self.assertTrue(self.mode.disable())
        self.assertTrue(self.mode.disable())
        self.assertFalse(self.mode.active())
        self.assertEqual(self.client.calls_for("ReleaseProfile"), [("ReleaseProfile", "(u)", (71,))])
        self.client._link.signal_unsubscribe.assert_called_once_with(23)
        self.client._link.close_sync.assert_called_once()

    def test_fresh_sender_after_disabling(self):
        second = FakeClient()
        second.cookie = 5
        self.factory.side_effect = [self.client, second]
        for _ in range(2):
            self.assertTrue(self.mode.enable())
            self.assertTrue(self.mode.disable())
        self.assertEqual(second.calls_for("ReleaseProfile"), [("ReleaseProfile", "(u)", (5,))])

    def test_existing_saver_has_priority(self):
        self.client.props["ActiveProfileHolds"] = [{"Profile": "power-saver"}]
        self.assertFalse(self.mode.enable())
        self.assertFalse(self.client.calls_for("HoldProfile"))

    def test_saver_preempts_no_automatic_resume(self):
        self.assertTrue(self.mode.enable())
        self.client.props["ActiveProfile"] = "power-saver"
        self.assertFalse(self.mode.active())
        self.client.props["ActiveProfile"] = "performance"
        self.assertFalse(self.mode.active())
        self.assertEqual(len(self.client.calls_for("ReleaseProfile")), 1)
        self.assertEqual(len(self.client.calls_for("HoldProfile")), 1)

    def test_degraded(self):
        self.client.props["PerformanceDegraded"] = "high-operating-temperature"
        self.assertFalse(self.mode.enable())
        self.assertFalse(self.client.calls_for("HoldProfile"))

    def test_signal_wins_over_stale_properties(self):
        self.assertTrue(self.mode.enable())
        self.client.manual_switch()
        self.assertFalse(self.mode.active())
        self.assertFalse(self.client.calls_for("ReleaseProfile"))

    def test_hold_disappears_even_without_signal_dispatch(self):
        self.assertTrue(self.mode.enable())
        self.client.props["ActiveProfileHolds"] = []
        self.assertFalse(self.mode.active())
        self.assertFalse(self.client.calls_for("ReleaseProfile"))

    def test_foreign_instance(self):
        self.client.props["ActiveProfileHolds"] = [
            {"Profile": "performance", "ApplicationId": perf._APP, "Reason": perf._REASON}]
        self.assertFalse(self.mode.enable())
        self.assertFalse(self.client.calls_for("HoldProfile"))
        self.assertFalse(self.client.calls_for("ReleaseProfile"))

    def test_unconfirmed_profile(self):
        self.client.change_profile = False
        self.assertFalse(self.mode.enable())
        self.assertTrue(self.client.calls_for("ReleaseProfile"))

    def test_invalid_cookie(self):
        self.client.cookie = -1
        self.assertFalse(self.mode.enable())
        self.assertFalse(self.client.calls_for("ReleaseProfile"))
        self.client._link.close_sync.assert_called_once()

    def test_acquisition_timeout_closes_sender(self):
        self.client.failure = "HoldProfile"
        self.assertFalse(self.mode.enable())
        self.client._link.close_sync.assert_called_once()

    def test_daemon_gone(self):
        self.assertTrue(self.mode.enable())
        self.client.failure = "GetAll"
        self.assertFalse(self.mode.active())
        self.assertFalse(self.client.calls_for("ReleaseProfile"))
        self.client._link.close_sync.assert_called_once()

    def test_release_failure_does_not_claim_success(self):
        self.assertTrue(self.mode.enable())
        self.client.failure = "ReleaseProfile"
        self.assertFalse(self.mode.disable())
        self.client._link.close_sync.assert_called_once()

    def test_request_pinned_to_original_service(self):
        mock = self.client
        mock._gio.DBusCallFlags = SimpleNamespace(NO_AUTO_START=2)
        mock._variant = lambda signature, args: (signature, args)
        mock._link.call_sync.return_value.unpack.return_value = ()
        super(FakeClient, mock)._call(perf._SERVICE, "ReleaseProfile", "(u)", (71,))
        args = mock._link.call_sync.call_args.args
        self.assertEqual(args[:5], (":1.43", perf._PATH, perf._SERVICE, "ReleaseProfile", ("(u)", (71,))))
        self.assertEqual(args[6], 2)


if __name__ == "__main__":
    unittest.main()
