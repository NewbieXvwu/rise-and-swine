"""Tests of tools/ci/unity-test-run.sh against a stand-in `unity` command.

The stand-in answers `unity command test run` with the exit code in
FAKE_RUN_EXIT, and writes FAKE_RUN_STATUS to the project's status file when
the request "starts" (the Editor deletes the file when a run starts and
writes it when the run ends); `unity command test status` prints the
status file, as the Editor does, or {} when there is none, and counts its
calls; `test cancel` ends a running status as cancelled (unless FAKE_STUCK),
and `editor status` reports the Editor ready with Play mode stopped. With
FAKE_SILENT the Editor answers nothing, and with FAKE_EMPTY `test status`
answers with no output. Requests need the integration Editor's lock (tools/ci/editor_lock.py,
its files moved into the test's folder): the script under test runs under
it unless a test says otherwise.
"""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
HELPER = os.path.join(HERE, "unity-test-run.sh")
EDITOR_LOCK = os.path.join(HERE, "editor_lock.py")

FAKE_UNITY = r"""#!/usr/bin/env bash
status="$FAKE_PROJECT/Temp/pipeline_test_status.json"
if [[ "$1 $2 $3" == "command test run" ]]; then
    printf '%s\n' "$*" >>"$FAKE_PROJECT/requests.txt"
    if [[ "$FAKE_RUN_EXIT" != 0 ]]; then
        echo "No Pipeline instance was found" >&2
        exit "$FAKE_RUN_EXIT"
    fi
    rm -f "$status"
    [[ -z "$FAKE_RUN_STATUS" ]] || printf '%s\n' "$FAKE_RUN_STATUS" >"$status"
    echo '{"result":"running"}'
    exit 0
fi
if [[ "$1 $2 $3" == "command test cancel" ]]; then
    printf '%s\n' "$*" >>"$FAKE_PROJECT/requests.txt"
    [[ -n "${FAKE_STUCK:-}" ]] || printf '%s\n' '{"status":"cancelled"}' >"$status"
    exit 0
fi
[[ -z "${FAKE_SILENT:-}" ]] || exit 1
if [[ "$1 $2 $3" == "command editor status" ]]; then
    echo '{"status":"ready","playMode":"stopped"}'
    exit 0
fi
if [[ "$1 $2 $3" == "command test status" ]]; then
    echo poll >>"$FAKE_PROJECT/polls.txt"
    [[ -z "${FAKE_EMPTY:-}" ]] || exit 0
    if [[ -f "$status" ]]; then cat "$status"; else echo '{}'; fi
    exit 0
fi
exit 2
"""

PREVIOUS_REBAKE = {
    "status": "completed",
    "duration": 87.28,
    "summary": {"total": 1, "passed": 1, "failed": 0, "skipped": 0, "inconclusive": 0},
    "results": [{"fullName": "LevelBakeTests.RebakingEveryLevelChangesNoFile", "status": "Passed"}],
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
        # The previous run in the Editor: the full rebake, passed.
        self.write_status(PREVIOUS_REBAKE)

    def env(self, **extra):
        env = dict(os.environ, PATH=self.path, FAKE_PROJECT=self.project, RS_EDITOR_LOCK_FILE=self.lock,
                   RS_EDITOR_LEGACY_LOCK=os.path.join(self.root, "rs-local-check.lock"),
                   UNITY_TEST_POLL_SECONDS="0", UNITY_TEST_POLL_LIMIT="3", UNITY_STOP_POLL_SECONDS="0", **extra)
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

    def run_named(self, name, run_exit=0, run_status=None, take_lock=True, poll_limit="3"):
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            f'state="$(run_named_test {name})"\n'
            f'why="$(named_test_passed "$state" {name})" && echo PASSED || echo "FAILED: $why"\n'
        )
        env = self.env(FAKE_RUN_EXIT=str(run_exit), FAKE_RUN_STATUS=json.dumps(run_status) if run_status is not None else "")
        env["UNITY_TEST_POLL_LIMIT"] = poll_limit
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
            f'state="$(run_named_test {PARITY})"\n'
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

    def start_fake_editor(self):
        """A process with the integration Editor's command line."""
        editor = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(120)", "-batchmode",
                                   "-projectPath", self.project, "-logFile", "/dev/null"])
        self.addCleanup(editor.wait)
        self.addCleanup(editor.kill)
        return editor

    def stop(self, **extra):
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            'stop_editor_work && echo STOPPED || echo "NOT STOPPED"\n'
        )
        env = self.env(UNITY_STOP_POLL_LIMIT="2", UNITY_KILL_WAIT_SECONDS="10", **extra)
        result = subprocess.run(["bash", "-c", script], env=env, capture_output=True, text=True, timeout=60)
        return result.stdout.strip().splitlines()[-1], result.stderr

    def test_a_cancelled_test_ends_with_the_editor(self):
        # A check that ends early cancels its test, but "cancelled" is
        # written as soon as the cancel is asked for, not when the run has
        # unwound: it is not idle, and the Editor is terminated before the
        # worktree may be touched.
        self.write_status({"status": "running"})
        editor = self.start_fake_editor()
        outcome, stderr = self.stop()
        self.assertEqual(outcome, "STOPPED", stderr)
        with open(os.path.join(self.project, "requests.txt"), encoding="utf-8") as f:
            self.assertIn("command test cancel", f.read())
        self.assertIn("terminating it", stderr)
        self.assertIsNotNone(editor.poll(), "the Editor was terminated")

    def test_a_test_that_does_not_stop_ends_with_the_editor(self):
        self.write_status({"status": "running"})
        editor = self.start_fake_editor()
        outcome, stderr = self.stop(FAKE_STUCK="1")
        self.assertEqual(outcome, "STOPPED", stderr)
        self.assertIn("terminating it", stderr)
        self.assertIsNotNone(editor.poll(), "the Editor was terminated")

    def test_an_editor_that_does_not_answer_is_not_idle(self):
        editor = self.start_fake_editor()
        outcome, stderr = self.stop(FAKE_SILENT="1")
        self.assertEqual(outcome, "STOPPED", stderr)
        self.assertIn("terminating it", stderr)
        self.assertIsNotNone(editor.poll(), "the Editor was terminated")

    def test_an_empty_answer_is_not_idle(self):
        self.write_status(PREVIOUS_REBAKE)
        editor = self.start_fake_editor()
        outcome, stderr = self.stop(FAKE_EMPTY="1")
        self.assertEqual(outcome, "STOPPED", stderr)
        self.assertIn("terminating it", stderr)
        self.assertIsNotNone(editor.poll(), "the Editor was terminated")

    def test_an_idle_editor_is_left_running(self):
        for status in (PREVIOUS_REBAKE, {"status": "error", "message": "Compilation failed"}, None):
            with self.subTest(status=status):
                if status is None:
                    os.remove(os.path.join(self.project, "Temp", "pipeline_test_status.json"))
                else:
                    self.write_status(status)
                editor = self.start_fake_editor()
                outcome, stderr = self.stop()
                self.assertEqual(outcome, "STOPPED", stderr)
                self.assertNotIn("terminating it", stderr)
                self.assertIsNone(editor.poll(), "an idle Editor keeps running")
                editor.kill()
                editor.wait()

    def test_an_error_ends_the_wait_at_once(self):
        start = time.monotonic()
        outcome = self.run_named(PARITY, run_status={"status": "error", "message": "Compilation failed"}, poll_limit="720")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: error (Compilation failed)"), outcome)
        with open(os.path.join(self.project, "polls.txt"), encoding="utf-8") as f:
            self.assertEqual(len(f.read().split()), 1)
        self.assertLess(time.monotonic() - start, 30)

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


if __name__ == "__main__":
    unittest.main()
