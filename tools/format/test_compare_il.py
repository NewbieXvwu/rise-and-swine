"""Tests of compare_il.py's checks that run without a build.

Among them, how it turns a DAG's source lists into each compared revision's.
The DAG's lists come from a compile-input snapshot, usually main's; a
compared revision (a stacked PR's base branch, say) can have C# files the
snapshot does not list, or lack some it lists. side_sources compiles what the
revision has, each file in the assembly Unity's rules give it
(tools/ci/unity_assemblies.py), and stops when the DAG's command lines cannot
do that.
"""
import io
import json
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stdout
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import compare_il  # noqa: E402


class PlanLoadingTest(unittest.TestCase):
    def test_comments_and_trailing_commas(self):
        with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False, encoding="utf-8") as f:
            f.write('// the plan\n{ "assembly": "A//B", /* inline */ "helpers": [], }')
            path = f.name
        try:
            self.assertEqual(compare_il.load_plan(path)["assembly"], "A//B")
        finally:
            os.unlink(path)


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
        # Unity reads a .meta without the key as order 0.
        self.assertEqual(compare_il.layout_refusals(changes, lambda path: "fileFormatVersion: 2\nguid: 0123\n"), [])

    def test_deleted_script_meta(self):
        self.assertTrue(compare_il.layout_refusals([["D", "Assets/Scripts/Game/A.cs.meta"]]))

    def test_deleted_script(self):
        self.assertIn("deletes Assets/Scripts/Game/A.cs", compare_il.layout_refusals([["D", "Assets/Scripts/Game/A.cs"]])[0])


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
            self.assertEqual(sorted(compare_il.player_defines(folder, "200000P")), ["ios-il2cpp", "macos-il2cpp"])
            configurations = compare_il.player_defines(
                folder, "200000P", [("DEVELOPMENT_BUILD",), ("RS_PLAYER_REPLAY",)])
            self.assertEqual(sorted(configurations), ["ios-il2cpp", "macos-il2cpp", "macos-il2cpp+DEVELOPMENT_BUILD",
                                                       "macos-il2cpp+RS_PLAYER_REPLAY"])
            replay = configurations["macos-il2cpp+RS_PLAYER_REPLAY"]
            self.assertIn("RS_PLAYER_REPLAY", replay)
            self.assertIn("ENABLE_IL2CPP", replay)
            self.assertNotIn("ENABLE_MONO", replay)
            self.assertNotIn("RS_PLAYER_REPLAY", configurations["macos-il2cpp"])
            self.assertNotIn("RS_PLAYER_REPLAY", configurations["ios-il2cpp"])
            self.assertEqual(compare_il.player_platform("macos-il2cpp+RS_PLAYER_REPLAY"), "macOSStandalone")
        # The checked-in list is read from a revision and has the replay player.
        self.assertIn(("RS_PLAYER_REPLAY",), compare_il.player_define_sets("HEAD"))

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


class MemberMoveLookupsTest(unittest.TestCase):
    def test_a_lookup_whose_type_no_build_has_is_reported_once(self):
        # IlMoves checks a lookup only where its declaring type is; one whose
        # type is in no compared build applied nowhere.
        plan = {"lookups": [
            {"method": "N.Owner::Probe", "string": "m_count"},
            {"method": "N.EditorOnly::Probe", "string": "m_jointMap"},
            {"method": "N.EditorOnly::Probe", "string": "m_jointMap"},
        ]}
        self.assertEqual(compare_il.unapplied_lookups(plan, {"N.Owner::Probe"}),
                         [{"method": "N.EditorOnly::Probe", "string": "m_jointMap"}])

    def test_a_lookup_whose_type_a_build_has_applied(self):
        plan = {"lookups": [{"method": "N.Owner::Probe", "string": "m_count"}]}
        self.assertEqual(compare_il.unapplied_lookups(plan, {"N.Owner::Probe"}), [])
        self.assertEqual(compare_il.unapplied_lookups({}, set()), [])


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


# What the snapshot compiled: the game, its Editor code and one asmdef.
LISTED = {
    "Assembly-CSharp": ["Assets/Scripts/Game/B.cs", "Assets/Scripts/Game/Core/D.cs"],
    "Assembly-CSharp-Editor": ["Assets/Editor/Build.cs"],
    "RiseAndSwine.Messages": ["Assets/Scripts/Messages/M.cs"],
    "Unity.Package": ["Library/PackageCache/p/P.cs"],
}
TREE = {
    "Assets/Scripts/Game/B.cs": None,
    "Assets/Scripts/Game/Core/D.cs": None,
    "Assets/Editor/Build.cs": None,
    "Assets/Scripts/Messages/RiseAndSwine.Messages.asmdef": json.dumps({"name": "RiseAndSwine.Messages"}),
    "Assets/Scripts/Messages/M.cs": None,
}


class SideSourcesTests(unittest.TestCase):
    def sources(self, changes=(), removed=(), moves=None, strict=False, listed=LISTED, aliases=None):
        files = dict(TREE)
        files.update(changes)
        for path in removed:
            del files[path]
        output = io.StringIO()
        with redirect_stdout(output):
            result = compare_il.side_sources("rev", listed, list(files), files.get, moves, strict, aliases)
        return result, output.getvalue()

    def refused(self, *args, **kwargs):
        with self.assertRaises(SystemExit) as raised, redirect_stdout(io.StringIO()):
            self.sources(*args, **kwargs)
        return str(raised.exception.code)

    def test_the_snapshots_revision_compiles_the_lists_unchanged(self):
        result, output = self.sources()
        self.assertEqual(result, LISTED)
        self.assertEqual(output, "")

    def test_a_file_the_snapshot_lacks_goes_to_its_assembly_in_ordinal_order(self):
        result, output = self.sources({
            "Assets/Scripts/Game/TestSupport/C.cs": None,
            "Assets/Scripts/Game/A.cs": None,
            "Assets/Scripts/Messages/N.cs": None,
            "Assets/Scripts/Tools/Editor/E.cs": None,
        })
        self.assertEqual(result["Assembly-CSharp"], [
            "Assets/Scripts/Game/A.cs", "Assets/Scripts/Game/B.cs",
            "Assets/Scripts/Game/Core/D.cs", "Assets/Scripts/Game/TestSupport/C.cs"])
        self.assertEqual(result["RiseAndSwine.Messages"], ["Assets/Scripts/Messages/M.cs", "Assets/Scripts/Messages/N.cs"])
        self.assertEqual(result["Assembly-CSharp-Editor"], ["Assets/Editor/Build.cs", "Assets/Scripts/Tools/Editor/E.cs"])
        self.assertEqual(result["Unity.Package"], LISTED["Unity.Package"])
        self.assertIn("rev: Assets/Scripts/Game/TestSupport/C.cs is compiled into Assembly-CSharp", output)

    def test_a_deleted_file_is_left_out(self):
        result, output = self.sources(removed=["Assets/Scripts/Game/B.cs"])
        self.assertEqual(result["Assembly-CSharp"], ["Assets/Scripts/Game/Core/D.cs"])
        self.assertIn("rev: Assets/Scripts/Game/B.cs is left out of Assembly-CSharp", output)

    def test_an_assembly_with_every_file_deleted_is_refused(self):
        message = self.refused(removed=["Assets/Scripts/Messages/M.cs"])
        self.assertIn("RiseAndSwine.Messages: rev deletes every file", message)
        self.assertIn("snapshot_inputs.py refresh", message)

    def test_a_new_assembly_definition_is_refused(self):
        message = self.refused({
            "Assets/Scripts/New/RiseAndSwine.New.asmdef": json.dumps({"name": "RiseAndSwine.New"}),
            "Assets/Scripts/New/N.cs": None,
        })
        self.assertIn("Assets/Scripts/New/N.cs: Unity compiles it into RiseAndSwine.New, which the DAG does not compile", message)

    def test_a_predefined_assembly_the_dag_lacks_is_refused(self):
        message = self.refused({"Assets/Plugins/P.cs": None})
        self.assertIn("into Assembly-CSharp-firstpass, which the DAG does not compile", message)

    def test_a_firstpass_asmdef_layout_is_refused(self):
        # Unity mixes custom asmdefs with the Standard Assets firstpass
        # references in a way unity_assemblies.py does not model; a revision
        # with such a layout must stop the proof, not be guessed at.
        changes = {"Assets/Plugins/Custom.asmdef": json.dumps({"name": "Custom"}), "Assets/Plugins/Other/O.cs": None,
                   "Assets/Plugins/Editor/Foo.cs": None}
        message = self.refused(changes)
        self.assertIn("Assets/Plugins/Custom.asmdef", message)
        self.assertIn("does not model", message)

    def test_an_asmdef_directly_in_assets_is_refused(self):
        changes = {"Assets/All.asmdef": json.dumps({"name": "All"})}
        message = self.refused(changes)
        self.assertIn("Assets/All.asmdef", message)
        self.assertIn("does not model", message)

    def test_a_file_that_changes_assembly_is_refused(self):
        # An asmdef added over a folder whose files the snapshot compiled into the game.
        message = self.refused({"Assets/Scripts/Game/Core/Core.asmdef": json.dumps({"name": "Core"})})
        self.assertIn("Assets/Scripts/Game/Core/D.cs: Unity compiles it into Core at rev, the DAG into Assembly-CSharp", message)
        # So under --split, where the DAG must list exactly the revision's files.
        listed = dict(LISTED, Core=[])
        message = self.refused({"Assets/Scripts/Game/Core/Core.asmdef": json.dumps({"name": "Core"})}, strict=True, listed=listed)
        self.assertIn("Assets/Scripts/Game/Core/D.cs: Unity compiles it into Core at rev, the DAG into Assembly-CSharp", message)

    def test_a_dag_that_compiles_a_listed_file_elsewhere_is_refused(self):
        # The revision's asmdef is the DAG's, and its file is in the DAG's
        # list of another assembly: a stale DAG, or a live project's.
        listed = dict(LISTED, **{"RiseAndSwine.Messages": ["Assets/Scripts/Game/Core/M.cs"]})
        message = self.refused({"Assets/Scripts/Game/Core/M.cs": None}, removed=["Assets/Scripts/Messages/M.cs"], listed=listed)
        self.assertIn("Assets/Scripts/Game/Core/M.cs: Unity compiles it into Assembly-CSharp at rev, the DAG into "
                      "RiseAndSwine.Messages", message)

    def test_the_split_dry_runs_parts_are_froms(self):
        # synthesize builds each part from FROM's list.
        changes = {"Assets/Scripts/Game/Core/Core.asmdef": json.dumps({"name": "Core"})}
        result, _ = self.sources(changes, strict=True, aliases={"Core": "Assembly-CSharp"})
        self.assertEqual(result, LISTED)

    def test_a_stacked_base_part_file_goes_to_its_primary_files_assembly(self):
        result, _ = self.sources({"Assets/Scripts/Game/Core/D.Parts.cs": None})
        self.assertEqual(result["Assembly-CSharp"], ["Assets/Scripts/Game/B.cs", "Assets/Scripts/Game/Core/D.Parts.cs", "Assets/Scripts/Game/Core/D.cs"])

    def test_hidden_files_are_not_compiled(self):
        result, output = self.sources({"Assets/Scripts/Game/Hidden~/A.cs": None, "Assets/Scripts/Game/.x/B.cs": None})
        self.assertEqual(result, LISTED)
        self.assertEqual(output, "")

    def test_a_broken_assembly_definition_is_refused(self):
        message = self.refused({"Assets/Scripts/Messages/RiseAndSwine.Messages.asmdef": "{"})
        self.assertIn("rev: Assets/Scripts/Messages/RiseAndSwine.Messages.asmdef is not JSON", message)

    def test_moves_are_the_dags_files_at_their_new_paths(self):
        moves = {"Assets/Scripts/Game/B.cs": "Assets/Scripts/Game/Core/A.cs"}
        result, output = self.sources({"Assets/Scripts/Game/Core/A.cs": None}, removed=["Assets/Scripts/Game/B.cs"], moves=moves)
        self.assertEqual(result["Assembly-CSharp"], ["Assets/Scripts/Game/Core/A.cs", "Assets/Scripts/Game/Core/D.cs"])
        self.assertEqual(output, "")

    def test_strict_refuses_any_difference(self):
        self.assertIn("Assets/Scripts/Game/A.cs: the DAG does not compile it",
                      self.refused({"Assets/Scripts/Game/A.cs": None}, strict=True))
        self.assertIn("Assets/Scripts/Game/B.cs: the DAG compiles it, rev does not have it",
                      self.refused(removed=["Assets/Scripts/Game/B.cs"], strict=True))
        self.assertEqual(self.sources(strict=True)[0], LISTED)

    def test_the_dags_order_is_kept_when_nothing_changes(self):
        listed = dict(LISTED, **{"Assembly-CSharp": ["Assets/Scripts/Game/Core/D.cs", "Assets/Scripts/Game/B.cs"]})
        self.assertEqual(self.sources(listed=listed)[0]["Assembly-CSharp"], listed["Assembly-CSharp"])


class InputsRevisionTests(unittest.TestCase):
    """compare_il.main() stops before building when the compile inputs are not
    the compared revisions': from a snapshot or a live Unity checkout."""

    def setUp(self):
        import subprocess
        self.subprocess = subprocess
        self.folder = tempfile.mkdtemp(prefix="rs-compare-il-test-")
        self.repo = os.path.join(self.folder, "repo")
        os.makedirs(self.repo)
        self.git("init", "-q")
        self.write(self.repo, "tools/namecheck/expected/player-defines.txt", "# No build script adds defines.\n")
        self.write(self.repo, "Assets/Game/Core/D.cs", "class D { }\n")
        self.old = self.commit("old")
        self.write(self.repo, "Assets/Game/Core/Core.asmdef", '{ "name": "Core" }\n')
        self.new = self.commit("an asmdef")
        self.old_root = compare_il.ROOT
        compare_il.ROOT = self.repo

    def tearDown(self):
        import shutil
        compare_il.ROOT = self.old_root
        shutil.rmtree(self.folder, ignore_errors=True)

    def git(self, *args):
        return self.subprocess.run(["git", "-c", "core.hooksPath=/dev/null", *args], cwd=self.repo, check=True,
                                   capture_output=True, text=True).stdout.strip()

    @staticmethod
    def write(root, path, text):
        os.makedirs(os.path.dirname(os.path.join(root, path)), exist_ok=True)
        with open(os.path.join(root, path), "w", encoding="utf-8") as f:
            f.write(text)

    def commit(self, label):
        self.git("add", "-A")
        self.git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", label)
        return self.git("rev-parse", "HEAD")

    def dag(self, project, assembly):
        """A DAG that compiles D.cs into assembly, in project."""
        bee = "Library/Bee/artifacts/200b0aE.dag"
        self.write(project, "Library/Bee/200b0aE.dag.json", json.dumps({"Nodes": [{"Annotation": f"Csc {bee}/{assembly}.dll", "Action": "csc"}]}))
        self.write(project, f"{bee}/{assembly}.rsp", f"-out:{assembly}.dll\nAssets/Game/Core/D.cs\n")

    def refused(self, *argv):
        sys_argv = sys.argv
        sys.argv = ["compare_il.py", *argv, "--work", os.path.join(self.folder, "work")]
        try:
            with self.assertRaises(SystemExit) as raised, redirect_stdout(io.StringIO()):
                compare_il.main()
        finally:
            sys.argv = sys_argv
        return str(raised.exception.code)

    def test_a_stale_snapshot_of_the_compared_revision_is_refused(self):
        # The snapshot's revision has the asmdef, its DAG still compiles D.cs
        # into the game (the Editor had not recompiled): the asmdef check alone
        # would pass.
        snapshot = os.path.join(self.folder, "snapshot")
        self.write(snapshot, "manifest.json", json.dumps({"rev": self.new}))
        self.dag(snapshot, "Assembly-CSharp")
        message = self.refused("--inputs", snapshot, "--base", self.new, "--head", self.new)
        self.assertIn("Assets/Game/Core/D.cs: Unity compiles it into Core at", message)
        self.assertIn("the DAG into Assembly-CSharp", message)

    def test_a_live_project_with_a_stale_dag_is_refused(self):
        self.dag(self.repo, "Assembly-CSharp")
        message = self.refused("--unity-project", self.repo, "--base", self.new, "--head", self.new)
        self.assertIn("Assets/Game/Core/D.cs: Unity compiles it into Core at", message)

    def test_a_live_project_at_another_revision_is_refused(self):
        # Its DAG compiles what its own tree has: a file under Packages
        # (an embedded package) is not in the source lists compared.
        self.write(self.repo, "Packages/com.example/A.cs", "class A { }\n")
        packaged = self.commit("an embedded package file")
        self.git("checkout", "-q", "--detach", self.new)
        self.dag(self.repo, "Core")
        message = self.refused("--unity-project", self.repo, "--base", packaged, "--head", packaged)
        self.assertIn("relative to the live Unity project", message)
        self.assertIn("Packages/com.example/A.cs", message)

    def test_a_live_project_with_local_compile_input_changes_is_refused(self):
        self.dag(self.repo, "Core")
        self.write(self.repo, "Packages/com.example/A.cs", "class A { }\n")
        message = self.refused("--unity-project", self.repo, "--base", self.new, "--head", self.new)
        self.assertIn("has local changes to what Unity compiles (Packages/com.example/A.cs)", message)


class PlayerSymbolsTests(unittest.TestCase):
    def test_a_build_script_define_no_configuration_defines_is_reported(self):
        editor = ("editor", "Assembly-CSharp", None, ["-define:UNITY_EDITOR"], [])
        replay = ("macos-il2cpp+RS_PLAYER_REPLAY", "Assembly-CSharp", None, ["-define:ENABLE_IL2CPP", "-define:RS_PLAYER_REPLAY"], [])
        tested = {"Assembly-CSharp": {"UNITY_EDITOR", "RS_PLAYER_REPLAY", "BOOST"}}
        sets = [("RS_PLAYER_REPLAY",)]
        self.assertEqual(compare_il.uncovered_player_symbols(tested, [editor], sets),
                         [("Assembly-CSharp", "RS_PLAYER_REPLAY")])
        self.assertEqual(compare_il.uncovered_player_symbols(tested, [editor, replay], sets), [])
        self.assertEqual(compare_il.uncovered_player_symbols({"Assembly-CSharp": {"UNITY_EDITOR"}}, [editor], sets), [])

    def test_coverage_is_per_assembly(self):
        # One assembly's replay job must not hide another assembly that its
        # defineConstraints keep out of the replay player: its #if branch
        # would never be compiled.
        editor = ("editor", "Assembly-CSharp", None, ["-define:UNITY_EDITOR"], [])
        replay = ("macos-il2cpp+RS_PLAYER_REPLAY", "Assembly-CSharp", None, ["-define:RS_PLAYER_REPLAY"], [])
        constrained = ("macos-il2cpp", "RiseAndSwine.NoReplay", None, ["-define:ENABLE_IL2CPP"], [])
        definitions = {"RiseAndSwine.NoReplay": {"name": "RiseAndSwine.NoReplay", "defineConstraints": ["!RS_PLAYER_REPLAY"]}}
        self.assertFalse(compare_il.in_player("RiseAndSwine.NoReplay", "macOSStandalone", {"RS_PLAYER_REPLAY"}, definitions))
        tested = {"Assembly-CSharp": {"RS_PLAYER_REPLAY"}, "RiseAndSwine.NoReplay": {"RS_PLAYER_REPLAY"}}
        self.assertEqual(compare_il.uncovered_player_symbols(tested, [editor, replay, constrained], [("RS_PLAYER_REPLAY",)]),
                         [("RiseAndSwine.NoReplay", "RS_PLAYER_REPLAY")])

    def test_semicolon_separated_defines_are_split(self):
        job = ("macos-il2cpp", "Assembly-CSharp", None, ["-define:ENABLE_IL2CPP;RS_PLAYER_REPLAY", "/d:BOOST"], [])
        self.assertEqual(compare_il.job_defines(job[3], "job"), ["BOOST", "ENABLE_IL2CPP", "RS_PLAYER_REPLAY"])
        tested = {"Assembly-CSharp": {"RS_PLAYER_REPLAY"}}
        self.assertEqual(compare_il.uncovered_player_symbols(tested, [job], [("RS_PLAYER_REPLAY",)]), [])

    def test_an_unexpanded_response_file_is_refused(self):
        for args in (["-define:A", "@more.rsp"], ["@C:/path/More.rsp"]):
            with self.subTest(args=args), self.assertRaises(SystemExit) as raised:
                compare_il.job_defines(args, "head: Assembly-CSharp")
            message = str(raised.exception.code)
            self.assertIn(args[-1], message)
            self.assertIn("does not expand", message)
            self.assertIn("defines of that job are unknown", message)


class PlayerDefineSetFileTests(unittest.TestCase):
    """The build scripts' define sets come from the compared revisions, not the checkout."""

    def test_the_checkout_does_not_decide_the_sets(self):
        import subprocess
        with tempfile.TemporaryDirectory() as folder:
            def git(*args):
                return subprocess.run(["git", "-c", "core.hooksPath=/dev/null", *args], cwd=folder, check=True,
                                      capture_output=True, text=True).stdout.strip()

            def write(text):
                path = os.path.join(folder, compare_il.PLAYER_DEFINE_SETS)
                os.makedirs(os.path.dirname(path), exist_ok=True)
                with open(path, "w", encoding="utf-8") as f:
                    f.write(text)

            def commit(label):
                git("add", "-A")
                git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", label)
                return git("rev-parse", "HEAD")

            git("init", "-q")
            write("# header\nMacReplayBuild DEVELOPMENT_BUILD\n")
            base = commit("base")
            write("# header\nOtherBuild RS_PLAYER_REPLAY\n")
            head = commit("head adds a define the checkout lacks")
            # The checkout is the base, whose file lacks RS_PLAYER_REPLAY.
            git("checkout", "-q", "-f", base)
            with open(os.path.join(folder, compare_il.PLAYER_DEFINE_SETS), encoding="utf-8") as f:
                self.assertNotIn("RS_PLAYER_REPLAY", f.read())
            old = compare_il.ROOT
            compare_il.ROOT = folder
            try:
                # The union: the base's define is still covered, the head's is added.
                self.assertEqual(compare_il.player_define_sets((base, head)),
                                 [("DEVELOPMENT_BUILD",), ("RS_PLAYER_REPLAY",)])
            finally:
                compare_il.ROOT = old


class PlanTests(unittest.TestCase):
    """plan() builds every assembly the DAG compiles from Assets, the vendored ones too."""

    def test_vendored_assemblies_are_compared_and_packages_are_not(self):
        dag = "200b0aE"
        sources = {
            "Assembly-CSharp": ["Assets/Scripts/Game/Levels/LevelLoader.cs"],
            # Every file is vendored (.editorconfig generated_code): a change
            # to e2dConstants still changes what LevelLoader reads.
            "RiseAndSwine.ThirdParty.E2d": ["Assets/Scripts/Assembly-CSharp/e2dConstants.cs"],
            "Unity.Package": ["Library/PackageCache/p/P.cs"],
        }
        with tempfile.TemporaryDirectory() as project:
            artifacts = os.path.join(project, "Library", "Bee", "artifacts", dag + ".dag")
            os.makedirs(artifacts)
            for name, paths in sources.items():
                with open(os.path.join(artifacts, name + ".rsp"), "w", encoding="utf-8") as f:
                    f.write(f'-out:"Library/Bee/artifacts/{dag}.dag/{name}.dll"\n' + "".join(f'"{p}"\n' for p in paths))
            nodes = [{"Annotation": f"Csc Library/Bee/artifacts/{dag}.dag/{name}.dll (+2 others)"} for name in sources]
            with open(os.path.join(project, "Library", "Bee", dag + ".dag.json"), "w", encoding="utf-8") as f:
                json.dump({"Nodes": nodes}, f)
            with mock.patch.object(compare_il, "asmdefs", return_value={}):
                jobs = compare_il.plan(project, dag, {}, "rev")
        self.assertEqual([(job[0], job[1], job[4]) for job in jobs], [
            ("editor", "Assembly-CSharp", sources["Assembly-CSharp"]),
            ("editor", "RiseAndSwine.ThirdParty.E2d", sources["RiseAndSwine.ThirdParty.E2d"]),
        ])


class AddedTests(unittest.TestCase):
    SIDE = {"Assembly-CSharp": ["Assets/Scripts/Game/A.cs"], "RiseAndSwine.Messages": ["Assets/Scripts/Messages/M.cs"]}

    def test_the_named_assembly_passes(self):
        compare_il.check_added({"Assembly-CSharp": ["Assets/Scripts/Game/A.cs"]}, self.SIDE, "head")

    def test_another_assembly_is_refused(self):
        with self.assertRaises(SystemExit) as raised:
            compare_il.check_added({"RiseAndSwine.Messages": ["Assets/Scripts/Game/A.cs"]}, self.SIDE, "head")
        self.assertIn("Unity compiles it into Assembly-CSharp at head", str(raised.exception.code))


if __name__ == "__main__":
    unittest.main()
