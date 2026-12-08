"""Tests of tools/ci/editor_lock.py with real processes.

Each test moves the flock file and the legacy lock directory into its own
temporary folder (RS_EDITOR_LOCK_FILE, RS_EDITOR_LEGACY_LOCK). The commands
under the lock append "start <name> <time>" and "end <name> <time>" to a
journal, so a test can check that no two of them held the lock at once.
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
LOCK = os.path.join(HERE, "editor_lock.py")


class EditorLockTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root, True)
        self.journal = os.path.join(self.root, "journal.txt")
        self.legacy = os.path.join(self.root, "rs-local-check.lock")
        self.env = dict(os.environ, RS_EDITOR_LOCK_FILE=os.path.join(self.root, "rs-local-check.flock"),
                        RS_EDITOR_LEGACY_LOCK=self.legacy, JOURNAL=self.journal)
        self.env.pop("RS_EDITOR_LOCK_HELD", None)
        self.processes = []

    def tearDown(self):
        for process in self.processes:
            if process.poll() is None:
                process.kill()
                process.wait()
            for stream in (process.stdout, process.stderr):
                if stream:
                    stream.close()

    def start(self, *command, wait=None):
        args = [sys.executable, "-I", LOCK] + (["--wait", str(wait)] if wait is not None else []) + ["--", *command]
        process = subprocess.Popen(args, env=self.env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
                                   start_new_session=True)
        self.processes.append(process)
        return process

    def work(self, name, seconds):
        """A command that journals its start and end around a sleep."""
        return ("bash", "-c", f'echo "start {name} $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"; '
                              f'sleep {seconds}; '
                              f'echo "end {name} $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"')

    def spans(self):
        with open(self.journal, encoding="utf-8") as f:
            events = [line.split() for line in f if line.strip()]
        spans = {}
        for kind, name, at in events:
            spans.setdefault(name, {})[kind] = float(at)
        return spans

    def assert_one_at_a_time(self, names):
        spans = self.spans()
        self.assertEqual(sorted(spans), sorted(names))
        ordered = sorted(spans.values(), key=lambda span: span["start"])
        for a, b in zip(ordered, ordered[1:]):
            self.assertLessEqual(a["end"], b["start"], f"two commands held the lock at once: {spans}")

    def wait_for_journal(self, text, timeout=10):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if os.path.exists(self.journal):
                with open(self.journal, encoding="utf-8") as f:
                    if text in f.read():
                        return
            time.sleep(0.05)
        self.fail(f"{text!r} never reached the journal")

    def test_runs_the_command_and_returns_its_exit_code(self):
        process = self.start("bash", "-c", "exit 7")
        self.assertEqual(process.wait(timeout=30), 7)

    def test_the_command_sees_the_lock_and_check_finds_it(self):
        process = self.start("bash", "-c", f'echo "$RS_EDITOR_LOCK_HELD"; "{sys.executable}" -I "{LOCK}" --check && echo CHECKED')
        out, _ = process.communicate(timeout=30)
        lines = out.split()
        self.assertTrue(lines[0].endswith(f":{process.pid}"), lines)
        self.assertEqual(lines[1], "CHECKED")

    def test_check_fails_without_the_lock_and_with_a_borrowed_variable(self):
        outside = subprocess.run([sys.executable, "-I", LOCK, "--check"], env=self.env, capture_output=True)
        self.assertEqual(outside.returncode, 1)
        # The variable copied from a holder that is not an ancestor counts for nothing.
        holder = self.start("sleep", "30")
        self.wait_for_lock_file()
        env = dict(self.env, RS_EDITOR_LOCK_HELD=f"{self.env['RS_EDITOR_LOCK_FILE']}:{holder.pid}")
        borrowed = subprocess.run([sys.executable, "-I", LOCK, "--check"], env=env, capture_output=True, text=True)
        self.assertEqual(borrowed.returncode, 1)
        self.assertIn("not an ancestor", borrowed.stderr)

    def test_check_wants_the_pid_the_holder_recorded(self):
        # An ancestor's PID in the variable is not enough: the lock must have
        # been taken by that process.
        holder = self.start("sleep", "30")
        self.wait_for_lock_file()
        script = f'RS_EDITOR_LOCK_HELD="$RS_EDITOR_LOCK_FILE:$$" "{sys.executable}" -I "{LOCK}" --check'
        spoofed = subprocess.run(["bash", "-c", script], env=self.env, capture_output=True, text=True)
        self.assertEqual(spoofed.returncode, 1)
        self.assertIn(f"was taken by {holder.pid}", spoofed.stderr)

    def wait_for_lock_file(self):
        deadline = time.monotonic() + 10
        path = self.env["RS_EDITOR_LOCK_FILE"]
        while time.monotonic() < deadline:
            if os.path.exists(path):
                with open(path, encoding="utf-8") as f:
                    if f.read().strip():
                        return
            time.sleep(0.05)
        self.fail("the holder never wrote the lock file")

    def test_a_switched_run_check_and_its_nested_check_do_not_wait_on_each_other(self):
        # ~/rs-logs/run-check.sh as the PR description switches it, starting
        # the check through perl's alarm as it does: the check reuses the
        # inherited lock, with no second lock and no exit 75.
        nested = os.path.join(self.root, "local-unity-check.sh")
        run_check = os.path.join(self.root, "run-check.sh")
        with open(nested, "w", encoding="utf-8") as f:
            f.write("#!/usr/bin/env bash\n"
                    f'python3 -I "{LOCK}" --check 2>/dev/null || exec python3 -I "{LOCK}" --wait 2 -- "$0" "$@"\n'
                    'echo "nested ran, legacy owner $(cat "$RS_EDITOR_LEGACY_LOCK/pid")"\n')
        with open(run_check, "w", encoding="utf-8") as f:
            f.write("#!/usr/bin/env bash\n"
                    f'python3 -I "{LOCK}" --check 2>/dev/null ||\n'
                    f'  exec python3 -I "{LOCK}" -- "$0" "$@"\n'
                    'echo "run-check holds it as $RS_EDITOR_LOCK_HELD"\n'
                    f'perl -e \'alarm shift; exec @ARGV\' 60 "{nested}"\n')
        os.chmod(nested, 0o755)
        os.chmod(run_check, 0o755)
        started = time.monotonic()
        result = subprocess.run([run_check], env=self.env, capture_output=True, text=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        lines = result.stdout.splitlines()
        holder = lines[0].rsplit(":", 1)[1]
        self.assertEqual(lines[1], f"nested ran, legacy owner {holder}")
        self.assertNotIn("waiting", result.stderr)
        # Checks that waited on each other would wait for the 60 s alarm
        # (and fail the 30 s run first); the bound leaves room for a loaded
        # machine starting a few interpreters.
        self.assertLess(time.monotonic() - started, 20)
        self.assertFalse(os.path.exists(self.legacy))

    def test_two_holders_never_overlap(self):
        first = self.start(*self.work("first", 1.0))
        self.wait_for_journal("start first")
        second = self.start(*self.work("second", 0.2))
        self.assertEqual(first.wait(timeout=30), 0)
        self.assertEqual(second.wait(timeout=30), 0)
        self.assert_one_at_a_time(["first", "second"])

    def test_wait_gives_up_with_75_and_runs_nothing(self):
        holder = self.start("sleep", "30")
        self.wait_for_lock_file()
        waiter = self.start(*self.work("late", 0), wait=0.5)
        self.assertEqual(waiter.wait(timeout=30), 75)
        self.assertFalse(os.path.exists(self.journal))
        holder.kill()

    def test_two_waiters_on_a_holder_killed_outright(self):
        # The kernel lets the lock go with its holder; the two waiters get it
        # one after the other, and neither has to judge a stale lock.
        holder = self.start("sleep", "30")
        self.wait_for_lock_file()
        waiters = [self.start(*self.work(name, 0.3)) for name in ("a", "b")]
        time.sleep(0.5)
        os.killpg(holder.pid, signal.SIGKILL)
        for waiter in waiters:
            self.assertEqual(waiter.wait(timeout=30), 0)
        self.assert_one_at_a_time(["a", "b"])

    def test_two_waiters_on_a_dead_legacy_owner(self):
        # A legacy lock directory whose owner died: only the flock holder
        # removes it, so the two waiters cannot both take it over.
        dead = subprocess.Popen(["true"])
        dead.wait()
        os.mkdir(self.legacy)
        with open(os.path.join(self.legacy, "pid"), "w", encoding="utf-8") as f:
            f.write(f"{dead.pid}\n")
        waiters = [self.start(*self.work(name, 0.3)) for name in ("a", "b")]
        for waiter in waiters:
            self.assertEqual(waiter.wait(timeout=30), 0)
        self.assert_one_at_a_time(["a", "b"])
        self.assertFalse(os.path.exists(self.legacy), "the legacy directory is removed when the last holder ends")

    def test_a_live_legacy_owner_is_waited_for(self):
        owner = subprocess.Popen(["sleep", "30"])
        self.processes.append(owner)
        os.mkdir(self.legacy)
        with open(os.path.join(self.legacy, "pid"), "w", encoding="utf-8") as f:
            f.write(f"{owner.pid}\n")
        waiter = self.start(*self.work("after", 0), wait=0.8)
        self.assertEqual(waiter.wait(timeout=30), 75)
        self.assertFalse(os.path.exists(self.journal))
        self.assertTrue(os.path.exists(self.legacy), "a live owner's directory stays")
        waiter = self.start(*self.work("after", 0))
        time.sleep(0.8)
        owner.kill()
        owner.wait()
        self.assertEqual(waiter.wait(timeout=30), 0)
        self.assertIn("after", self.spans())

    def test_the_legacy_directory_names_the_holder_while_it_runs(self):
        process = self.start("bash", "-c", 'cat "$RS_EDITOR_LEGACY_LOCK/pid"')
        out, _ = process.communicate(timeout=30)
        self.assertEqual(out.strip(), str(process.pid))
        self.assertFalse(os.path.exists(self.legacy))

    def test_a_legacy_directory_owned_by_an_ancestor_is_left_alone(self):
        # run-check.sh on the old convention holds the directory and starts
        # a check that takes the flock: no deadlock, and the directory stays.
        script = (f'mkdir "$RS_EDITOR_LEGACY_LOCK" && echo $$ >"$RS_EDITOR_LEGACY_LOCK/pid"; '
                  f'"{sys.executable}" -I "{LOCK}" --wait 5 -- bash -c \'echo RAN\'; '
                  'cat "$RS_EDITOR_LEGACY_LOCK/pid"; echo $$')
        result = subprocess.run(["bash", "-c", script], env=self.env, capture_output=True, text=True, timeout=30)
        lines = result.stdout.split()
        self.assertEqual(lines[0], "RAN", result.stderr)
        self.assertEqual(lines[1], lines[2])

    def test_a_nested_call_runs_at_once(self):
        nested = f'"{sys.executable}" -I "{LOCK}" --wait 1 -- bash -c "exit 3"; echo "nested exit $?"'
        process = self.start("bash", "-c", nested)
        out, _ = process.communicate(timeout=30)
        self.assertEqual(out.strip(), "nested exit 3")

    def test_a_wrapper_that_dies_at_once_does_not_release_before_its_check_has_cleaned_up(self):
        # run-check.sh is a bash wrapper: SIGTERM ends it at once, while the
        # check it runs is still in its exit handler. The whole group gets
        # the signal, and the lock is held until the check is done.
        inner = ('trap \'echo "start cleanup $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"; '
                 'kill $! 2>/dev/null; sleep 0.8; '
                 'echo "end cleanup $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"; exit 143\' TERM; '
                 'echo "start check $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"; sleep 30 & wait')
        script = os.path.join(self.root, "check.sh")
        with open(script, "w", encoding="utf-8") as f:
            f.write("#!/usr/bin/env bash\n" + inner + "\n")
        os.chmod(script, 0o755)
        holder = self.start("bash", "-c", f'"{script}"; echo "wrapper done"')
        self.wait_for_journal("start check")
        next_one = self.start(*self.work("next", 0))
        time.sleep(0.3)
        holder.send_signal(signal.SIGTERM)
        holder.wait(timeout=30)
        self.assertEqual(next_one.wait(timeout=30), 0)
        spans = self.spans()
        self.assertLessEqual(spans["cleanup"]["end"], spans["next"]["start"])

    def test_a_terminated_holder_keeps_the_lock_until_its_command_has_cleaned_up(self):
        # SIGTERM and SIGALRM (run-check.sh's timeout) reach the command,
        # whose exit handler still runs alone before the next holder starts.
        command = ("bash", "-c", 'trap \'echo "start cleanup $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"; '
                                 'kill $! 2>/dev/null; sleep 0.5; echo "end cleanup $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"; exit 143\' TERM; '
                                 'echo "start holder $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"; '
                                 'sleep 30 & wait; echo "end holder $(python3 -c "import time; print(time.time())")" >>"$JOURNAL"')
        for signum, code in ((signal.SIGTERM, 143), (signal.SIGALRM, 143)):
            with self.subTest(signal=signum):
                if os.path.exists(self.journal):
                    os.remove(self.journal)
                holder = self.start(*command)
                self.wait_for_journal("start holder")
                next_one = self.start(*self.work("next", 0))
                time.sleep(0.3)
                holder.send_signal(signum)
                self.assertEqual(holder.wait(timeout=30), code)
                self.assertEqual(next_one.wait(timeout=30), 0)
                spans = self.spans()
                self.assertLessEqual(spans["cleanup"]["end"], spans["next"]["start"])


if __name__ == "__main__":
    unittest.main()
