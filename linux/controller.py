"""Serialized radio control. GTK only receives public state and fixed error codes."""
import time

import probe
from model import State, ap_confirmed
from nm_session import BridgeSession, SessionError
from performance import PerformanceMode


class Controller:
    def __init__(self):
        self.bridge = BridgeSession()
        self.boost = PerformanceMode()
        self._boost_possible = False
        self._boost_retry = 0
        self._failure = ""
        self._target = None
        self._uncertain = False

    def _end(self):
        # Never leave a performance hold behind after a failed start or lost AP.
        self._target = None
        self._uncertain = False
        try:
            self.bridge.stop()
        except Exception:
            self._failure = "stop"
        finally:
            released = self.boost.disable()
        return "" if released else "boost"

    @staticmethod
    def _snapshot():
        try:
            return probe.inspect()
        except (OSError, RuntimeError, ValueError):
            return probe.Snapshot(21)

    def _confirm(self, sample):
        if not self.bridge.is_active():
            return False
        if not self._target or (sample.interface and sample.interface != self._target[0]):
            raise SessionError("adapter")
        if sample.code == 18:
            raise SessionError("route")
        if sample.code == 16 or (sample.ap and sample.channel and
                (sample.channel != self._target[1] or sample.channel not in sample.channels)):
            raise SessionError("channel")
        if ap_confirmed(sample):
            self._uncertain = False
            return True
        # The AP may have become active during the passive sample. Allow one
        # fresh check without marking it online or hiding the Stop button.
        if self._uncertain:
            raise SessionError("ipv4" if sample.ap and sample.ipv4 is not True else "lost")
        self._uncertain = True
        return False

    def run(self, action, args=()):
        # All calls, including cleanup, share one dedicated worker thread.
        if action == "close":
            warning = self._end()
            return None, "stop" if self._failure == "stop" else warning
        if action in ("start", "stop", "refresh"):
            self._failure = ""
        confirmed = False
        warning = ""
        try:
            if action == "stop":
                warning = self._end()
            elif action == "start" and not self.bridge.owns_session():
                if len(args) != 4:
                    raise SessionError("credentials")
                self.bridge.start(*args)
                # Retain interface and channel only, never SSID or password.
                self._target = (args[0], args[3])
                self._uncertain = False
                if not self.bridge.owns_session():
                    raise SessionError("activation")
            elif action == "boost":
                if len(args) != 1 or type(args[0]) is not bool:
                    warning = "boost"
                elif not (self.boost.enable() if args[0] else self.boost.disable()):
                    warning = "boost"
            snapshot = self._snapshot()
            # The USB driver can briefly withhold iw data after a confirmed stop.
            # Retry once on the worker without hiding a persistent error.
            if action == "stop" and not self._failure and snapshot.code == 14:
                time.sleep(1)
                snapshot = self._snapshot()
            if action != "stop" and self.bridge.owns_session():
                confirmed = self._confirm(snapshot)
            elif self._target is not None:
                raise SessionError("lost")
        except SessionError as exc:
            self._failure = exc.code
            warning = self._end() or warning
            snapshot = self._snapshot()
        now = time.monotonic()
        if now >= self._boost_retry or action == "refresh":
            self._boost_possible = self.boost.supported()
            self._boost_retry = now + 60
        return State(snapshot, self.bridge.owns_session(), confirmed, self._failure,
                     self.boost.active(), self._boost_possible), warning
