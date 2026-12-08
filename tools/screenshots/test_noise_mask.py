"""Tests for noise_mask.py and compare.py --noise-runs; check.py runs them.

The compare.py tests need numpy and Pillow and are skipped without them.
"""
import json
import os
import tempfile
import unittest

from noise_mask import mask_status, noise_run_problem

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
        )
        return results[0]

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
