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


FOLDERS = {"Assets/Scripts/Game": "RiseAndSwine.Game", "Assets/Scripts/Modding": "RiseAndSwine.Modding"}


class UnityAssemblyTest(unittest.TestCase):
    def test_nearest_asmdef(self):
        self.assertEqual(compare_il.unity_assembly("Assets/Scripts/Game/Levels/LevelManager.Building.cs", FOLDERS), "RiseAndSwine.Game")
        self.assertEqual(compare_il.unity_assembly("Assets/Scripts/Modding/A.cs", FOLDERS), "RiseAndSwine.Modding")

    def test_folder_rules(self):
        self.assertEqual(compare_il.unity_assembly("Assets/Scripts/Other/A.cs", FOLDERS), "Assembly-CSharp")
        self.assertEqual(compare_il.unity_assembly("Assets/Editor/LevelBake/A.cs", FOLDERS), "Assembly-CSharp-Editor")
        self.assertEqual(compare_il.unity_assembly("Assets/Plugins/A.cs", FOLDERS), "Assembly-CSharp-firstpass")
        self.assertEqual(compare_il.unity_assembly("Assets/Plugins/Editor/A.cs", FOLDERS), "Assembly-CSharp-Editor-firstpass")


class ResolveAddedTest(unittest.TestCase):
    NEW = ["Assets/Scripts/Game/Menus/GadgetButton.State.cs", "Assets/Editor/Tool.cs"]

    def test_added_that_agrees(self):
        added, problems = compare_il.resolve_added(
            ["Assets/Scripts/Game/Menus/GadgetButton.State.cs=RiseAndSwine.Game"], self.NEW, FOLDERS, layout=False)
        self.assertEqual(problems, [])
        self.assertEqual(added, {"RiseAndSwine.Game": ["Assets/Scripts/Game/Menus/GadgetButton.State.cs"]})

    def test_added_that_names_another_assembly(self):
        added, problems = compare_il.resolve_added(
            ["Assets/Scripts/Game/Menus/GadgetButton.State.cs=Assembly-CSharp"], self.NEW, FOLDERS, layout=False)
        self.assertEqual(len(problems), 1)
        self.assertIn("Unity compiles it into RiseAndSwine.Game", problems[0])

    def test_added_file_the_head_does_not_add(self):
        _, problems = compare_il.resolve_added(["Assets/Scripts/Game/Old.cs=RiseAndSwine.Game"], self.NEW, FOLDERS, layout=False)
        self.assertIn("the head does not add it", problems[0])

    def test_layout_change_adds_every_new_file(self):
        added, problems = compare_il.resolve_added([], self.NEW, FOLDERS, layout=True)
        self.assertEqual(problems, [])
        self.assertEqual(added, {"RiseAndSwine.Game": ["Assets/Scripts/Game/Menus/GadgetButton.State.cs"],
                                 "Assembly-CSharp-Editor": ["Assets/Editor/Tool.cs"]})

    def test_layout_change_with_a_wrong_added(self):
        _, problems = compare_il.resolve_added(["Assets/Editor/Tool.cs=Assembly-CSharp"], self.NEW, FOLDERS, layout=True)
        self.assertIn("Unity compiles it into Assembly-CSharp-Editor", problems[0])

    def test_other_comparison_adds_only_named_files(self):
        added, _ = compare_il.resolve_added([], self.NEW, FOLDERS, layout=False)
        self.assertEqual(added, {})


if __name__ == "__main__":
    unittest.main()
