"""compare_il.py --split end to end on a small repository and hand-made
compile-input snapshots: what a split may and may not change. The fixtures
follow GPT's review of the #406/#444 merge (false greens with --split).
Needs a .NET SDK (csc) and builds SourceProof."""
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


@unittest.skipIf(compiler() is None, "no .NET SDK with csc")
class SplitInputsTest(unittest.TestCase):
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
        cls.misplaced = cls.variant("asmdef outside its folder", lambda: cls.git("mv", ASMDEF, "Assets/GamePart.asmdef"))
        cls.no_asmdef = cls.variant("no asmdef", lambda: cls.git("rm", "-q", ASMDEF))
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

    @classmethod
    def plugin(cls, label, value):
        folder = os.path.join(cls.scratch, label)
        cls.write(folder, "Motion.cs", f"public static class Motion {{ public static int Tune() => {value}; }}")
        subprocess.run([cls.dotnet, cls.csc, "-nologo", "-noconfig", "-nostdlib+", "-target:library", f"-reference:{cls.corelib}",
                        f"-out:{os.path.join(folder, 'Motion.dll')}", os.path.join(folder, "Motion.cs")], check=True, capture_output=True)
        return os.path.join(folder, "Motion.dll")

    @classmethod
    def snapshot(cls, label, rev, assembly, sources, dll, define=None, additional=None, action_extra=""):
        project = os.path.join(cls.scratch, label)
        bee = f"Library/Bee/artifacts/{DAG}.dag"
        cls.write(project, "manifest.json", json.dumps({"rev": rev}))
        rsp = f"{bee}/{assembly}.rsp"
        action = shlex.join([cls.dotnet, cls.csc, "-noconfig", "@" + rsp]) + action_extra
        extra = []
        if additional is not None:
            # Unity's per-assembly additional file, named after the assembly.
            cls.write(project, f"{bee}/{assembly}.UnityAdditionalFile.txt", additional)
            extra.append(f"-additionalfile:{bee}/{assembly}.UnityAdditionalFile.txt")
        cls.write(project, f"Library/Bee/{DAG}.dag.json",
                  json.dumps({"Nodes": [{"Annotation": f"Csc {bee}/{assembly}.dll", "Action": action}]}))
        cls.write(project, rsp, "\n".join(["-nologo", "-nostdlib+", "-target:library", "-optimize+", f"-out:{assembly}.dll",
                                         f"-reference:{cls.corelib}", f"-reference:{PLUGIN}",
                                         *([f"-define:{define}"] if define else []), *extra, *sources]))
        os.makedirs(os.path.dirname(os.path.join(project, PLUGIN)), exist_ok=True)
        shutil.copyfile(dll, os.path.join(project, PLUGIN))
        return project

    def compare(self, label, head, *args, base_inputs=None):
        """(exit code or message, output) of compare_il.py --split for the base and head."""
        argv = ["compare_il.py", "--base", self.base, "--head", head, "--work", os.path.join(self.scratch, label),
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
                           "reference:Motion.dll has other contents than the base's")

    def test_head_source_list_from_its_own_revision(self):
        # The new file is in the head's tree and its snapshot, not in the checkout's or the base's.
        self.assertEqual(self.compare("real-added-file", self.added, "--head-inputs", self.added_inputs)[0], 0)

    def test_synthesized_split_with_version_defines_is_refused(self):
        # The dry run builds the part from FROM's arguments; the asmdef's
        # version define would add BOOST in Unity.
        self.assertRefused(self.compare("version-defines", self.version_defines, "--synthesize-split", os.path.join(self.scratch, "plan.json")),
                           "versionDefines would change GamePart's arguments")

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

    def test_split_with_drop_attribute_is_refused(self):
        self.assertRefused(self.compare("drop", self.split, "--head-inputs", self.split_inputs,
                                        "--drop-attribute", "System.ObsoleteAttribute"),
                           "--split is a proof of its own")


if __name__ == "__main__":
    unittest.main()
