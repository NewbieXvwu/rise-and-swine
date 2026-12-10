"""Tests for player.py's restart supervisor; tools/check.py runs them."""
import os
import tempfile
import unittest
from unittest import mock

import player


class ExitedProcess:
    """A player that has already quit, as one asked for a restart does."""
    pid = 0

    def wait(self, timeout=None):
        return 0

    def poll(self):
        return 0


class RestartRaceTest(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        root = os.path.join(self.directory.name, "slot")
        os.makedirs(root)
        self.supervisor = player.SandboxPlayer("player", root=root,
                                               slot_dir=os.path.join(self.directory.name, "slots"))
        self.supervisor.process = ExitedProcess()
        with open(self.supervisor.state_path, "w", encoding="utf-8") as handle:
            handle.write("restart\n")
        self.spawned = 0

    def tearDown(self):
        self.directory.cleanup()

    def spawn(self):
        self.spawned += 1

    def test_stop_during_a_restart_starts_no_player(self):
        # stop() lands after the watch thread saw the player exit and before
        # it starts the next one: the window of run 48600240554, where a
        # player started after stop() and its log was read half written.
        sleep = player.time.sleep

        def stop_then_sleep(seconds):
            self.supervisor.stop()
            sleep(seconds)

        with mock.patch.object(self.supervisor, "_spawn", self.spawn), \
                mock.patch.object(player.time, "sleep", stop_then_sleep), \
                mock.patch.object(player, "wait_port", lambda port, deadline: True), \
                mock.patch.object(player.telemetry, "append", lambda record: None):
            self.supervisor._watch()
        self.assertEqual(self.spawned, 0)
        self.assertEqual(self.supervisor.restarts, 1)


if __name__ == "__main__":
    unittest.main()
