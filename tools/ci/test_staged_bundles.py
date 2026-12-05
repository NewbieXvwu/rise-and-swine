"""Tests for staged_bundles.py, the staged asset bundles of local-unity-check.sh.

They run against a temporary project folder; no Unity. The key is whatever
the Editor would compute (LocalCheckBundles.Key), so any 64-digit hex string.
"""

import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest

DIRECTORY = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, DIRECTORY)

import staged_bundles  # noqa: E402
from staged_bundles import CACHE, KEY_FILE, STAGED  # noqa: E402

MAIN = "a" * 64
PR = "b" * 64
OTHER = "c" * 64


class StagedBundlesTests(unittest.TestCase):
    def setUp(self):
        self.project = tempfile.mkdtemp(prefix="rs-staged-bundles-test-")
        self.addCleanup(shutil.rmtree, self.project)
        os.makedirs(self.path(STAGED))
        self.clock = time.time() - 1000

    def path(self, *names):
        return os.path.join(self.project, *names)

    def build(self, key, files):
        """What a run does after `prepare` says build: Unity stages the
        bundles (and writes .meta files beside them), then `record`."""
        self.assertEqual(staged_bundles.prepare(self.project, key), "build")
        for name, content in files.items():
            self.write(name, content)
            self.write(name + ".meta", "guid: 0\n")
        staged_bundles.record(self.project, key)
        # Cache entries are ordered by modification time; give each a
        # distinct one.
        self.clock += 10
        os.utime(self.path(CACHE, key), (self.clock, self.clock))

    def write(self, name, content):
        with open(self.path(STAGED, name), "w", encoding="utf-8") as f:
            f.write(content)

    def staged(self):
        """The staged bundles and their contents, .meta files aside."""
        result = {}
        for name in sorted(os.listdir(self.path(STAGED))):
            if not name.endswith(".meta"):
                with open(self.path(STAGED, name), encoding="utf-8") as f:
                    result[name] = f.read()
        return result

    def cached(self):
        return sorted(os.listdir(self.path(CACHE)))

    def test_a_first_run_builds_and_the_next_one_keeps_the_bundles(self):
        self.write("Stale.unity3d", "from a tree nobody recorded")
        self.build(MAIN, {"Episode_1_Levels.unity3d": "main"})
        self.assertEqual(self.staged(), {"Episode_1_Levels.unity3d": "main"})
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "current")
        self.assertEqual(self.staged(), {"Episode_1_Levels.unity3d": "main"})
        self.assertEqual(self.cached(), [MAIN])

    def test_a_new_key_empties_the_staged_folder(self):
        self.build(MAIN, {"Episode_1_Levels.unity3d": "main", "Gone.unity3d": "main"})
        self.assertEqual(staged_bundles.prepare(self.project, PR), "build")
        # Nothing of the old set is left, .meta files included, and nothing
        # claims to be staged until the new set is recorded.
        self.assertEqual(os.listdir(self.path(STAGED)), [])
        self.assertFalse(os.path.exists(self.path(KEY_FILE)))

    def test_runs_that_alternate_between_two_keys_copy_from_the_cache(self):
        self.build(MAIN, {"Episode_1_Levels.unity3d": "main"})
        self.build(PR, {"Episode_1_Levels.unity3d": "pr", "New.unity3d": "pr"})
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "restored")
        self.assertEqual(self.staged(), {"Episode_1_Levels.unity3d": "main"})
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "current")
        self.assertEqual(staged_bundles.prepare(self.project, PR), "restored")
        self.assertEqual(self.staged(), {"Episode_1_Levels.unity3d": "pr", "New.unity3d": "pr"})

    def test_the_cache_keeps_the_two_most_recently_used_keys(self):
        self.build(MAIN, {"A.unity3d": "main"})
        self.build(PR, {"A.unity3d": "pr"})
        # Using MAIN again makes PR the oldest.
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "restored")
        self.build(OTHER, {"A.unity3d": "other"})
        self.assertEqual(self.cached(), sorted([MAIN, OTHER]))
        self.assertEqual(staged_bundles.prepare(self.project, PR), "build")

    def test_bundles_staged_by_hand_are_not_taken_for_the_recorded_ones(self):
        self.build(MAIN, {"A.unity3d": "main", "B.unity3d": "main"})
        # The Assets > Build AssetBundles menu, run from another tree.
        self.write("A.unity3d", "built by hand")
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "restored")
        self.assertEqual(self.staged(), {"A.unity3d": "main", "B.unity3d": "main"})
        # A staged bundle deleted, or one added.
        os.remove(self.path(STAGED, "B.unity3d"))
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "restored")
        self.write("C.unity3d", "extra")
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "restored")
        self.assertEqual(self.staged(), {"A.unity3d": "main", "B.unity3d": "main"})

    def test_meta_files_unity_writes_later_do_not_count(self):
        self.build(MAIN, {"A.unity3d": "main"})
        self.write("A.unity3d.meta", "guid: rewritten\n")
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "current")

    def test_a_run_killed_before_record_is_repaired_by_the_next_run(self):
        self.build(MAIN, {"A.unity3d": "main"})
        self.assertEqual(staged_bundles.prepare(self.project, PR), "build")
        # Killed while Unity was building: half a set and no record.
        self.write("A.unity3d", "half")
        self.assertEqual(staged_bundles.prepare(self.project, PR), "build")
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "restored")
        self.assertEqual(self.staged(), {"A.unity3d": "main"})

    def test_an_unfinished_or_changed_cache_entry_is_not_used(self):
        self.build(MAIN, {"A.unity3d": "main"})
        self.build(PR, {"A.unity3d": "pr"})
        # Killed while record copied PR's set: no completion mark.
        os.remove(self.path(CACHE, PR, staged_bundles.COMPLETE))
        # MAIN's cached bundle changed on disk.
        with open(self.path(CACHE, MAIN, "A.unity3d"), "w", encoding="utf-8") as f:
            f.write("changed")
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "build")
        self.assertEqual(staged_bundles.prepare(self.project, PR), "build")
        self.build(OTHER, {"A.unity3d": "other"})
        # Eviction drops what cannot be used.
        self.assertEqual(self.cached(), [OTHER])

    def test_a_linked_staged_folder_is_not_emptied(self):
        elsewhere = tempfile.mkdtemp(prefix="rs-staged-bundles-elsewhere-")
        self.addCleanup(shutil.rmtree, elsewhere)
        with open(os.path.join(elsewhere, "Audio_Collection.unity3d"), "w", encoding="utf-8") as f:
            f.write("built by hand")
        os.rmdir(self.path(STAGED))
        os.symlink(elsewhere, self.path(STAGED))
        with self.assertRaises(staged_bundles.StagedBundlesError):
            staged_bundles.prepare(self.project, MAIN)
        self.assertEqual(os.listdir(elsewhere), ["Audio_Collection.unity3d"])

    def test_recording_an_empty_folder_fails(self):
        self.assertEqual(staged_bundles.prepare(self.project, MAIN), "build")
        with self.assertRaises(staged_bundles.StagedBundlesError):
            staged_bundles.record(self.project, MAIN)
        self.assertFalse(os.path.exists(self.path(KEY_FILE)))

    def test_command_line(self):
        script = os.path.join(DIRECTORY, "staged_bundles.py")

        def run(*args):
            return subprocess.run([sys.executable, "-I", script, *args], capture_output=True, text=True)

        result = run("prepare", self.project, MAIN)
        self.assertEqual((result.returncode, result.stdout), (0, "build\n"), result.stderr)
        self.write("A.unity3d", "main")
        self.assertEqual(run("record", self.project, MAIN).returncode, 0)
        self.assertEqual(run("prepare", self.project, MAIN).stdout, "current\n")
        # What an eval that printed something else would pass.
        result = run("prepare", self.project, "Error: TIMEOUT")
        self.assertEqual(result.returncode, 1)
        self.assertIn("not a bundle key", result.stderr)
        self.assertEqual(self.staged(), {"A.unity3d": "main"})
        self.assertEqual(run("prepare", self.project).returncode, 2)


if __name__ == "__main__":
    unittest.main()
