"""An Editor capture under the integration Editor's lock (capture.py,
tools/ci/editor_lock.py), against a stand-in `unity` command.

The stand-in starts the capture (`script eval`) in Play mode, reports Play
mode as playing until it is asked to stop (`editor.playmode stop`), and
journals both with the time. A process with the Editor's command line
stands in for the Editor, so the reset at the start finds one.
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
    "command script eval") touch "$PLAYING"; echo "capture $(now)" >>"$JOURNAL"; echo '"started"' ;;
    "command test status") echo '{}' ;;
    "command editor status")
        if [[ -f "$PLAYING" ]]; then echo '{"status":"playing","playMode":"playing"}'
        else echo '{"status":"ready","playMode":"stopped"}'; fi ;;
    "command editor.playmode stop")
        sleep 0.5
        rm -f "$PLAYING"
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
                        PLAYING=os.path.join(self.root, "playing"),
                        RS_EDITOR_RESTART_LOG=os.path.join(self.root, "editor-restarts.log"),
                        RS_EDITOR_LOG=os.path.join(self.root, "int-editor.log"),
                        RS_UNITY_EDITOR="/usr/bin/false", RS_EDITOR_RESET_SECONDS="0.1",
                        RS_EDITOR_LOCK_FILE=os.path.join(self.root, "rs-local-check.flock"),
                        RS_EDITOR_LEGACY_LOCK=os.path.join(self.root, "rs-local-check.lock"))
        self.env.pop("RS_EDITOR_LOCK_HELD", None)
        self.editor = self.start_fake_editor()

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
        # Waiting: its ticket is in the lock's queue.
        queue = os.path.realpath(self.env["RS_EDITOR_LOCK_FILE"]) + ".queue"
        deadline = time.monotonic() + 30
        while not (os.path.isdir(queue) and any(not name.startswith(".") for name in os.listdir(queue))):
            self.assertLess(time.monotonic(), deadline, "the next user never queued")
            time.sleep(0.05)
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

    def test_an_editor_that_exits_ends_the_capture_at_once(self):
        # A crashed Editor answers nothing: the capture must not wait for
        # its timeout with the lock held.
        self.env["RS_CAPTURE_POLL_SECONDS"] = "0.2"
        capture = self.start_capture()
        self.editor.kill()
        self.editor.wait()
        start = time.monotonic()
        _, stderr = capture.communicate(timeout=30)
        # Waiting would take the 4 h capture timeout; the bound leaves room
        # for a loaded machine.
        self.assertLess(time.monotonic() - start, 20)
        self.assertNotEqual(capture.returncode, 0)
        self.assertIn("Unity Editor exited during the capture (see %s)" % self.env["RS_EDITOR_LOG"], stderr)

    def test_an_editor_that_exits_after_writing_the_result_ends_the_capture_at_once(self):
        # GPT's review: once capture.json is written, the capture waits for
        # Play mode to stop, which a dead Editor never reports.
        self.env["RS_CAPTURE_POLL_SECONDS"] = "0.2"
        capture = self.start_capture()
        out = os.path.join(self.root, "out", "10x10")
        os.makedirs(out, exist_ok=True)
        with open(os.path.join(out, "capture.json"), "w", encoding="utf-8") as f:
            f.write('{"captures": []}')
        self.editor.kill()
        self.editor.wait()
        start = time.monotonic()
        _, stderr = capture.communicate(timeout=30)
        self.assertLess(time.monotonic() - start, 20)
        self.assertNotEqual(capture.returncode, 0)
        self.assertIn("Unity Editor exited during the capture", stderr)

    def test_play_mode_an_earlier_holder_left_is_stopped_before_the_capture(self):
        # An earlier holder left the Editor in Play mode: the capture's reset
        # stops it before the capture starts.
        open(self.env["PLAYING"], "w").close()
        capture = self.start_capture()
        capture.send_signal(signal.SIGTERM)
        capture.communicate(timeout=30)
        lines = self.journal_lines()
        self.assertEqual([line[0] for line in lines][:2], ["stop", "capture"])


if __name__ == "__main__":
    unittest.main()
