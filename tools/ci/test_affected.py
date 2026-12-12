import os
import shutil
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from affected import affected, unity_inputs_key  # noqa: E402
import subprocess  # noqa: E402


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
        # The member-moves proof and its cases run in the SourceProof self-test.
        self.assertTrue(needed("format-selftests", "tools/format/SourceProof/IlMoves.cs"))
        self.assertTrue(needed("format-selftests", "tools/format/SourceProof/MoveSelfTest.cs"))
        self.assertTrue(needed("format-selftests", "tools/format/compare_il.py"))
        self.assertTrue(needed("format-selftests", "tools/analysis/FindClassifier/Classifier.cs"))
        self.assertTrue(needed("format-selftests", "tools/analysis/GameApi/Inventory.cs"))
        self.assertFalse(needed("format-selftests", "docs/reports/find-inventory.md"))
        self.assertFalse(needed("format-selftests", "docs/reports/game-api-inventory.md"))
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

    def test_a_part_of_a_listed_script_runs(self):
        # A partial type's part file holds code of the component the baker lists by its main file.
        self.assertTrue(self.bake("Assets/Scripts/Game/Parts/Fan.Blades.cs"))
        self.assertTrue(self.bake("Assets/Scripts/Game/Parts/Fan.Blades.cs.meta"))
        self.assertTrue(self.bake("Assets/Scripts/Game/Levels/LevelLoader.Terrain.cs"))
        self.assertFalse(self.bake("Assets/Scripts/Game/Parts/FanBlades.cs"))
        self.assertFalse(self.bake("Assets/Scripts/Game/Menus/Fan.Blades.cs"))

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
                     "tools/ci/local-unity-check.sh", "tools/ci/unity-test-run.sh", "tools/ci/reload_flake.py",
                     "tools/ci/unity_test_plan.py",
                     "tools/ci/explicit-tests.eval"):
            self.assertTrue(self.parity(path), path)
        self.assertTrue(self.parity("Assets/Scripts/Game/Core/PhysicsReplay.Batches.cs"))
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

    def test_only_the_committed_tree_counts(self):
        before = unity_inputs_key(self.root)[0]
        self.write("Assets/Prefab/Bird.prefab", "not committed\n")
        self.assertEqual(unity_inputs_key(self.root)[0], before)


if __name__ == "__main__":
    unittest.main()
