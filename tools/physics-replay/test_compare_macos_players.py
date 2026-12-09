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


class CompareWithBaseTests(unittest.TestCase):
    """Each run against the same run on the merge base (RS_REPLAY_BASE_EVIDENCE, compare-base)."""

    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)
        self.head = self.root / "head"
        self.base = self.root / "base"
        for root in (self.head, self.base):
            for run in ("editor", "IL2CPP", "Mono2x"):
                self.write(root, run, report(KEYS))
            (root / "machine.txt").write_text("Apple M1 (Virtual)\n")
        patcher = mock.patch.object(compare, "BACKENDS", ["IL2CPP", "Mono2x"])
        patcher.start()
        self.addCleanup(patcher.stop)

    def write(self, root, run, content, scope="pilot"):
        (root / scope).mkdir(parents=True, exist_ok=True)
        (root / scope / f"{run}.json").write_text(json.dumps(content))

    def changed(self, key, **fields):
        content = report(KEYS)
        for row in content["results"]:
            if row["key"] == key:
                row.update(fields)
        return content

    def compare(self):
        errors = []
        lines = compare.compare_with_base("pilot", self.head / "pilot", self.base, errors)
        return errors, "\n".join(lines)

    def row(self, text, name):
        line = next(line for line in text.splitlines() if line.startswith(f"| {name} |"))
        return [cell.strip() for cell in line.strip("|").split("|")]

    def test_identical_runs_pass(self):
        errors, text = self.compare()
        self.assertEqual(errors, [])
        self.assertEqual(self.row(text, "IL2CPP player")[1:5], ["2", "0", "0", "0"])
        self.assertEqual(self.row(text, "Editor")[1], "2")

    def test_a_changed_hash_in_one_backend_fails_for_that_backend_only(self):
        self.write(self.head, "Mono2x", self.changed(KEYS[1], hash="other"))
        errors, text = self.compare()
        self.assertEqual(len(errors), 1)
        self.assertTrue(errors[0].startswith("pilot Mono2x: differs from the merge base: 1 differing row(s)"))
        self.assertIn(f"first {KEYS[1]}", errors[0])
        self.assertEqual(self.row(text, "Mono2x player")[2], "1")
        self.assertEqual(self.row(text, "IL2CPP player")[2], "0")

    def test_changed_steps_or_result_fail_too(self):
        self.write(self.head, "IL2CPP", self.changed(KEYS[0], simulatedSteps=119))
        self.write(self.head, "editor", self.changed(KEYS[0], passes=0))
        errors, _ = self.compare()
        self.assertEqual(sorted(error.split(":")[0] for error in errors), ["pilot IL2CPP", "pilot editor"])

    def test_a_player_that_differs_from_the_editor_as_on_the_merge_base_passes(self):
        # The reason for the comparison: the players already differ from the
        # Editor, so only the comparison with the same backend sees a change.
        for root in (self.head, self.base):
            self.write(root, "IL2CPP", self.changed(KEYS[0], hash="player-hash"))
        errors, _ = self.compare()
        self.assertEqual(errors, [])
        self.write(self.head, "IL2CPP", self.changed(KEYS[0], hash="new-player-hash"))
        errors, _ = self.compare()
        self.assertEqual(len(errors), 1)
        self.assertIn("pilot IL2CPP: differs from the merge base", errors[0])

    def test_the_first_differing_step_comes_from_the_step_hashes(self):
        self.write(self.head, "IL2CPP", self.changed(KEYS[0], hash="other"))
        (self.base / "pilot" / "IL2CPP.steps.tsv").write_text(f"{KEYS[0]}\ta,b,c\n")
        (self.head / "pilot" / "IL2CPP.steps.tsv").write_text(f"{KEYS[0]}\ta,x,c\n")
        errors, _ = self.compare()
        self.assertIn(f"first {KEYS[0]} (step 2)", errors[0])

    def test_rows_only_on_one_side_fail(self):
        extra = "episode_2/scenario_69/one-star"
        self.write(self.head, "IL2CPP", report([KEYS[0], extra]))
        errors, text = self.compare()
        self.assertEqual(len(errors), 1)
        self.assertIn("1 only on the merge base, 1 only here", errors[0])
        self.assertEqual(self.row(text, "IL2CPP player")[3:5], ["1", "1"])

    def test_another_engine_selection_or_timestep_is_not_compared(self):
        self.write(self.base, "IL2CPP", report(KEYS, steps=1000))
        self.write(self.base, "Mono2x", report(KEYS, unity="6000.7.0b12"))
        errors, _ = self.compare()
        self.assertEqual(errors, ["pilot IL2CPP: the merge base's report has another steps",
                                  "pilot Mono2x: the merge base's report has another unity"])

    def test_a_missing_report_on_either_side_fails(self):
        (self.base / "pilot" / "IL2CPP.json").unlink()
        (self.head / "pilot" / "Mono2x.json").unlink()
        errors, _ = self.compare()
        self.assertEqual(errors, ["pilot IL2CPP: no report on the merge base to compare with the merge base",
                                  "pilot Mono2x: no report here to compare with the merge base"])

    def test_a_merge_base_without_the_scope_fails(self):
        errors = []
        compare.compare_with_base("full", self.head / "pilot", self.base, errors)
        self.assertEqual(errors, [f"full merge base: no full evidence in {self.base}"])

    def test_an_unfinished_merge_base_run_is_not_compared(self):
        (self.base / "errors.txt").write_text("Incomplete measurement:\n- full IL2CPP: batch 3/14 timed out\n")
        errors, text = self.compare()
        self.assertEqual(len(errors), 1)
        self.assertIn("its own run did not finish cleanly (full IL2CPP: batch 3/14 timed out)", errors[0])
        self.assertNotIn("| IL2CPP player |", text)

    def test_another_cpu_is_not_compared(self):
        (self.head / "machine.txt").write_text("Apple M2\n")
        (self.base / "machine.txt").write_text("Apple M1 (Virtual)\n")
        errors, _ = self.compare()
        self.assertEqual(len(errors), 1)
        self.assertIn("another CPU (Apple M1 (Virtual), here Apple M2)", errors[0])
        (self.base / "machine.txt").write_text("Apple M2\n")
        self.assertEqual(self.compare()[0], [])

    def test_a_run_that_recorded_no_cpu_is_not_compared(self):
        # Without machine.txt on both sides the CPU check would pass unchecked.
        for root, side in ((self.base, "the merge base's run"), (self.head, "this run")):
            (root / "machine.txt").unlink()
            errors, text = self.compare()
            self.assertEqual(len(errors), 1)
            self.assertIn(f"{side} recorded no CPU (machine.txt)", errors[0])
            self.assertNotIn("| IL2CPP player |", text)

    def test_the_recording_compares_with_the_merge_base_when_given_one(self):
        evidence = self.head / "pilot"
        self.write(self.head, "IL2CPP", self.changed(KEYS[0], hash="other"))
        errors = []
        with mock.patch.object(compare, "BASELINE", evidence / "editor.json"), \
                mock.patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": "", "RS_REPLAY_BASE_EVIDENCE": str(self.base)}), \
                redirect_stdout(io.StringIO()):
            compare.compare("pilot", evidence, errors)
        self.assertEqual(len(errors), 1)
        self.assertIn("pilot IL2CPP: differs from the merge base", errors[0])
        self.assertIn("#### pilot: against the merge base", (evidence / "summary.md").read_text())

    def test_the_recording_without_a_merge_base_does_not_compare(self):
        evidence = self.head / "pilot"
        errors = []
        with mock.patch.object(compare, "BASELINE", evidence / "editor.json"), \
                mock.patch.dict(os.environ, {"GITHUB_STEP_SUMMARY": "", "RS_REPLAY_BASE_EVIDENCE": ""}), \
                redirect_stdout(io.StringIO()):
            compare.compare("pilot", evidence, errors)
        self.assertEqual(errors, [])
        self.assertNotIn("merge base", (evidence / "summary.md").read_text())

    def run_cli(self, *argv):
        with redirect_stdout(io.StringIO()) as output, mock.patch("sys.stderr", io.StringIO()):
            code = compare.compare_base_main(list(argv))
        return code, output.getvalue()

    def write_full(self):
        for root in (self.head, self.base):
            for run in ("editor", "IL2CPP", "Mono2x"):
                self.write(root, run, report(KEYS), scope="full")

    def test_compare_base_on_downloaded_folders(self):
        self.write_full()
        (self.head / "commit.txt").write_text("head-sha\n")
        (self.base / "commit.txt").write_text("base-sha\n")
        code, output = self.run_cli(str(self.head), str(self.base))
        self.assertEqual(code, 0)
        self.assertIn("Comparing head-sha with its merge base base-sha.", output)
        self.write(self.head, "IL2CPP", self.changed(KEYS[0], hash="other"))
        code, output = self.run_cli(str(self.head), str(self.base))
        self.assertEqual(code, 1)
        self.assertIn("- pilot IL2CPP: differs from the merge base", output)

    def test_compare_base_compares_every_scope(self):
        self.write_full()
        self.write(self.head, "Mono2x", self.changed(KEYS[1], hash="other"), scope="full")
        code, output = self.run_cli(str(self.head), str(self.base))
        self.assertEqual(code, 1)
        self.assertIn("- full Mono2x: differs from the merge base", output)
        self.assertNotIn("- pilot", output)

    def test_compare_base_rejects_an_unfinished_run_or_missing_evidence(self):
        (self.head / "errors.txt").write_text("Incomplete measurement:\n- full Editor: not started\n")
        code, output = self.run_cli(str(self.head), str(self.base))
        self.assertEqual(code, 1)
        self.assertIn("this run did not finish cleanly (full Editor: not started)", output)
        code, output = self.run_cli(str(self.root / "nothing"), str(self.base))
        self.assertEqual(code, 1)
        self.assertIn("pilot: no pilot evidence", output)
        self.assertEqual(self.run_cli(str(self.head))[0], 2)

    def test_compare_base_rejects_a_run_without_every_scope(self):
        # A run stopped before it wrote errors.txt may have only the pilot;
        # passing on the pilot alone would hide the full scope.
        code, output = self.run_cli(str(self.head), str(self.base))
        self.assertEqual(code, 1)
        self.assertIn("- full: no full evidence", output)
        self.assertNotIn("- pilot", output)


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
