import os
import shutil
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from affected import affected, compile_config_key, run_proof, runtime_tests, same_compile_config, same_runtime_candidate, unity_inputs_key  # noqa: E402
import json  # noqa: E402
import signal  # noqa: E402
import subprocess  # noqa: E402
import time  # noqa: E402
from unittest import mock  # noqa: E402


def needed(check, *paths):
    return affected(check, list(paths))[0]


class UnityTests(unittest.TestCase):
    def test_docs_and_notes_skip(self):
        self.assertFalse(needed("unity", "AGENTS.md", "docs/plans/phase-h.md", ".agents/notes/x.md"))

    def test_tools_and_workflows_skip(self):
        self.assertFalse(needed("unity", "tools/namecheck/Program.cs", ".github/workflows/macos-release.yml"))

    def test_game_files_run(self):
        for path in ("Assets/Scripts/A.cs", "Packages/manifest.json", "ProjectSettings/TagManager.asset"):
            self.assertTrue(needed("unity", "AGENTS.md", path), path)

    def test_files_unity_reads_outside_assets_run(self):
        self.assertTrue(needed("unity", "tools/physics-replay/baselines/mac.strict.json"))
        self.assertTrue(needed("unity", "tools/ci/local-unity-check.sh"))
        self.assertTrue(needed("unity", "tools/ci/unity-test-run.sh"))
        self.assertTrue(needed("unity", "tools/ci/editor_lock.py"))
        self.assertTrue(needed("unity", "tools/ci/editor_reset.py"))
        self.assertTrue(needed("unity", "tools/ci/local-unity-check-worktree.sh"))
        self.assertTrue(needed("unity", "tools/ci/unity_audio.py"))
        self.assertTrue(needed("unity", "tools/ci/staged_bundles.py"))
        # The plan of the Edit Mode test requests; its own tests are not.
        self.assertTrue(needed("unity", "tools/ci/unity_test_plan.py"))
        self.assertTrue(needed("unity", "tools/ci/explicit-tests.eval"))
        self.assertFalse(needed("unity", "tools/ci/test_unity_test_plan.py"))
        self.assertTrue(needed("unity", "tools/analysis/unity_yaml.py"))
        self.assertFalse(needed("unity", "tools/ci/test_local_unity_check.py"))
        self.assertTrue(needed("unity", ".gitattributes"))

    def test_unknown_and_nested_markdown_run(self):
        self.assertTrue(needed("unity", "something-new/file.txt"))
        self.assertTrue(needed("unity", "Assets/README.md"))


class ToolTests(unittest.TestCase):
    def test_namecheck_selftest(self):
        self.assertFalse(needed("namecheck-selftest", "Assets/Scripts/A.cs", "docs/x.md"))
        self.assertTrue(needed("namecheck-selftest", "tools/namecheck/YamlChecks.cs"))
        # GameCodeParity compares the checker with this script.
        self.assertTrue(needed("namecheck-selftest", "tools/format/first_party_files.py"))

    def test_namecheck_selftest_skips_the_style_baselines_and_readme(self):
        self.assertFalse(needed("namecheck-selftest", "tools/namecheck/style-debt/Assets/Scripts/Game/A.cs.txt",
                                "tools/namecheck/style-debt/categories.txt", "tools/namecheck/README.md"))
        # The other lists are copied into its fixture.
        self.assertTrue(needed("namecheck-selftest", "tools/namecheck/style-debt/categories.txt", "tools/namecheck/static-state.txt"))
        self.assertTrue(needed("namecheck-selftest", "tools/namecheck/expected/event-enums.txt"))
        # The formatter tools compile the checker's code, not its baselines,
        # but their rule is not narrowed.
        self.assertTrue(needed("format-selftests", "tools/namecheck/style-debt/categories.txt"))

    def test_format_selftests_follow_namecheck(self):
        self.assertTrue(needed("format-selftests", "tools/namecheck/YamlChecks.cs"))
        self.assertTrue(needed("format-selftests", "tools/format/SourceProof/Program.cs"))
        self.assertFalse(needed("format-selftests", "Assets/Scripts/A.cs"))

    def test_actionlint(self):
        self.assertTrue(needed("actionlint", ".github/workflows/ios-release.yml"))
        self.assertFalse(needed("actionlint", "tools/check.py"))


class LevelBakeTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, directory)
        self.inputs = os.path.join(directory, "level-bake-inputs.txt")
        with open(self.inputs, "w", encoding="utf-8") as f:
            f.write("# header\nAssets/Prefab/Fan.prefab\nAssets/Scripts/Game/Parts/Fan.cs\n")

    def bake(self, *paths, inputs=None):
        return affected("level-bake", list(paths), inputs or self.inputs)[0]

    def test_inputs_the_baker_lists_run(self):
        self.assertTrue(self.bake("Assets/Prefab/Fan.prefab"))
        self.assertTrue(self.bake("Assets/Prefab/Fan.prefab.meta"))
        self.assertTrue(self.bake("Assets/Scripts/Game/Parts/Fan.cs"))

    def test_baker_loaders_and_outputs_run(self):
        for path in ("Assets/Editor/LevelBake/LevelBaker.cs", "Assets/LevelBaked/episode_1/level_01.prefab",
                     "Assets/Resources/levels/episode_1/level_01_loader.prefab", "Assets/Scripts/Game/Levels/BakedLevelLoader.cs",
                     "Assets/Scripts/Game/Levels/ObjectDeserializer.cs", "tools/ci/level-bake-inputs.txt"):
            self.assertTrue(self.bake(path), path)

    def test_script_assembly_definitions_run(self):
        for path in ("Assets/Scripts/Assembly-CSharp/RiseAndSwine.ThirdParty.E2d.asmdef",
                     "Assets/Scripts/Assembly-CSharp/RiseAndSwine.ThirdParty.E2d.asmdef.meta",
                     "Assets/Scripts/Game/Levels/RiseAndSwine.Levels.asmref"):
            self.assertTrue(self.bake(path), path)
        self.assertFalse(self.bake("Assets/Tests/LevelData/RiseAndSwine.LevelDataTests.asmdef"))

    def test_unity_version_and_packages_run(self):
        for path in ("Packages/manifest.json", "Packages/packages-lock.json", "ProjectSettings/ProjectVersion.txt"):
            self.assertTrue(self.bake(path), path)

    def test_other_files_skip(self):
        self.assertFalse(self.bake("Assets/Prefab/UI/Button.prefab", "Assets/Scripts/Game/Menus/MainMenu.cs", "docs/x.md"))
        # The pilot's double bake covers the other settings.
        self.assertFalse(self.bake("ProjectSettings/EditorSettings.asset", "ProjectSettings/ProjectSettings.asset"))

    def test_without_the_list_any_prefab_script_or_data_runs(self):
        missing = os.path.join(os.path.dirname(self.inputs), "missing.txt")
        self.assertTrue(self.bake("Assets/Prefab/UI/Button.prefab", inputs=missing))
        self.assertTrue(self.bake("Assets/BundledAssets/x.unity3d/Level_01_data.bytes", inputs=missing))
        self.assertFalse(self.bake("Assets/Textures/a.png", "docs/x.md", inputs=missing))

    def test_the_list_counts_for_unity(self):
        self.assertTrue(needed("unity", "tools/ci/level-bake-inputs.txt"))


class LevelParityTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, directory)
        self.inputs = os.path.join(directory, "level-bake-inputs.txt")
        with open(self.inputs, "w", encoding="utf-8") as f:
            f.write("Assets/Prefab/Fan.prefab\n")

    def parity(self, *paths):
        return affected("level-parity", list(paths), self.inputs)[0]

    def test_whatever_can_change_the_bakes_runs(self):
        self.assertTrue(self.parity("Assets/Prefab/Fan.prefab"))
        self.assertTrue(self.parity("Assets/Scripts/Game/Levels/LevelLoader.cs"))

    def test_the_check_itself_runs(self):
        for path in ("Assets/Scripts/Game/Replay/LevelSceneSnapshot.cs", "Assets/Scripts/Game/Replay/LevelSceneSnapshot.cs.meta",
                     "Assets/Scripts/Game/Core/PhysicsReplay.cs", "Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs",
                     "Assets/Scripts/Game/Presentation/PointLightContainer.cs", "Assets/Scripts/Game/Audio/AudioOutput.cs",
                     "tools/ci/local-unity-check.sh", "tools/ci/unity-test-run.sh", "tools/ci/unity_test_plan.py",
                     "tools/ci/explicit-tests.eval"):
            self.assertTrue(self.parity(path), path)
        # The check's own files do not change what the baker writes.
        self.assertFalse(affected("level-bake", ["Assets/Scripts/Game/Replay/LevelSceneSnapshot.cs"], self.inputs)[0])

    def test_other_files_skip(self):
        self.assertFalse(self.parity("Assets/Scripts/Game/Menus/MainMenu.cs", "docs/x.md"))


class AnyTests(unittest.TestCase):
    def test_docs_only_needs_nothing(self):
        self.assertFalse(needed("any", "AGENTS.md", "docs/plans/phase-h.md", ".agents/notes/x.md"))

    def test_any_relevant_file_needs_something(self):
        self.assertTrue(needed("any", "AGENTS.md", "Assets/Scripts/A.cs"))
        self.assertTrue(needed("any", "tools/namecheck/Program.cs"))
        self.assertTrue(needed("any"))


class SafetyTests(unittest.TestCase):
    def test_empty_list_runs_everything(self):
        for check in ("unity", "level-bake", "level-parity", "namecheck-selftest", "format-selftests", "actionlint"):
            self.assertTrue(needed(check), check)
            self.assertTrue(needed(check, "", "  "), check)

    def test_changing_the_selection_runs_everything(self):
        for check in ("namecheck-selftest", "format-selftests", "actionlint", "any"):
            self.assertTrue(needed(check, "tools/ci/affected.py"), check)
            self.assertTrue(needed(check, ".github/workflows/checks.yml"), check)
        # Unity reads neither file.
        self.assertFalse(needed("unity", "tools/ci/affected.py", ".github/workflows/checks.yml"))

    def test_unknown_check_is_an_error(self):
        with self.assertRaises(ValueError):
            affected("everything", ["AGENTS.md"])



class LevelInputsKeyTests(unittest.TestCase):
    """The key changes with every file Unity reads and with nothing else."""

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="rs-affected-test-")
        self.addCleanup(shutil.rmtree, self.root)
        env = dict(os.environ, GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_NOSYSTEM="1")
        self.git = lambda *args: subprocess.run(["git", "-C", self.root, *args], env=env, check=True, capture_output=True)
        self.git("init", "-q", "-b", "main")
        self.write("tools/ci/level-bake-inputs.txt", "# list\nAssets/Prefab/Bird.prefab\n")
        self.write("Assets/Prefab/Bird.prefab", "bird\n")
        self.write("Assets/Prefab/Menu.prefab", "menu\n")
        self.write("Assets/Scripts/Game/Core/PhysicsReplay.cs", "replay\n")
        self.write("Assets/Scripts/Game/Ui/Menu.cs", "menu\n")
        self.commit()

    def write(self, path, text):
        full = os.path.join(self.root, path)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "w", encoding="utf-8") as f:
            f.write(text)

    def commit(self):
        self.git("add", "-A")
        self.git("-c", "user.name=t", "-c", "user.email=t@l", "-c", "commit.gpgsign=false", "commit", "-qm", "x", "--allow-empty")
        return unity_inputs_key(self.root)[0]

    def test_files_unity_does_not_read_leave_the_key(self):
        before = unity_inputs_key(self.root)[0]
        self.write("docs/plan.md", "changed\n")
        self.write(".agents/notes/implemented/process/note.md", "note\n")
        self.write("tools/screenshots/capture.py", "tool\n")
        self.write("README.md", "readme\n")
        self.assertEqual(self.commit(), before)

    def test_every_file_unity_reads_changes_it(self):
        # GPT's review of #442: the level-bake and level-parity selections
        # left out what the phases also read, among them the replay test
        # assembly, physics and tag settings, a loaded prefab and a helper the
        # binary reader calls.
        keys = {unity_inputs_key(self.root)[0]}
        for path, text in (("Assets/Prefab/Bird.prefab", "changed\n"),
                           ("Assets/Prefab/Menu.prefab", "changed\n"),
                           ("Assets/Scripts/Game/Ui/Menu.cs", "changed\n"),
                           ("Assets/Scripts/Game/Core/PhysicsReplay.cs", "changed\n"),
                           ("Assets/Tests/PhysicsReplay/RiseAndSwine.PhysicsReplayTests.asmdef", "{}\n"),
                           ("Assets/Resources/menucontraptions/sandbox.bytes", "blueprint\n"),
                           ("Assets/Resources/Utility/SingletonSpawner.prefab", "spawner\n"),
                           ("Assets/Scripts/Game/Levels/TerrainColliderCooking.cs", "cooking\n"),
                           ("ProjectSettings/DynamicsManager.asset", "physics\n"),
                           ("ProjectSettings/TagManager.asset", "tags\n"),
                           ("Packages/manifest.json", "{}\n"),
                           ("tools/ci/level-bake-inputs.txt", "# list\nAssets/Prefab/Bird.prefab\nAssets/Prefab/Menu.prefab\n"),
                           ("tools/ci/unity-test-run.sh", "run\n"),
                           # The rule that selects the inputs (DeepSeek's re-check of #442).
                           ("tools/ci/affected.py", "rule\n"),
                           ("Assets/LevelBaked/episode_1/level_1.prefab", "baked\n")):
            self.write(path, text)
            keys.add(self.commit())
        self.assertEqual(len(keys), 16)

    def test_the_key_of_another_revision(self):
        # The check asks for main's key while the worktree holds the merge.
        before = unity_inputs_key(self.root)[0]
        self.write("Assets/Prefab/Bird.prefab", "changed\n")
        self.assertNotEqual(self.commit(), before)
        self.assertEqual(unity_inputs_key(self.root, "HEAD~1")[0], before)

    def test_only_the_committed_tree_counts(self):
        before = unity_inputs_key(self.root)[0]
        self.write("Assets/Prefab/Bird.prefab", "not committed\n")
        self.assertEqual(unity_inputs_key(self.root)[0], before)


def candidate(*lines):
    return same_runtime_candidate(list(lines))[0]


class SameRuntimeCandidateTests(unittest.TestCase):
    def test_csharp_edited_in_place_is_a_candidate(self):
        self.assertTrue(candidate("M\tAssets/Scripts/Game/Parts/Bird.cs", "M\tAssets/Editor/LocalCheckBundles.cs",
                                  "M\tAssets/Tests/Audio/AudioOutputTests.cs"))

    def test_files_unity_does_not_read_do_not_count(self):
        self.assertTrue(candidate("M\tAssets/Scripts/Game/Parts/Bird.cs", "M\ttools/namecheck/style-debt/x.txt",
                                  "A\t.agents/notes/implemented/process/n.md", "D\tdocs/old.md"))

    def test_csharp_added_deleted_or_retyped_is_not(self):
        for status in ("A", "D", "T"):
            self.assertFalse(candidate("M\tAssets/Scripts/A.cs", f"{status}\tAssets/Scripts/B.cs"), status)

    def test_anything_else_unity_reads_is_not(self):
        for path in ("Assets/Scripts/A.cs.meta", "Assets/Prefab/Bird.prefab", "Assets/Scripts/Messages/X.asmdef",
                     "Assets/BundledAssets/Levels/level_1_data.bytes", "ProjectSettings/DynamicsManager.asset",
                     "Packages/manifest.json", "Packages/com.example/Runtime/A.cs", ".gitignore",
                     "tools/physics-replay/baselines/osxeditor-arm64.strict.json", "tools/ci/local-unity-check.sh",
                     "Assets/csc.rsp"):
            self.assertFalse(candidate("M\tAssets/Scripts/A.cs", f"M\t{path}"), path)

    def test_the_proofs_own_tools_are_not(self):
        # Unity does not read them, but the proof is theirs.
        for path in ("tools/format/compare_il.py", "tools/format/SourceProof/IlProof.cs",
                     "tools/format/snapshot_inputs.py", "tools/ci/game_assembly.py", "tools/Directory.Build.props",
                     "tools/global.json"):
            self.assertFalse(candidate("M\tAssets/Scripts/A.cs", f"M\t{path}"), path)

    def test_no_list_or_an_unreadable_line_is_not(self):
        self.assertFalse(candidate())
        self.assertFalse(candidate("M Assets/Scripts/A.cs"))

    def test_the_command(self):
        script = os.path.join(os.path.dirname(os.path.abspath(__file__)), "affected.py")
        for lines, answer in (("M\tAssets/Scripts/A.cs\nM\tdocs/x.md\n", "yes"), ("A\tAssets/Scripts/A.cs\n", "no")):
            result = subprocess.run([sys.executable, "-I", script, "il-candidate"], input=lines, capture_output=True,
                                    text=True, timeout=30)
            self.assertEqual((result.returncode, result.stdout.strip()), (0, answer), result.stderr)


# Stand-ins for the tree's own proof tools: the snapshot is named "snap" in
# FAKE_STORE, and the proof answers as FAKE_PROOF says, recording that it ran
# in FAKE_MARK and leaving a file in its work folder.
FAKE_SNAPSHOT_INPUTS = """import os
def store():
    return os.environ["FAKE_STORE"]
def trees(rev):
    return {"Assets": rev}
def key_of(trees):
    return "snap"
"""

FAKE_COMPARE_IL = """import os, sys, time
args = sys.argv[1:]
with open(os.environ["FAKE_MARK"], "a") as f:
    f.write(" ".join(args) + "\\n")
work = args[args.index("--work") + 1]
os.makedirs(work, exist_ok=True)
open(os.path.join(work, "left"), "w").close()
mode = os.environ.get("FAKE_PROOF", "identical")
if mode == "slow":
    with open(os.environ["FAKE_MARK"] + ".pid", "w") as f:
        f.write(str(os.getpid()))
    time.sleep(60)
lines = ["Building base", "editor: Assembly-CSharp.dll: identical (5 methods, 9 instructions, 20 dump lines)"]
if mode == "different":
    lines.append("editor: Game.dll: first difference at dump line 3")
    lines.append("2 assemblies compared, 1 different.")
elif mode == "unsaid":
    lines.append("editor: Game.dll: compared")
    lines.append("2 assemblies compared, 0 different.")
elif mode == "crash":
    lines.append("Traceback: boom")
else:
    lines.append("editor: Game.dll: identical (1 methods, 2 instructions, 3 dump lines)")
    lines.append("2 assemblies compared, 0 different.")
print("\\n".join(lines))
sys.exit(1 if mode in ("different", "crash") else 0)
"""


class RuntimeTestsTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root)
        self.project = os.path.join(self.root, "project")
        self.store = os.path.join(self.root, "store")
        self.work = os.path.join(self.root, "work")
        self.mark = os.path.join(self.root, "ran.txt")
        os.makedirs(os.path.join(self.store, "snap"))
        with open(os.path.join(self.store, "snap", "manifest.json"), "w") as f:
            f.write("{}\n")
        # What the snapshot's Editor DAG compiles: the proof compares Game
        # and Assembly-CSharp, not the third-party assembly.
        write_rsps(os.path.join(self.store, "snap"), {
            "Game": '-define:UNITY_EDITOR\n-r:"/snap/files/UnityEngine.dll"\n"Assets/Scripts/A.cs"\n',
            "Assembly-CSharp": '-define:UNITY_EDITOR\n"Assets/Scripts/B.cs"\n',
            "RiseAndSwine.ThirdParty.E2d": '-define:UNITY_EDITOR\n"Assets/Scripts/Assembly-CSharp/e2dConstants.cs"\n'})
        os.makedirs(self.project)
        self.git("init", "-q")
        self.write("tools/format/snapshot_inputs.py", FAKE_SNAPSHOT_INPUTS)
        self.write("tools/format/compare_il.py", FAKE_COMPARE_IL)
        self.write("Assets/Scripts/A.cs", "class A {}\n")
        self.write("Assets/Scripts/Assembly-CSharp/e2dConstants.cs", "class E { const float Depth = 1f; }\n")
        self.write("Assets/Scripts/Loose.cs", "class Loose {}\n")
        self.base = self.commit()
        patcher = mock.patch.dict(os.environ, {"FAKE_STORE": self.store, "FAKE_MARK": self.mark})
        patcher.start()
        self.addCleanup(patcher.stop)

    def git(self, *args):
        return subprocess.run(["git", *args], cwd=self.project, capture_output=True, text=True,
                              check=True).stdout.strip()

    def write(self, path, text):
        full = os.path.join(self.project, path)
        os.makedirs(os.path.dirname(full), exist_ok=True)
        with open(full, "w", encoding="utf-8") as f:
            f.write(text)

    def commit(self):
        self.git("add", "-A")
        self.git("-c", "user.name=t", "-c", "user.email=t@example.com", "commit", "-q", "-m", "x", "--allow-empty")
        return self.git("rev-parse", "HEAD")

    def check(self, proof="identical", seconds=60):
        with mock.patch.dict(os.environ, {"FAKE_PROOF": proof}):
            return runtime_tests(self.project, self.base, self.git("rev-parse", "HEAD"), self.work,
                                 log=os.path.join(self.root, "proof.log"), seconds=seconds)

    def ran(self):
        return os.path.exists(self.mark)

    def test_an_identical_proof_leaves_the_runtime_tests_out(self):
        self.write("Assets/Scripts/A.cs", "class A { } // reformatted\n")
        self.commit()
        needed, reason = self.check()
        self.assertFalse(needed, reason)
        self.assertIn("2 assemblies", reason)
        # The proof was given the snapshot of the base's own trees.
        with open(self.mark) as f:
            self.assertIn(f"--inputs {os.path.join(self.store, 'snap')} --base {self.base}", f.read())
        self.assertFalse(os.path.exists(self.work))
        with open(os.path.join(self.root, "proof.log")) as f:
            self.assertIn("0 different", f.read())

    def test_a_difference_a_failure_or_an_unsaid_assembly_runs_them(self):
        self.write("Assets/Scripts/A.cs", "class A { int x; }\n")
        self.commit()
        for proof, words in (("different", "Game.dll: first difference"), ("crash", "Traceback"),
                             ("unsaid", "2 assemblies, 1 identical")):
            needed, reason = self.check(proof)
            self.assertTrue(needed, proof)
            self.assertIn(words, reason)
            self.assertFalse(os.path.exists(self.work))

    def test_a_proof_that_runs_too_long_is_ended(self):
        self.write("Assets/Scripts/A.cs", "class A { }\n")
        self.commit()
        started = time.monotonic()
        needed, reason = self.check("slow", seconds=2)
        self.assertTrue(needed)
        self.assertIn("within 2 s", reason)
        self.assertLess(time.monotonic() - started, 30)
        self.assertFalse(os.path.exists(self.work))

    def test_no_snapshot_of_the_base_runs_them(self):
        os.remove(os.path.join(self.store, "snap", "manifest.json"))
        self.write("Assets/Scripts/A.cs", "class A { }\n")
        self.commit()
        needed, reason = self.check()
        self.assertTrue(needed)
        self.assertIn("no compile-input snapshot", reason)
        self.assertFalse(self.ran())

    def test_what_the_proof_cannot_cover_runs_them_without_a_proof(self):
        self.write("Assets/Scripts/B.cs", "class B {}\n")
        self.commit()
        needed, reason = self.check()
        self.assertTrue(needed)
        self.assertIn("Assets/Scripts/B.cs is added", reason)
        self.assertFalse(self.ran())

    def test_a_change_to_the_proof_itself_runs_them(self):
        self.write("tools/format/compare_il.py", FAKE_COMPARE_IL + "# changed\n")
        self.write("Assets/Scripts/A.cs", "class A { }\n")
        self.commit()
        needed, reason = self.check()
        self.assertTrue(needed)
        self.assertIn("part of the IL proof", reason)
        self.assertFalse(self.ran())

    def test_an_edit_in_an_assembly_the_proof_does_not_compare_runs_them(self):
        # GPT-6.2-Astra's review of #502: compare_il.py leaves out the
        # third-party assemblies, so a changed constant there (the e2d
        # collision depth LevelLoader reads) came back "identical".
        self.write("Assets/Scripts/Assembly-CSharp/e2dConstants.cs", "class E { const float Depth = 2f; }\n")
        self.commit()
        needed, reason = self.check()
        self.assertTrue(needed)
        self.assertIn("compiles into RiseAndSwine.ThirdParty.E2d, which the IL proof does not compare", reason)

    def test_an_edit_no_assembly_compiles_runs_them(self):
        self.write("Assets/Scripts/Loose.cs", "class Loose { int x; }\n")
        self.commit()
        needed, reason = self.check()
        self.assertTrue(needed)
        self.assertIn("Assets/Scripts/Loose.cs compiles into no assembly", reason)

    def test_a_signal_ends_the_proof_with_the_command(self):
        # GPT-6.2-Astra's review of #502: the proof has its own process group,
        # so the check's TERM did not reach it.
        self.write("Assets/Scripts/A.cs", "class A { }\n")
        self.commit()
        script = os.path.join(os.path.dirname(os.path.abspath(__file__)), "affected.py")
        command = subprocess.Popen([sys.executable, "-I", script, "runtime-tests", self.project, self.base,
                                    self.git("rev-parse", "HEAD"), self.work],
                                   env=dict(os.environ, FAKE_PROOF="slow"), stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        self.addCleanup(command.kill)
        pid_file = self.mark + ".pid"
        deadline = time.monotonic() + 30
        while not (os.path.exists(pid_file) and open(pid_file).read()):
            self.assertLess(time.monotonic(), deadline, "the proof never started")
            time.sleep(0.05)
        proof = int(open(pid_file).read())
        command.send_signal(signal.SIGTERM)
        command.communicate(timeout=30)
        self.assertEqual(command.returncode, 128 + signal.SIGTERM)
        deadline = time.monotonic() + 10
        while True:
            try:
                os.kill(proof, 0)
            except ProcessLookupError:
                break
            self.assertLess(time.monotonic(), deadline, "the proof outlived the command")
            time.sleep(0.05)
        self.assertFalse(os.path.exists(self.work))

    def test_a_signal_while_the_proof_starts_still_ends_it(self):
        # GPT-6.2-Astra's re-check of #502: a TERM between starting the proof
        # and knowing its process left the process group running. Here the
        # signal comes inside Popen, once the child exists.
        real = subprocess.Popen
        started = []

        def popen(*args, **kwargs):
            child = real(*args, **kwargs)
            started.append(child)
            os.kill(os.getpid(), signal.SIGTERM)
            return child

        with mock.patch.object(subprocess, "Popen", popen):
            with self.assertRaises(SystemExit) as stopped:
                run_proof([sys.executable, "-c", "import time; time.sleep(60)"], self.root, None, 60)
        self.assertEqual(stopped.exception.code, 128 + signal.SIGTERM)
        started[0].wait(timeout=10)
        self.assertIsNotNone(started[0].returncode)
        # The test's own handler is back.
        self.assertIs(signal.getsignal(signal.SIGTERM), signal.SIG_DFL)

    def test_an_unknown_revision_runs_them(self):
        needed, reason = runtime_tests(self.project, self.base, "0" * 40, self.work)
        self.assertTrue(needed)
        self.assertIn("cannot list what changed", reason)



def write_rsps(project, files):
    folder = os.path.join(project, "Library", "Bee", "artifacts", "200b0aE.dag")
    os.makedirs(folder, exist_ok=True)
    for name, text in files.items():
        with open(os.path.join(folder, name + ".rsp"), "w", encoding="utf-8") as f:
            f.write(text)


def write_dag(project, files, snapshot=False, action=None, env=None):
    """A Bee Editor DAG: one Csc node per assembly whose action passes its
    .rsp and .rsp2; files maps an assembly to the text of both. A snapshot's
    .rsp names its copies of absolute paths under files/abs."""
    nodes = []
    for name, (rsp, rsp2) in files.items():
        if snapshot:
            rsp = rsp.replace('"/', f'"{project}/files/abs/')
        write_rsps(project, {name: rsp})
        with open(os.path.join(project, "Library", "Bee", "artifacts", "200b0aE.dag", name + ".rsp2"), "w") as f:
            f.write(rsp2)
        folder = "Library/Bee/artifacts/200b0aE.dag/"
        nodes.append({"Annotation": f"Csc {folder}{name}.dll (+2 others)",
                      "Action": (action or '"/Unity/dotnet" exec "/Unity/csc.dll" /nostdlib /noconfig /shared')
                      + f' "@{folder}{name}.rsp" "@{folder}{name}.rsp2"',
                      "Env": env or [{"Key": "DOTNET_ROOT", "Value": "/Unity"}]})
    with open(os.path.join(project, "Library", "Bee", "200b0aE.dag.json"), "w") as f:
        json.dump({"Nodes": nodes}, f)


GAME = ('-define:UNITY_EDITOR\n-define:UNITY_STANDALONE_OSX\n-r:"/Unity/UnityEngine.dll"\n'
        '/additionalfile:"Library/Bee/artifacts/200b0aE.dag/Game.UnityAdditionalFile.txt"\n"Assets/A.cs"\n', "")


class CompileConfigTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root)
        self.snapshot = os.path.join(self.root, "snap")
        self.project = os.path.join(self.root, "int")
        write_dag(self.snapshot, {"Game": GAME}, snapshot=True)

    def check(self, files=None, **extra):
        write_dag(self.project, files or {"Game": GAME}, **extra)
        return same_compile_config(self.snapshot, self.project)

    def test_the_same_action_and_arguments_are_the_same(self):
        same, reason = self.check()
        self.assertTrue(same, reason)
        self.assertEqual(compile_config_key(self.project), compile_config_key(self.project))

    def test_another_target_or_define_is_not(self):
        # GPT-6.2-Astra's review of #502: a snapshot of a macOS Editor proves
        # nothing about an Editor on iOS, whose #if branches differ.
        same, reason = self.check({"Game": (GAME[0].replace("UNITY_STANDALONE_OSX", "UNITY_IOS"), "")})
        self.assertFalse(same)
        self.assertIn("-define:UNITY_IOS", reason)

    def test_a_define_only_in_the_second_response_file_is_not(self):
        # GPT-6.2-Astra's re-check of #502: the action passes .rsp2 too, which
        # the first version did not read; a define there changed what Mono ran.
        same, reason = self.check({"Game": (GAME[0], "-define:EXTRA\n")})
        self.assertFalse(same)
        self.assertIn("-define:EXTRA", reason)

    def test_the_same_arguments_in_another_order_or_directory_are_not(self):
        lines = GAME[0].splitlines()
        swapped = "\n".join([lines[1], lines[0]] + lines[2:]) + "\n"
        self.assertFalse(self.check({"Game": (swapped, "")})[0])
        moved = GAME[0].replace('"/Unity/UnityEngine.dll"', '"/Other/UnityEngine.dll"')
        self.assertFalse(self.check({"Game": (moved, "")})[0])

    def test_another_compiler_or_environment_is_not(self):
        self.assertFalse(self.check(action='"/Other/dotnet" exec "/Unity/csc.dll" /nostdlib /noconfig /shared')[0])
        self.assertFalse(self.check(env=[{"Key": "DOTNET_ROOT", "Value": "/Other"}])[0])

    def test_an_assembly_the_editor_does_not_compile_is_not(self):
        self.assertFalse(self.check({"Other": GAME})[0])
        self.assertFalse(same_compile_config(self.snapshot, os.path.join(self.root, "none"))[0])

    def test_the_key_follows_the_options_and_not_the_sources(self):
        write_dag(self.project, {"Game": GAME})
        key = compile_config_key(self.project)
        write_dag(self.project, {"Game": (GAME[0] + '"Assets/B.cs"\n', "")})
        self.assertEqual(compile_config_key(self.project), key)
        write_dag(self.project, {"Game": (GAME[0], "-define:EXTRA\n")})
        self.assertNotEqual(compile_config_key(self.project), key)
        self.assertIsNone(compile_config_key(os.path.join(self.root, "none")))


if __name__ == "__main__":
    unittest.main()
