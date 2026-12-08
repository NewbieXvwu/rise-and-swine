"""Tests of compare_il.py's checks that run without a build."""
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import compare_il  # noqa: E402


class LayoutRefusalsTest(unittest.TestCase):
    def test_new_part_file_and_meta(self):
        self.assertEqual(compare_il.layout_refusals([
            ["M", "Assets/Scripts/Game/Levels/LevelManager.cs"],
            ["A", "Assets/Scripts/Game/Levels/LevelManager.Building.cs"],
            ["A", "Assets/Scripts/Game/Levels/LevelManager.Building.cs.meta"],
        ]), [])

    def test_changed_script_meta(self):
        refused = compare_il.layout_refusals([
            ["M", "Assets/Scripts/Game/Levels/LevelManager.cs"],
            ["M", "Assets/Scripts/Game/Levels/LevelManager.cs.meta"],
            ["A", "Assets/Scripts/Game/Levels/LevelManager.Building.cs"],
        ])
        self.assertEqual(len(refused), 1)
        self.assertIn("LevelManager.cs.meta", refused[0])

    def test_new_meta_execution_order(self):
        meta = "fileFormatVersion: 2\nguid: 0123\nMonoImporter:\n  serializedVersion: 2\n  executionOrder: {}\n"
        changes = [["A", "Assets/Scripts/Game/Levels/LevelManager.Building.cs.meta"]]
        self.assertEqual(compare_il.layout_refusals(changes, lambda path: meta.format(0)), [])
        self.assertIn("-190", compare_il.layout_refusals(changes, lambda path: meta.format(-190))[0])

    def test_deleted_script_meta(self):
        self.assertTrue(compare_il.layout_refusals([["D", "Assets/Scripts/Game/A.cs.meta"]]))

    def test_deleted_script(self):
        self.assertIn("deletes Assets/Scripts/Game/A.cs", compare_il.layout_refusals([["D", "Assets/Scripts/Game/A.cs"]])[0])


if __name__ == "__main__":
    unittest.main()
