"""An Editor capture under the integration Editor's lock (capture.py,
tools/ci/editor_lock.py), against a stand-in `unity` command.

The stand-in starts the capture (`script eval`), reports Play mode as
playing until it is asked to stop (`editor.playmode stop`; with FAKE_STUCK
Play mode never stops), and journals both with the time.
"""

import os
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
CAPTURE = os.path.join(HERE, "capture.py")
LOCK = os.path.join(HERE, os.pardir, "ci", "editor_lock.py")

FAKE_UNITY = r"""#!/usr/bin/env bash
now() { python3 -c 'import time; print(time.time())'; }
case "$1 $2 $3" in
    "command script eval") echo "capture $(now)" >>"$JOURNAL"; echo '"started"' ;;
    "command editor status")
        if [[ -f "$STOPPED" ]]; then echo '{"playMode":"stopped"}'; else echo '{"playMode":"playing"}'; fi ;;
    "command editor.playmode stop")
        sleep 0.5
        [[ -n "${FAKE_STUCK:-}" ]] || touch "$STOPPED"
        echo "stop $(now)" >>"$JOURNAL" ;;
    *) exit 2 ;;
esac
"""


class CaptureLockTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root, True)
        bin_dir = os.path.join(self.root, "bin")
        os.makedirs(bin_dir)
        with open(os.path.join(bin_dir, "unity"), "w", encoding="utf-8") as f:
            f.write(FAKE_UNITY)
        os.chmod(os.path.join(bin_dir, "unity"), 0o755)
        self.journal = os.path.join(self.root, "journal.txt")
        self.env = dict(os.environ, PATH=bin_dir + os.pathsep + os.environ.get("PATH", ""), JOURNAL=self.journal,
                        STOPPED=os.path.join(self.root, "stopped"),
                        RS_EDITOR_LOCK_FILE=os.path.join(self.root, "rs-local-check.flock"),
                        RS_EDITOR_LEGACY_LOCK=os.path.join(self.root, "rs-local-check.lock"))
        self.env.pop("RS_EDITOR_LOCK_HELD", None)

    def journal_lines(self):
        if not os.path.exists(self.journal):
            return []
        with open(self.journal, encoding="utf-8") as f:
            return [line.split() for line in f if line.strip()]

    def start_capture(self, *extra):
        capture = subprocess.Popen([sys.executable, "-I", CAPTURE, "--editor", "--project-path", self.root,
                                    "--out", os.path.join(self.root, "out"), "--sizes", "10x10", *extra],
                                   env=self.env, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
        self.addCleanup(capture.kill)
        deadline = time.monotonic() + 20
        while not any(line[0] == "capture" for line in self.journal_lines()):
            self.assertLess(time.monotonic() - deadline, 0, "the capture never started")
            time.sleep(0.05)
        return capture

    def start_next_user(self):
        """The next user of the Editor, already waiting for the lock."""
        waiter = subprocess.Popen([sys.executable, "-I", LOCK, "--", "bash", "-c",
                                   'echo "next $(python3 -c \'import time; print(time.time())\')" >>"$JOURNAL"'],
                                  env=self.env, stderr=subprocess.DEVNULL)
        self.addCleanup(waiter.kill)
        time.sleep(0.5)
        return waiter

    def start_fake_editor(self):
        """A process with the integration Editor's command line."""
        editor = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(120)", "-batchmode",
                                   "-projectPath", os.path.abspath(self.root), "-logFile", "/dev/null"])
        self.addCleanup(editor.wait)
        self.addCleanup(editor.kill)
        return editor

    def test_sigterm_stops_play_mode_before_the_lock_is_given_back(self):
        capture = self.start_capture()
        waiter = self.start_next_user()
        # capture.py ran itself again under editor_lock.py, which kept its
        # PID: this signal reaches the lock holder, as a timeout would.
        capture.send_signal(signal.SIGTERM)
        _, stderr = capture.communicate(timeout=30)
        self.assertEqual(capture.returncode, 128 + signal.SIGTERM, stderr)
        self.assertEqual(waiter.wait(timeout=30), 0)
        events = {line[0]: float(line[1]) for line in self.journal_lines()}
        self.assertIn("stop", events, "the capture did not stop Play mode")
        self.assertLess(events["stop"], events["next"], "the lock was given back before Play mode stopped")


    def test_a_timeout_stops_play_mode_before_the_lock_is_given_back(self):
        self.env["RS_CAPTURE_POLL_SECONDS"] = "0.2"
        capture = self.start_capture("--timeout", "0")
        waiter = self.start_next_user()
        _, stderr = capture.communicate(timeout=30)
        self.assertNotEqual(capture.returncode, 0)
        self.assertIn("timed out", stderr)
        self.assertEqual(waiter.wait(timeout=30), 0)
        events = {line[0]: float(line[1]) for line in self.journal_lines()}
        self.assertLess(events["stop"], events["next"], "the lock was given back before Play mode stopped")

    def test_an_editor_that_stays_in_play_mode_is_terminated_before_the_lock_is_given_back(self):
        self.env.update(FAKE_STUCK="1", RS_CAPTURE_STOP_POLLS="3", RS_CAPTURE_STOP_SECONDS="0.1", RS_CAPTURE_KILL_WAIT="10")
        editor = self.start_fake_editor()
        capture = self.start_capture()
        waiter = self.start_next_user()
        capture.send_signal(signal.SIGTERM)
        _, stderr = capture.communicate(timeout=30)
        self.assertEqual(capture.returncode, 128 + signal.SIGTERM, stderr)
        self.assertIn("terminating it", stderr)
        self.assertIsNotNone(editor.poll(), "the Editor was terminated")
        self.assertEqual(waiter.wait(timeout=30), 0)


if __name__ == "__main__":
    unittest.main()
