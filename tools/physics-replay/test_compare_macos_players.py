"""Tests for compare_macos_players.py; tools/check.py runs them.

The script reads RS_REPLAY_OUTPUT when it is imported, so the tests point it at
a temporary directory and patch the paths they use.
"""

import io
import json
import os
from contextlib import ExitStack, redirect_stdout
from pathlib import Path
import plistlib
import sys
import tempfile
import time
import unittest
from unittest import mock

_OUTPUT = tempfile.TemporaryDirectory()
os.environ["RS_REPLAY_OUTPUT"] = _OUTPUT.name

import compare_macos_players as compare  # noqa: E402


def tearDownModule():
    _OUTPUT.cleanup()


KEYS = ["episode_1/level_05/one-star", "episode_1/level_05/three-star"]


def report(keys, **overrides):
    content = {
        "unity": "6000.7.0b11",
        "platform": "osxeditor-arm64",
        "selection": ".*",
        "steps": 120,
        "timestep": 0.02,
        "seconds": 1.0,
        "results": [
            {"key": key, "missing": False, "runs": 1, "passes": 1,
             "hash": f"hash-{key}", "simulatedSteps": 120, "startTicks": 1}
            for key in keys
        ],
    }
    content.update(overrides)
    return content


def process_exists(pid):
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    return True


class CompareTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)

    def compare(self, editor_keys, player_keys):
        evidence = self.root / "pilot"
        evidence.mkdir()
        baseline = self.root / "baseline.json"
        baseline.write_text(json.dumps(report(editor_keys)))
        (evidence / "editor.json").write_text(json.dumps(report(editor_keys)))
        (evidence / "IL2CPP.json").write_text(json.dumps(report(player_keys)))
        errors = []
        with mock.patch.object(compare, "BACKENDS", ["IL2CPP"]), \
                mock.patch.object(compare, "BASELINE", baseline), \
                mock.patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": ""}), \
                redirect_stdout(io.StringIO()):
            compare.compare("pilot", evidence, errors)
        return errors, (evidence / "summary.md").read_text()

    def player_row(self, summary):
        line = next(line for line in summary.splitlines() if line.startswith("| IL2CPP player |"))
        return [cell.strip() for cell in line.strip("|").split("|")]

    def test_a_complete_player_report_is_finished(self):
        errors, summary = self.compare(KEYS, KEYS)
        self.assertEqual(errors, [])
        row = self.player_row(summary)
        self.assertEqual(row[1], "finished")
        self.assertEqual(row[4], "0")  # Not run
        self.assertEqual(row[5], "0")  # Extra

    def test_missing_rows_make_the_result_incomplete(self):
        errors, summary = self.compare(KEYS, KEYS[:1])
        self.assertEqual(len(errors), 1)
        self.assertIn("incomplete report", errors[0])
        self.assertIn(f"1 missing row(s), first {KEYS[1]}", errors[0])
        row = self.player_row(summary)
        self.assertNotEqual(row[1], "finished")
        self.assertIn("1 missing row(s)", row[1])
        self.assertEqual(row[4], "1")
        self.assertEqual(row[5], "0")

    def test_extra_rows_make_the_result_incomplete(self):
        extra = "episode_2/scenario_69/one-star"
        errors, summary = self.compare(KEYS, [*KEYS, extra])
        self.assertEqual(len(errors), 1)
        self.assertIn(f"1 extra row(s), first {extra}", errors[0])
        row = self.player_row(summary)
        self.assertNotEqual(row[1], "finished")
        self.assertIn("1 extra row(s)", row[1])
        self.assertEqual(row[4], "0")
        self.assertEqual(row[5], "1")

    def test_missing_and_extra_rows_are_both_counted(self):
        extra = "episode_2/scenario_69/one-star"
        errors, summary = self.compare(KEYS, [KEYS[0], extra])
        self.assertEqual(len(errors), 1)
        self.assertIn("1 missing row(s)", errors[0])
        self.assertIn("1 extra row(s)", errors[0])
        row = self.player_row(summary)
        self.assertEqual(row[4], "1")
        self.assertEqual(row[5], "1")

    def test_an_empty_report_is_incomplete(self):
        errors, summary = self.compare(KEYS, [])
        self.assertIn("2 missing row(s)", errors[0])
        row = self.player_row(summary)
        self.assertNotEqual(row[1], "finished")
        self.assertEqual(row[4], "2")


class RunPlayerTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)
        self.evidence = self.root / "evidence"
        self.evidence.mkdir()
        self.output = self.root / "out"
        self.output.mkdir()
        self.plan = {"batches": [{}]}

    def make_app(self, script):
        app = self.output / "IL2CPP" / "StrictReplay.app"
        (app / "Contents/MacOS").mkdir(parents=True)
        with (app / "Contents/Info.plist").open("wb") as info:
            plistlib.dump({"CFBundleExecutable": "Replay"}, info)
        executable = app / "Contents/MacOS/Replay"
        executable.write_text("#!/bin/sh\n" + script)
        executable.chmod(0o755)

    def run_player(self, timeout=None, sample_timeout=None):
        with ExitStack() as stack:
            stack.enter_context(mock.patch.object(compare, "OUTPUT", self.output))
            stack.enter_context(mock.patch.object(compare, "CRASH_REPORT_DELAY", 0))
            if timeout is not None:
                stack.enter_context(mock.patch.object(compare, "BATCH_TIMEOUT", timeout))
            if sample_timeout is not None:
                stack.enter_context(mock.patch.object(compare, "SAMPLE_TIMEOUT", sample_timeout))
            stack.enter_context(redirect_stdout(io.StringIO()))
            return compare.run_player("IL2CPP", "pilot", self.evidence, self.plan, {})

    def assert_gone(self, pid, timeout=5):
        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if not process_exists(pid):
                return
            time.sleep(0.05)
        self.fail(f"process {pid} is still running")

    def test_build_failure_marker_wins_over_a_runnable_app(self):
        marker = self.root / "launched"
        self.make_app(f'touch "{marker}"\n')
        (self.output / "IL2CPP" / "build-failed.txt").write_text("the Editor build stopped\n")
        error = self.run_player()
        self.assertEqual(error, "did not build: the Editor build stopped")
        self.assertFalse(marker.exists())

    def test_an_empty_build_failure_marker_is_reported(self):
        (self.output / "IL2CPP").mkdir()
        (self.output / "IL2CPP" / "build-failed.txt").write_text("")
        self.assertEqual(self.run_player(), "did not build (no reason recorded)")

    def test_a_missing_app_without_a_marker_did_not_build(self):
        self.assertEqual(self.run_player(), "did not build")

    def test_a_complete_player_run_writes_a_report(self):
        self.make_app(f'printf "{{}}" > "{self.evidence / "IL2CPP.json"}"\n')
        self.assertIsNone(self.run_player())

    def test_a_failed_sample_still_kills_and_reaps_a_timed_out_player(self):
        pid_file = self.root / "player.pid"
        self.make_app(f'echo $$ > "{pid_file}"\nexec sleep 60\n')
        with mock.patch("subprocess.run", side_effect=OSError("sample is missing")):
            error = self.run_player(timeout=0.2)
        self.assertIn("timed out after", error)
        self.assertIn("the stack sample failed: sample is missing", error)
        self.assert_gone(int(pid_file.read_text()))

    def test_a_hung_sample_times_out_and_the_player_is_still_killed(self):
        pid_file = self.root / "player.pid"
        self.make_app(f'echo $$ > "{pid_file}"\nexec sleep 60\n')
        bin_dir = self.root / "bin"
        bin_dir.mkdir()
        sample = bin_dir / "sample"
        sample.write_text(f"#!{sys.executable}\nimport time\ntime.sleep(60)\n")
        sample.chmod(0o755)
        with mock.patch.dict(os.environ, {"PATH": f"{bin_dir}:{os.environ['PATH']}"}):
            error = self.run_player(timeout=0.2, sample_timeout=0.2)
        self.assertIn("timed out after", error)
        self.assertIn("the stack sample failed", error)
        self.assert_gone(int(pid_file.read_text()))


class SummarizeTracesTests(unittest.TestCase):
    def test_summarize_traces_reports_first_diff_and_archives_traces(self):
        with tempfile.TemporaryDirectory() as tmp:
            evidence = Path(tmp)
            (evidence / "editor.json").write_text(json.dumps(report(KEYS)))
            (evidence / "editor.steps.tsv").write_text(f"{KEYS[0]}\ta,b\n{KEYS[1]}\tc,d\n")
            (evidence / "IL2CPP.steps.tsv").write_text(f"{KEYS[0]}\ta,b\n{KEYS[1]}\tc,d\n")
            (evidence / "CoreCLR.steps.tsv").write_text(f"{KEYS[0]}\ta,b\n{KEYS[1]}\tc,e\n")
            for backend, line in (("IL2CPP", "body v=(1,2,3)"), ("CoreCLR", "body v=(1,2,4)")):
                folder = evidence / "trace" / backend
                folder.mkdir(parents=True)
                safe = KEYS[1].replace("/", "_") + ".txt"
                (folder / safe).write_text(f"# before step 1\ninit=1\n# after step 1\nbody v=(0,0,0)\n# after step 2\n{line}\n")
            with mock.patch.object(compare, "BACKENDS", ["IL2CPP", "CoreCLR"]), \
                    mock.patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": ""}), \
                    redirect_stdout(io.StringIO()):
                compare.summarize_traces("diag", evidence)
            summary = (evidence / "trace-summary.md").read_text()
            self.assertIn(f"| `{KEYS[0]}` | identical |", summary)
            self.assertIn(f"| `{KEYS[1]}` | 2 |", summary)
            self.assertIn("# after step 2", summary)
            self.assertIn("IL2CPP: `body v=(1,2,3)`", summary)
            self.assertIn("CoreCLR: `body v=(1,2,4)`", summary)
            self.assertTrue((evidence / "trace.tar.gz").is_file())
            self.assertFalse((evidence / "trace").exists())


if __name__ == "__main__":
    unittest.main()
