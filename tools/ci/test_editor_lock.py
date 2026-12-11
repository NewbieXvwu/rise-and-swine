"""Tests of tools/ci/editor_lock.py with real processes.

Each test moves the flock file, its ticket directory and the legacy lock
directory into its own temporary folder (RS_EDITOR_LOCK_FILE,
RS_EDITOR_LEGACY_LOCK). The commands
under the lock append "start <name>" and "end <name>" to a journal, so a
test can check that no two of them held the lock at once. Each line is one
append, so the journal's order is the order they happened in; the lines
carry no time, which a `$(python3 -c ...)` would have read in a process the
signal under test could reach.
"""

import contextlib
import importlib.util
import io
import json
import os
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

HERE = os.path.dirname(os.path.abspath(__file__))
LOCK = os.path.join(HERE, "editor_lock.py")
_spec = importlib.util.spec_from_file_location("editor_lock", LOCK)
editor_lock = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(editor_lock)


# macOS's own Python (3.9), beside the one running the tests: agents and the
# merge queue start editor_lock.py with either, and they must queue together.
APPLE_PYTHON = "/usr/bin/python3"
OTHER_PYTHON = (APPLE_PYTHON if os.path.exists(APPLE_PYTHON) and
                os.path.realpath(APPLE_PYTHON) != os.path.realpath(sys.executable) else None)

# A command with an exit handler that takes a while, as the check's. It is
# Python rather than a bash trap: bash 3.2 (macOS's) may let `sleep & wait`
# return when the group's signal kills the sleep, and then runs the trap late
# (after the next command, and in 12-09's runs twice) or not at all when the
# script ends there. The handler is in place before the command
# journals its start, which the tests wait for before they signal it.
CHECK_WITH_HANDLER = """\
import os, signal, sys, time

name, cleanup = sys.argv[1], float(sys.argv[2])

def journal(line):
    with open(os.environ["JOURNAL"], "a", encoding="utf-8") as f:
        f.write(line + "\\n")

def clean_up(signum, frame):
    journal("start cleanup")
    time.sleep(cleanup)
    journal("end cleanup")
    sys.exit(143)

signal.signal(signal.SIGTERM, clean_up)
journal("start " + name)
time.sleep(30)
journal("end " + name)
"""


class EditorLockTests(unittest.TestCase):
    # The interpreter that runs editor_lock.py in the tests.
    PYTHON = sys.executable

    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root, True)
        self.journal = os.path.join(self.root, "journal.txt")
        self.legacy = os.path.join(self.root, "rs-local-check.lock")
        self.env = dict(os.environ, RS_EDITOR_LOCK_FILE=os.path.join(self.root, "rs-local-check.flock"),
                        RS_EDITOR_LEGACY_LOCK=self.legacy, JOURNAL=self.journal)
        self.env.pop("RS_EDITOR_LOCK_HELD", None)
        self.env.pop("RS_EDITOR_LOCK_PRIORITY", None)
        self.queue = os.path.realpath(self.env["RS_EDITOR_LOCK_FILE"]) + ".queue"
        self.release = os.path.join(self.root, "release")
        self.processes = []

    def tearDown(self):
        # A test that failed early leaves holders behind: their commands run
        # in process groups of their own (editor_lock.py starts them so) and
        # would go on polling for the release file after the folder is gone.
        if os.path.isdir(self.root):
            with open(self.release, "w", encoding="utf-8"):
                pass
        for process in self.processes:
            if process.poll() is None:
                children = subprocess.run(["pgrep", "-P", str(process.pid)], capture_output=True,
                                          text=True).stdout.split()
                process.kill()
                process.wait()
                for child in children:
                    try:
                        os.killpg(int(child), signal.SIGKILL)
                    except (ProcessLookupError, PermissionError):
                        pass
            for stream in (process.stdout, process.stderr):
                if stream:
                    stream.close()

    def start(self, *command, wait=None, options=(), env=None, python=None):
        args = [python or self.PYTHON, "-I", LOCK] + (["--wait", str(wait)] if wait is not None else []) + [*options, "--", *command]
        process = subprocess.Popen(args, env=dict(self.env, **(env or {})), stdout=subprocess.PIPE,
                                   stderr=subprocess.PIPE, text=True, start_new_session=True)
        self.processes.append(process)
        return process

    def work(self, name, seconds):
        """A command that journals its start and end around a sleep."""
        return ("bash", "-c", f'echo "start {name}" >>"$JOURNAL"; sleep {seconds}; echo "end {name}" >>"$JOURNAL"')

    def with_handler(self, name, cleanup):
        """A command that journals its start and, on SIGTERM, a cleanup of
        `cleanup` seconds before it exits 143 (CHECK_WITH_HANDLER)."""
        script = os.path.join(self.root, "check.py")
        with open(script, "w", encoding="utf-8") as f:
            f.write(CHECK_WITH_HANDLER)
        return (sys.executable, "-I", script, name, str(cleanup))

    def spans(self):
        """Each command's start and end, as their places in the journal."""
        with open(self.journal, encoding="utf-8") as f:
            events = [line.split() for line in f if line.strip()]
        spans = {}
        for at, (kind, name) in enumerate(events):
            spans.setdefault(name, {})[kind] = at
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
        process = self.start("bash", "-c", f'echo "$RS_EDITOR_LOCK_HELD"; "{self.PYTHON}" -I "{LOCK}" --check && echo CHECKED')
        out, _ = process.communicate(timeout=30)
        lines = out.split()
        self.assertTrue(lines[0].endswith(f":{process.pid}"), lines)
        self.assertEqual(lines[1], "CHECKED")

    def test_check_fails_without_the_lock_and_with_a_borrowed_variable(self):
        outside = subprocess.run([self.PYTHON, "-I", LOCK, "--check"], env=self.env, capture_output=True)
        self.assertEqual(outside.returncode, 1)
        # The variable copied from a holder that is not an ancestor counts for nothing.
        holder = self.start("sleep", "30")
        self.wait_for_lock_file()
        env = dict(self.env, RS_EDITOR_LOCK_HELD=f"{self.env['RS_EDITOR_LOCK_FILE']}:{holder.pid}")
        borrowed = subprocess.run([self.PYTHON, "-I", LOCK, "--check"], env=env, capture_output=True, text=True)
        self.assertEqual(borrowed.returncode, 1)
        self.assertIn("not an ancestor", borrowed.stderr)

    def test_check_wants_the_pid_the_holder_recorded(self):
        # An ancestor's PID in the variable is not enough: the lock must have
        # been taken by that process.
        holder = self.start("sleep", "30")
        self.wait_for_lock_file()
        script = f'RS_EDITOR_LOCK_HELD="$RS_EDITOR_LOCK_FILE:$$" "{self.PYTHON}" -I "{LOCK}" --check'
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

    def test_each_integration_worktree_has_its_own_lock(self):
        # The merge train's slots: rise-and-swine-int and rise-and-swine-int2
        # are held at the same time; two holders of one never overlap.
        int2 = ("--worktree", os.path.join(self.root, "rise-and-swine-int2"))
        first = self.start(*self.work("first", 1.0))
        self.wait_for_journal("start first")
        other = self.start(*self.work("other", 0.2), options=int2)
        self.wait_for_journal("end other")
        self.assertIsNone(first.poll(), "the second worktree's holder waited for the first worktree's lock")
        same = self.start(*self.work("same", 0.2), options=int2)
        self.assertEqual(first.wait(timeout=30), 0)
        self.assertEqual(other.wait(timeout=30), 0)
        self.assertEqual(same.wait(timeout=30), 0)
        spans = self.spans()
        self.assertLess(spans["other"]["end"], spans["first"]["end"])
        self.assertTrue(os.path.exists(os.path.join(self.root, "rs-local-check-int2.flock")))
        # The old lock directory belongs to the first worktree alone.
        self.assertFalse(os.path.exists(self.legacy))

    def test_any_other_folder_takes_the_first_worktrees_lock(self):
        lock = os.path.realpath(self.env["RS_EDITOR_LOCK_FILE"])
        for name in ("rise-and-swine-int", "rise-and-swine-integration", "agent-checkout", "rise-and-swine-int2x"):
            self.assertEqual(self.lock_for(name), lock, name)
        self.assertEqual(self.lock_for("rise-and-swine-int2"), os.path.join(os.path.dirname(lock), "rs-local-check-int2.flock"))
        self.assertEqual(self.lock_for("rise-and-swine-int3/"), os.path.join(os.path.dirname(lock), "rs-local-check-int3.flock"))

    def lock_for(self, name):
        with mock.patch.dict(os.environ, {"RS_EDITOR_LOCK_FILE": self.env["RS_EDITOR_LOCK_FILE"]}):
            return editor_lock.lock_path(os.path.join(self.root, name))

    def test_a_nested_check_checks_the_lock_its_ancestor_holds(self):
        int1 = os.path.join(self.root, "rise-and-swine-int")
        int2 = os.path.join(self.root, "rise-and-swine-int2")
        check = f'"{self.PYTHON}" -I "{LOCK}"'
        script = (f'{check} --check && echo plain; {check} --worktree "{int2}" --check && echo int2; '
                  f'{check} --worktree "{int1}" --check || echo "not int"; '
                  f'RS_EDITOR_LOCK_WORKTREE="{int1}" {check} --check || echo "not int by the variable"; '
                  'echo "$RS_EDITOR_LOCK_WORKTREE"')
        process = self.start("bash", "-c", script, options=("--worktree", int2))
        out, err = process.communicate(timeout=30)
        self.assertEqual(out.splitlines(), ["plain", "int2", "not int", "not int by the variable", os.path.realpath(int2)], err)
        # Under the first worktree's lock, the variable is not passed on.
        process = self.start("bash", "-c", f'{check} --worktree "{int2}" --check || echo "not int2"; echo "[$RS_EDITOR_LOCK_WORKTREE]"',
                             env={"RS_EDITOR_LOCK_WORKTREE": int1})
        out, err = process.communicate(timeout=30)
        self.assertEqual(out.splitlines(), ["not int2", "[]"], err)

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
        self.assertEqual(self.tickets(), [], "a waiter that gives up gives its ticket back")
        holder.kill()

    def test_two_waiters_on_a_holder_killed_outright(self):
        # The kernel lets the lock go with its holder; the two waiters get it
        # one after the other, and neither has to judge a stale lock.
        holder = self.start("sleep", "30")
        self.wait_for_lock_file()
        waiters = [self.start(*self.work(name, 0.3)) for name in ("a", "b")]
        # Both are waiting (their tickets are in the queue) when it dies.
        self.wait_for_tickets(2)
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
        # It has the flock and waits on the legacy directory when the owner dies.
        self.wait_for_holder(waiter.pid)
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
                  f'"{self.PYTHON}" -I "{LOCK}" --wait 5 -- bash -c \'echo RAN\'; '
                  'cat "$RS_EDITOR_LEGACY_LOCK/pid"; echo $$')
        result = subprocess.run(["bash", "-c", script], env=self.env, capture_output=True, text=True, timeout=30)
        lines = result.stdout.split()
        self.assertEqual(lines[0], "RAN", result.stderr)
        self.assertEqual(lines[1], lines[2])

    def test_a_nested_call_runs_at_once(self):
        nested = f'"{self.PYTHON}" -I "{LOCK}" --wait 1 -- bash -c "exit 3"; echo "nested exit $?"'
        process = self.start("bash", "-c", nested)
        out, _ = process.communicate(timeout=30)
        self.assertEqual(out.strip(), "nested exit 3")

    def test_a_wrapper_that_dies_at_once_does_not_release_before_its_check_has_cleaned_up(self):
        # run-check.sh is a bash wrapper: SIGTERM ends it at once, while the
        # check it runs is still in its exit handler. The whole group gets
        # the signal, and the lock is held until the check is done.
        check = " ".join(f'"{arg}"' for arg in self.with_handler("check", 0.8))
        holder = self.start("bash", "-c", f'{check}; echo "end wrapper" >>"$JOURNAL"')
        self.wait_for_journal("start check")
        next_one = self.start(*self.work("next", 0))
        # The next holder is waiting (its ticket is in the queue) when the signal comes.
        self.wait_for_tickets(1)
        holder.send_signal(signal.SIGTERM)
        self.assertEqual(holder.wait(timeout=30), 143)
        self.assertEqual(next_one.wait(timeout=30), 0)
        spans = self.spans()
        # The wrapper died with the signal, before the check it waited for:
        # only the drain held the lock through the check's cleanup.
        self.assertNotIn("wrapper", spans, "the wrapper outlived its check, so the drain was not tested")
        self.assertLessEqual(spans["cleanup"]["end"], spans["next"]["start"])

    def test_a_terminated_holder_keeps_the_lock_until_its_command_has_cleaned_up(self):
        # SIGTERM and SIGALRM (run-check.sh's timeout) reach the command,
        # whose exit handler still runs alone before the next holder starts.
        command = self.with_handler("holder", 0.5)
        for signum, code in ((signal.SIGTERM, 143), (signal.SIGALRM, 143)):
            with self.subTest(signal=signum):
                if os.path.exists(self.journal):
                    os.remove(self.journal)
                holder = self.start(*command)
                self.wait_for_journal("start holder")
                next_one = self.start(*self.work("next", 0))
                self.wait_for_tickets(1)
                holder.send_signal(signum)
                self.assertEqual(holder.wait(timeout=30), code)
                self.assertEqual(next_one.wait(timeout=30), 0)
                spans = self.spans()
                self.assertLessEqual(spans["cleanup"]["end"], spans["next"]["start"])

    # The queue: waiters take turns, the merge queue first.

    def hold(self):
        """A holder that keeps the lock until the test lets it go (release())."""
        holder = self.start("bash", "-c", f'while [ ! -e "{self.release}" ]; do sleep 0.05; done')
        self.wait_for_lock_file()
        return holder

    def let_go(self):
        with open(self.release, "w", encoding="utf-8"):
            pass

    def tickets(self):
        try:
            return sorted((name for name in os.listdir(self.queue) if editor_lock.ticket_key(name) is not None),
                          key=editor_lock.ticket_key)
        except FileNotFoundError:
            return []

    def wait_for_holder(self, pid, timeout=30):
        """Until the lock file names pid: it has the flock."""
        deadline = time.monotonic() + timeout
        while editor_lock.recorded_holder(self.env["RS_EDITOR_LOCK_FILE"]) != pid:
            if time.monotonic() >= deadline:
                self.fail(f"{pid} never took the lock")
            time.sleep(0.05)

    def wait_for_tickets(self, count, timeout=30):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if len(self.tickets()) == count:
                return
            time.sleep(0.05)
        self.fail(f"expected {count} tickets, found {self.tickets()}")

    def queue_in_turn(self, *waiters):
        """Starts (name, options, env) waiters one after the other, each once
        the one before has its ticket, behind a holder."""
        started = []
        for name, options, env in waiters:
            started.append(self.start(*self.work(name, 0.1), options=options, env=env))
            self.wait_for_tickets(len(started))
        return started

    def order(self):
        return [name for name, _ in sorted(self.spans().items(), key=lambda item: item[1]["start"])]

    def fake_ticket(self, pid, start, rank=0):
        """A ticket as a waiter with this PID and start time would write it."""
        os.makedirs(self.queue, exist_ok=True)
        name = f"{rank}-{time.monotonic_ns()}-{pid}"
        with open(os.path.join(self.queue, name), "w", encoding="utf-8") as f:
            json.dump({"pid": pid, "start": start, "priority": "high", "arrived": time.time(), "cwd": "/",
                       "command": ["fake"]}, f)
        return name

    def test_waiters_get_the_lock_in_the_order_they_came(self):
        holder = self.hold()
        waiters = self.queue_in_turn(*((name, (), None) for name in ("a", "b", "c", "d")))
        self.let_go()
        self.assertEqual(holder.wait(timeout=30), 0)
        for waiter in waiters:
            self.assertEqual(waiter.wait(timeout=30), 0)
        self.assertEqual(self.order(), ["a", "b", "c", "d"])
        self.assert_one_at_a_time(["a", "b", "c", "d"])
        self.assertEqual(self.tickets(), [])

    def test_high_priority_waiters_go_first_in_the_order_they_came(self):
        holder = self.hold()
        waiters = self.queue_in_turn(("a", (), None), ("b", (), None),
                                     ("h1", ("--priority", "high"), None),
                                     ("c", (), None),
                                     ("h2", (), {"RS_EDITOR_LOCK_PRIORITY": "high"}))
        self.let_go()
        self.assertEqual(holder.wait(timeout=30), 0)
        for waiter in waiters:
            self.assertEqual(waiter.wait(timeout=30), 0)
        self.assertEqual(self.order(), ["h1", "h2", "a", "b", "c"])

    def test_a_high_priority_waiter_does_not_take_the_lock_from_its_holder(self):
        holder = self.start(*self.work("holder", 1.0))
        self.wait_for_journal("start holder")
        high = self.start(*self.work("high", 0), options=("--priority", "high"))
        self.assertEqual(high.wait(timeout=30), 0)
        self.assertEqual(holder.wait(timeout=30), 0)
        self.assert_one_at_a_time(["holder", "high"])

    def test_the_priority_is_checked_and_not_passed_on(self):
        bad = self.start(*self.work("bad", 0), env={"RS_EDITOR_LOCK_PRIORITY": "queue"})
        _, err = bad.communicate(timeout=30)
        self.assertEqual(bad.returncode, 2)
        self.assertIn("unknown priority 'queue'", err)
        self.assertFalse(os.path.exists(self.journal))
        seen = self.start("bash", "-c", 'echo "${RS_EDITOR_LOCK_PRIORITY-unset}"', env={"RS_EDITOR_LOCK_PRIORITY": "high"})
        out, _ = seen.communicate(timeout=30)
        self.assertEqual(out.strip(), "unset")

    def test_tickets_of_dead_waiters_are_removed(self):
        # One whose process has exited, one left by a zombie, and one whose
        # PID now belongs to another process (a start time that is not the
        # process's): all three come first, none of them holds up a waiter.
        dead = subprocess.Popen(["true"])
        dead.wait()
        zombie = subprocess.Popen(["true"])
        self.addCleanup(zombie.wait)
        reused = subprocess.Popen(["sleep", "30"])
        self.processes.append(reused)
        deadline = time.monotonic() + 10
        while editor_lock.alive(zombie.pid) and time.monotonic() < deadline:
            time.sleep(0.05)
        stale = [self.fake_ticket(dead.pid, editor_lock.start_time(os.getpid())),
                 self.fake_ticket(zombie.pid, None),
                 self.fake_ticket(reused.pid, "Thu Jan  1 00:00:00 1970")]
        # A waiter the stale tickets held up would give up after its wait
        # with 75; it runs at once (0) when they are removed. The wait is long
        # enough that a loaded machine never runs out of it.
        waiter = self.start(*self.work("after", 0), wait=60)
        self.assertEqual(waiter.wait(timeout=90), 0)
        self.assertEqual(self.tickets(), [])
        _, err = waiter.communicate()
        for name in stale:
            self.assertIn(f"removed the ticket {name}", err)
        self.assertIsNone(reused.poll(), "the process that reused the PID is left alone")

    def test_a_live_waiter_ahead_is_waited_for_and_a_stopped_one_passed_over(self):
        # A ticket of a live process with its real start time is a waiter
        # ahead: it keeps its place until it goes. Stopped, it is passed over.
        ahead = subprocess.Popen(["sleep", "30"])
        self.processes.append(ahead)
        name = self.fake_ticket(ahead.pid, editor_lock.start_time(ahead.pid))
        waiter = self.start(*self.work("behind", 0), wait=1.5)
        self.assertEqual(waiter.wait(timeout=30), 75)
        self.assertFalse(os.path.exists(self.journal))
        self.assertEqual(self.tickets(), [name])
        os.kill(ahead.pid, signal.SIGSTOP)
        waiter = self.start(*self.work("behind", 0), wait=5)
        self.assertEqual(waiter.wait(timeout=30), 0)
        self.assertEqual(self.tickets(), [name], "a stopped waiter keeps its ticket")
        os.kill(ahead.pid, signal.SIGKILL)
        ahead.wait()

    def test_a_waiter_signalled_while_waiting_gives_its_ticket_back_and_runs_nothing(self):
        holder = self.hold()
        for signum in (signal.SIGTERM, signal.SIGINT, signal.SIGHUP, signal.SIGALRM):
            with self.subTest(signal=signum):
                waiter = self.start(*self.work("never", 0))
                self.wait_for_tickets(1)
                waiter.send_signal(signum)
                expected = 128 + (signal.SIGTERM if signum == signal.SIGALRM else signum)
                self.assertEqual(waiter.wait(timeout=10), expected)
                self.assertEqual(self.tickets(), [])
        self.let_go()
        self.assertEqual(holder.wait(timeout=30), 0)
        self.assertFalse(os.path.exists(self.journal))

    def test_a_waiter_killed_outright_does_not_hold_up_those_behind_it(self):
        holder = self.hold()
        first, second = self.queue_in_turn(("first", (), None), ("second", (), None))
        os.kill(first.pid, signal.SIGKILL)
        first.wait()
        self.let_go()
        self.assertEqual(holder.wait(timeout=30), 0)
        self.assertEqual(second.wait(timeout=30), 0)
        self.assertEqual(self.order(), ["second"])
        self.assertEqual(self.tickets(), [])

    def test_a_lost_ticket_is_written_again(self):
        holder = self.hold()
        waiter = self.start(*self.work("waiter", 0))
        self.wait_for_tickets(1)
        shutil.rmtree(self.queue)
        self.wait_for_tickets(1)
        self.let_go()
        self.assertEqual(holder.wait(timeout=30), 0)
        self.assertEqual(waiter.wait(timeout=30), 0)

    def test_a_nested_call_does_not_queue_behind_waiters(self):
        # The holder's own nested call runs at once even with a waiter in
        # line, and takes no ticket.
        # Ticket names have dashes; the arrival counter has none.
        script = (f'while ! ls "{self.queue}" 2>/dev/null | grep -q -- -; do sleep 0.05; done; '
                  f'ls "{self.queue}" | grep -c -- -; '
                  f'"{self.PYTHON}" -I "{LOCK}" --wait 1 --priority high -- bash -c "ls \\"{self.queue}\\" | grep -c -- -; exit 3"; '
                  'echo "nested exit $?"')
        holder = self.start("bash", "-c", script)
        self.wait_for_lock_file()
        waiter = self.start(*self.work("waiter", 0))
        out, _ = holder.communicate(timeout=30)
        self.assertEqual(out.split(), ["1", "1", "nested", "exit", "3"])
        self.assertEqual(waiter.wait(timeout=30), 0)

    def test_status_lists_the_holder_and_the_waiters_in_order(self):
        holder = self.hold()
        waiters = self.queue_in_turn(("a", (), None), ("h", ("--priority", "high"), None))
        dead = subprocess.Popen(["true"])
        dead.wait()
        self.fake_ticket(dead.pid, None, rank=1)
        result = subprocess.run([self.PYTHON, "-I", LOCK, "--status"], env=self.env, capture_output=True, text=True,
                                timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        lines = result.stdout.splitlines()
        self.assertTrue(lines[0].startswith(f"holder: pid {holder.pid}, running"), lines)
        self.assertEqual(lines[1], "waiting, in the order they get the lock:")
        self.assertTrue(lines[2].startswith(f"1. high pid {waiters[1].pid}, waiting"), lines)
        self.assertTrue(lines[3].startswith(f"2. normal pid {waiters[0].pid}, waiting"), lines)
        self.assertIn("start a", lines[3], "the waiter's command")
        self.assertEqual(len(lines), 4, lines)
        self.assertEqual(len(self.tickets()), 2, "status removed the dead waiter's ticket")
        self.let_go()
        for process in (holder, *waiters):
            self.assertEqual(process.wait(timeout=30), 0)
        idle = subprocess.run([self.PYTHON, "-I", LOCK, "--status"], env=self.env, capture_output=True, text=True,
                              timeout=30)
        self.assertEqual(idle.stdout.splitlines(), ["holder: none", "waiting: nobody"])
    def in_process(self):
        """Points this process's editor_lock module at the test's paths."""
        stack = contextlib.ExitStack()
        stack.enter_context(mock.patch.dict(os.environ, {"RS_EDITOR_LOCK_FILE": self.env["RS_EDITOR_LOCK_FILE"],
                                                         "RS_EDITOR_LEGACY_LOCK": self.legacy}))
        stack.enter_context(contextlib.redirect_stderr(io.StringIO()))
        return stack

    def test_a_waiter_whose_turn_passed_while_it_took_the_flock_lets_it_go(self):
        # GPT's review: a normal waiter that saw nobody ahead, then a
        # high-priority ticket arrives and the holder lets go before the
        # normal one calls flock: it must not keep the lock. The first look
        # at the queue is made stale here (the high ticket is left out of it).
        ahead = subprocess.Popen(["sleep", "30"])
        self.processes.append(ahead)
        self.fake_ticket(ahead.pid, editor_lock.start_time(ahead.pid), rank=0)
        real = editor_lock.read_queue
        looks = []

        def stale_first_look(directory):
            looks.append(directory)
            tickets = real(directory)
            return [t for t in tickets if t[0][2] == os.getpid()] if len(looks) == 1 else tickets

        with self.in_process(), mock.patch.object(editor_lock, "read_queue", stale_first_look):
            fd = editor_lock.take_flock(editor_lock.lock_path(), time.monotonic() + 1.5, "normal", ["true"])
            self.assertIsNone(fd, "the normal waiter kept the lock ahead of a high-priority one")
            self.assertGreaterEqual(len(looks), 2)
            self.assertFalse(editor_lock.lock_is_held(editor_lock.lock_path()))
        os.kill(ahead.pid, signal.SIGKILL)
        ahead.wait()
        with self.in_process():
            fd = editor_lock.take_flock(editor_lock.lock_path(), time.monotonic() + 5, "normal", ["true"])
            self.assertIsNotNone(fd, "the dead waiter's ticket still held up the queue")
            os.close(fd)
        self.assertEqual(self.tickets(), [])

    def test_waiters_with_other_time_zones_and_locales_do_not_judge_each_other_dead(self):
        # GPT's review: ps prints start times in the caller's zone, so a
        # --status run with another TZ removed a live high-priority ticket.
        holder = self.hold()
        waiter = self.start(*self.work("tokyo", 0), options=("--priority", "high"),
                            env={"TZ": "Asia/Tokyo", "LC_ALL": "de_DE.UTF-8"})
        self.wait_for_tickets(1)
        later = self.start(*self.work("la", 0), env={"TZ": "America/Los_Angeles", "LC_ALL": "C"})
        self.wait_for_tickets(2)
        result = subprocess.run([self.PYTHON, "-I", LOCK, "--status"], capture_output=True, text=True, timeout=30,
                                env=dict(self.env, TZ="America/New_York", LC_ALL="fr_FR.UTF-8"))
        self.assertNotIn("removed the ticket", result.stderr)
        self.assertEqual(len(self.tickets()), 2, result.stdout)
        self.let_go()
        for process in (holder, waiter, later):
            self.assertEqual(process.wait(timeout=30), 0)
        _, err = later.communicate()
        self.assertNotIn("removed the ticket", err)
        self.assertEqual(self.order(), ["tokyo", "la"])

    def test_arrivals_are_counted_across_interpreters(self):
        # GPT's re-check of #400: Apple's Python 3.9 counts time.monotonic()
        # from its own start, so waiters on two interpreters queued in
        # reverse. Arrival numbers come from a counter instead.
        holder = self.hold()
        other = OTHER_PYTHON or sys.executable
        names = ("a", "b", "c", "d")
        waiters = []
        for i, name in enumerate(names):
            waiters.append(self.start(*self.work(name, 0.1), python=other if i % 2 else sys.executable))
            self.wait_for_tickets(i + 1)
        self.assertEqual([editor_lock.ticket_key(name)[2] for name in self.tickets()], [w.pid for w in waiters])
        self.let_go()
        self.assertEqual(holder.wait(timeout=30), 0)
        for waiter in waiters:
            self.assertEqual(waiter.wait(timeout=30), 0)
        self.assertEqual(self.order(), list(names))

    def test_a_lost_counter_still_counts_past_every_ticket(self):
        holder = self.hold()
        first = self.start(*self.work("first", 0))
        self.wait_for_tickets(1)
        os.remove(os.path.join(self.queue, editor_lock.COUNTER))
        second = self.start(*self.work("second", 0))
        self.wait_for_tickets(2)
        self.assertEqual([editor_lock.ticket_key(name)[2] for name in self.tickets()], [first.pid, second.pid])
        self.let_go()
        for process in (holder, first, second):
            self.assertEqual(process.wait(timeout=30), 0)
        self.assertEqual(self.order(), ["first", "second"])

    def test_a_signal_while_counting_leaves_the_new_number(self):
        with mock.patch.dict(os.environ, self.env):
            self.assertEqual(editor_lock.next_arrival(self.queue), 1)
            with mock.patch.object(editor_lock.os, "ftruncate", side_effect=KeyboardInterrupt):
                with self.assertRaises(KeyboardInterrupt):
                    editor_lock.next_arrival(self.queue)
            self.assertEqual(editor_lock.next_arrival(self.queue), 3)
        with open(os.path.join(self.queue, editor_lock.COUNTER), encoding="ascii") as f:
            self.assertEqual(f.read(), "3\n")

    def test_a_signal_while_writing_a_ticket_leaves_no_hidden_file(self):
        with self.in_process(), mock.patch.object(editor_lock.os, "replace",
                                                  side_effect=editor_lock.Interrupted(signal.SIGTERM)):
            with self.assertRaises(editor_lock.Interrupted):
                editor_lock.write_ticket(self.queue, f"1-1-{os.getpid()}", {"pid": os.getpid()})
        self.assertEqual(os.listdir(self.queue), [])

    def test_a_writer_whose_hidden_ticket_vanished_writes_it_again(self):
        real = os.replace
        calls = []

        def vanish_first(source, target):
            calls.append(source)
            if len(calls) == 1:
                os.remove(source)
                raise FileNotFoundError(source)
            real(source, target)

        name = f"1-1-{os.getpid()}"
        with self.in_process(), mock.patch.object(editor_lock.os, "replace", vanish_first):
            editor_lock.write_ticket(self.queue, name, {"pid": os.getpid()})
        self.assertEqual(len(calls), 2)
        self.assertEqual(os.listdir(self.queue), [name])

    def test_hidden_tickets_of_writers_that_are_gone_are_removed(self):
        # GPT's re-check: removing them by age took a stopped writer's away.
        dead = subprocess.Popen(["true"])
        dead.wait()
        stopped = subprocess.Popen(["sleep", "30"])
        self.processes.append(stopped)
        os.kill(stopped.pid, signal.SIGSTOP)
        reused = subprocess.Popen(["sleep", "30"])
        self.processes.append(reused)
        tag = editor_lock.writer_tag
        os.makedirs(self.queue)
        gone = [f".1-5-{dead.pid}.{tag(editor_lock.start_time(os.getpid()))}",
                f".1-6-{reused.pid}.{tag('Thu Jan 1 00:00:00 1970')}"]
        kept = [f".1-7-{stopped.pid}.{tag(editor_lock.start_time(stopped.pid))}", ".DS_Store", ".1-8-99999"]
        for name in gone + kept:
            with open(os.path.join(self.queue, name), "w", encoding="utf-8"):
                pass
        subprocess.run([self.PYTHON, "-I", LOCK, "--status"], env=self.env, capture_output=True, timeout=30)
        self.assertEqual(sorted(os.listdir(self.queue)), sorted(kept))
        os.kill(stopped.pid, signal.SIGKILL)
        stopped.wait()


@unittest.skipIf(OTHER_PYTHON is None, f"no {APPLE_PYTHON} beside {sys.executable}")
class AppleEditorLockTests(EditorLockTests):
    """The same tests with editor_lock.py run by macOS's own Python 3.9."""
    PYTHON = OTHER_PYTHON

if __name__ == "__main__":
    unittest.main()
