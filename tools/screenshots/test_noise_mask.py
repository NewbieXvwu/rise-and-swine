"""Tests for noise_mask.py and compare.py --noise-runs; check.py runs them.

The compare.py tests need numpy and Pillow and are skipped without them.
"""
import json
import os
import tempfile
import unittest

from noise_mask import envelope_status, mask_status, noise_run_problem

try:
    import numpy
    from PIL import Image

    import compare
except ImportError:
    numpy = None


class MaskStatusTest(unittest.TestCase):
    def test_identical_images_pass_without_a_mask(self):
        self.assertEqual(mask_status(0, 0, 0, 100), "ok")
        self.assertEqual(mask_status(0, 0, 0, 100, mask_problem="no image"), "ok")
        self.assertEqual(mask_status(0, 0, 100, 100), "ok")

    def test_differences_inside_the_mask_pass(self):
        self.assertEqual(mask_status(3, 0, 5, 1000), "ok (noise mask)")

    def test_one_pixel_outside_the_mask_fails(self):
        self.assertEqual(mask_status(3, 1, 5, 1000), "1 pixels differ outside the noise mask")

    def test_a_large_mask_fails_a_differing_pair(self):
        self.assertTrue(mask_status(3, 0, 50, 1000, max_mask_percent=1.0).startswith("noise mask too large"))
        self.assertEqual(mask_status(3, 0, 50, 1000, max_mask_percent=5.0), "ok (noise mask)")

    def test_a_missing_mask_fails_a_differing_pair(self):
        self.assertEqual(mask_status(3, 0, 0, 1000, mask_problem="run: no image"), "no noise mask (run: no image)")


class EnvelopeStatusTest(unittest.TestCase):
    NOISE = [5, 0, 12, 3, 0, 400]
    PAIRS = [0.1, 0.0, 0.3, 0.05, 0.2, 9.0]

    def test_identical_images_pass(self):
        self.assertEqual(envelope_status(0, 0, 0.0, self.NOISE, self.PAIRS), "ok")

    def test_a_candidate_within_the_second_largest_counts_passes(self):
        self.assertEqual(envelope_status(40, 12, 0.3, self.NOISE, self.PAIRS), "ok (run envelope)")

    def test_one_unusual_noise_run_does_not_set_the_limit(self):
        # 400 is one run's count; the limit is the second largest, 12.
        self.assertEqual(envelope_status(40, 13, 0.1, self.NOISE, self.PAIRS), "13 pixels outside the run envelope (limit 12)")
        self.assertTrue(envelope_status(40, 0, 0.31, self.NOISE, self.PAIRS).startswith("mean difference 0.3100"))

    def test_a_differing_candidate_fails_an_envelope_of_identical_runs(self):
        self.assertEqual(envelope_status(3, 3, 0.0, [0] * 6, [0.0] * 21), "3 pixels outside the run envelope (limit 0)")
        self.assertEqual(envelope_status(3, 0, 0.001, [0] * 6, [0.0] * 21), "mean difference 0.0010 over the run envelope's 0.0000")

    def test_too_few_noise_runs_or_a_missing_one_fail(self):
        self.assertEqual(envelope_status(1, 0, 0.0, [0] * 5, [0.0] * 15), "no run envelope (5 noise runs, need 6)")
        self.assertEqual(envelope_status(1, 0, 0.0, [0] * 6, []), "no run envelope (6 noise runs, need 6)")
        self.assertEqual(envelope_status(1, 0, 0.0, [], [], "n1: no image"), "no run envelope (n1: no image)")


class NoiseRunProblemTest(unittest.TestCase):
    BASE = {"id": "a", "file": "a.png", "scene": "Level", "levelState": "Building"}

    def test_same_frame_has_no_problem(self):
        self.assertIsNone(noise_run_problem("a", self.BASE, dict(self.BASE), {}))

    def test_problems(self):
        self.assertEqual(noise_run_problem("a", self.BASE, None, {}), "no image")
        self.assertEqual(noise_run_problem("a", self.BASE, dict(self.BASE), {"a": "start: x"}), "capture failed (start: x)")
        self.assertEqual(noise_run_problem("a", self.BASE, dict(self.BASE, timedOut=True), {}), "timed out")
        self.assertIn("levelState", noise_run_problem("a", self.BASE, dict(self.BASE, levelState="Running"), {}))


@unittest.skipIf(numpy is None, "needs numpy and Pillow")
class CompareNoiseRunsTest(unittest.TestCase):
    SETTINGS = {"mode": "offscreen", "size": "8x4", "graphicsDevice": "Metal", "options": {"msaa": 4}}

    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = self.temp.name

    def tearDown(self):
        self.temp.cleanup()

    def run_dir(self, name, changes, settings=None, ids=("shot",)):
        """A run of 8x4 grey shots, each with {(x, y): (r, g, b)} changed."""
        directory = os.path.join(self.root, name)
        os.makedirs(directory)
        pixels = numpy.full((4, 8, 3), 100, dtype=numpy.uint8)
        for (x, y), value in changes.items():
            pixels[y, x] = value
        entries = []
        for capture_id in ids:
            Image.fromarray(pixels, "RGB").save(os.path.join(directory, capture_id + ".png"))
            entries.append({"id": capture_id, "file": capture_id + ".png", "scene": "Level", "levelState": "Building"})
        with open(os.path.join(directory, "capture.json"), "w", encoding="utf-8") as stream:
            json.dump(dict(settings or self.SETTINGS, captures=entries, expected=list(ids), failed=[]), stream)
        return directory

    def compare(self, candidate, noise_runs, **options):
        baseline = os.path.join(self.root, "baseline")
        if not os.path.exists(baseline):
            self.run_dir("baseline", {})
        results, _ = compare.compare(
            baseline, candidate, os.path.join(self.root, "report"), 24, 1.0, 0.5, None,
            noise_run_paths=noise_runs, max_mask_percent=options.get("max_mask_percent", 100.0),
            envelope=options.get("envelope"),
        )
        return results[0]

    def envelope_runs(self):
        """Six noise runs: runs 0 to 4 each with a pixel of their own, run 5
        with a whole row of its own (one unusual run)."""
        runs = [self.run_dir("noise%d" % k, {(k, 0): (0, 0, 0)}) for k in range(5)]
        runs.append(self.run_dir("noise5", {(x, 2): (0, 0, 0) for x in range(8)}))
        return runs

    def test_the_envelope_counts_each_noise_run_against_the_others(self):
        noise = self.envelope_runs()
        result = self.compare(self.run_dir("candidate", {(7, 3): (0, 0, 0)}), noise, envelope="shot")
        # Left out in turn, each run keeps its own pixels: one each, and the
        # unusual run's whole row. A union of all six would leave none.
        self.assertEqual(result["envelope"]["noiseOutside"], [1, 1, 1, 1, 1, 8])
        self.assertEqual(result["envelope"]["limit"], 1)
        self.assertEqual(len(result["envelope"]["pairMeans"]), 21)
        self.assertEqual(result["status"], "ok (run envelope)")

    def test_one_unusual_noise_run_does_not_widen_the_envelope(self):
        noise = self.envelope_runs()
        result = self.compare(self.run_dir("candidate", {(7, 3): (0, 0, 0), (6, 3): (0, 0, 0)}), noise, envelope="shot")
        self.assertEqual(result["status"], "2 pixels outside the run envelope (limit 1)")

    def test_shots_the_envelope_does_not_match_keep_the_mask(self):
        ids = ("shot", "run")
        noise = [self.run_dir("noise%d" % k, {(k, 0): (0, 0, 0)}, ids=ids) for k in range(6)]
        baseline = self.run_dir("baseline", {}, ids=ids)
        results, _ = compare.compare(
            baseline, self.run_dir("candidate", {(7, 3): (0, 0, 0)}, ids=ids), os.path.join(self.root, "report"),
            24, 1.0, 0.5, None, noise_run_paths=noise, max_mask_percent=100.0, envelope="^run$",
        )
        by_id = {r["id"]: r for r in results}
        self.assertEqual(by_id["shot"]["status"], "1 pixels differ outside the noise mask")
        self.assertNotIn("envelope", by_id["shot"])
        self.assertEqual(by_id["run"]["status"], "ok (run envelope)")

    def test_the_mask_size_limit_does_not_apply_to_envelope_shots(self):
        noise = self.envelope_runs()
        candidate = self.run_dir("candidate", {(0, 0): (0, 0, 0)})
        self.assertTrue(self.compare(candidate, noise, max_mask_percent=1.0)["status"].startswith("noise mask too large"))
        self.assertEqual(self.compare(candidate, noise, max_mask_percent=1.0, envelope="shot")["status"], "ok (run envelope)")

    def test_an_envelope_needs_six_noise_runs(self):
        noise = self.envelope_runs()[:5]
        result = self.compare(self.run_dir("candidate", {(0, 0): (0, 0, 0)}), noise, envelope="shot")
        self.assertEqual(result["status"], "no run envelope (5 noise runs, need 6)")

    def test_an_envelope_that_matches_nothing_or_is_not_a_regex_is_refused(self):
        noise = self.envelope_runs()
        for pattern in ("^nothing$", "("):
            with self.assertRaises(SystemExit):
                self.compare(self.run_dir("candidate-" + str(len(pattern)), {}), noise, envelope=pattern)

    def test_envelope_needs_noise_runs(self):
        baseline = self.run_dir("baseline", {})
        for pattern in ("shot", ""):
            with self.assertRaises(SystemExit):
                compare.compare(baseline, baseline, os.path.join(self.root, "report"), 24, 1.0, 0.5, None, envelope=pattern)

    def test_a_difference_of_one_level_outside_the_mask_fails(self):
        # The plain thresholds would pass it: one pixel, below --pixel-threshold.
        result = self.compare(self.run_dir("candidate", {(1, 1): (101, 100, 100)}), [self.run_dir("noise", {(5, 2): (0, 0, 0)})])
        self.assertEqual(result["status"], "1 pixels differ outside the noise mask")
        self.assertEqual(result["outside"], 1)

    def test_differences_inside_the_mask_of_any_noise_run_pass(self):
        noise = [self.run_dir("noise1", {(5, 2): (0, 0, 0)}), self.run_dir("noise2", {(1, 1): (99, 100, 100)})]
        result = self.compare(self.run_dir("candidate", {(1, 1): (200, 0, 0), (5, 2): (7, 7, 7)}), noise)
        self.assertEqual(result["status"], "ok (noise mask)")
        self.assertAlmostEqual(result["maskPercent"], 2 * 100.0 / 32)
        self.assertTrue(os.path.exists(os.path.join(self.root, "report", result["mask"])))

    def test_mask_size_limit(self):
        noise = [self.run_dir("noise", {(5, 2): (0, 0, 0)})]
        result = self.compare(self.run_dir("candidate", {(5, 2): (7, 7, 7)}), noise, max_mask_percent=1.0)
        self.assertTrue(result["status"].startswith("noise mask too large"), result["status"])

    def test_noise_run_taken_another_way_is_refused(self):
        noise = self.run_dir("noise", {}, dict(self.SETTINGS, size="16x8"))
        with self.assertRaises(SystemExit):
            self.compare(self.run_dir("candidate", {}), [noise])

    def test_noise_and_noise_runs_are_exclusive(self):
        baseline = self.run_dir("baseline", {})
        with self.assertRaises(SystemExit):
            compare.compare(baseline, baseline, os.path.join(self.root, "report"), 24, 1.0, 0.5, None,
                            noise_paths=["metrics.json"], noise_run_paths=[baseline])


if __name__ == "__main__":
    unittest.main()
