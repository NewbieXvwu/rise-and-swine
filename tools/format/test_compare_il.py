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

    def test_folder_rules_ignore_case(self):
        # Unity lowercases the path before its rules: DeviceInfo moved into a
        # lowercase editor folder goes to the Editor assembly (GPT's repro).
        self.assertEqual(compare_il.unity_assembly("Assets/Scripts/Other/editor/DeviceInfo.cs", FOLDERS), "Assembly-CSharp-Editor")
        self.assertEqual(compare_il.unity_assembly("Assets/Scripts/Other/EDITOR/A.cs", FOLDERS), "Assembly-CSharp-Editor")
        self.assertEqual(compare_il.unity_assembly("Assets/plugins/A.cs", FOLDERS), "Assembly-CSharp-firstpass")
        self.assertEqual(compare_il.unity_assembly("Assets/STANDARD ASSETS/x/editor/A.cs", FOLDERS), "Assembly-CSharp-Editor-firstpass")
        self.assertEqual(compare_il.unity_assembly("Assets/iPhone Standard Assets/A.cs", FOLDERS), "Assembly-CSharp-firstpass")
        # "Editors" is not an Editor folder, and a file named editor is not a folder.
        self.assertEqual(compare_il.unity_assembly("Assets/Scripts/Other/Editors/A.cs", FOLDERS), "Assembly-CSharp")
        self.assertEqual(compare_il.unity_assembly("Assets/Scripts/Other/Editor.cs", FOLDERS), "Assembly-CSharp")

    def test_asmdef_folder_ignores_case(self):
        self.assertEqual(compare_il.unity_assembly("Assets/scripts/game/A.cs", FOLDERS), "RiseAndSwine.Game")

    def test_ignored_folders(self):
        _, problems = compare_il.resolve_added([], ["Assets/Scripts/Game/Hidden~/A.cs", "Assets/Scripts/Game/.x/B.cs"], FOLDERS, layout=True)
        self.assertEqual(len(problems), 2)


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


class DagOwnerTest(unittest.TestCase):
    # Unity 6.7 compiles Assets/Plugins/Editor into the Editor firstpass
    # assembly even beside Assets/Plugins/Custom.asmdef (GPT's repro on
    # #444): the DAG's assignment of the folder's other files wins.
    OWNERS = {"Assets/Plugins/Editor/Foo.cs": "Assembly-CSharp-Editor-firstpass", "Assets/Scripts/Game/A.cs": "RiseAndSwine.Game"}
    PLUGINS = {"Assets/Plugins": "Custom"}

    def test_folder_assembly_from_the_dag(self):
        self.assertEqual(compare_il.new_file_assembly("Assets/Plugins/Editor/Foo.Part.cs", self.PLUGINS, self.OWNERS),
                         ("Assembly-CSharp-Editor-firstpass", None))

    def test_inference_without_files_beside(self):
        self.assertEqual(compare_il.new_file_assembly("Assets/Plugins/Other/Bar.cs", self.PLUGINS, self.OWNERS), ("Custom", None))

    def test_folder_in_two_assemblies(self):
        owners = dict(self.OWNERS, **{"Assets/Plugins/Editor/Baz.cs": "Custom"})
        assembly, problem = compare_il.new_file_assembly("Assets/Plugins/Editor/Foo.Part.cs", self.PLUGINS, owners)
        self.assertIsNone(assembly)
        self.assertIn("several assemblies", problem)

    def test_added_checked_against_the_dag(self):
        _, problems = compare_il.resolve_added(["Assets/Plugins/Editor/Foo.Part.cs=Custom"], ["Assets/Plugins/Editor/Foo.Part.cs"],
                                               self.PLUGINS, layout=False, owners=self.OWNERS)
        self.assertIn("Unity compiles it into Assembly-CSharp-Editor-firstpass", problems[0])


class FirstPartyAtTest(unittest.TestCase):
    def test_from_the_revision_not_the_checkout(self):
        import subprocess
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            def git(*args):
                subprocess.run(["git", *args], cwd=folder, check=True, capture_output=True)
            git("init", "-q")
            files = {".editorconfig": "[Assets/Vendor/**.cs]\ngenerated_code = true\n", "Assets/Messages/A.cs": "class A { }\n",
                     "Assets/Vendor/V.cs": "class V { }\n", "Assets/Gen.cs": "// <auto-generated/>\nclass G { }\n"}
            for path, text in files.items():
                os.makedirs(os.path.dirname(os.path.join(folder, path)), exist_ok=True)
                with open(os.path.join(folder, path), "w", encoding="utf-8") as f:
                    f.write(text)
            git("add", "-A")
            git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", "a")
            # The checkout lacks the first-party file; the revision has it.
            os.remove(os.path.join(folder, "Assets/Messages/A.cs"))
            old = compare_il.ROOT
            compare_il.ROOT = folder
            try:
                self.assertEqual(compare_il.first_party_at(["HEAD"]), {"Assets/Messages/A.cs"})
            finally:
                compare_il.ROOT = old


class PlanRulesTest(unittest.TestCase):
    def test_define_constraints_with_alternatives(self):
        self.assertTrue(compare_il.constraint_holds("UNITY_IOS || UNITY_EDITOR", {"UNITY_EDITOR"}))
        self.assertTrue(compare_il.constraint_holds("UNITY_IOS || UNITY_EDITOR", {"UNITY_IOS"}))
        self.assertFalse(compare_il.constraint_holds("UNITY_IOS || UNITY_EDITOR", {"UNITY_STANDALONE_OSX"}))
        self.assertTrue(compare_il.constraint_holds("!UNITY_EDITOR", {"UNITY_IOS"}))
        self.assertTrue(compare_il.constraint_holds("!UNITY_EDITOR || UNITY_INCLUDE_TESTS", {"UNITY_EDITOR", "UNITY_INCLUDE_TESTS"}))
        self.assertFalse(compare_il.constraint_holds("!UNITY_EDITOR || UNITY_INCLUDE_TESTS", {"UNITY_EDITOR"}))

    def test_player_assemblies(self):
        definitions = {"Ios": {"name": "Ios", "defineConstraints": ["UNITY_IOS || UNITY_EDITOR"]}}
        self.assertTrue(compare_il.in_player("Assembly-CSharp-firstpass", "macOSStandalone", set(), definitions))
        self.assertFalse(compare_il.in_player("Assembly-CSharp-Editor-firstpass", "macOSStandalone", set(), definitions))
        self.assertTrue(compare_il.in_player("Ios", "iOS", {"UNITY_IOS"}, definitions))
        self.assertFalse(compare_il.in_player("Ios", "macOSStandalone", {"UNITY_STANDALONE_OSX"}, definitions))

    def test_compile_input_changes(self):
        self.assertEqual(compare_il.compile_input_changes([
            "Assets/Scripts/Game/Construction/Contraption.cs", "Assets/Scripts/Game/Construction/Contraption.Grid.cs.meta",
            "Assets/Scripts/Game/Nested/Nested.asmdef", "Assets/Scripts/Game/X.asmref", "Assets/csc.rsp",
            "Packages/manifest.json", "Packages/com.example.local/Runtime/A.cs", "ProjectSettings/ProjectSettings.asset",
            "ProjectSettings/AudioManager.asset", "Assets/Plugins/Generator.dll", "Assets/Plugins/Generator.dll.meta",
            "Assets/Textures/A.png.meta", "ProjectSettings/ProjectVersion.txt",
        ]), ["Assets/Plugins/Generator.dll", "Assets/Plugins/Generator.dll.meta", "Assets/Scripts/Game/Nested/Nested.asmdef",
             "Assets/Scripts/Game/X.asmref", "Assets/csc.rsp", "Packages/com.example.local/Runtime/A.cs", "Packages/manifest.json",
             "ProjectSettings/ProjectSettings.asset", "ProjectSettings/ProjectVersion.txt"])

    def test_player_configurations_include_the_build_scripts_defines(self):
        # The replay and capture players add defines to a macOS player; code
        # only they compile (RS_PLAYER_REPLAY) must be in a compared configuration.
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            dag = os.path.join(folder, "Library", "Bee", "artifacts", "200000P.dag")
            os.makedirs(dag)
            with open(os.path.join(dag, "Assembly-CSharp.rsp"), "w", encoding="utf-8") as f:
                f.write("-define:UNITY_STANDALONE_OSX\n-define:UNITY_STANDALONE\n-define:ENABLE_MONO\n")
            listed = os.path.join(folder, "player-defines.txt")
            with open(listed, "w", encoding="utf-8") as f:
                f.write("# header\nCaptureBuild DEVELOPMENT_BUILD\nIosReleaseBuild\nMacReplayBuild RS_PLAYER_REPLAY\nOther RS_PLAYER_REPLAY\n")
            checked_in = compare_il.PLAYER_DEFINE_SETS
            compare_il.PLAYER_DEFINE_SETS = listed
            try:
                self.assertEqual(compare_il.player_define_sets(), [("DEVELOPMENT_BUILD",), ("RS_PLAYER_REPLAY",)])
                self.assertEqual(sorted(compare_il.player_defines(folder, "200000P")), ["ios-il2cpp", "macos-il2cpp"])
                configurations = compare_il.player_defines(folder, "200000P", define_sets=True)
            finally:
                compare_il.PLAYER_DEFINE_SETS = checked_in
            self.assertEqual(sorted(configurations), ["ios-il2cpp", "macos-il2cpp", "macos-il2cpp+DEVELOPMENT_BUILD", "macos-il2cpp+RS_PLAYER_REPLAY"])
            replay = configurations["macos-il2cpp+RS_PLAYER_REPLAY"]
            self.assertIn("RS_PLAYER_REPLAY", replay)
            self.assertIn("ENABLE_IL2CPP", replay)
            self.assertNotIn("ENABLE_MONO", replay)
            self.assertNotIn("RS_PLAYER_REPLAY", configurations["macos-il2cpp"])
            self.assertNotIn("RS_PLAYER_REPLAY", configurations["ios-il2cpp"])
            self.assertEqual(compare_il.player_platform("macos-il2cpp+RS_PLAYER_REPLAY"), "macOSStandalone")
        # The checked-in list is read the same way: the replay player is in it.
        self.assertIn(("RS_PLAYER_REPLAY",), compare_il.player_define_sets())

    def test_compile_inputs_checked_without_a_snapshot(self):
        # A live Unity project has no manifest.json: base and head are still compared.
        import subprocess
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            def git(*args):
                subprocess.run(["git", *args], cwd=folder, check=True, capture_output=True)

            def commit(path, text):
                os.makedirs(os.path.dirname(os.path.join(folder, path)), exist_ok=True)
                with open(os.path.join(folder, path), "w", encoding="utf-8") as f:
                    f.write(text)
                git("add", "-A")
                git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", path)
            git("init", "-q")
            commit("Assets/Scripts/A.cs", "class A { }\n")
            commit("Assets/Scripts/Game.asmdef", '{ "name": "Game", "defineConstraints": ["UNITY_IOS"] }\n')
            old = compare_il.ROOT
            compare_il.ROOT = folder
            try:
                with self.assertRaises(SystemExit) as raised:
                    compare_il.check_compile_inputs(folder, "HEAD~1", "HEAD")
                self.assertIn("Assets/Scripts/Game.asmdef", str(raised.exception))
                compare_il.check_compile_inputs(folder, "HEAD", "HEAD")
            finally:
                compare_il.ROOT = old


class GitPathsTest(unittest.TestCase):
    def test_non_ascii_paths_are_not_quoted(self):
        import subprocess
        import tempfile
        with tempfile.TemporaryDirectory() as folder:
            def git(*args):
                subprocess.run(["git", *args], cwd=folder, check=True, capture_output=True)
            git("init", "-q")
            os.makedirs(os.path.join(folder, "Assets", "关卡"))
            with open(os.path.join(folder, "Assets", "关卡", "A.cs"), "w", encoding="utf-8") as f:
                f.write("class A { }\n")
            git("add", "-A")
            git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", "a")
            old = compare_il.ROOT
            compare_il.ROOT = folder
            try:
                self.assertEqual(compare_il.tree_files("HEAD"), ["Assets/关卡/A.cs"])
                self.assertEqual(compare_il.name_status("4b825dc642cb6eb9a060e54bf8d69288fbee4904", "HEAD", "Assets"),
                                 [["A", "Assets/关卡/A.cs"]])
            finally:
                compare_il.ROOT = old


class ResolveStackedTest(unittest.TestCase):
    OWNERS = {"Assets/Scripts/Game/Construction/Contraption.cs": "Assembly-CSharp", "Assets/Scripts/Game/Menus/GadgetButton.cs": "Assembly-CSharp",
              "Assets/Plugins/Editor/Foo.cs": "Assembly-CSharp-Editor-firstpass"}
    PRIMARY = ("RiseAndSwine.Construction.Contraption", True, False)

    def declarations(self, **parts):
        found = {"Assets/Scripts/Game/Construction/Contraption.cs": [self.PRIMARY, ("RiseAndSwine.Construction.Contraption.Kind", False, True)],
                 "Assets/Plugins/Editor/Foo.cs": [("Foo", True, False)]}
        found.update({k.replace("__", "/").replace("_", "."): v for k, v in parts.items()})
        return found

    def test_base_part_files_the_snapshot_lacks(self):
        parts = ["Assets/Scripts/Game/Construction/Contraption.Parts.cs", "Assets/Scripts/Game/Construction/Contraption.Boosts.cs"]
        declarations = self.declarations()
        for part in parts:
            # A nested type inside the partial type is part of it.
            declarations[part] = [self.PRIMARY, ("RiseAndSwine.Construction.Contraption.Cache", False, True)]
        extras, problems = compare_il.resolve_stacked(self.OWNERS, list(self.OWNERS) + parts, declarations)
        self.assertEqual(problems, [])
        self.assertEqual(extras, {"Assembly-CSharp": sorted(parts)})

    def test_part_goes_to_its_primary_files_assembly(self):
        # Unity 6.7 puts Assets/Plugins/Editor in the Editor firstpass
        # assembly beside an Assets/Plugins .asmdef (GPT's repro on #444):
        # the DAG's assembly of the primary file decides, not folders.
        part = "Assets/Plugins/Editor/Foo.Part.cs"
        declarations = self.declarations()
        declarations[part] = [("Foo", True, False)]
        extras, problems = compare_il.resolve_stacked(self.OWNERS, list(self.OWNERS) + [part], declarations)
        self.assertEqual(problems, [])
        self.assertEqual(extras, {"Assembly-CSharp-Editor-firstpass": [part]})

    def test_base_that_is_the_snapshot(self):
        self.assertEqual(compare_il.resolve_stacked(self.OWNERS, list(self.OWNERS), self.declarations()), ({}, []))

    def test_base_file_that_is_not_a_part(self):
        _, problems = compare_il.resolve_stacked(self.OWNERS, list(self.OWNERS) + ["Assets/Scripts/Game/Construction/Gadget.cs"], self.declarations())
        self.assertIn("not a part file", problems[0])

    def test_part_of_a_type_the_snapshot_does_not_compile(self):
        _, problems = compare_il.resolve_stacked(self.OWNERS, list(self.OWNERS) + ["Assets/Scripts/Game/Construction/Widget.Parts.cs"],
                                                 self.declarations())
        self.assertIn("no Assets/Scripts/Game/Construction/Widget.cs", problems[0])

    def test_file_named_like_a_part_with_an_unrelated_class(self):
        # GPT's repro: DeviceInfo.Extra.cs declaring only `class Unrelated`.
        part = "Assets/Scripts/Game/Construction/Contraption.Extra.cs"
        for declared in ([("Unrelated", False, False)], [self.PRIMARY, ("Unrelated", False, False)],
                         [("RiseAndSwine.Construction.Contraption", False, False)], [("Other", True, False)], []):
            declarations = self.declarations()
            declarations[part] = declared
            _, problems = compare_il.resolve_stacked(self.OWNERS, list(self.OWNERS) + [part], declarations)
            self.assertEqual(len(problems), 1, declared)
            self.assertIn("is named like a part of", problems[0])

    def test_snapshot_file_the_base_lacks(self):
        _, problems = compare_il.resolve_stacked(self.OWNERS, list(self.OWNERS)[1:], self.declarations())
        self.assertIn("which the base does not have", problems[0])


if __name__ == "__main__":
    unittest.main()
