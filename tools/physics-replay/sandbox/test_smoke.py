"""Tests for smoke.py's offline check; tools/check.py runs them."""
import os
import tempfile
import unittest

import smoke

START_UP = "SimHost offline: kept off NetworkManager\nSimHost listening on 127.0.0.1:47610\n"


class OfflineCheckTest(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.smoke = smoke.Smoke("player", os.path.join(self.directory.name, "out"), None)

    def tearDown(self):
        self.smoke.log_handle.close()
        self.directory.cleanup()

    def check(self, text):
        path = os.path.join(self.directory.name, "unity.log")
        if text is not None:
            with open(path, "w", encoding="utf-8") as handle:
                handle.write(text)
        self.smoke.check_offline("player", path)
        return self.smoke.network_problems

    def test_an_offline_player_passes(self):
        self.assertEqual(self.check("Initialize engine\n" + START_UP + "Loaded level\n"), [])
        self.smoke.require_offline()

    def test_a_request_fails(self):
        problems = self.check(START_UP + "Curl error 6: Could not resolve: 27dc.playfabapi.com:443\n")
        self.assertEqual(len(problems), 1)
        self.assertIn("unity.log:3: Curl error 6", problems[0])
        with self.assertRaises(SystemExit):
            self.smoke.require_offline()

    def test_a_missing_log_fails(self):
        self.assertEqual(len(self.check(None)), 1)
        with self.assertRaises(SystemExit):
            self.smoke.require_offline()

    def test_an_empty_log_fails(self):
        self.assertEqual(len(self.check("")), 1)

    def test_a_log_without_the_start_up_lines_fails(self):
        self.assertEqual(len(self.check("Initialize engine\nSimHost listening on 127.0.0.1:47610\n")), 1)
        self.smoke.network_problems.clear()
        self.assertEqual(len(self.check("Initialize engine\nSimHost offline: kept off NetworkManager\n")), 1)

    def test_no_log_read_fails(self):
        with self.assertRaises(SystemExit):
            self.smoke.require_offline()


if __name__ == "__main__":
    unittest.main()
