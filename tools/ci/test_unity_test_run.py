"""Tests of tools/ci/unity-test-run.sh against a stand-in `unity` command.

The stand-in answers `unity command test run` with the exit code in
FAKE_RUN_EXIT, and writes FAKE_RUN_STATUS to the project's status file when
the request "starts" (the Editor deletes the file when a run starts and
writes it when the run ends); `unity command test status` prints the
status file, as the Editor does, or {} when there is none, and counts its
calls; `test cancel` ends a running status as cancelled (not with
FAKE_STUCK), and `editor status` reports the Editor ready with Play mode
stopped. The Editor itself is a process with the project open, which a test
kills to have it exit. Requests need the integration Editor's lock
(tools/ci/editor_lock.py, its files moved into the test's folder): the
script under test runs under it unless a test says otherwise.
"""

import json
import os
import random
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
HELPER = os.path.join(HERE, "unity-test-run.sh")
sys.path.insert(0, HERE)

import test_reload_flake  # noqa: E402  (the log pieces of 12-11)
EDITOR_LOCK = os.path.join(HERE, "editor_lock.py")

FAKE_UNITY = r"""#!/usr/bin/env bash
# With FAKE_IGNORE_ALARM, a CLI that does not stop at the watchdog's
# SIGALRM, so a slow answer does come, late: ignored from the first line.
[[ -z "$FAKE_IGNORE_ALARM" ]] || trap '' ALRM
status="$FAKE_PROJECT/Temp/pipeline_test_status.json"
# A call that never returns: the same process, so its time limit ends it.
# FAKE_TAG's digits end the odd lengths, so a test finds its own sleep and not
# one of a run of these tests in another checkout at the same time.
if [[ "$1 $2" == "command slow" ]]; then exec sleep "63.25$FAKE_TAG"; fi
if [[ "$1 $2 $3" == "command test status" && -n "$FAKE_STALL" ]]; then exec sleep "64.75$FAKE_TAG"; fi
# A call that dies of SIGTERM before the check has the same signal, as when
# editor_lock.py signals the group and the CLI gets it first. With
# FAKE_SHELL_SIGNAL_DELAY, the check's own SIGTERM follows that many seconds
# later: the check started the call (interruptibly), so it is the parent.
if [[ "$1 $2" == "command dies-first" ]]; then
    if [[ -n "$FAKE_SHELL_SIGNAL_DELAY" ]]; then
        (sleep "$FAKE_SHELL_SIGNAL_DELAY"; kill -TERM "$PPID") </dev/null >/dev/null 2>&1 &
    fi
    kill -TERM $$
fi
# A status request that takes FAKE_SLOW_STATUS seconds and then answers.
if [[ "$1 $2 $3" == "command test status" && -n "$FAKE_SLOW_STATUS" ]]; then
    sleep "$FAKE_SLOW_STATUS"
fi
if [[ "$1 $2 $3" == "command test run" ]]; then
    printf '%s\n' "$*" >>"$FAKE_PROJECT/requests.txt"
    # FAKE_RETRY_EXIT: how a run after the first exits, when that is set.
    run_exit="$FAKE_RUN_EXIT"
    if [[ -n "$FAKE_RETRY_EXIT" && "$(grep -c "command test run" "$FAKE_PROJECT/requests.txt")" -gt 1 ]]; then
        run_exit="$FAKE_RETRY_EXIT"
    fi
    if [[ "$run_exit" != 0 ]]; then
        echo "No Pipeline instance was found" >&2
        exit "$run_exit"
    fi
    rm -f "$status"
    # The run's Editor log (FAKE_RUN_LOG) goes into RS_EDITOR_LOG, and a run
    # after the first ends with FAKE_RETRY_STATUS when that is set.
    [[ -z "$FAKE_RUN_LOG" ]] || cat "$FAKE_RUN_LOG" >>"$RS_EDITOR_LOG"
    run_status="$FAKE_RUN_STATUS"
    if [[ -n "$FAKE_RETRY_STATUS" && "$(grep -c "command test run" "$FAKE_PROJECT/requests.txt")" -gt 1 ]]; then
        run_status="$FAKE_RETRY_STATUS"
    fi
    [[ -z "$run_status" ]] || printf '%s\n' "$run_status" >"$status"
    echo '{"result":"running"}'
    exit 0
fi
if [[ "$1 $2 $3" == "command test cancel" ]]; then
    printf '%s\n' "$*" >>"$FAKE_PROJECT/requests.txt"
    [[ -n "$FAKE_STUCK" ]] || printf '%s\n' '{"status":"cancelled"}' >"$status"
    exit 0
fi
if [[ "$1 $2 $3" == "command editor.playmode stop" ]]; then
    printf '%s\n' "$*" >>"$FAKE_PROJECT/requests.txt"
    exit 0
fi
if [[ "$1 $2 $3" == "command editor status" ]]; then
    echo '{"status":"ready","playMode":"stopped"}'
    exit 0
fi
if [[ "$1 $2 $3" == "command test status" ]]; then
    echo poll >>"$FAKE_PROJECT/polls.txt"
    if [[ -f "$status" ]]; then cat "$status"; else echo '{}'; fi
    exit 0
fi
exit 2
"""

PREVIOUS_REBAKE = {
    "status": "completed",
    "duration": 87.28,
    "summary": {"total": 1, "passed": 1, "failed": 0, "skipped": 0, "inconclusive": 0},
    "results": [{"fullName": "RiseAndSwine.Tests.LevelBakeTests.RebakingEveryLevelChangesNoFile", "status": "Passed"}],
}

PARITY = "PhysicsReplayTests.BakedLevelsMatchBytes"


def completed(*results):
    passed = sum(1 for _, status in results if status == "Passed")
    failed = sum(1 for _, status in results if status == "Failed")
    return {
        "status": "completed",
        "summary": {"total": len(results), "passed": passed, "failed": failed, "skipped": 0, "inconclusive": 0},
        "results": [{"fullName": name, "status": status} for name, status in results],
    }


class NamedTestTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root)
        self.project = os.path.join(self.root, "project")
        os.makedirs(os.path.join(self.project, "Temp"))
        bin_dir = os.path.join(self.root, "bin")
        os.makedirs(bin_dir)
        unity = os.path.join(bin_dir, "unity")
        with open(unity, "w", encoding="utf-8") as f:
            f.write(FAKE_UNITY)
        os.chmod(unity, 0o755)
        self.path = bin_dir + os.pathsep + os.environ.get("PATH", "")
        self.lock = os.path.join(self.root, "rs-local-check.flock")
        self.tag = "%09d" % random.randrange(10 ** 9)
        # The previous run in the Editor: the full rebake, passed.
        self.write_status(PREVIOUS_REBAKE)
        # The Editor: a process with the project open (editor_gone).
        self.editor = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(300)",
                                        "-batchmode", "-projectPath", self.project])
        self.addCleanup(self.editor.wait)
        self.addCleanup(self.editor.kill)

    def sleep(self, seconds):
        """The command line of the stand-in's sleep of that odd length."""
        return f"sleep {seconds}{self.tag}"

    def editor_exits(self):
        self.editor.kill()
        self.editor.wait()

    def polls(self):
        path = os.path.join(self.project, "polls.txt")
        if not os.path.exists(path):
            return 0
        with open(path, encoding="utf-8") as f:
            return len(f.read().split())

    def env(self, **extra):
        env = dict(os.environ, PATH=self.path, FAKE_PROJECT=self.project, FAKE_TAG=self.tag, RS_EDITOR_LOCK_FILE=self.lock,
                   RS_EDITOR_LEGACY_LOCK=os.path.join(self.root, "rs-local-check.lock"),
                   UNITY_TEST_POLL_SECONDS="0", UNITY_TEST_POLL_LIMIT="3", UNITY_TEST_FAST_POLLS="0",
                   UNITY_STOP_POLL_SECONDS="0", RS_EDITOR_LOG="/logs/int-editor.log", TMPDIR=self.root)
        env.update(extra)
        env.pop("RS_EDITOR_LOCK_HELD", None)
        return env

    def status_file(self):
        with open(os.path.join(self.project, "Temp", "pipeline_test_status.json"), encoding="utf-8") as f:
            return json.load(f)

    def hold_lock_elsewhere(self):
        """Another check holds the lock: a process under editor_lock.py that
        is not an ancestor of the script under test."""
        owner = subprocess.Popen([sys.executable, "-I", EDITOR_LOCK, "--", "sleep", "60"], env=self.env())
        self.addCleanup(owner.wait)
        self.addCleanup(owner.terminate)
        deadline = time.monotonic() + 10
        while not os.path.exists(os.path.join(self.root, "rs-local-check.lock", "pid")):
            self.assertLess(time.monotonic(), deadline, "the other check never took the lock")
            time.sleep(0.05)
        return owner

    def write_status(self, status):
        with open(os.path.join(self.project, "Temp", "pipeline_test_status.json"), "w", encoding="utf-8") as f:
            json.dump(status, f)

    def run_named(self, name, run_exit=0, run_status=None, take_lock=True, poll_limit="3", fast_polls="0", **extra):
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            f'run_named_test {name}; state="$test_state"\n'
            f'why="$(named_test_passed "$state" {name})" && echo PASSED || echo "FAILED: $why"\n'
        )
        env = self.env(FAKE_RUN_EXIT=str(run_exit), FAKE_RUN_STATUS=json.dumps(run_status) if run_status is not None else "", **extra)
        env["UNITY_TEST_POLL_LIMIT"] = poll_limit
        env["UNITY_TEST_FAST_POLLS"] = fast_polls
        env["UNITY_TEST_FAST_POLL_SECONDS"] = "0"
        command = ["bash", "-c", script]
        if take_lock:
            command = [sys.executable, "-I", EDITOR_LOCK, "--wait", "20", "--", *command]
        result = subprocess.run(command, env=env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr)
        return result.stdout.strip().splitlines()[-1]

    def test_a_request_that_never_starts_does_not_pass_on_the_last_run(self):
        # The failure GPT's review found: the parity run is refused, and the
        # rebake's completed, passed status is still in the Editor.
        outcome = self.run_named(PARITY, run_exit=6)
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: not started"), outcome)
        self.assertIn("No Pipeline instance", outcome)

    def test_a_started_request_that_never_reports_does_not_pass(self):
        outcome = self.run_named(PARITY, run_exit=0, run_status=None)
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish"), outcome)

    def test_a_status_of_another_test_does_not_pass(self):
        outcome = self.run_named(PARITY, run_status=PREVIOUS_REBAKE)
        self.assertTrue(outcome.startswith("FAILED: the run was not one passing"), outcome)

    def test_an_empty_run_does_not_pass(self):
        # An [Explicit] test the filter did not select runs nothing.
        outcome = self.run_named(PARITY, run_status=completed())
        self.assertTrue(outcome.startswith("FAILED: the run was not one passing"), outcome)

    def test_a_failed_run_does_not_pass(self):
        outcome = self.run_named(PARITY, run_status=completed((PARITY, "Failed")))
        self.assertTrue(outcome.startswith("FAILED"), outcome)

    def test_a_skipped_run_does_not_pass(self):
        outcome = self.run_named(PARITY, run_status=completed((PARITY, "Skipped")))
        self.assertTrue(outcome.startswith("FAILED"), outcome)

    def test_a_check_without_the_lock_cannot_request(self):
        outcome = self.run_named(PARITY, run_status=completed((PARITY, "Passed")), take_lock=False)
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: not started"), outcome)
        self.assertIn("does not run under the integration Editor's lock", outcome)
        self.assertFalse(os.path.exists(os.path.join(self.project, "requests.txt")))

    def test_an_overlapping_check_cannot_request_or_read(self):
        # GPT's second review: a check whose request overlapped another
        # check's request for the same test accepted the other's pass. Now a
        # second check that is not under the first one's lock (a copied
        # RS_EDITOR_LOCK_HELD counts for nothing) makes no request, and the
        # first check's status stays as it is.
        owner = self.hold_lock_elsewhere()
        first = completed((PARITY, "Passed"))
        self.write_status(first)
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            f'run_named_test {PARITY}; state="$test_state"\n'
            f'why="$(named_test_passed "$state" {PARITY})" && echo PASSED || echo "FAILED: $why"\n'
        )
        env = self.env(FAKE_RUN_EXIT="0", FAKE_RUN_STATUS="")
        env["RS_EDITOR_LOCK_HELD"] = f"{self.lock}:{owner.pid}"
        result = subprocess.run(["bash", "-c", script], env=env, capture_output=True, text=True, timeout=60)
        outcome = result.stdout.strip().splitlines()[-1]
        self.assertIn("does not run under the integration Editor's lock", outcome)
        self.assertFalse(os.path.exists(os.path.join(self.project, "requests.txt")))
        self.assertEqual(self.status_file(), first)

    def test_a_check_waits_for_the_other_check_to_end(self):
        # Under the lock the second check runs only after the first is done.
        owner = self.hold_lock_elsewhere()
        waiting = subprocess.Popen([sys.executable, "-I", EDITOR_LOCK, "--", "bash", "-c",
                                    f'source "{HELPER}"; holds_editor_lock && echo HELD'],
                                   env=self.env(), stdout=subprocess.PIPE, text=True)
        self.addCleanup(waiting.wait)
        self.addCleanup(waiting.kill)
        with self.assertRaises(subprocess.TimeoutExpired):
            waiting.wait(timeout=1.5)
        owner.terminate()
        out, _ = waiting.communicate(timeout=30)
        self.assertEqual(out.strip(), "HELD")

    def test_a_check_that_ends_early_asks_the_editor_to_stop(self):
        # Best effort on the way out: the test is cancelled and Play mode
        # left; the next lock holder resets the Editor if it did not stop.
        self.write_status({"status": "running"})
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            'stop_editor_work; echo "exit $?"\n'
        )
        env = self.env(UNITY_STOP_POLL_LIMIT="2")
        result = subprocess.run(["bash", "-c", script], env=env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stdout.strip(), "exit 0", result.stderr)
        with open(os.path.join(self.project, "requests.txt"), encoding="utf-8") as f:
            requests = f.read()
        self.assertIn("command test cancel", requests)

    def test_an_error_ends_the_wait_at_once(self):
        start = time.monotonic()
        outcome = self.run_named(PARITY, run_status={"status": "error", "message": "Compilation failed"}, poll_limit="720")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: error (Compilation failed)"), outcome)
        with open(os.path.join(self.project, "polls.txt"), encoding="utf-8") as f:
            self.assertEqual(len(f.read().split()), 1)
        self.assertLess(time.monotonic() - start, 30)

    def test_the_first_polls_come_sooner_and_are_not_counted_in_the_limit(self):
        # A request that never reports is polled for the quick polls and then
        # the limit, no more.
        outcome = self.run_named(PARITY, run_status=None, poll_limit="3", fast_polls="4")
        self.assertTrue(outcome.startswith("FAILED"), outcome)
        with open(os.path.join(self.project, "polls.txt"), encoding="utf-8") as f:
            self.assertEqual(len(f.read().split()), 7)

    def test_a_cancelled_run_ends_the_wait_at_once(self):
        outcome = self.run_named(PARITY, run_status={"status": "cancelled"}, poll_limit="720")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: cancelled"), outcome)
        with open(os.path.join(self.project, "polls.txt"), encoding="utf-8") as f:
            self.assertEqual(len(f.read().split()), 1)

    def test_the_named_test_passing_passes(self):
        self.assertEqual(self.run_named(PARITY, run_status=completed((PARITY, "Passed"))), "PASSED")
        with open(os.path.join(self.project, "requests.txt"), encoding="utf-8") as f:
            request = f.read()
        self.assertIn(f"--filter {PARITY} --include-explicit true", request)


    def test_an_editor_that_exits_ends_the_wait_at_once(self):
        # 12-07: the Editor crashed during a run, its status file still said
        # "running", and the check polled it for 1 h 50 min.
        self.editor_exits()
        start = time.monotonic()
        outcome = self.run_named(PARITY, run_status={"status": "running"}, poll_limit="720")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: editor exited"), outcome)
        self.assertIn("no Editor has", outcome)
        self.assertEqual(self.polls(), 1)
        self.assertLess(time.monotonic() - start, 30)

    def test_a_live_editor_that_never_finishes_is_waited_for_until_the_time_limit(self):
        start = time.monotonic()
        outcome = self.run_named(PARITY, run_status={"status": "running"}, poll_limit="100000",
                                 UNITY_TEST_POLL_SECONDS="0.1", UNITY_NAMED_TEST_TIMEOUT="2")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: timed out"), outcome)
        self.assertIn("no final status within 2 s; the last poll said running", outcome)
        self.assertGreater(self.polls(), 1)
        self.assertLess(time.monotonic() - start, 30)

    def test_a_wait_does_not_sleep_past_its_deadline(self):
        # GPT's review of #352: the poll interval was slept in full before
        # the deadline was looked at.
        start = time.monotonic()
        outcome = self.run_named(PARITY, run_status={"status": "running"}, poll_limit="720",
                                 UNITY_TEST_POLL_SECONDS="50", UNITY_NAMED_TEST_TIMEOUT="1")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: timed out"), outcome)
        # A slept poll interval takes 50 s; the bound leaves room for a
        # loaded machine.
        self.assertLess(time.monotonic() - start, 25)

    def test_no_poll_starts_after_the_deadline(self):
        # GPT's third review of #352: the first poll started once the time
        # was up and took the run's passing status.
        outcome = self.run_named(PARITY, run_status=completed((PARITY, "Passed")), poll_limit="720",
                                 UNITY_TEST_POLL_SECONDS="2", UNITY_NAMED_TEST_TIMEOUT="1")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: timed out"), outcome)
        self.assertEqual(self.polls(), 0)

    def test_an_answer_after_the_deadline_is_not_taken(self):
        # The status request itself outlasts the time left: its answer, a
        # pass, comes too late.
        outcome = self.run_named(PARITY, run_status=completed((PARITY, "Passed")), poll_limit="720",
                                 UNITY_TEST_POLL_SECONDS="0", UNITY_NAMED_TEST_TIMEOUT="3", FAKE_SLOW_STATUS="6",
                                 FAKE_IGNORE_ALARM="1")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: timed out"), outcome)
        # The passing answer was read, after the deadline, and refused.
        self.assertEqual(self.polls(), 1)

    def test_a_signal_to_the_check_alone_ends_the_wait_at_once(self):
        # The polls run in the check's own shell, and sleep in a way a
        # signal interrupts: a TERM sent to the check's PID (not its process
        # group) is handled at once, not after the run's time limit.
        pid_file = os.path.join(self.root, "check.pid")
        script = (
            f'source "{HELPER}"\n'
            "trap 'exit 143' TERM\n"
            "trap 'end_descendants TERM' EXIT\n"
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            f'echo $$ >"{pid_file}"\n'
            f'run_named_test {PARITY}\n'
            'echo "not reached"\n'
        )
        env = self.env(FAKE_RUN_EXIT="0", FAKE_RUN_STATUS=json.dumps({"status": "running"}), UNITY_TEST_POLL_SECONDS="60")
        check = subprocess.Popen([sys.executable, "-I", EDITOR_LOCK, "--wait", "20", "--", "bash", "-c", script],
                                 env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 30
        # After its request it waits 60 s before the first poll; the signal
        # comes during that wait or just before it, and must end it at once
        # either way.
        while not os.path.exists(os.path.join(self.project, "requests.txt")):
            self.assertLess(time.monotonic(), deadline, "the check never made its request")
            time.sleep(0.05)
        with open(pid_file, encoding="utf-8") as f:
            os.kill(int(f.read()), signal.SIGTERM)
        start = time.monotonic()
        out, err = check.communicate(timeout=30)
        # The poll it interrupts sleeps 60 s; the bound leaves room for a
        # loaded machine.
        self.assertLess(time.monotonic() - start, 25)
        self.assertEqual(check.returncode, 143, err)
        self.assertNotIn("not reached", out)

    def test_stopping_an_editor_that_has_exited_asks_it_nothing(self):
        self.write_status({"status": "running"})
        self.editor_exits()
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            'stop_editor_work; echo "exit $?"\n'
        )
        result = subprocess.run(["bash", "-c", script], env=self.env(UNITY_STOP_POLL_LIMIT="720"),
                                capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stdout.strip(), "exit 0", result.stderr)
        self.assertIn("The Editor has exited", result.stderr)
        self.assertFalse(os.path.exists(os.path.join(self.project, "requests.txt")))

    def test_stopping_an_editor_that_does_not_stop_gives_up_at_its_time_limit(self):
        self.write_status({"status": "running"})
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            'stop_editor_work; echo "exit $?"\n'
        )
        env = self.env(FAKE_STUCK="1", UNITY_STOP_POLL_LIMIT="100000", UNITY_STOP_POLL_SECONDS="0.1", UNITY_STOP_TIMEOUT="2")
        start = time.monotonic()
        result = subprocess.run(["bash", "-c", script], env=env, capture_output=True, text=True, timeout=60)
        self.assertLess(time.monotonic() - start, 30)
        self.assertEqual(result.stdout.strip(), "exit 0", result.stderr)
        self.assertIn("did not say it stopped", result.stderr)

    def test_a_second_signal_ends_the_exit_handler_at_once(self):
        # The exit handler's waits are bounded, but a second signal must not
        # wait even for them (12-07: a handler kept polling a dead Editor).
        marks = os.path.join(self.root, "marks")
        pid_file = os.path.join(self.root, "check.pid")
        script = (
            f'source "{HELPER}"\n'
            "trap 'exit 143' TERM\n"
            'on_exit() {\n'
            '    second_signal_exits\n'
            '    end_descendants TERM\n'
            f'    echo handler >>"{marks}"\n'
            '    start_unity_reads\n'
            '    run_interruptibly nested\n'
            f'    echo done >>"{marks}"\n'
            '}\n'
            # A cleanup request with a CLI call nested in a $(...): every
            # level must be gone when the check exits, or it would run on
            # while the next lock holder uses the Editor (GPT's review).
            'nested() { local x; x="$(unity_read 120 command slow; echo)"; }\n'
            'trap on_exit EXIT\n'
            f'echo $$ >"{pid_file}"\n'
            'nap 60\n'
        )
        check = subprocess.Popen(["bash", "-c", script], env=self.env(), stdout=subprocess.PIPE,
                                 stderr=subprocess.PIPE, text=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 30
        # Its traps are set before it writes its PID.
        while not os.path.exists(pid_file):
            self.assertLess(time.monotonic(), deadline, "the script never started")
            time.sleep(0.05)
        check.send_signal(signal.SIGTERM)
        # The second signal comes while the handler's nested call runs.
        while subprocess.run(["pgrep", "-f", self.sleep("63.25")], capture_output=True).returncode != 0:
            self.assertLess(time.monotonic(), deadline, "the exit handler's nested call never started")
            time.sleep(0.05)
        start = time.monotonic()
        check.send_signal(signal.SIGTERM)
        _, err = check.communicate(timeout=30)
        # The nested call it cuts short sleeps 63.25 s; the bound leaves room
        # for a loaded machine.
        self.assertLess(time.monotonic() - start, 25)
        self.assertEqual(check.returncode, 143, err)
        self.assertIn("Second signal", err)
        with open(marks, encoding="utf-8") as f:
            self.assertEqual(f.read().split(), ["handler"])
        self.assert_nothing_left(self.sleep("63.25"))
        self.assertEqual([name for name in os.listdir(self.root) if name.startswith("rs-unity-read")], [])

    def assert_nothing_left(self, pattern):
        # SIGKILL is delivered at once, but the process table may lag a moment.
        deadline = time.monotonic() + 5
        while subprocess.run(["pgrep", "-f", pattern], capture_output=True).returncode == 0:
            self.assertLess(time.monotonic(), deadline, "%s still runs after the check exited" % pattern)
            time.sleep(0.1)

    def test_a_signal_during_a_slow_unity_call_is_handled_at_once(self):
        # 12-07 review: a TERM to the check's PID waited for a slow foreground
        # call (a recompile may take 30 minutes). Every unity call runs
        # interruptibly, and the exit handler ends it.
        pid_file = os.path.join(self.root, "check.pid")
        script = (
            f'source "{HELPER}"\n'
            "trap 'exit 143' TERM\n"
            "trap 'end_descendants TERM' EXIT\n"
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            f'echo $$ >"{pid_file}"\n'
            'unity_within 120 command slow >/dev/null\n'
            'echo "not reached"\n'
        )
        check = subprocess.Popen(["bash", "-c", script], env=self.env(), stdout=subprocess.PIPE,
                                 stderr=subprocess.PIPE, text=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 20
        while subprocess.run(["pgrep", "-f", self.sleep("63.25")], capture_output=True).returncode != 0:
            self.assertLess(time.monotonic(), deadline, "the slow call never started")
            time.sleep(0.05)
        start = time.monotonic()
        with open(pid_file, encoding="utf-8") as f:
            os.kill(int(f.read()), signal.SIGTERM)
        out, err = check.communicate(timeout=30)
        # The slow call sleeps 63.25 s; the bound leaves room for a loaded
        # machine.
        self.assertLess(time.monotonic() - start, 25)
        self.assertEqual(check.returncode, 143, err)
        self.assertNotIn("not reached", out)
        self.assert_nothing_left(self.sleep("63.25"))

    def test_a_signal_that_reaches_the_check_after_its_call_died_of_it_still_stops_the_check(self):
        # 12-09: editor_lock.py signals the whole group, and the CLI can die
        # of the TERM before the check's shell has it. bash 3.2's `wait` then
        # returned the CLI's 143 with no trap pending, and the check went on
        # as if the call had failed. Here the shell's TERM comes 0.5 s after
        # the CLI died: the check waits for it and stops then, long before
        # its 30 s grace is up, runs nothing after the call, and its exit
        # handler ends the grace's sleep.
        script = (
            f'source "{HELPER}"\n'
            "trap 'exit 143' TERM\n"
            "trap 'end_descendants TERM' EXIT\n"
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'unity_within 120 command dies-first >/dev/null\n'
            'echo "not reached"\n'
        )
        start = time.monotonic()
        result = subprocess.run(["bash", "-c", script], capture_output=True, text=True, timeout=60,
                                env=self.env(FAKE_SHELL_SIGNAL_DELAY="0.5", UNITY_SIGNAL_GRACE_SECONDS="30." + self.tag))
        self.assertEqual(result.returncode, 143, result.stderr)
        self.assertNotIn("not reached", result.stdout)
        self.assertLess(time.monotonic() - start, 20)
        self.assert_nothing_left(self.sleep("30."))

    def test_a_call_killed_alone_is_returned_once_no_signal_follows(self):
        # Nothing in the check kills a call by itself, but one that dies of a
        # TERM the check never gets costs only the grace.
        script = (
            f'source "{HELPER}"\n'
            "trap 'exit 143' TERM\n"
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'unity_within 120 command dies-first >/dev/null\n'
            'echo "status $?"\n'
        )
        result = subprocess.run(["bash", "-c", script], capture_output=True, text=True, timeout=60,
                                env=self.env(UNITY_SIGNAL_GRACE_SECONDS="0.5"))
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout.split("\n")[0], "status 143")

    def test_stopping_an_editor_whose_calls_stall_ends_at_its_time_limit(self):
        # Each call gets no more than the time left, not its own limit.
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            'stop_editor_work; echo "exit $?"\n'
        )
        env = self.env(FAKE_STALL="1", UNITY_STOP_TIMEOUT="2", UNITY_STOP_CALL_SECONDS="50")
        start = time.monotonic()
        result = subprocess.run(["bash", "-c", script], env=env, capture_output=True, text=True, timeout=60)
        # A call given its own 50 s instead of the 2 s left takes 50 s; the
        # bound leaves room for a loaded machine.
        self.assertLess(time.monotonic() - start, 25)
        self.assertEqual(result.stdout.strip(), "exit 0", result.stderr)
        self.assertIn("did not say it stopped", result.stderr)

    def runs(self):
        with open(os.path.join(self.project, "requests.txt"), encoding="utf-8") as f:
            return sum(1 for line in f if line.startswith("command test run"))

    def run_with_log(self, run_log, before="", after="", **extra):
        """run_named on an Editor whose log holds `before` already and gets
        `run_log` during each run; returns the outcome and the stderr, and
        keeps what the shell code `after` printed in self.after."""
        log = os.path.join(self.root, "int-editor.log")
        with open(log, "w", encoding="utf-8") as f:
            f.write(before)
        run_log_file = os.path.join(self.root, "run.log")
        with open(run_log_file, "w", encoding="utf-8") as f:
            f.write(run_log)
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            f'run_named_test {PARITY}; state="$test_state"\n'
            f'why="$(named_test_passed "$state" {PARITY})" && echo PASSED || echo "FAILED: $why"\n'
            f'echo "after: $({after or ":"})"\n'
            'echo "retries $reload_retries: $reload_retried"\n'
        )
        env = self.env(FAKE_RUN_EXIT="0", RS_EDITOR_LOG=log, FAKE_RUN_LOG=run_log_file, UNITY_TEST_FAST_POLL_SECONDS="0", **extra)
        result = subprocess.run([sys.executable, "-I", EDITOR_LOCK, "--wait", "20", "--", "bash", "-c", script],
                                env=env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr)
        lines = result.stdout.strip().splitlines()
        self.after = lines[-2][len("after: "):]
        return lines[-3], lines[-1], result.stderr

    def test_a_pipeline_reload_error_runs_the_request_once_more(self):
        # 12-11: the parity check failed with "Errors occurred during domain
        # reload." after com.unity.pipeline logged an error in a reload.
        outcome, retries, err = self.run_with_log(
            test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)),
            FAKE_RUN_STATUS=json.dumps(test_reload_flake.status(test_reload_flake.failed(PARITY))),
            FAKE_RETRY_STATUS=json.dumps(completed((PARITY, "Passed"))))
        self.assertEqual(outcome, "PASSED")
        self.assertEqual(retries, f"retries 1: {PARITY}")
        self.assertEqual(self.runs(), 2)
        self.assertIn("RETRY: ", err)
        self.assertIn("BasePipelineServer.cs:697", err)

    def test_a_retry_that_fails_again_fails_and_is_not_retried_again(self):
        failure = json.dumps(test_reload_flake.status(test_reload_flake.failed(PARITY)))
        outcome, retries, err = self.run_with_log(
            test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)),
            FAKE_RUN_STATUS=failure, after='retried_failure "the parity check failed"')
        self.assertTrue(outcome.startswith("FAILED: the run was not one passing"), outcome)
        self.assertEqual(self.after, "Failed again after one retry for Unity's pipeline reload error: the parity check failed")
        self.assertEqual(retries, f"retries 1: {PARITY}")
        self.assertEqual(self.runs(), 2)
        self.assertEqual(err.count("RETRY: "), 1)

    def test_a_reload_error_of_the_game_is_not_retried(self):
        outcome, retries, err = self.run_with_log(
            test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR,
                                                           test_reload_flake.GAME_ERROR)),
            FAKE_RUN_STATUS=json.dumps(test_reload_flake.status(test_reload_flake.failed(PARITY))),
            FAKE_RETRY_STATUS=json.dumps(completed((PARITY, "Passed"))), after='retried_failure "the parity check failed"')
        self.assertTrue(outcome.startswith("FAILED"), outcome)
        self.assertEqual(retries, "retries 0:")
        self.assertEqual(self.after, "the parity check failed")
        self.assertEqual(self.runs(), 1)
        self.assertIn("Domain reload failure not retried", err)

    def test_a_pipeline_error_logged_before_the_request_is_not_retried(self):
        outcome, retries, _ = self.run_with_log(
            test_reload_flake.run(test_reload_flake.reload()),
            before=test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)),
            FAKE_RUN_STATUS=json.dumps(test_reload_flake.status(test_reload_flake.failed(PARITY))),
            FAKE_RETRY_STATUS=json.dumps(completed((PARITY, "Passed"))))
        self.assertTrue(outcome.startswith("FAILED"), outcome)
        self.assertEqual(self.runs(), 1)

    def test_another_failure_is_not_retried(self):
        outcome, retries, err = self.run_with_log(
            test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)),
            FAKE_RUN_STATUS=json.dumps(test_reload_flake.status(test_reload_flake.failed(PARITY, "Expected 1 but was 2"))),
            FAKE_RETRY_STATUS=json.dumps(completed((PARITY, "Passed"))))
        self.assertTrue(outcome.startswith("FAILED"), outcome)
        self.assertEqual(self.runs(), 1)
        self.assertNotIn("Domain reload", err)

    def test_a_group_request_is_retried_as_well(self):
        log = os.path.join(self.root, "int-editor.log")
        with open(log, "w", encoding="utf-8") as f:
            f.write("Date: 2026-12-11T02:00:00Z\n")
        run_log_file = os.path.join(self.root, "run.log")
        with open(run_log_file, "w", encoding="utf-8") as f:
            f.write(test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)))
        name = "RiseAndSwine.ModLoader.EditorTests.ModLocalizationPlayTests.SliceTextsShowInItsProfileAndVanillaTextsOutsideIt"
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            'run_tests --mode editor --filter-type Category --filter Uncategorized\n'
            'jq -r .summary.failed <<<"$test_state"\n'
        )
        env = self.env(FAKE_RUN_EXIT="0", RS_EDITOR_LOG=log, FAKE_RUN_LOG=run_log_file, UNITY_TEST_FAST_POLL_SECONDS="0",
                       FAKE_RUN_STATUS=json.dumps(test_reload_flake.status(test_reload_flake.failed(name),
                                                                           test_reload_flake.passed("Other"))),
                       FAKE_RETRY_STATUS=json.dumps(completed((name, "Passed"), ("Other", "Passed"))))
        result = subprocess.run([sys.executable, "-I", EDITOR_LOCK, "--wait", "20", "--", "bash", "-c", script],
                                env=env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stdout.strip().splitlines()[-1], "0", result.stderr)
        self.assertEqual(self.runs(), 2)
        with open(os.path.join(self.project, "requests.txt"), encoding="utf-8") as f:
            requests = [line for line in f if line.startswith("command test run")]
        self.assertEqual(requests[0], requests[1])

    def test_a_group_whose_failed_test_cannot_be_told_from_the_log_is_not_retried(self):
        # The review of #545: A's reload logged a game error, B's only
        # Pipeline's; with two tests and two reloads the log does not say
        # which was A's.
        log = os.path.join(self.root, "int-editor.log")
        with open(log, "w", encoding="utf-8") as f:
            f.write("Date: 2026-12-11T02:00:00Z\n")
        run_log_file = os.path.join(self.root, "run.log")
        with open(run_log_file, "w", encoding="utf-8") as f:
            f.write(test_reload_flake.run(test_reload_flake.reload(test_reload_flake.GAME_ERROR),
                                          test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)))
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            'run_tests --mode editor --filter-type Category --filter Uncategorized\n'
            'jq -r .summary.failed <<<"$test_state"\n'
        )
        env = self.env(FAKE_RUN_EXIT="0", RS_EDITOR_LOG=log, FAKE_RUN_LOG=run_log_file, UNITY_TEST_FAST_POLL_SECONDS="0",
                       FAKE_RUN_STATUS=json.dumps(test_reload_flake.status(test_reload_flake.failed("A"),
                                                                           test_reload_flake.passed("B"))),
                       FAKE_RETRY_STATUS=json.dumps(completed(("A", "Passed"), ("B", "Passed"))))
        result = subprocess.run([sys.executable, "-I", EDITOR_LOCK, "--wait", "20", "--", "bash", "-c", script],
                                env=env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stdout.strip().splitlines()[-1], "1", result.stderr)
        self.assertEqual(self.runs(), 1)
        self.assertIn("Domain reload failure not retried", result.stderr)
        self.assertIn("ran more than one test and reloaded the domain 2 times", result.stderr)

    def test_a_retry_that_did_not_start_says_so(self):
        # The review of #545: "Failed again after one retry" when the second
        # request never ran.
        outcome, retries, err = self.run_with_log(
            test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)),
            FAKE_RUN_STATUS=json.dumps(test_reload_flake.status(test_reload_flake.failed(PARITY))), FAKE_RETRY_EXIT="1",
            after='retried_failure "the parity check failed"')
        self.assertTrue(outcome.startswith("FAILED"), outcome)
        self.assertEqual(self.after, "The retry for Unity's pipeline reload error did not finish: the parity check failed")
        self.assertEqual(self.runs(), 2)
        self.assertEqual(err.count("RETRY: "), 1)

    def test_the_retry_note_is_only_there_after_a_retry(self):
        script = (f'source "{HELPER}"\n'
                  'echo "[$(reload_retry_note)]"; reload_retries=2; echo "[$(reload_retry_note)]"\n')
        result = subprocess.run(["bash", "-c", script], env=self.env(), capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stdout.splitlines(),
                         ["[]", "[2 request(s) retried once after Unity's pipeline reload error]"], result.stderr)

    def test_the_message_for_an_editor_that_exited_names_the_step_and_the_log(self):
        script = f'source "{HELPER}"\neditor_exited_message "the recompile"; echo "$EDITOR_EXITED"\n'
        result = subprocess.run(["bash", "-c", script], env=self.env(), capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stdout.splitlines(), ["Unity Editor exited during the recompile (see /logs/int-editor.log)", "4"])

if __name__ == "__main__":
    unittest.main()
