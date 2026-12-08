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
    NOISE = [5, 0, 12, 3]
    MEANS = [0.1, 0.0, 0.3, 0.05]

    def test_identical_images_pass(self):
        self.assertEqual(envelope_status(0, [0, 0, 0, 0], 0.0, self.NOISE, self.MEANS), "ok")

    def test_a_candidate_no_worse_than_the_worst_noise_run_passes(self):
        self.assertEqual(envelope_status(40, [12, 7, 0, 9], 0.3, self.NOISE, self.MEANS), "ok (run envelope)")

    def test_more_pixels_outside_than_any_noise_run_fail(self):
        self.assertEqual(envelope_status(40, [13, 0, 0, 0], 0.1, self.NOISE, self.MEANS),
                         "13 pixels outside the run envelope (the noise runs leave up to 12)")

    def test_a_larger_mean_difference_fails(self):
        self.assertTrue(envelope_status(40, [0, 0, 0, 0], 0.31, self.NOISE, self.MEANS).startswith("mean difference 0.3100"))

    def test_too_few_noise_runs_or_a_missing_one_fail(self):
        self.assertEqual(envelope_status(1, [0, 0, 0], 0.0, [0, 0, 0], [0.0] * 3), "no run envelope (3 noise runs, need 4)")
        self.assertEqual(envelope_status(1, [], 0.0, [], [], "n1: no image"), "no run envelope (n1: no image)")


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

    def run_dir(self, name, changes, settings=None):
        """A run of one 8x4 grey shot, with {(x, y): (r, g, b)} changed."""
        directory = os.path.join(self.root, name)
        os.makedirs(directory)
        pixels = numpy.full((4, 8, 3), 100, dtype=numpy.uint8)
        for (x, y), value in changes.items():
            pixels[y, x] = value
        Image.fromarray(pixels, "RGB").save(os.path.join(directory, "shot.png"))
        entry = {"id": "shot", "file": "shot.png", "scene": "Level", "levelState": "Building"}
        with open(os.path.join(directory, "capture.json"), "w", encoding="utf-8") as stream:
            json.dump(dict(settings or self.SETTINGS, captures=[entry], expected=["shot"], failed=[]), stream)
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

    def test_the_envelope_compares_the_candidate_with_each_left_out_noise_run(self):
        # Every noise run has a pixel of its own; left out, it is outside the
        # others' mask: the envelope allows one pixel outside.
        noise = [self.run_dir("noise%d" % k, {(k, 0): (0, 0, 0)}) for k in range(4)]
        inside = self.compare(self.run_dir("candidate", {(7, 3): (0, 0, 0)}), noise, envelope="shot")
        self.assertEqual(inside["status"], "ok (run envelope)")
        self.assertEqual(inside["envelope"]["noiseOutside"], [1, 1, 1, 1])
        self.assertEqual(len(inside["envelope"]["pairMeans"]), 10)
        two = self.compare(self.run_dir("candidate2", {(7, 3): (0, 0, 0), (6, 3): (0, 0, 0)}), noise, envelope="shot")
        self.assertEqual(two["status"], "2 pixels outside the run envelope (the noise runs leave up to 1)")
        # Without --envelope the same pair fails the per-pixel mask.
        self.assertEqual(self.compare(self.run_dir("candidate3", {(7, 3): (0, 0, 0)}), noise)["status"],
                         "1 pixels differ outside the noise mask")

    def test_envelope_needs_noise_runs(self):
        baseline = self.run_dir("baseline", {})
        with self.assertRaises(SystemExit):
            compare.compare(baseline, baseline, os.path.join(self.root, "report"), 24, 1.0, 0.5, None, envelope="shot")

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
