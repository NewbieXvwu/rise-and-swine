"""Tests for smoke.py's offline check; tools/check.py runs them."""
import os
import tempfile
import threading
import time
import unittest
from unittest import mock

import player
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


class ExitedProcess:
    """A player that has quit for a restart."""
    pid = 0

    def wait(self, timeout=None):
        return 0

    def poll(self):
        return 0


class RunningProcess:
    """A player that runs until the supervisor ends it."""
    pid = 0

    def __init__(self):
        self.ended = threading.Event()

    def wait(self, timeout=None):
        self.ended.wait(timeout)
        return 0

    def poll(self):
        return 0 if self.ended.is_set() else None

    def terminate(self):
        self.ended.set()


class StopDuringRestartTest(unittest.TestCase):
    """The smoke stops a player while the host restarts it (run 48600240554)."""

    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.smoke = smoke.Smoke("player", os.path.join(self.directory.name, "out"),
                                 os.path.join(self.directory.name, "slots"))
        root = os.path.join(self.directory.name, "slot")
        os.makedirs(root)
        self.player = self.smoke.start("guides-1")
        self.player.root = root
        # The player that served the last attempt started up and quit for a restart.
        self.write(START_UP)
        self.player.process = ExitedProcess()
        with open(self.player.state_path, "w", encoding="utf-8") as handle:
            handle.write("restart\n")
        self.listen = threading.Event()

    def tearDown(self):
        self.smoke.log_handle.close()
        self.directory.cleanup()

    def write(self, text):
        with open(self.player.unity_log_path, "w", encoding="utf-8") as handle:
            handle.write(text)

    def spawn(self):
        # The restarted player has logged that it is offline, not yet its port.
        os.replace(self.player.unity_log_path, self.player.unity_log_path + ".previous")
        self.write("Initialize engine\nSimHost offline: kept off NetworkManager\n")
        self.player.process = RunningProcess()

    def wait_port(self, port, deadline, process=None):
        self.listen.wait(10)
        with open(self.player.unity_log_path, "a", encoding="utf-8") as handle:
            handle.write("SimHost listening on 127.0.0.1:47611\n")
        return True

    def test_stop_lets_the_restarted_player_start_up(self):
        with mock.patch.object(player.SandboxPlayer, "_spawn", lambda supervisor: self.spawn()), \
                mock.patch.object(player, "wait_port", self.wait_port), \
                mock.patch.object(player.SandboxPlayer, "_terminate", staticmethod(lambda process: process and process.terminate())), \
                mock.patch.object(player.telemetry, "append", lambda record: None):
            watch = threading.Thread(target=self.player._watch, daemon=True)
            self.player.thread = watch
            watch.start()
            deadline = time.monotonic() + 10
            while self.player.status != "starting" and time.monotonic() < deadline:
                time.sleep(0.01)
            self.assertEqual(self.player.status, "starting")
            threading.Timer(0.3, self.listen.set).start()
            self.player.stop()
            watch.join(10)
        self.assertFalse(watch.is_alive())
        self.assertEqual(self.smoke.network_problems, [])
        self.assertEqual(self.smoke.offline_logs, 2)
        self.smoke.require_offline()


if __name__ == "__main__":
    unittest.main()
