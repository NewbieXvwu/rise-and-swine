"""Tests for match_baseline.py; tools/check.py runs them."""

import copy
import io
import json
import os
import tempfile
import unittest
from contextlib import redirect_stdout

import match_baseline


def report(**hashes):
    return {
        "unity": "6000.7.0b11",
        "platform": "linuxeditor-x64",
        "selection": ".*",
        "steps": 120,
        "timestep": 0.019999992102384567,
        "seconds": 180.0,
        "results": [
            {"key": key, "missing": value is None, "runs": 0 if value is None else 1, "passes": 0,
             "hash": value or "", "simulatedSteps": 0 if value is None else 120, "startTicks": 7}
            for key, value in hashes.items()
        ],
    }


INTEL = report(a="1111", b="2222", c=None)
AMD = report(a="1111", b="3333", c=None)


class MatchBaselineTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.write("linuxeditor-x64.intel-xeon-6975p-c.strict.json", INTEL)
        self.write("linuxeditor-x64.amd-epyc-7763-64-core-processor.strict.json", AMD)
        self.write("osxeditor-arm64.strict.json", report(a="9999", b="9999", c=None))
        self.write("linuxeditor-x64.statistical.json", INTEL)

    def write(self, name, content):
        with open(os.path.join(self.directory.name, name), "w", encoding="utf-8") as handle:
            json.dump(content, handle)

    def run_main(self, content):
        path = os.path.join(self.directory.name, "report.json")
        with open(path, "w", encoding="utf-8") as handle:
            json.dump(content, handle)
        output = io.StringIO()
        with redirect_stdout(output):
            status = match_baseline.main(["match_baseline.py", path, self.directory.name])
        return status, output.getvalue()

    def test_only_strict_baselines_of_the_same_platform_are_candidates(self):
        self.assertEqual(match_baseline.candidates(AMD, self.directory.name), [
            "linuxeditor-x64.amd-epyc-7763-64-core-processor.strict.json",
            "linuxeditor-x64.intel-xeon-6975p-c.strict.json",
        ])

    def test_a_report_matching_one_baseline_passes_and_names_it(self):
        other_cpu = copy.deepcopy(AMD)
        other_cpu["seconds"] = 264.7
        for row in other_cpu["results"]:
            row["startTicks"] = 8
        status, output = self.run_main(other_cpu)
        self.assertEqual(status, 0)
        self.assertIn("Matches linuxeditor-x64.amd-epyc-7763-64-core-processor.strict.json", output)
        self.assertNotIn("intel", output)

    def test_one_different_hash_fails(self):
        status, output = self.run_main(report(a="1111", b="4444", c=None))
        self.assertEqual(status, 1)
        self.assertIn("Differs from linuxeditor-x64.intel-xeon-6975p-c.strict.json in 1 entry:", output)
        self.assertIn("b: 2222/120/0 → 4444/120/0 (hash/steps/pass)", output)

    def test_steps_and_passes_count(self):
        steps = copy.deepcopy(INTEL)
        steps["results"][0]["simulatedSteps"] = 119
        passes = copy.deepcopy(INTEL)
        passes["results"][0]["passes"] = 1
        for content in (steps, passes):
            self.assertEqual(self.run_main(content)[0], 1)

    def test_inventory_changes_fail(self):
        fewer = copy.deepcopy(INTEL)
        del fewer["results"][1]
        now_present = copy.deepcopy(INTEL)
        now_present["results"][2].update(missing=False, hash="5555", simulatedSteps=120)
        for content in (fewer, now_present):
            self.assertEqual(self.run_main(content)[0], 1)

    def test_another_unity_version_fails(self):
        other = copy.deepcopy(INTEL)
        other["unity"] = "6000.7.0b12"
        status, output = self.run_main(other)
        self.assertEqual(status, 1)
        self.assertIn("unity '6000.7.0b11' → '6000.7.0b12'", output)

    def test_no_candidates_fails(self):
        other = copy.deepcopy(INTEL)
        other["platform"] = "windowseditor-x64"
        status, output = self.run_main(other)
        self.assertEqual(status, 1)
        self.assertIn("No strict baselines for windowseditor-x64", output)


if __name__ == "__main__":
    unittest.main()
