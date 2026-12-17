"""Offline UI checks. No GTK, D-Bus, Wi-Fi, clipboard or files."""
from dataclasses import replace
import unittest
from unittest.mock import patch

from model import State, Traffic, credentials_error, new_key, state_text, wifi_code
from probe import Snapshot


READY = Snapshot(0, interface="wltest", channels=(36, 44), region="set", uplink=True)
# In a separate passive probe an already running AP can be reported as occupied.
AP = replace(READY, code=20, ap=True, channel=36, clients=1, ipv4=True)
OWN = State(AP, own=True, confirmed=True)


def de(german, english):
    return german


def en(german, english):
    return english


class CredentialsTests(unittest.TestCase):
    def test_ssid_bound_is_in_utf8_bytes(self):
        for name in ("Q", "ä" * 16, "🎧" * 8, "Q" * 32):
            self.assertEqual(credentials_error(name, "abcdefgh"), "")
        for name in ("", "  ", "Q" * 33, "ä" * 16 + "x", "Q\nB", "Q\x00B"):
            self.assertEqual(credentials_error(name, "abcdefgh"), "ssid")

    def test_printable_ascii_password_limits(self):
        for key in ("1" * 8, "x" * 63, " Xy 23 ~"):
            self.assertEqual(credentials_error("Q", key), "")
        for key in ("", "x" * 7, "x" * 64, "abcdefg\n", "a" * 7 + "ü", "\x7f" * 9):
            self.assertEqual(credentials_error("Q", key), "password")

    def test_generator_produces_a_usable_key(self):
        with patch("model.secrets.choice", side_effect=lambda alphabet: alphabet[0]) as choice:
            key = new_key()
        self.assertEqual(len(key), 20)
        self.assertEqual(choice.call_count, len(key))
        self.assertFalse(credentials_error("Q", key))

    def test_wifi_payload_preserves_unicode_and_spaces(self):
        self.assertEqual(wifi_code("VR für Gäste", " abcdefg "),
                         "WIFI:T:WPA;S:VR für Gäste;P: abcdefg ;;")

    def test_wifi_payload_escapes_all_delimiters_in_both_fields(self):
        self.assertEqual(wifi_code('Q;a:b,"\\', 'abcdefgh":;,\\'),
                         r'WIFI:T:WPA;S:Q\;a\:b\,\"\\;P:abcdefgh\"\:\;\,\\;;')

    def test_wifi_payload_does_not_inject_extra_fields(self):
        self.assertEqual(wifi_code("Q;P:spoof;H:true", "12;S:test"),
                         r"WIFI:T:WPA;S:Q\;P\:spoof\;H\:true;P:12\;S\:test;;")

    def test_rejected_input_is_not_repeated_in_error(self):
        for name, key in (("INVALID\nNAME", "test-value"), ("Private", "short")):
            with self.assertRaises(ValueError) as raised:
                wifi_code(name, key)
            self.assertEqual(str(raised.exception), "credentials")


class StateTests(unittest.TestCase):
    def test_ready_requires_free_target_and_channel(self):
        self.assertTrue(State(READY).ready)
        self.assertFalse(State(READY, own=True).ready)
        for changes in ({"channels": ()}, {"interface": ""}, {"region": "unknown"}, {"ap": True}):
            self.assertFalse(State(replace(READY, **changes)).ready)
        for code in (-1, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 21, 99):
            self.assertFalse(State(replace(READY, code=code)).ready)
        self.assertFalse(State(replace(READY, channels=(149,))).ready)
        self.assertFalse(State(READY, failure="stop").ready)

    def test_local_only_is_explicit(self):
        local = State(replace(READY, code=19, uplink=False))
        self.assertTrue(local.ready)
        self.assertFalse(local.online)
        self.assertIn("lokal", state_text(local, de)[0].lower())
        self.assertIn("internet", state_text(local, en)[1].lower())
        self.assertEqual(state_text(local, de)[2], "warning")

    def test_online_requires_ownership_nm_confirmation_ap_and_ipv4(self):
        self.assertTrue(OWN.online)
        self.assertFalse(OWN.ready)
        self.assertFalse(replace(OWN, own=False).online)
        self.assertFalse(replace(OWN, confirmed=False).online)
        for changes in ({"ipv4": False}, {"ipv4": None}, {"ap": False}):
            self.assertFalse(replace(OWN, probe=replace(AP, **changes)).online)

    def test_inconsistent_ap_snapshot_never_enables_qr(self):
        for changes in ({"channel": 1}, {"channel": 40}, {"channels": ()},
                        {"code": 18}, {"code": 21}, {"interface": ""}):
            self.assertFalse(replace(OWN, probe=replace(AP, **changes)).online)
        self.assertFalse(replace(OWN, failure="stop").online)
        self.assertTrue(replace(OWN, probe=replace(AP, code=19, uplink=False)).online)

    def test_stop_warning_has_priority_over_an_old_lease(self):
        state = replace(OWN, failure="stop")
        title, text, tone = state_text(state, en)
        self.assertIn("Stop", text)
        self.assertEqual(tone, "warning")
        self.assertNotEqual(title, state_text(OWN, en)[0])

    def test_foreign_ap_is_never_startable(self):
        foreign = State(AP)
        self.assertFalse(foreign.ready)
        self.assertFalse(foreign.online)
        self.assertIn("hotspot", state_text(foreign, en)[0].lower())
        self.assertEqual(state_text(foreign, de)[2], "warning")

    def test_pending_is_distinct_from_confirmed(self):
        pending = replace(OWN, confirmed=False)
        self.assertNotEqual(state_text(pending, en)[0], state_text(OWN, en)[0])
        self.assertEqual(state_text(pending, de)[2], "warning")

    def test_operation_takes_priority_over_previous_confirmation(self):
        for op in ("start", "stop", "close"):
            heading, _, style = state_text(OWN, en, operation=op)
            self.assertNotEqual(heading, state_text(OWN, en)[0])
            self.assertEqual(style, "warning")

    def test_unknown_zero_and_connected_clients_are_different(self):
        for tr in (de, en):
            messages = set()
            for count in (None, 0, 1):
                state = replace(OWN, probe=replace(AP, clients=count))
                self.assertTrue(state.online)
                title, message, style = state_text(state, tr)
                self.assertEqual(style, "accent")
                self.assertEqual(title, state_text(OWN, tr)[0])
                messages.add(message)
            self.assertEqual(len(messages), 3)

    def test_validation_messages(self):
        ready = State(READY)
        name = state_text(ready, en, invalid="ssid")
        key = state_text(ready, en, invalid="password")
        self.assertNotEqual(name[0], key[0])
        self.assertIn("32", name[1])
        self.assertIn("63", key[1])
        self.assertEqual(name[2], "warning")
        self.assertEqual(key[2], "warning")

    def test_world_regulatory_restriction(self):
        for reason in ("mixed", "no_ir"):
            blocked = State(replace(READY, code=16, channels=(), region="world", reason=reason))
            self.assertFalse(blocked.ready)
            self.assertIn("00", state_text(blocked, de)[1])
            self.assertIn("00", state_text(blocked, en)[1])

    def test_private_diagnostics_are_not_rendered(self):
        for code in ("adapter", "radio", "permission", "unavailable", "busy", "route",
                     "channel", "timeout", "lost", "credentials", "stop", "activation", "PRIVATE"):
            state = State(replace(READY, interface="PRIVATE"), failure=code)
            for tr in (de, en):
                title, text, style = state_text(state, tr)
                self.assertTrue(title and text)
                self.assertNotIn("PRIVATE", title + text)
                self.assertEqual(style, "warning")

    def test_diagnostic_labels_are_translated(self):
        for code in (-1, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20, 21):
            state = State(Snapshot(code))
            self.assertNotEqual(state_text(state, de)[0], state_text(state, en)[0])
            self.assertEqual(state_text(state, en)[2], "warning")


class TrafficTests(unittest.TestCase):
    def setUp(self):
        self.graph = Traffic()

    def sample(self, now, outgoing, incoming, active=True):
        self.graph.update(replace(AP, ap=active, tx_bytes=outgoing, rx_bytes=incoming), now=now)

    def test_decimal_megabits_and_direction(self):
        self.sample(0, 100, 200)
        self.assertFalse(self.graph.samples)
        self.sample(2, 2_500_100, 500_200)
        self.assertEqual(list(self.graph.samples), [(10.0, 2.0)])

    def test_short_interval_is_skipped_without_losing_bytes(self):
        self.sample(0, 0, 0)
        self.sample(.1, 500_000, 250_000)
        self.assertFalse(self.graph.samples)
        self.sample(1, 1_000_000, 500_000)
        self.assertEqual(list(self.graph.samples), [(8.0, 4.0)])

    def test_no_interpolation_through_missing_data_or_disconnected_radio(self):
        for missing in ((None, 200, True), (100, None, True), (100, 200, False)):
            self.graph = Traffic()
            self.sample(0, 0, 0)
            self.sample(1, *missing)
            self.sample(2, 900_000, 800_000)
            self.assertFalse(self.graph.samples)
            self.sample(3, 900_000, 800_000)
            self.assertEqual(list(self.graph.samples), [(0.0, 0.0)])

    def test_counter_reset_and_long_pause_rebase(self):
        self.sample(0, 500_000, 800_000)
        self.sample(2, 400_000, 900_000)
        self.sample(32, 500_000, 950_000)
        self.assertFalse(self.graph.samples)
        self.assertFalse(self.graph.times)
        self.sample(33, 1_500_000, 1_450_000)
        self.assertEqual(list(self.graph.samples), [(8.0, 4.0)])
        self.assertEqual(list(self.graph.times), [33])

    def test_history_keeps_only_last_sixty_samples(self):
        self.assertEqual(len(self.graph.times), 0)
        for i in range(62):
            self.sample(i, 125_000 * (i * (i + 1) // 2), 0)
        self.assertEqual(len(self.graph.samples), 60)
        self.assertEqual(list(self.graph.times), list(range(2, 62)))
        self.assertAlmostEqual(self.graph.samples[0][0], 2.0)
        self.assertAlmostEqual(self.graph.samples[-1][0], 61.0)

    def test_measurement_gap_is_not_counted_as_a_slow_sample(self):
        self.sample(0, 0, 0)
        self.sample(7, 42, 42)
        self.assertFalse(self.graph.samples)
        self.sample(8, 125042, 42)
        self.assertEqual(list(self.graph.samples), [(1.0, 0.0)])
        self.assertEqual(list(self.graph.times), [8])
        self.assertEqual(self.graph.window(8)[1], [(22, 29)])

    def test_weighted_average_clips_oldest_interval_and_includes_measured_zero(self):
        for item in ((16, 22, 10, 20), (22, 25, 2, 4), (27, 30, 0, 6), (48, 50, 5, 7)):
            self.graph.add_interval(*item)
        intervals, gaps, means = self.graph.window(50)
        self.assertEqual(intervals[0], (0, 2, 10, 20))
        self.assertEqual(intervals[-1], (28, 30, 5, 7))
        self.assertEqual(gaps, [(5, 7), (10, 28)])
        self.assertEqual(means, (3.6, 8.4))  # 10 measured seconds out of 30
        self.assertEqual(self.graph.current(50), (5, 7))

    def test_missing_read_invalidates_rate_until_second_good_counter(self):
        self.sample(0, 0, 0)
        self.sample(1, 125000, 250000)
        self.sample(1.25, None, 300000)
        self.assertIsNone(self.graph.current(1.25))
        self.assertEqual(self.graph.window(1.25)[1], [(29.75, 30)])
        self.sample(1.5, 9000000, 10000000)
        self.assertIsNone(self.graph.current(1.5))
        self.sample(2, 9000000, 10000000)
        self.assertEqual(self.graph.current(2), (0, 0))
        self.assertEqual(self.graph.window(2)[1], [(29, 29.5)])
        self.assertAlmostEqual(self.graph.window(2)[2][0], 1 / 1.5)

    def test_reset_in_short_recheck_rebases_immediately(self):
        self.sample(0, 0, 0)
        self.sample(1, 125000, 250000)
        self.sample(1.125, 10, 20)
        self.assertIsNone(self.graph.current(1.125))
        self.sample(1.625, 250010, 125020)
        self.assertEqual(self.graph.current(1.625), (4, 2))
        _, gaps, means = self.graph.window(1.625)
        self.assertEqual(gaps, [(29.375, 29.5)])
        self.assertEqual(means, (2, 2))

    def test_expiry_while_waiting_for_worker_and_frozen_history_after_stop(self):
        self.graph.add_interval(0, 3, 10, 1)
        self.assertEqual(self.graph.current(9), (10, 1))
        self.assertIsNone(self.graph.current(9.01))
        self.assertFalse(self.graph.window(9)[1])
        self.assertEqual(self.graph.window(10)[1], [(23, 30)])
        self.assertEqual(self.graph.window(33), ([], [(0, 30)], (None, None)))
        self.assertEqual(self.graph.window(100, live=False), ([(27, 30, 10, 1)], [], (10, 1)))

    def test_gap_before_first_interval_does_not_count_time_before_session(self):
        self.assertEqual(self.graph.window(0), ([], [], (None, None)))
        self.sample(5, 0, 0)
        self.assertFalse(self.graph.window(6)[1])
        self.graph.mark_gap(7)
        self.sample(8, 10, 20)
        self.sample(9, 125010, 250020)
        self.assertEqual(self.graph.window(9), ([(29, 30, 1, 2)], [(26, 29)], (1, 2)))

    def test_fast_measurements_keep_full_window_beyond_last_sixty_readings(self):
        for n in range(120):
            self.graph.add_interval(n / 4, (n + 1) / 4, 8 if n < 60 else 2, 0)
        self.assertEqual(len(self.graph.samples), 60)
        self.assertEqual(self.graph.window(30)[1:], ([], (5, 0)))

    def test_invalid_or_overlapping_intervals_cannot_distort_the_average(self):
        self.graph.add_interval(1, 4, 1, 2)
        for item in ((3, 5, 10, 0), (4, 4, 0, 0), (4, 5, -1, 0), (4, 5, 0, float("nan"))):
            with self.assertRaises(ValueError):
                self.graph.add_interval(*item)
        self.assertEqual(self.graph.window(4), ([(27, 30, 1, 2)], [], (1, 2)))


if __name__ == "__main__":
    unittest.main()
