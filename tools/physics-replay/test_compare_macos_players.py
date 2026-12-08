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

    def test_overrides_replace_session_fields_and_report_names_the_file_required(self):
        copy = self.root / "session.json"
        table = self.evidence / "level-source-check.md"
        # The player is called with -batchmode -logFile <log> -rsReplaySession <session> <batch>.
        self.make_app(f'cp "$5" "{copy}"\ntouch "{table}"\n')
        with ExitStack() as stack:
            stack.enter_context(mock.patch.object(compare, "OUTPUT", self.output))
            stack.enter_context(redirect_stdout(io.StringIO()))
            error = compare.run_player("IL2CPP", "level-source", self.evidence, self.plan, {},
                                       overrides={"traceFolder": "/traces"}, report=table)
        self.assertIsNone(error)
        self.assertEqual(json.loads(copy.read_text())["traceFolder"], "/traces")

    def test_a_stale_report_and_logs_from_an_earlier_run_do_not_count(self):
        report = self.evidence / "IL2CPP.json"
        report.write_text("{}")
        stale_log = self.evidence / "IL2CPP-07.log"
        stale_log.write_text("did not load its baked level\n")
        self.make_app("exit 0\n")
        self.assertEqual(self.run_player(), "finished every batch but wrote no report")
        self.assertFalse(stale_log.exists())


class LevelSourceTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)

    def write_log(self, folder, name, text):
        folder.mkdir(parents=True, exist_ok=True)
        (folder / name).write_text(text)

    def test_baked_level_failures_are_found_in_the_backend_logs(self):
        self.write_log(self.root, "IL2CPP-00.log", "loading\n")
        self.write_log(self.root, "IL2CPP-01.log", "ok\nLevelLoader: Level_05 did not load its baked level (x), so it loads its binary data instead.\n")
        self.write_log(self.root, "IL2CPP-02.log", "LevelLoader: Level_15 stopped loading its baked level (y).\n")
        self.write_log(self.root, "Mono2x-00.log", "did not load its baked level\n")
        failures = compare.baked_level_failures(self.root, "IL2CPP")
        self.assertEqual(len(failures), 2)
        self.assertTrue(failures[0].startswith("IL2CPP-01.log:2: "))
        self.assertTrue(failures[1].startswith("IL2CPP-02.log:1: "))

    def level_source(self, player_log, player_error=None, table="| table |\n"):
        evidence = self.root / "evidence"

        def export(editor, folder, selection, env):
            (folder / "plan.json").write_text(json.dumps({"batches": [{}, {}]}))

        def run_player(backend, scope, folder, plan, env, overrides=None, report=None):
            self.assertEqual(overrides, {"traceFolder": str(folder / "traces")})
            self.write_log(folder, f"{backend}-01.log", player_log)
            if table is not None:
                report.write_text(table)
            return player_error

        with mock.patch.object(compare, "EVIDENCE", evidence), \
                mock.patch.object(compare, "BACKENDS", ["IL2CPP"]), \
                mock.patch.object(compare, "export_level_source_plan", export), \
                mock.patch.object(compare, "run_player", run_player), \
                mock.patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": ""}), \
                redirect_stdout(io.StringIO()):
            errors = compare.level_source("^episode_1/", "Unity", {})
        return errors, (evidence / "level-source" / "summary.md").read_text()

    def test_a_clean_run_passes_and_shows_the_comparison(self):
        errors, summary = self.level_source("all levels loaded\n")
        self.assertEqual(errors, [])
        self.assertIn("| table |", summary)
        self.assertIn("2 batches", summary)

    def test_a_baked_level_that_fell_back_fails_the_check(self):
        errors, _ = self.level_source("LevelLoader: Level_05 did not load its baked level (z), so it loads its binary data instead.\n")
        self.assertEqual(len(errors), 1)
        self.assertIn("1 baked level(s) did not load", errors[0])

    def test_a_failed_batch_fails_the_check(self):
        errors, summary = self.level_source("", player_error="batch 2/2 exited with 1", table=None)
        self.assertEqual(errors, ["level-source IL2CPP: batch 2/2 exited with 1"])
        self.assertIn("No comparison was written.", summary)


if __name__ == "__main__":
    unittest.main()
