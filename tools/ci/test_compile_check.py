"""Tests for compile-check.py's player configurations, asmdef references and inputs, read without Unity.

The compile itself needs the integration worktree's Library; these cover how
the script turns the name checker's player-defines snapshot into the player
configurations it compiles, and how it reads the first-party references of
this checkout's asmdefs when the integration Editor's command lines are older.
"""

import contextlib
import importlib.util
import io
import json
import os
import shutil
import tempfile
import unittest
from pathlib import Path

DIRECTORY = os.path.dirname(os.path.abspath(__file__))
SPEC = importlib.util.spec_from_file_location("compile_check", os.path.join(DIRECTORY, "compile-check.py"))
compile_check = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(compile_check)


class PlayerDefineSetTests(unittest.TestCase):
    def setUp(self):
        self.directory = Path(tempfile.mkdtemp(prefix="rs-compile-check-test-"))
        self.addCleanup(shutil.rmtree, self.directory)

    def sets(self, text):
        path = self.directory / "player-defines.txt"
        path.write_text(text, encoding="utf-8")
        return compile_check.player_define_sets(path)

    def test_distinct_sets_plain_player_first(self):
        sets = self.sets(
            "# Generated header.\n"
            "CaptureBuild DEVELOPMENT_BUILD\n"
            "MacReleaseBuild\n"
            "MacReplayBuild RS_PLAYER_REPLAY\n"
            "OtherReplayBuild RS_PLAYER_REPLAY\n"
            "ProbeBuild RS_B RS_A\n"
        )
        self.assertEqual(sets, [(), ("DEVELOPMENT_BUILD",), ("RS_PLAYER_REPLAY",), ("RS_A", "RS_B")])

    def test_plain_player_without_a_plain_build(self):
        self.assertEqual(self.sets("MacReplayBuild RS_PLAYER_REPLAY\n"), [(), ("RS_PLAYER_REPLAY",)])

    def test_missing_snapshot_cannot_run(self):
        with self.assertRaises(SystemExit) as raised:
            compile_check.player_define_sets(self.directory / "missing.txt")
        self.assertEqual(raised.exception.code, 2)

    def test_config_names(self):
        self.assertEqual(compile_check.player_config(()), "player")
        self.assertEqual(compile_check.player_config(("RS_A", "RS_B")), "player+RS_A+RS_B")

    def test_snapshot_in_repository_has_the_replay_player(self):
        # The build that broke unseen (#278) stays covered.
        self.assertIn(("RS_PLAYER_REPLAY",), compile_check.player_define_sets())


class AsmdefReferenceTests(unittest.TestCase):
    """The references come from this checkout's asmdefs, not the old rsp files."""

    RUNTIME_GUID = "0123456789abcdef0123456789abcdef"

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="rs-compile-check-test-"))
        self.addCleanup(shutil.rmtree, self.root)

    def write(self, relative, text):
        path = self.root / relative
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        return path

    def checkout(self, references):
        """Runtime (by GUID), Other (references Runtime), Tests and the predefined assembly."""
        self.write("Assets/Runtime/Runtime.asmdef", '{"name": "Runtime"}')
        self.write("Assets/Runtime/Runtime.asmdef.meta", f"fileFormatVersion: 2\nguid: {self.RUNTIME_GUID}\n")
        self.write("Assets/Runtime/Runtime.cs", "class Runtime {}\n")
        self.write("Assets/Other/Other.asmdef", '{"name": "Other", "references": ["Runtime"]}')
        self.write("Assets/Other/Other.cs", "class Other {}\n")
        self.write("Assets/Game/Game.cs", "class Game {}\n")
        self.write("Assets/Tests/Tests.asmdef", json.dumps({"name": "Tests", "references": references}))
        self.write("Assets/Tests/Tests.cs", "class Tests {}\n")
        return compile_check.assign_sources(self.root)

    def write_rsp(self, relative, name, source, refs=(), defines=("UNITY_6000", "UNITY_EDITOR"), dag="200b0aE"):
        text = f'-target:library\n-out:"Library/Bee/artifacts/{dag}.dag/{name}.dll"\n'
        text += "".join(f"-define:{define}\n" for define in defines)
        text += "".join(f'-r:"{ref}"\n' for ref in refs)
        text += f'"{source}"\n'
        return compile_check.Rsp(self.write(relative, text))

    def rsp(self, name, source, refs=(), defines=("UNITY_6000", "UNITY_EDITOR"), dag="200b0aE"):
        return self.write_rsp(f"old/{name}.rsp", name, source, refs, defines, dag)

    def test_references_by_name_and_by_guid(self):
        _, _, references = self.checkout(["Other", f"GUID:{self.RUNTIME_GUID}"])
        self.assertEqual(references["Tests"], ["Other", "Runtime"])
        self.assertEqual(references["Other"], ["Runtime"])

    def test_guid_outside_the_checkout_is_not_first_party(self):
        _, _, references = self.checkout(["GUID:ffffffffffffffffffffffffffffffff"])
        self.assertEqual(references["Tests"], [])

    def editor_rsps(self):
        return {
            "Assembly-CSharp": self.rsp("Assembly-CSharp", "Assets/Game/Game.cs"),
            "Runtime": self.rsp("Runtime", "Assets/Runtime/Runtime.cs"),
            "Other": self.rsp("Other", "Assets/Other/Other.cs"),
            # The integration Editor last compiled Tests before its asmdef
            # gained Other: only Runtime is on the old command line.
            "Tests": self.rsp("Tests", "Assets/Tests/Tests.cs", refs=("Library/Bee/artifacts/200b0aE.dag/Runtime.dll",)),
        }

    def test_editor_plan_adds_a_reference_the_old_command_line_lacks(self):
        sources, _, references = self.checkout(["Other", f"GUID:{self.RUNTIME_GUID}"])
        scratch = self.root / "scratch"
        jobs = {job.name: job for job in compile_check.plan_editor(self.root, self.editor_rsps(), sources, references, scratch)}
        lines = jobs["Tests"].lines
        self.assertIn(f'-r:"{scratch / "editor" / "Other.ref.dll"}"', lines)
        self.assertEqual(jobs["Tests"].deps, ["Runtime", "Other"])
        # The reference the old command line already had is not added twice.
        runtime = f'-r:"{scratch / "editor" / "Runtime.ref.dll"}"'
        self.assertEqual([line for line in lines if line == runtime], [runtime])

    def test_player_plan_adds_a_reference_the_old_command_line_lacks(self):
        sources, asmdefs, references = self.checkout(["Other", f"GUID:{self.RUNTIME_GUID}"])
        editor = self.editor_rsps()
        player_dag = self.root / "player"
        self.write_rsp("player/Assembly-CSharp.rsp", "Assembly-CSharp", "Assets/Game/Game.cs", defines=("UNITY_6000",), dag="player-dag")
        scratch = self.root / "scratch"
        jobs = {job.name: job for job in compile_check.plan_player(self.root, editor, player_dag, sources, asmdefs, references, scratch)}
        lines = jobs["Tests"].lines
        self.assertIn(f'-r:"{scratch / "player" / "Other.ref.dll"}"', lines)
        self.assertEqual(jobs["Tests"].deps, ["Runtime", "Other"])

    def test_an_unmodelled_asmdef_layout_stops_the_check(self):
        # unity_assemblies.assign refuses an asmdef in Assets/ or a firstpass
        # folder; the compile check must report it, not compile a guess.
        self.write("Assets/Plugins/Custom.asmdef", '{"name": "Custom"}')
        self.write("Assets/Plugins/P.cs", "class P {}\n")
        error = io.StringIO()
        with contextlib.redirect_stderr(error), self.assertRaises(SystemExit) as raised:
            compile_check.assign_sources(self.root)
        self.assertEqual(raised.exception.code, 2)
        self.assertIn("Assets/Plugins/Custom.asmdef", error.getvalue())
        self.assertIn("does not model", error.getvalue())


class SnapshotInputTests(unittest.TestCase):
    """Editor command lines from a compile-input snapshot (snapshot_inputs.py), not the live worktree."""

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="rs-compile-check-test-"))
        self.addCleanup(shutil.rmtree, self.root)
        for name in ("find_snapshot", "find_project"):
            self.addCleanup(setattr, compile_check, name, getattr(compile_check, name))
        compile_check.find_project = lambda explicit: Path(explicit) if explicit else self.root / "live"

    def snapshot(self, assemblies):
        path = self.root / "store" / "aa2a33f2c0faff20cca31fe9413913759761bca6"
        manifest = {"rev": "b18479f548e1b0a35823e76b6599980ab61e1c08", "assemblies": assemblies,
                    "source": "/Users/someone/rise-and-swine-int", "unity": [str(self.root / "unity" / "DotNetSdk" / "dotnet")]}
        compile_check.find_snapshot = lambda: (path, manifest)
        return path, manifest

    def test_a_snapshot_with_every_assembly_is_used(self):
        path, manifest = self.snapshot(["Assembly-CSharp", "RiseAndSwine.ThirdParty.E2d"])
        project, label, chosen = compile_check.choose_editor_inputs(None, {"Assembly-CSharp": ["Assets/A.cs"], "RiseAndSwine.ThirdParty.E2d": ["Assets/E.cs"]})
        self.assertEqual((project, chosen), (path, manifest))
        self.assertIn("compile-input snapshot aa2a33f2c0fa of b18479f54", label)

    def test_a_snapshot_without_an_assembly_falls_back_to_the_live_worktree(self):
        self.snapshot(["Assembly-CSharp"])
        project, label, chosen = compile_check.choose_editor_inputs(None, {"Assembly-CSharp": ["Assets/A.cs"], "RiseAndSwine.New": ["Assets/N.cs"]})
        self.assertEqual((project, chosen), (self.root / "live", None))
        self.assertIn("live integration worktree", label)

    def test_no_snapshot_or_an_explicit_project_reads_that_project(self):
        compile_check.find_snapshot = lambda: None
        self.assertEqual(compile_check.choose_editor_inputs(None, {})[0], self.root / "live")
        self.snapshot(["Assembly-CSharp"])
        explicit = compile_check.choose_editor_inputs(str(self.root / "elsewhere"), {"Assembly-CSharp": ["Assets/A.cs"]})
        self.assertEqual((explicit[0], explicit[2]), (self.root / "elsewhere", None))

    def test_a_snapshot_copy_of_a_first_party_output_is_this_runs_output(self):
        copy = f"{self.root}/store/key/files/project/Library/Bee/artifacts/200b0aE.dag/Runtime.dll"
        self.assertEqual(compile_check.ref_key(copy), ("bee", "Runtime"))
        self.assertEqual(compile_check.ref_key("Library/Bee/artifacts/200b0aE.dag/Runtime.ref.dll"), ("bee", "Runtime"))
        self.assertEqual(compile_check.ref_key("/Applications/Unity/Managed/UnityEngine.dll")[0], "file")
        rsps = {}
        for name, source, refs in (("Runtime", "Assets/Runtime/Runtime.cs", ()), ("Tests", "Assets/Tests/Tests.cs", (copy,))):
            text = f'-target:library\n-out:"Library/Bee/artifacts/200b0aE.dag/{name}.dll"\n-define:UNITY_EDITOR\n'
            text += "".join(f'-r:"{ref}"\n' for ref in refs) + f'"{source}"\n'
            path = self.root / "store" / "key" / f"{name}.rsp"
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text, encoding="utf-8")
            rsps[name] = compile_check.Rsp(path)
        sources = {"Runtime": ["Assets/Runtime/Runtime.cs"], "Tests": ["Assets/Tests/Tests.cs"]}
        scratch = self.root / "scratch"
        jobs = {job.name: job for job in compile_check.plan_editor(self.root / "store" / "key", rsps, sources, {}, scratch)}
        self.assertIn(f'-r:"{scratch / "editor" / "Runtime.ref.dll"}"', jobs["Tests"].lines)
        self.assertNotIn(f'-r:"{copy}"', jobs["Tests"].lines)
        self.assertEqual(jobs["Tests"].deps, ["Runtime"])

    def test_the_analyzers_project_root_is_this_checkout(self):
        additional = self.root / "store" / "key" / "files" / "project" / "Library" / "Bee" / "root.txt"
        additional.parent.mkdir(parents=True)
        additional.write_text("/Users/someone/rise-and-swine-int\n", encoding="utf-8")
        rsp_path = self.root / "store" / "key" / "Game.rsp"
        rsp_path.write_text(f'-out:"Library/Bee/artifacts/200b0aE.dag/Game.dll"\n/additionalfile:"{additional}"\n"Assets/Game.cs"\n', encoding="utf-8")
        out = self.root / "out"
        out.mkdir()
        compile_check.render(compile_check.Rsp(rsp_path), out, [], [], [], ["Assets/Game.cs"], self.root / "store" / "key",
                             ("/Users/someone/rise-and-swine-int",))
        self.assertEqual((out / "root.txt").read_text(encoding="utf-8"), f"{compile_check.ROOT}\n")

    def test_no_integration_worktree_fails_the_player_configuration(self):
        # DeepSeek's review of #452: it skipped the player and passed.
        def missing(explicit):
            raise SystemExit(2)
        compile_check.find_project = missing
        with self.assertRaises(SystemExit) as raised:
            compile_check.live_player_dag()
        self.assertEqual(raised.exception.code, 2)

    def test_the_compiler_is_the_snapshots_unity(self):
        _, manifest = self.snapshot([])
        scripting = self.root / "unity" / "DotNetSdk"
        for relative in ("dotnet", "sdk/8.0.100/Roslyn/bincore/csc.dll", "sdk/10.0.1/Roslyn/bincore/csc.dll"):
            (scripting / relative).parent.mkdir(parents=True, exist_ok=True)
            (scripting / relative).write_text("", encoding="utf-8")
        self.assertEqual(compile_check.compiler_of_snapshot(manifest),
                         (scripting / "dotnet", scripting / "sdk" / "10.0.1" / "Roslyn" / "bincore" / "csc.dll"))


class GameAssemblyTests(unittest.TestCase):
    """The DAGs and the player template follow the game's assembly across the H4d split."""

    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="rs-compile-check-test-"))
        self.addCleanup(shutil.rmtree, self.root)

    def rsp(self, dag, name, mtime, editor=True):
        path = self.root / "Library" / "Bee" / "artifacts" / f"{dag}.dag" / f"{name}.rsp"
        path.parent.mkdir(parents=True, exist_ok=True)
        defines = "-define:UNITY_6000\n" + ("-define:UNITY_EDITOR\n" if editor else "")
        path.write_text(f'-out:"Library/Bee/artifacts/{dag}.dag/{name}.dll"\n{defines}"Assets/{name}.cs"\n', encoding="utf-8")
        os.utime(path, (mtime, mtime))
        return path

    def test_before_the_split(self):
        editor = self.rsp("editor", "Assembly-CSharp", 100)
        self.rsp("player", "Assembly-CSharp", 50, editor=False)
        self.assertEqual(compile_check.game_rsp(editor.parent), editor)
        self.assertEqual(compile_check.find_dags(self.root), (editor.parent, self.root / "Library/Bee/artifacts/player.dag"))

    def test_after_the_split_the_stale_response_file_loses(self):
        self.rsp("editor", "Assembly-CSharp", 100)
        game = self.rsp("editor", "RiseAndSwine.Game", 200)
        self.assertEqual(compile_check.game_rsp(game.parent), game)
        rsps = compile_check.load_rsps(game.parent)
        self.assertEqual(compile_check.game_template(rsps).name, "RiseAndSwine.Game")

    def test_back_before_the_split_the_old_one_wins_again(self):
        # A check of an older tree after the split: Unity compiled
        # Assembly-CSharp last, and RiseAndSwine.Game's file is the stale one.
        self.rsp("editor", "RiseAndSwine.Game", 200)
        old = self.rsp("editor", "Assembly-CSharp", 300)
        self.assertEqual(compile_check.game_rsp(old.parent), old)

    def inputdata(self, dag, *names):
        path = self.root / "Library" / "Bee" / f"{dag}-inputdata.json"
        data = {"ScriptCompilationBuildProgram.Data.ScriptCompilationData": {"Assemblies": [{"Name": name} for name in names]}}
        path.write_text(json.dumps(data), encoding="utf-8")

    def test_the_input_data_decides_over_modification_times(self):
        # Bee rewrites a response file only when its text changes: back on a
        # tree it had compiled before, the current file can be the older one.
        game = self.rsp("editor", "RiseAndSwine.Game", 100)
        stale = self.rsp("editor", "Assembly-CSharp", 200)
        self.inputdata("editor", "RiseAndSwine.Game", "RiseAndSwine.Messages")
        self.assertEqual(compile_check.game_rsp(game.parent), game)
        self.assertEqual(compile_check.game_template(compile_check.load_rsps(game.parent)).name, "RiseAndSwine.Game")
        self.inputdata("editor", "Assembly-CSharp", "Assembly-CSharp-Editor")
        self.assertEqual(compile_check.game_rsp(game.parent), stale)

    def test_unreadable_input_data_fails(self):
        game = self.rsp("editor", "RiseAndSwine.Game", 100)
        self.rsp("editor", "Assembly-CSharp", 200)
        (self.root / "Library" / "Bee" / "editor-inputdata.json").write_text('{"Assemblies": []}', encoding="utf-8")
        with self.assertRaises(SystemExit):
            compile_check.game_rsp(game.parent)

    def test_no_game_response_file_is_no_dag(self):
        self.rsp("editor", "RiseAndSwine.Messages", 100)
        self.assertEqual(compile_check.find_dags(self.root), (None, None))

    def test_player_template_from_a_player_dag_before_the_split(self):
        # The integration Library's player DAG is older than the split: the
        # player template falls back to its Assembly-CSharp response file.
        game = self.rsp("editor", "RiseAndSwine.Game", 200)
        self.rsp("player", "Assembly-CSharp", 50, editor=False)
        editor_rsps = compile_check.load_rsps(game.parent)
        sources = {"RiseAndSwine.Game": ["Assets/RiseAndSwine.Game.cs"]}
        asmdefs = {"RiseAndSwine.Game": {"name": "RiseAndSwine.Game"}}
        jobs = compile_check.plan_player(self.root, editor_rsps, self.root / "Library/Bee/artifacts/player.dag", sources, asmdefs, {}, self.root / "scratch")
        self.assertEqual([job.name for job in jobs], ["RiseAndSwine.Game"])
        self.assertNotIn("-define:UNITY_EDITOR", jobs[0].lines)
        self.assertIn("-define:ENABLE_IL2CPP", jobs[0].lines)


if __name__ == "__main__":
    unittest.main()
