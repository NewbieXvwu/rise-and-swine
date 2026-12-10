"""Tests for how compare_il.py turns a DAG's source lists into each compared revision's.

The DAG's lists come from a compile-input snapshot, usually main's; a
compared revision (a stacked PR's base branch, say) can have C# files the
snapshot does not list, or lack some it lists. side_sources compiles what the
revision has, by Unity's rules (tools/ci/unity_assemblies.py), and stops when
the DAG's command lines cannot do that.
"""

import io
import json
import os
import sys
import tempfile
import unittest
from contextlib import redirect_stdout

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import compare_il  # noqa: E402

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
    def sources(self, changes=(), removed=(), moves=None, strict=False, listed=LISTED):
        files = dict(TREE)
        files.update(changes)
        for path in removed:
            del files[path]
        output = io.StringIO()
        with redirect_stdout(output):
            result = compare_il.side_sources("rev", listed, list(files), files.get, moves, strict)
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

    def test_a_file_that_changes_assembly_is_refused(self):
        # An asmdef added over a folder whose files the snapshot compiled into the game.
        message = self.refused({"Assets/Scripts/Game/Core/Core.asmdef": json.dumps({"name": "Core"})})
        self.assertIn("Assets/Scripts/Game/Core/D.cs: Unity compiles it into Core at rev, the DAG into Assembly-CSharp", message)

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
            jobs = compare_il.plan(project, dag, {})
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
