"""Tests for compare_statistical.py; tools/check.py runs them."""

import io
import json
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
import tempfile
import unittest

import compare_statistical as compare


def row(key, runs=50, passes=0, steps=None, missing=False, stale=False):
    return {"key": key, "missing": missing, "staleClock": stale, "runs": 0 if missing else runs,
            "passes": passes, "CompletionSteps": steps if steps is not None else [500] * passes}


def report(rows, **overrides):
    content = {"unity": "6000.7.0b11", "platform": "osxplayer-arm64-il2cpp", "selection": ".*",
               "steps": 1000, "timestep": 0.02, "seconds": 1.0, "results": rows}
    content.update(overrides)
    return content


class CompareTests(unittest.TestCase):
    def check(self, baseline, candidate, plan=None):
        lines, failures, unusable = compare.compare(baseline, candidate, plan=plan)
        self.failures = failures
        return "\n".join(lines), sum(failures.values()), unusable

    def test_the_same_results_pass(self):
        rows = [row("e/l1/one-star", passes=20), row("e/l1/three-star", missing=True)]
        text, failures, unusable = self.check(report(rows), report(rows))
        self.assertEqual((failures, unusable), (0, []))
        self.assertIn("Pass rate outside tolerance (5 points + 1.96 pooled SE): **0**", text)

    def test_tolerance_matches_the_csharp_formula(self):
        # 25/50 against 25/50 + d: pooled 0.5, SE sqrt(0.25 * 2 / 50) = 0.1.
        self.assertAlmostEqual(compare.tolerance({"passes": 25, "runs": 50}, {"passes": 25, "runs": 50}), 0.05 + 0.196)

    def test_a_pass_rate_outside_tolerance_fails(self):
        text, failures, _ = self.check(report([row("e/l1/one-star", passes=50)]), report([row("e/l1/one-star", runs=25, passes=1)]))
        self.assertEqual(failures, 1)
        self.assertIn("`e/l1/one-star`: 50/50 → 1/25", text)
        self.assertIn("Never passes on one side, passes on the other: **0**", text)

    def test_a_small_move_within_tolerance_passes(self):
        _, failures, _ = self.check(report([row("e/l1/one-star", passes=26)]), report([row("e/l1/one-star", runs=10, passes=4)]))
        self.assertEqual(failures, 0)

    def test_a_flip_is_listed(self):
        text, failures, _ = self.check(report([row("e/l1/one-star", passes=0)]), report([row("e/l1/one-star", passes=2)]))
        self.assertEqual(failures, 0)
        self.assertIn("Never passes on one side, passes on the other: **1**", text)

    def test_completion_time_moving_more_than_ten_percent_fails(self):
        baseline = report([row("e/l1/one-star", passes=5, steps=[400, 410, 420, 430, 440])])
        slower = report([row("e/l1/one-star", passes=5, steps=[470, 480, 470, 480, 490])])
        text, failures, _ = self.check(baseline, slower)
        self.assertEqual(failures, 1)
        self.assertIn("median 420 → 480 steps (+14.3%)", text)
        close = report([row("e/l1/one-star", passes=5, steps=[430, 440, 450, 460, 470])])
        self.assertEqual(self.check(baseline, close)[1], 0)

    def test_completion_time_needs_enough_passing_seeds(self):
        baseline = report([row("e/l1/one-star", passes=2, steps=[400, 400])])
        candidate = report([row("e/l1/one-star", passes=2, steps=[900, 900])])
        text, failures, _ = self.check(baseline, candidate)
        self.assertEqual(failures, 0)
        self.assertIn("not compared", text)

    def test_an_editor_baseline_without_completion_times(self):
        baseline = report([dict(row("e/l1/one-star", passes=50), CompletionSteps=None)], platform="osxeditor-arm64")
        text, failures, _ = self.check(baseline, report([row("e/l1/one-star", passes=10, runs=10)]))
        self.assertEqual(failures, 0)
        self.assertIn("a side has no completion steps", text)

    def test_the_baseline_may_cover_more_levels(self):
        baseline = report([row("e/l1/one-star", passes=3), row("e/l2/one-star", passes=9)])
        text, failures, unusable = self.check(baseline, report([row("e/l1/one-star", passes=3)]))
        self.assertEqual((failures, unusable), (0, []))
        self.assertIn("has 1 more level(s), not compared", text)
        self.assertIn("| candidate | 1 | 1 | 50 | 3 (6.0%) |", text)

    def test_a_level_the_baseline_lacks_is_unusable(self):
        _, _, unusable = self.check(report([row("e/l1/one-star")]), report([row("e/l2/one-star")]))
        self.assertIn("does not cover 1 level(s) of the candidate, first e/l2", unusable[0])

    def test_different_steps_are_unusable(self):
        _, _, unusable = self.check(report([row("e/l1/one-star")]), report([row("e/l1/one-star")], steps=120))
        self.assertEqual(unusable, ["steps differ: 1000 in the baseline, 120 in the candidate"])

    def test_inventory_and_stale_rows_fail(self):
        baseline = report([row("e/l1/one-star"), row("e/l1/three-star", missing=True), row("e/l1/three-star-2", stale=True)])
        candidate = report([row("e/l1/one-star"), row("e/l1/three-star"), row("e/l1/three-star-2")])
        text, failures, _ = self.check(baseline, candidate)
        self.assertEqual(failures, 2)
        self.assertEqual(self.failures, {"inventory differs": 1, "stale baseline rows": 1})
        self.assertIn("Blueprint inventory differs (missing on one side, or no runs): **1**", text)
        self.assertIn("stale pre-batch clock", text)

    def test_a_zero_median_does_not_divide(self):
        baseline = report([row("e/l1/one-star", passes=3, steps=[0, 0, 0])])
        candidate = report([row("e/l1/one-star", passes=3, steps=[5, 5, 5])])
        text, failures, _ = self.check(baseline, candidate)
        self.assertEqual(self.failures, {"completion time moved": 1})
        self.assertIn("median 0 → 5 steps, 3 and 3 passing seeds", text)

    def test_a_row_with_fewer_seeds_than_planned_is_unusable(self):
        plan = {"samples": 10, "batches": [{"loaderPaths": ["Assets/Resources/levels/e/l1_loader.prefab"]}]}
        _, _, unusable = self.check(report([row("e/l1/one-star")]), report([row("e/l1/one-star", runs=7)]), plan)
        self.assertEqual(unusable, ["1 row(s) of the candidate did not run the plan's 10 seeds, first e/l1/one-star"])

    def test_a_planned_level_without_rows_is_unusable(self):
        plan = {"samples": 50, "batches": [{"loaderPaths": ["Assets/Resources/levels/e/l1_loader.prefab"]},
                            {"loaderPaths": ["Assets/Resources/levels/e/sandbox_loader.prefab"]}]}
        _, _, unusable = self.check(report([row("e/l1/one-star")]), report([row("e/l1/one-star")]), plan)
        self.assertEqual(unusable, ["1 planned level(s) have no row in the candidate, first e/sandbox"])


class MergeTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.root = Path(self.directory.name)

    def tearDown(self):
        self.directory.cleanup()

    def write(self, name, content):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(content))
        return path

    def test_shards_merge_into_one_report(self):
        self.write("run/IL2CPP-s0-w0.statistical.json", report([row("e/l1/one-star", passes=1)], seconds=2.0))
        self.write("run/IL2CPP-s1-w0.statistical.json", report([row("e/l2/one-star", passes=2)], seconds=3.0))
        merged = compare.load_side(self.root / "run")
        self.assertEqual([r["key"] for r in merged["results"]], ["e/l1/one-star", "e/l2/one-star"])
        self.assertEqual(merged["seconds"], 5.0)

    def test_a_repeated_row_or_another_engine_is_refused(self):
        self.write("a/x.statistical.json", report([row("e/l1/one-star")]))
        self.write("a/y.statistical.json", report([row("e/l1/one-star")]))
        with self.assertRaisesRegex(compare.Unusable, "is in both"):
            compare.load_side(self.root / "a")
        self.write("b/x.statistical.json", report([row("e/l1/one-star")]))
        self.write("b/y.statistical.json", report([row("e/l2/one-star")], unity="7000.0.0a23"))
        with self.assertRaisesRegex(compare.Unusable, "unity"):
            compare.load_side(self.root / "b")

    def test_main_exit_status_and_merged_output(self):
        baseline = self.write("base.json", report([row("e/l1/one-star", passes=50)]))
        self.write("cand/IL2CPP-s0-w0.statistical.json", report([row("e/l1/one-star", passes=0)]))
        merged = self.root / "merged.json"
        with redirect_stdout(io.StringIO()):
            self.assertEqual(compare.main([str(baseline), str(self.root / "cand"), "--merged", str(merged)]), 1)
            self.assertEqual(compare.main([str(baseline), str(self.root / "cand"), "--report-only"]), 0)
        self.assertEqual(json.loads(merged.read_text())["results"][0]["passes"], 0)
        with redirect_stderr(io.StringIO()), redirect_stdout(io.StringIO()):
            self.assertEqual(compare.main([str(baseline), str(self.root / "nothing-here")]), 2)
            broken = self.write("broken.statistical.json", report([{"key": "e/l1/one-star"}]))
            self.assertEqual(compare.main([str(broken), str(self.root / "cand")]), 2)


if __name__ == "__main__":
    unittest.main()
