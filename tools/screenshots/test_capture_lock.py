"""An Editor capture under the integration Editor's lock (capture.py,
tools/ci/editor_lock.py), against a stand-in `unity` command.

The stand-in starts the capture (`script eval`), reports Play mode as
playing until it is asked to stop (`editor.playmode stop`), and journals
both with the time.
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
    "command editor.playmode stop") sleep 0.5; touch "$STOPPED"; echo "stop $(now)" >>"$JOURNAL" ;;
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

    def test_sigterm_stops_play_mode_before_the_lock_is_given_back(self):
        capture = subprocess.Popen([sys.executable, "-I", CAPTURE, "--editor", "--project-path", self.root,
                                    "--out", os.path.join(self.root, "out"), "--sizes", "10x10"],
                                   env=self.env, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, text=True)
        self.addCleanup(capture.kill)
        deadline = time.monotonic() + 20
        while not any(line[0] == "capture" for line in self.journal_lines()):
            self.assertLess(time.monotonic() - deadline, 0, "the capture never started")
            time.sleep(0.05)
        # The next user of the Editor, already waiting for the lock.
        waiter = subprocess.Popen([sys.executable, "-I", LOCK, "--", "bash", "-c",
                                   'echo "next $(python3 -c \'import time; print(time.time())\')" >>"$JOURNAL"'],
                                  env=self.env, stderr=subprocess.DEVNULL)
        self.addCleanup(waiter.kill)
        time.sleep(0.5)
        # capture.py ran itself again under editor_lock.py, which kept its
        # PID: this signal reaches the lock holder, as a timeout would.
        capture.send_signal(signal.SIGTERM)
        _, stderr = capture.communicate(timeout=30)
        self.assertEqual(capture.returncode, 128 + signal.SIGTERM, stderr)
        self.assertEqual(waiter.wait(timeout=30), 0)
        events = {line[0]: float(line[1]) for line in self.journal_lines()}
        self.assertIn("stop", events, "the capture did not stop Play mode")
        self.assertLess(events["stop"], events["next"], "the lock was given back before Play mode stopped")


if __name__ == "__main__":
    unittest.main()
