"""Offline controller tests using in-memory NM, radio and power doubles."""
from dataclasses import replace
import unittest
from unittest.mock import patch

import controller
from nm_session import SessionError
from probe import Snapshot


READY = Snapshot(0, interface="wltest", channels=(36, 40), region="set", uplink=True)
AP = replace(READY, code=20, ap=True, channel=36, clients=0, ipv4=True)
ARGS = (READY.interface, "NeverReported", "DummyTestValue", 36)


class FakeBridge:
    def __init__(self):
        self.own = False
        self.confirmed = True
        self.start_error = self.poll_error = self.stop_error = None
        self.starts = self.stops = 0

    def owns_session(self):
        return self.own

    def start(self, *args):
        self.starts += 1
        if self.start_error:
            raise self.start_error
        self.own = True

    def is_active(self):
        if self.poll_error:
            self.own = False
            raise self.poll_error
        return self.own and self.confirmed

    def stop(self):
        if self.own:
            self.stops += 1
            self.own = False
        if self.stop_error:
            raise self.stop_error


class FakePower:
    def __init__(self):
        self.held = False
        self.release_ok = True
        self.checks = 0

    def supported(self):
        self.checks += 1
        return True

    def enable(self):
        self.held = True
        return True

    def disable(self):
        self.held = False
        return self.release_ok

    def active(self):
        return self.held


class ControllerTests(unittest.TestCase):
    def setUp(self):
        self.radio, self.power = FakeBridge(), FakePower()
        for module, name, return_value in (
            (controller, "BridgeSession", self.radio), (controller, "PerformanceMode", self.power),
            (controller.probe, "inspect", READY),
        ):
            stub = patch.object(module, name, return_value=return_value)
            self.addCleanup(stub.stop)
            mock = stub.start()
            if name == "inspect":
                self.inspect = mock
        self.ctrl = controller.Controller()

    def start(self, sample=AP):
        self.inspect.return_value = sample
        return self.ctrl.run("start", ARGS)[0]

    def test_idle_observation_is_read_only(self):
        self.inspect.return_value = AP
        state, warning = self.ctrl.run("refresh")
        self.assertFalse(state.own or state.online or warning)
        self.assertEqual(self.radio.starts, 0)
        self.assertEqual(self.radio.stops, 0)
        self.assertFalse(self.power.held)

    def test_start_requires_nm_confirmation(self):
        self.radio.confirmed = False
        state = self.start()
        self.assertTrue(state.own)
        self.assertFalse(state.confirmed or state.online)
        self.radio.confirmed = True
        self.assertTrue(self.ctrl.run("poll")[0].online)
        self.assertNotIn(ARGS[1], repr(vars(self.ctrl)))
        self.assertNotIn(ARGS[2], repr(vars(self.ctrl)))

    def test_duplicate_start_does_not_replace_session(self):
        self.assertTrue(self.start().online)
        self.assertTrue(self.start().online)
        self.assertEqual(self.radio.starts, 1)
        self.assertEqual(self.radio.stops, 0)

    def test_local_session_without_an_uplink(self):
        self.assertTrue(self.start(replace(AP, code=19, uplink=False)).online)

    def test_missing_ipv4_gets_one_fresh_sample(self):
        state = self.start(replace(AP, ipv4=None))
        self.assertTrue(state.own)
        self.assertFalse(state.online or state.confirmed)
        self.inspect.return_value = AP
        self.assertTrue(self.ctrl.run("poll")[0].online)

    def test_missing_ipv4_repeated(self):
        self.power.held = True
        self.start(replace(AP, ipv4=False))
        state, _ = self.ctrl.run("poll")
        self.assertFalse(state.own or state.performance or state.online)
        self.assertEqual(state.failure, "ipv4")
        self.assertEqual(self.radio.stops, 1)

    def test_temporary_probe_failure_does_not_kill_session(self):
        self.start()
        self.inspect.side_effect = [OSError(), AP]
        state, _ = self.ctrl.run("poll")
        self.assertTrue(state.own)
        self.assertFalse(state.online)
        self.assertTrue(self.ctrl.run("poll")[0].online)

    def test_another_channel_even_if_legal(self):
        self.start()
        self.power.held = True
        self.inspect.return_value = replace(AP, channel=40)
        state, _ = self.ctrl.run("poll")
        self.assertFalse(state.online or state.own or state.performance)
        self.assertEqual(state.failure, "channel")
        self.assertEqual(self.radio.stops, 1)

    def test_wrong_interface(self):
        state = self.start(replace(AP, interface="other"))
        self.assertFalse(state.own)
        self.assertEqual(state.failure, "adapter")

    def test_target_default_route(self):
        state = self.start(replace(AP, code=18))
        self.assertFalse(state.own or state.online)
        self.assertEqual(state.failure, "route")

    def test_blocked_channel(self):
        state = self.start(replace(AP, code=16, channels=()))
        self.assertFalse(state.own or state.online)
        self.assertEqual(state.failure, "channel")

    def test_failed_start_releases_prior_hold(self):
        self.ctrl.run("boost", (True,))
        self.radio.start_error = SessionError("permission")
        state = self.start(READY)
        self.assertFalse(state.own or state.performance)
        self.assertEqual(state.failure, "permission")
        self.assertEqual(self.ctrl.run("poll")[0].failure, "permission")
        self.assertEqual(self.ctrl.run("refresh")[0].failure, "")

    def test_lost_lease_releases_hold(self):
        self.start()
        self.power.held = True
        self.radio.poll_error = SessionError("lost")
        state, _ = self.ctrl.run("poll")
        self.assertFalse(state.own or state.performance)
        self.assertEqual(state.failure, "lost")

    def test_disappearing_lease_releases_hold(self):
        self.start()
        self.power.held = True
        self.radio.own = False
        state, _ = self.ctrl.run("poll")
        self.assertFalse(state.own or state.performance)
        self.assertEqual(state.failure, "lost")

    def test_stop_releases_pending_hold(self):
        self.radio.confirmed = False
        self.start()
        self.ctrl.run("boost", (True,))
        state, _ = self.ctrl.run("stop")
        self.assertFalse(state.own or state.performance)
        self.assertEqual(self.radio.stops, 1)

    def test_driver_settles_after_stop(self):
        self.start()
        self.inspect.side_effect = [Snapshot(14), READY]
        with patch.object(controller.time, "sleep") as pause:
            state, _ = self.ctrl.run("stop")
        pause.assert_called_once_with(1)
        self.assertTrue(state.ready)
        self.assertEqual(self.radio.stops, 1)

    def test_driver_error_after_retry_is_visible(self):
        self.start()
        self.inspect.side_effect = [Snapshot(14), Snapshot(14)]
        with patch.object(controller.time, "sleep") as pause:
            state, _ = self.ctrl.run("stop")
        pause.assert_called_once_with(1)
        self.assertFalse(state.ready)
        self.assertEqual(state.probe.code, 14)

    def test_stop_failure_is_never_hidden_by_probe_retry(self):
        self.start()
        self.radio.stop_error = SessionError("stop")
        self.inspect.return_value = Snapshot(14)
        with patch.object(controller.time, "sleep") as pause:
            state, _ = self.ctrl.run("stop")
        pause.assert_not_called()
        self.assertEqual(state.failure, "stop")

    def test_unconfirmed_stop_warns_and_releases_hold(self):
        self.start()
        self.power.held = True
        self.radio.stop_error = SessionError("stop")
        self.inspect.return_value = READY
        state, _ = self.ctrl.run("stop")
        self.assertFalse(state.ready or state.online or state.performance)
        self.assertEqual(state.failure, "stop")

    def test_unconfirmed_power_release_warns(self):
        self.start()
        self.power.held = True
        self.power.release_ok = False
        self.assertEqual(self.ctrl.run("stop")[1], "boost")

    def test_close_releases_both_even_on_stop_exception(self):
        self.start()
        self.power.held = True
        self.radio.stop_error = RuntimeError("private detail")
        self.assertEqual(self.ctrl.run("close"), (None, "stop"))
        self.assertFalse(self.power.held)

    def test_malformed_boost_action_preserves_session(self):
        self.start()
        state, warning = self.ctrl.run("boost")
        self.assertTrue(state.online)
        self.assertFalse(state.performance)
        self.assertEqual(warning, "boost")

    def test_poll_does_not_probe_power_capability_each_time(self):
        self.ctrl.run("refresh")
        self.ctrl.run("poll")
        self.ctrl.run("poll")
        self.assertEqual(self.power.checks, 1)


if __name__ == "__main__":
    unittest.main()
