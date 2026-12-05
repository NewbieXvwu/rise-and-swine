"""Tests for watchdog.py; tools/check.py runs them."""

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

import watchdog


LEADER_EXITS_ON_TERM = r"""
import subprocess, sys, time
child = subprocess.Popen([
    sys.executable, "-c",
    "import signal, time; signal.signal(signal.SIGTERM, signal.SIG_IGN); time.sleep(600)",
])
with open(sys.argv[1], "w") as handle:
    handle.write(str(child.pid) + "\n")
time.sleep(600)
"""

LEADER_IGNORES_TERM = r"""
import os, signal, sys, time
signal.signal(signal.SIGTERM, signal.SIG_IGN)
with open(sys.argv[1], "w") as handle:
    handle.write(str(os.getpid()) + "\n")
time.sleep(600)
"""


def process_exists(pid):
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    return True


class StopTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)

    def wait_for_pid_file(self, path, timeout=5):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if path.exists() and path.read_text().strip():
                return
            time.sleep(0.02)
        self.fail(f"{path} was not written")

    def assert_gone(self, pid, timeout=5):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if not process_exists(pid):
                return
            time.sleep(0.02)
        self.fail(f"process {pid} is still running")

    def test_stop_kills_a_child_that_outlives_the_leader(self):
        pid_file = self.root / "child.pid"
        process = subprocess.Popen([sys.executable, "-c", LEADER_EXITS_ON_TERM, str(pid_file)],
                                   start_new_session=True)
        self.addCleanup(watchdog.stop, process, 0.1, 1)
        self.wait_for_pid_file(pid_file)
        child = int(pid_file.read_text())
        watchdog.stop(process, grace=0.2, kill_wait=10)
        self.assertIsNotNone(process.returncode)
        self.assert_gone(child)

    def test_stop_escalates_to_kill_when_the_group_ignores_term(self):
        pid_file = self.root / "group.pid"
        process = subprocess.Popen([sys.executable, "-c", LEADER_IGNORES_TERM, str(pid_file)],
                                   start_new_session=True)
        self.addCleanup(watchdog.stop, process, 0.1, 1)
        self.wait_for_pid_file(pid_file)
        pid = int(pid_file.read_text())
        watchdog.stop(process, grace=0.2, kill_wait=10)
        self.assertIsNotNone(process.returncode)
        self.assert_gone(pid)

    def test_stop_accepts_an_already_finished_process(self):
        process = subprocess.Popen([sys.executable, "-c", "pass"], start_new_session=True)
        process.wait()
        watchdog.stop(process)


class MainTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)

    def test_a_failed_diagnostic_still_stops_the_command(self):
        pid_file = self.root / "pid"
        log = self.root / "watchdog.log"
        command = [sys.executable, "-c",
                   "import os, sys, time; open(sys.argv[1], 'w').write(str(os.getpid())); time.sleep(600)",
                   str(pid_file)]
        with mock.patch.object(watchdog, "POLL", 0.01), \
                mock.patch.object(watchdog, "HEARTBEAT", 3600), \
                mock.patch.object(watchdog, "diagnose", side_effect=OSError("cannot write the report")), \
                mock.patch.object(sys, "argv", ["watchdog.py", "--label", "test", "--log", str(log),
                                                "--timeout", "1", "--", *command]):
            with self.assertRaises(OSError):
                watchdog.main()
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline and not pid_file.exists():
            time.sleep(0.02)
        self.assertTrue(pid_file.exists(), "the command did not start")
        pid = int(pid_file.read_text())
        deadline = time.monotonic() + 5
        while time.monotonic() < deadline:
            if not process_exists(pid):
                break
            time.sleep(0.02)
        else:
            self.fail(f"process {pid} survived a failed diagnostic")


if __name__ == "__main__":
    unittest.main()
