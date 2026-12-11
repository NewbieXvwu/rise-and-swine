"""compare_il.py end to end on a small repository and hand-made compile-input
snapshots: what a split (--split) may and may not change, and which player
configurations a comparison builds. The split fixtures follow GPT's review of
the #406/#444 merge (false greens with --split). Needs a .NET SDK (csc) and
builds SourceProof."""
import contextlib
import glob
import io
import json
import os
import shlex
import shutil
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import compare_il  # noqa: E402
import snapshot_inputs  # noqa: E402

DAG = "200b0aE"
GAME = "Assets/Game/Vehicle.cs"
EMPTY = "Assets/Game/Empty.cs"
PLUGIN = "Assets/Plugins/Motion.dll"
SETTINGS = "ProjectSettings/ProjectSettings.asset"
ASMDEF = "Assets/Game/GamePart.asmdef"


def compiler():
    """(dotnet, csc.dll, System.Private.CoreLib.dll) of one major version, or None."""
    for dotnet in (shutil.which("dotnet"), os.path.expanduser("~/.dotnet/dotnet")):
        if not dotnet or not os.access(dotnet, os.X_OK):
            continue
        root = os.path.dirname(os.path.realpath(dotnet))
        for csc in sorted(glob.glob(os.path.join(root, "sdk", "*", "Roslyn", "bincore", "csc.dll")), reverse=True):
            major = os.path.basename(os.path.dirname(os.path.dirname(os.path.dirname(csc)))).split(".")[0]
            corelib = sorted(glob.glob(os.path.join(root, "shared", "Microsoft.NETCore.App", major + ".*", "System.Private.CoreLib.dll")))
            if corelib:
                return dotnet, csc, corelib[-1]
    return None


class ScratchRepository:
    """A Git repository in the test's scratch folder (cls.repo)."""

    @classmethod
    def git(cls, *args):
        return subprocess.run(["git", "-c", "core.hooksPath=/dev/null", *args], cwd=cls.repo, check=True,
                              capture_output=True, text=True).stdout.strip()

    @staticmethod
    def write(root, path, text):
        os.makedirs(os.path.dirname(os.path.join(root, path)), exist_ok=True)
        with open(os.path.join(root, path), "w", encoding="utf-8") as f:
            f.write(text)

    @classmethod
    def commit(cls, label):
        cls.git("add", "-A")
        cls.git("-c", "user.name=t", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false", "commit", "-qm", label)
        return cls.git("rev-parse", "HEAD")


@unittest.skipIf(compiler() is None, "no .NET SDK with csc")
class SplitInputsTest(ScratchRepository, unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.dotnet, cls.csc, cls.corelib = compiler()
        cls.scratch = tempfile.mkdtemp(prefix="rs-split-test-")
        cls.repo = os.path.join(cls.scratch, "repo")
        os.makedirs(cls.repo)
        cls.old_roots = compare_il.ROOT, snapshot_inputs.ROOT
        compare_il.ROOT = snapshot_inputs.ROOT = cls.repo
        old_dll, new_dll = cls.plugin("old", 10), cls.plugin("new", 20)
        cls.git("init", "-q")
        cls.write(cls.repo, "tools/namecheck/expected/player-defines.txt", "# No build script adds defines.\n")
        cls.write(cls.repo, ".editorconfig", "root = true\n\n[Assets/ThirdParty/**.cs]\ngenerated_code = true\n")
        cls.write(cls.repo, GAME, "public static class Vehicle {\n    public static int Power() {\n#if BOOST\n"
                  "        return 2;\n#else\n        return 1;\n#endif\n    }\n"
                  "    public static int Grip() => Motion.Tune();\n}\n")
        cls.write(cls.repo, SETTINGS, "scriptingDefineSymbols: {}\n")
        os.makedirs(os.path.dirname(os.path.join(cls.repo, PLUGIN)))
        shutil.copyfile(old_dll, os.path.join(cls.repo, PLUGIN))
        cls.base = cls.commit("base")
        cls.base_inputs = cls.snapshot("base-inputs", cls.base, "Assembly-CSharp", [GAME], old_dll)
        cls.write(cls.repo, ASMDEF, '{"name":"GamePart"}\n')
        cls.write(cls.scratch, "plan.json", json.dumps({"assemblies": [{"name": "GamePart", "folder": "Assets/Game", "references": []}]}))
        cls.split = cls.commit("split")
        cls.split_inputs = cls.snapshot("split-inputs", cls.split, "GamePart", [GAME], old_dll)
        # The same revision, compiled with a define or a plugin it does not have.
        cls.split_define_inputs = cls.snapshot("split-define-inputs", cls.split, "GamePart", [GAME], old_dll, "BOOST")
        cls.split_plugin_inputs = cls.snapshot("split-plugin-inputs", cls.split, "GamePart", [GAME], new_dll)
        cls.write(cls.repo, SETTINGS, "scriptingDefineSymbols: {Standalone: BOOST}\n")
        cls.define = cls.commit("enable BOOST")
        cls.define_inputs = cls.snapshot("define-inputs", cls.define, "GamePart", [GAME], old_dll, "BOOST")
        cls.git("checkout", "--detach", "-q", cls.split)
        cls.write(cls.repo, EMPTY, "// Empty C# file\n")
        cls.added = cls.commit("add a comment-only source")
        cls.added_inputs = cls.snapshot("added-inputs", cls.added, "GamePart", [GAME, EMPTY], old_dll)
        cls.git("checkout", "--detach", "-q", cls.split)
        shutil.copyfile(new_dll, os.path.join(cls.repo, PLUGIN))
        cls.plugin_change = cls.commit("change Motion.Tune from 10 to 20")
        cls.plugin_inputs = cls.snapshot("plugin-inputs", cls.plugin_change, "GamePart", [GAME], new_dll)
        # Unity's additional file, renamed with the assembly: the same and other contents.
        cls.base_additional_inputs = cls.snapshot("base-additional", cls.base, "Assembly-CSharp", [GAME], old_dll, additional="/project")
        cls.split_additional_inputs = cls.snapshot("split-additional", cls.split, "GamePart", [GAME], old_dll, additional="/project")
        cls.split_other_additional_inputs = cls.snapshot("split-other-additional", cls.split, "GamePart", [GAME], old_dll,
                                                         additional="/elsewhere")
        # A reference in the Csc node's command line instead of its response file.
        cls.split_action_inputs = cls.snapshot("split-action", cls.split, "GamePart", [GAME], old_dll,
                                               action_extra=" " + shlex.quote(f"-reference:{new_dll}"))
        # Heads whose new asmdef is not the plan's: version defines, another
        # folder, none at all; and one that changes the Editor version.
        cls.version_defines = cls.variant("version defines", lambda: cls.write(cls.repo, ASMDEF, json.dumps(
            {"name": "GamePart", "versionDefines": [{"name": "com.unity.inputsystem", "expression": "1.0", "define": "BOOST"}]})))
        def move_asmdef():
            os.makedirs(os.path.join(cls.repo, "Assets/Elsewhere"), exist_ok=True)
            cls.git("mv", ASMDEF, "Assets/Elsewhere/GamePart.asmdef")
        cls.misplaced = cls.variant("asmdef outside its folder", move_asmdef)
        cls.no_asmdef = cls.variant("no asmdef", lambda: cls.git("rm", "-q", ASMDEF))
        # The H4d split tool (assembly_split.asmdef_text) writes every key, at
        # Unity's default unless the plan says otherwise.
        written = {"name": "GamePart", "references": [], "includePlatforms": [], "excludePlatforms": [], "allowUnsafeCode": False,
                   "overrideReferences": False, "precompiledReferences": [], "autoReferenced": True, "defineConstraints": [],
                   "versionDefines": [], "noEngineReferences": False}
        cls.defaults_spelled_out = cls.variant("defaults spelled out", lambda: cls.write(cls.repo, ASMDEF, json.dumps(written, indent=4) + "\n"))
        cls.unsafe_code = cls.variant("unsafe code", lambda: cls.write(cls.repo, ASMDEF, json.dumps(dict(written, allowUnsafeCode=True)) + "\n"))
        # Two references with the same file name: a package's and the plugin, which changed.
        auxiliary = cls.plugin("auxiliary", 99)
        def with_package_copy(project):
            os.makedirs(os.path.join(project, "Library/PackageCache/extra"), exist_ok=True)
            shutil.copyfile(auxiliary, os.path.join(project, "Library/PackageCache/extra/Motion.dll"))
            return project
        cls.base_two_motion_inputs = with_package_copy(cls.snapshot("base-two-motion", cls.base, "Assembly-CSharp", [GAME], old_dll,
                                                                    extra_args=["-reference:Library/PackageCache/extra/Motion.dll"]))
        cls.split_two_motion_inputs = with_package_copy(cls.snapshot("split-two-motion", cls.split, "GamePart", [GAME], new_dll,
                                                                     extra_args=["-reference:Library/PackageCache/extra/Motion.dll"]))
        cls.editor_version = cls.variant("another Editor", lambda: cls.write(cls.repo, "ProjectSettings/ProjectVersion.txt",
                                                                             "m_EditorVersion: 6000.1.0f1\n"))

    @classmethod
    def variant(cls, label, change):
        """A head made from the split commit by change()."""
        cls.git("checkout", "--detach", "-q", cls.split)
        change()
        return cls.commit(label)

    @classmethod
    def tearDownClass(cls):
        compare_il.ROOT, snapshot_inputs.ROOT = cls.old_roots
        shutil.rmtree(cls.scratch, ignore_errors=True)

    @classmethod
    def plugin(cls, label, value):
        folder = os.path.join(cls.scratch, label)
        cls.write(folder, "Motion.cs", f"public static class Motion {{ public static int Tune() => {value}; }}")
        subprocess.run([cls.dotnet, cls.csc, "-nologo", "-noconfig", "-nostdlib+", "-target:library", f"-reference:{cls.corelib}",
                        f"-out:{os.path.join(folder, 'Motion.dll')}", os.path.join(folder, "Motion.cs")], check=True, capture_output=True)
        return os.path.join(folder, "Motion.dll")

    @classmethod
    def snapshot(cls, label, rev, assembly, sources, dll, define=None, additional=None, action_extra="", extra_args=(), rsp2=None):
        project = os.path.join(cls.scratch, label)
        bee = f"Library/Bee/artifacts/{DAG}.dag"
        cls.write(project, "manifest.json", json.dumps({"rev": rev}))
        rsp = f"{bee}/{assembly}.rsp"
        action = shlex.join([cls.dotnet, cls.csc, "-noconfig", "@" + rsp]) + action_extra
        if rsp2 is not None:
            # A second response file, which Bee passes as it is.
            cls.write(project, f"{bee}/{assembly}.rsp2", rsp2)
            action += " " + shlex.quote(f"@{bee}/{assembly}.rsp2")
        extra = []
        if additional is not None:
            # Unity's per-assembly additional file, named after the assembly.
            cls.write(project, f"{bee}/{assembly}.UnityAdditionalFile.txt", additional)
            extra.append(f"-additionalfile:{bee}/{assembly}.UnityAdditionalFile.txt")
        cls.write(project, f"Library/Bee/{DAG}.dag.json",
                  json.dumps({"Nodes": [{"Annotation": f"Csc {bee}/{assembly}.dll", "Action": action}]}))
        cls.write(project, rsp, "\n".join(["-nologo", "-nostdlib+", "-target:library", "-optimize+", f"-out:{assembly}.dll",
                                         f"-reference:{cls.corelib}", f"-reference:{PLUGIN}",
                                         *([f"-define:{define}"] if define else []), *extra, *extra_args, *sources]))
        os.makedirs(os.path.dirname(os.path.join(project, PLUGIN)), exist_ok=True)
        shutil.copyfile(dll, os.path.join(project, PLUGIN))
        return project

    def compare(self, label, head, *args, base_inputs=None, base=None):
        """(exit code or message, output) of compare_il.py --split for the base and head."""
        argv = ["compare_il.py", "--base", base or self.base, "--head", head, "--work", os.path.join(self.scratch, label),
                "--base-inputs", base_inputs or self.base_inputs, "--split", "Assembly-CSharp=GamePart", *args]
        out = io.StringIO()
        old = sys.argv
        sys.argv = argv
        try:
            with contextlib.redirect_stdout(out):
                code = compare_il.main()
        except SystemExit as e:
            code = e.code
        finally:
            sys.argv = old
        return code, out.getvalue()

    def assertRefused(self, result, needle):
        code, out = result
        self.assertIsInstance(code, str, f"expected a refusal, got {code}: {out}")
        self.assertIn(needle, code)

    def test_split_alone_is_the_same(self):
        self.assertEqual(self.compare("split", self.split, "--head-inputs", self.split_inputs)[0], 0)

    def test_synthesized_split_alone_is_the_same(self):
        self.assertEqual(self.compare("synthesized", self.split, "--synthesize-split", os.path.join(self.scratch, "plan.json"))[0], 0)

    def test_synthesized_split_with_a_define_is_refused(self):
        # The dry run builds the head from the base's compiler arguments, so it
        # would not see the head's define.
        self.assertRefused(self.compare("synthetic-define", self.define, "--synthesize-split", os.path.join(self.scratch, "plan.json")),
                           "ProjectSettings/ProjectSettings.asset (M)")

    def test_head_with_a_define_is_refused(self):
        self.assertRefused(self.compare("real-define", self.define, "--head-inputs", self.define_inputs),
                           "ProjectSettings/ProjectSettings.asset (M)")

    def test_head_with_another_plugin_is_refused(self):
        # Vehicle.Grip's IL is the same; Motion.Tune returns 20 instead of 10.
        self.assertRefused(self.compare("real-plugin", self.plugin_change, "--head-inputs", self.plugin_inputs),
                           "Assets/Plugins/Motion.dll (M)")

    def test_head_snapshot_with_a_define_the_revision_lacks_is_refused(self):
        self.assertRefused(self.compare("snapshot-define", self.split, "--head-inputs", self.split_define_inputs),
                           "other defines: BOOST")

    def test_head_snapshot_with_another_plugin_is_refused(self):
        self.assertRefused(self.compare("snapshot-plugin", self.split, "--head-inputs", self.split_plugin_inputs),
                           "reference:Assets/Plugins/Motion.dll has other contents than the base's")

    def test_head_source_list_from_its_own_revision(self):
        # The new file is in the head's tree and its snapshot, not in the checkout's or the base's.
        self.assertEqual(self.compare("real-added-file", self.added, "--head-inputs", self.added_inputs)[0], 0)

    def test_synthesized_split_with_version_defines_is_refused(self):
        # The dry run builds the part from FROM's arguments; the asmdef's
        # version define would add BOOST in Unity.
        self.assertRefused(self.compare("version-defines", self.version_defines, "--synthesize-split", os.path.join(self.scratch, "plan.json")),
                           "versionDefines = [{\"name\": \"com.unity.inputsystem\"")

    def test_synthesized_split_with_the_asmdef_elsewhere_is_refused(self):
        self.assertRefused(self.compare("misplaced", self.misplaced, "--synthesize-split", os.path.join(self.scratch, "plan.json")),
                           "GamePart is planned in Assets/Game")

    def test_synthesized_split_before_the_asmdefs_exist_is_the_dry_run(self):
        # The runbook's first step: the head adds no asmdef (its tree is the
        # base's), and the parts come from the plan alone.
        self.assertEqual(self.compare("no-asmdef", self.no_asmdef, "--synthesize-split", os.path.join(self.scratch, "plan.json"))[0], 0)

    def test_another_editor_version_is_refused(self):
        self.assertRefused(self.compare("editor-version", self.editor_version, "--synthesize-split", os.path.join(self.scratch, "plan.json")),
                           "ProjectSettings/ProjectVersion.txt (")

    def test_unity_additional_file_renamed_with_its_assembly_is_the_same(self):
        self.assertEqual(self.compare("additional", self.split, "--head-inputs", self.split_additional_inputs,
                                      base_inputs=self.base_additional_inputs)[0], 0)

    def test_unity_additional_file_with_other_contents_is_refused(self):
        self.assertRefused(self.compare("other-additional", self.split, "--head-inputs", self.split_other_additional_inputs,
                                        base_inputs=self.base_additional_inputs),
                           "additionalfile:<assembly>.UnityAdditionalFile.txt has other contents")

    def test_reference_in_the_compiler_command_is_refused(self):
        self.assertRefused(self.compare("action-reference", self.split, "--head-inputs", self.split_action_inputs),
                           "another compiler command")

    def test_synthesized_split_accepts_unity_defaults_spelled_out(self):
        self.assertEqual(self.compare("defaults", self.defaults_spelled_out, "--synthesize-split", os.path.join(self.scratch, "plan.json"))[0], 0)

    def test_synthesized_split_with_a_value_other_than_the_default_is_refused(self):
        self.assertRefused(self.compare("unsafe", self.unsafe_code, "--synthesize-split", os.path.join(self.scratch, "plan.json")),
                           "allowUnsafeCode = true would change GamePart's arguments")

    def test_references_with_the_same_file_name_are_compared_by_path(self):
        # The package's Motion.dll is the same on both sides; the plugin's is not.
        self.assertRefused(self.compare("two-motion", self.split, "--head-inputs", self.split_two_motion_inputs,
                                        base_inputs=self.base_two_motion_inputs),
                           "reference:Assets/Plugins/Motion.dll has other contents")

    def test_resource_read_through_the_rsp2_is_compared_in_the_revision(self):
        # The compiler reads a relative .rsp2 path in the exported tree, not the snapshot.
        old_dll = os.path.join(self.scratch, "old", "Motion.dll")
        self.git("checkout", "--detach", "-q", self.base)
        self.write(self.repo, "Assets/Game/Motion.txt", "base resource contents")
        base = self.commit("base with a resource")
        self.write(self.repo, ASMDEF, '{"name":"GamePart"}\n')
        self.write(self.repo, "Assets/Game/Motion.txt", "head resource contents")
        head = self.commit("split, and the resource changed")
        base_inputs = self.snapshot("base-resource", base, "Assembly-CSharp", [GAME], old_dll, rsp2="-resource:Assets/Game/Motion.txt\n")
        head_inputs = self.snapshot("head-resource", head, "GamePart", [GAME], old_dll, rsp2="-resource:Assets/Game/Motion.txt\n")
        self.assertRefused(self.compare("resource", head, "--head-inputs", head_inputs, base_inputs=base_inputs, base=base),
                           "resource:Assets/Game/Motion.txt has other contents")

    def test_split_with_drop_attribute_is_refused(self):
        self.assertRefused(self.compare("drop", self.split, "--head-inputs", self.split_inputs,
                                        "--drop-attribute", "System.ObsoleteAttribute"),
                           "--split is a proof of its own")



REPLAY = "Assets/Game/Replay.cs"


@unittest.skipIf(compiler() is None, "no .NET SDK with csc")
class PlayerDefineSetsTest(ScratchRepository, unittest.TestCase):
    """With --player-dag, the define sets of the player build scripts are built
    by default (DeepSeek's review of #525): a change only the replay player
    compiles is a difference, not "0 different"."""

    @classmethod
    def setUpClass(cls):
        cls.dotnet, cls.csc, cls.corelib = compiler()
        cls.scratch = tempfile.mkdtemp(prefix="rs-player-sets-test-")
        cls.repo = os.path.join(cls.scratch, "repo")
        os.makedirs(cls.repo)
        cls.old_roots = compare_il.ROOT, snapshot_inputs.ROOT
        compare_il.ROOT = snapshot_inputs.ROOT = cls.repo
        cls.git("init", "-q")
        body = ("public static class Vehicle {{\n    public static int Power() {{\n#if RS_PLAYER_REPLAY\n"
                "        return {};\n#else\n        return 1;\n#endif\n    }}\n}}\n")
        cls.write(cls.repo, GAME, body.format(1))
        cls.write(cls.repo, "tools/namecheck/expected/player-defines.txt", "# header\nMacReplayBuild RS_PLAYER_REPLAY\n")
        cls.base = cls.commit("base")
        cls.define_sets = compare_il.player_define_sets((cls.base,))
        cls.write(cls.repo, GAME, body.format(2))
        cls.changed_body = cls.commit("change the replay player's body")
        cls.git("checkout", "--detach", "-q", cls.base)
        cls.write(cls.repo, REPLAY, "#if RS_PLAYER_REPLAY\npublic static class ReplayOnly { public static int Frames() => 60; }\n#endif\n")
        cls.new_file = cls.commit("add a file only the replay player compiles")
        cls.inputs = os.path.join(cls.scratch, "inputs")
        bee = f"Library/Bee/artifacts/{DAG}.dag"
        cls.write(cls.inputs, "manifest.json", json.dumps({"rev": cls.base}))
        cls.write(cls.inputs, f"Library/Bee/{DAG}.dag.json", json.dumps(
            {"Nodes": [{"Annotation": f"Csc {bee}/Assembly-CSharp.dll", "Action": shlex.join([cls.dotnet, cls.csc, "-noconfig", f"@{bee}/Assembly-CSharp.rsp"])}]}))
        cls.write(cls.inputs, f"{bee}/Assembly-CSharp.rsp", "\n".join(["-nologo", "-nostdlib+", "-target:library", "-optimize+",
                                                                      "-out:Assembly-CSharp.dll", f"-reference:{cls.corelib}",
                                                                      "-define:UNITY_EDITOR", GAME]))
        # The macOS Mono player whose defines the IL2CPP configurations edit.
        cls.write(cls.inputs, "Library/Bee/artifacts/200000P.dag/Assembly-CSharp.rsp",
                  "-define:UNITY_STANDALONE_OSX\n-define:UNITY_STANDALONE\n-define:ENABLE_MONO\n")

    @classmethod
    def tearDownClass(cls):
        compare_il.ROOT, snapshot_inputs.ROOT = cls.old_roots
        shutil.rmtree(cls.scratch, ignore_errors=True)

    def compare(self, label, head, *args):
        """(exit code or message, output) of compare_il.py --player-dag for the base and head."""
        argv = ["compare_il.py", "--inputs", self.inputs, "--player-dag", "200000P", "--base", self.base, "--head", head,
                "--work", os.path.join(self.scratch, label), *args]
        out = io.StringIO()
        old = sys.argv
        sys.argv = argv
        try:
            with contextlib.redirect_stdout(out):
                code = compare_il.main()
        except SystemExit as e:
            code = e.code
        finally:
            sys.argv = old
        return code, out.getvalue()

    def assertOnlyTheReplayPlayerDiffers(self, result):
        code, out = result
        self.assertEqual(code, 1, out)
        verdicts = {line.split(":")[0]: line for line in out.splitlines() if ": Assembly-CSharp.dll: " in line}
        # The checked-in define sets: the replay player's and the others.
        sets = ["+".join(("macos-il2cpp", *defines)) for defines in self.define_sets]
        self.assertIn("macos-il2cpp+RS_PLAYER_REPLAY", sets)
        self.assertEqual(sorted(verdicts), sorted(["editor", "ios-il2cpp", "macos-il2cpp", *sets]), out)
        for configuration, line in verdicts.items():
            self.assertEqual("identical" not in line, configuration == "macos-il2cpp+RS_PLAYER_REPLAY", line)
        self.assertIn(f"{len(verdicts)} assemblies compared, 1 different.", out)

    def test_the_replay_players_body(self):
        self.assertOnlyTheReplayPlayerDiffers(self.compare("body", self.changed_body))

    def test_a_new_file_only_the_replay_player_compiles(self):
        self.assertOnlyTheReplayPlayerDiffers(self.compare("new-file", self.new_file))

    def test_leaving_the_define_sets_out_is_refused(self):
        for label, head in (("body-without", self.changed_body), ("new-file-without", self.new_file)):
            with self.subTest(label):
                code, out = self.compare(label, head, "--no-player-define-sets")
                self.assertIsInstance(code, str, out)
                self.assertIn("test RS_PLAYER_REPLAY (in Assembly-CSharp), which no compared configuration", code)


if __name__ == "__main__":
    unittest.main()
