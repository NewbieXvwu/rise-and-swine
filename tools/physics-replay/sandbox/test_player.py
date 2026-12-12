"""Tests for player.py's restart supervisor; tools/check.py runs them."""
import os
import socket
import tempfile
import threading
import time
import unittest
from unittest import mock

import player


class ExitedProcess:
    """A player that has already quit, as one asked for a restart does."""
    pid = 0

    def __init__(self, code=0):
        self.code = code

    def wait(self, timeout=None):
        return self.code

    def poll(self):
        return self.code


class RunningProcess:
    pid = 0

    def poll(self):
        return None


class WatchedSupervisor(player.SandboxPlayer):
    """Calls on_read after the watch thread reads `stopping`, before the
    value it read is used: a test can act in the gap after that read."""
    watcher = None
    on_read = None

    @property
    def stopping(self):
        value = self._stopping
        if self.on_read is not None and threading.current_thread() is self.watcher:
            on_read, self.on_read = self.on_read, None
            on_read()
        return value

    @stopping.setter
    def stopping(self, value):
        self._stopping = value


def free_port():
    with socket.socket() as probe:
        probe.bind(("127.0.0.1", 0))
        return probe.getsockname()[1]


class WaitPortTest(unittest.TestCase):
    def test_a_player_that_exited_ends_the_wait_at_once(self):
        start = time.monotonic()
        self.assertFalse(player.wait_port(free_port(), start + 60, ExitedProcess(3)))
        self.assertLess(time.monotonic() - start, 10)

    def test_a_running_player_is_waited_for_until_the_deadline(self):
        start = time.monotonic()
        self.assertFalse(player.wait_port(free_port(), start + 0.5, RunningProcess()))
        self.assertGreaterEqual(time.monotonic() - start, 0.5)

    def test_a_listening_player_is_ready(self):
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            listener.listen()
            port = listener.getsockname()[1]
            self.assertTrue(player.wait_port(port, time.monotonic() + 10, ExitedProcess(0)))


class RestartRaceTest(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        root = os.path.join(self.directory.name, "slot")
        os.makedirs(root)
        self.supervisor = WatchedSupervisor("player", root=root, slot_dir=os.path.join(self.directory.name, "slots"))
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
                mock.patch.object(player, "wait_port", lambda port, deadline, process=None: True), \
                mock.patch.object(player.telemetry, "append", lambda record: None):
            self.supervisor._watch()
        self.assertEqual(self.spawned, 0)
        self.assertEqual(self.supervisor.restarts, 1)

    def test_stop_after_the_stopping_check_waits_for_the_spawn(self):
        # stop() comes right after the watch thread read `stopping` before a
        # restart. Checking it and starting the player are one step under the
        # lock, so stop() returns only after that player started, and ends
        # it; checked outside the lock, the player would start after stop()
        # returned and live on.
        stop_returned = threading.Event()
        spawned_after_stop = []
        sleep = player.time.sleep

        def stop():
            self.supervisor.stop()
            stop_returned.set()

        def stop_in_the_gap():
            threading.Thread(target=stop, daemon=True).start()
            # With the lock held, stop() cannot return; give it the time to.
            stop_returned.wait(1.0)

        def arm_then_sleep(seconds):
            # The next read of `stopping` is the check before the spawn.
            self.supervisor.on_read = stop_in_the_gap
            sleep(seconds)

        def spawn():
            spawned_after_stop.append(stop_returned.is_set())

        self.supervisor.watcher = threading.current_thread()
        with mock.patch.object(self.supervisor, "_spawn", spawn), \
                mock.patch.object(player.time, "sleep", arm_then_sleep), \
                mock.patch.object(player, "wait_port", lambda port, deadline, process=None: True), \
                mock.patch.object(player.telemetry, "append", lambda record: None):
            self.supervisor._watch()
            self.assertTrue(stop_returned.wait(10))
        self.assertEqual(spawned_after_stop, [False])

    def test_a_restarted_player_that_exits_is_counted_at_once(self):
        # The restarted player quits before it listens: the supervisor notes
        # its exit code and moves on, instead of waiting 180 s for its port.
        self.supervisor.port = free_port()
        records = []

        def spawn():
            self.spawned += 1
            os.remove(self.supervisor.state_path)
            self.supervisor.log_handle = open(self.supervisor.log_path, "a", encoding="utf-8")
            self.supervisor.process = ExitedProcess(3)

        def stop_then_sleep(seconds):
            # The pass after the exit counted it as a crash; end here.
            self.supervisor.stop()

        start = time.monotonic()
        with mock.patch.object(self.supervisor, "_spawn", spawn), \
                mock.patch.object(player.time, "sleep", lambda seconds: None if seconds == 0 else stop_then_sleep(seconds)), \
                mock.patch.object(player.telemetry, "append", records.append):
            self.supervisor._watch()
        self.assertLess(time.monotonic() - start, 30)
        self.assertEqual(self.spawned, 1)
        self.assertEqual((self.supervisor.restarts, self.supervisor.crashes), (1, 1))
        self.assertEqual([(record["outcome"], record["exit"]) for record in records], [("exited", 3)])
        with open(self.supervisor.log_path, encoding="utf-8") as handle:
            log = handle.read()
        self.assertIn("the restarted player exited with 3 before it listened", log)
        self.assertIn("ended without a reason (exit 3); crash 1", log)


if __name__ == "__main__":
    unittest.main()
