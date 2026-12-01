"""Tests for run_settings.py; check.py runs them."""
import unittest

from run_settings import settings_mismatch


def run(**options):
    return {"mode": "offscreen", "size": "1920x1080", "graphicsDevice": "Metal", "options": options}


OLD = {"msaa": 4, "rcas": True, "bicubic": True}


class SettingsMismatchTest(unittest.TestCase):
    def test_same_options_match(self):
        self.assertEqual(settings_mismatch(run(**OLD), run(**OLD)), [])

    def test_old_run_has_the_default_text_options(self):
        new = run(sharpText=True, locale="en-EN", **OLD)
        self.assertEqual(settings_mismatch(run(**OLD), new), [])
        self.assertEqual(settings_mismatch(new, run(**OLD)), [])

    def test_other_text_options_do_not_match_an_old_run(self):
        self.assertEqual(len(settings_mismatch(run(**OLD), run(sharpText=False, locale="en-EN", **OLD))), 1)
        self.assertEqual(len(settings_mismatch(run(**OLD), run(sharpText=True, locale="zh-CN", **OLD))), 1)

    def test_other_settings_still_count(self):
        self.assertEqual(len(settings_mismatch(run(**OLD), run(msaa=1, rcas=True, bicubic=True))), 1)
        self.assertEqual(len(settings_mismatch(dict(run(**OLD), size="3840x2160"), run(**OLD))), 1)

    def test_runs_without_capture_json_match(self):
        self.assertEqual(settings_mismatch({}, {}), [])
        self.assertEqual(len(settings_mismatch({}, run(**OLD))), 4)


if __name__ == "__main__":
    unittest.main()
