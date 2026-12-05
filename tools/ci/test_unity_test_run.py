"""Tests of tools/ci/unity-test-run.sh against a stand-in `unity` command.

The stand-in answers `unity command test run` with the exit code in
FAKE_RUN_EXIT, and writes FAKE_RUN_STATUS to the project's status file when
the request "starts" (the Editor deletes the file when a run starts and
writes it when the run ends); `unity command test status` prints the
status file, as the Editor does, or {} when there is none, and counts its
calls.
"""

import json
import os
import shutil
import subprocess
import tempfile
import time
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
HELPER = os.path.join(HERE, "unity-test-run.sh")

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
        # The previous run in the Editor: the full rebake, passed.
        self.write_status(PREVIOUS_REBAKE)

    def write_status(self, status):
        with open(os.path.join(self.project, "Temp", "pipeline_test_status.json"), "w", encoding="utf-8") as f:
            json.dump(status, f)

    def run_named(self, name, run_exit=0, run_status=None, poll_limit="3"):
        script = (
            f'source "{HELPER}"\n'
            'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
            'project="$FAKE_PROJECT"\n'
            f'state="$(run_named_test {name})"\n'
            f'why="$(named_test_passed "$state" {name})" && echo PASSED || echo "FAILED: $why"\n'
        )
        env = dict(os.environ, PATH=self.path, FAKE_PROJECT=self.project, FAKE_RUN_EXIT=str(run_exit),
                   FAKE_RUN_STATUS=json.dumps(run_status) if run_status is not None else "",
                   UNITY_TEST_POLL_SECONDS="0", UNITY_TEST_POLL_LIMIT=poll_limit)
        result = subprocess.run(["bash", "-c", script], env=env, capture_output=True, text=True, timeout=60)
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

    def polls(self):
        with open(os.path.join(self.project, "polls.txt"), encoding="utf-8") as f:
            return len(f.read().split())

    def test_an_error_ends_the_wait_at_once_and_fails(self):
        start = time.monotonic()
        outcome = self.run_named(PARITY, run_status={"status": "error", "message": "Compilation failed"}, poll_limit="720")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: error (Compilation failed)"), outcome)
        self.assertEqual(self.polls(), 1)
        self.assertLess(time.monotonic() - start, 30)

    def test_a_cancelled_run_ends_the_wait_at_once_and_fails(self):
        outcome = self.run_named(PARITY, run_status={"status": "cancelled"}, poll_limit="720")
        self.assertTrue(outcome.startswith("FAILED: the run of PhysicsReplayTests.BakedLevelsMatchBytes did not finish: cancelled"), outcome)
        self.assertEqual(self.polls(), 1)

    def test_the_named_test_passing_passes(self):
        self.assertEqual(self.run_named(PARITY, run_status=completed((PARITY, "Passed"))), "PASSED")
        with open(os.path.join(self.project, "requests.txt"), encoding="utf-8") as f:
            request = f.read()
        self.assertIn(f"--filter {PARITY} --include-explicit true", request)


if __name__ == "__main__":
    unittest.main()
