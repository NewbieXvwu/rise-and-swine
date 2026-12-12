import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from affected import affected  # noqa: E402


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
        # The TESTED line and phase selection the check itself uses.
        self.assertTrue(needed("unity", "tools/ci/local-unity-check-result.sh"))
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

    def test_namecheck_selftest_follows_the_game_files_it_edits(self):
        # The self-test edits these real game files by exact text. #579 (a
        # named constant in Button.cs) and #583 (GameManager.LoadLevel moved
        # to GameManager.LevelFlow.cs) broke it although no tools/namecheck
        # file changed, so both must select it now.
        self.assertTrue(needed("namecheck-selftest", "Assets/Scripts/Game/Ui/Button.cs"))
        self.assertTrue(needed("namecheck-selftest", "Assets/Scripts/Game/Core/GameManager.LevelFlow.cs"))
        self.assertTrue(needed("namecheck-selftest", "Assets/Scripts/Game/Ui/Button.cs.meta"))
        self.assertTrue(needed("namecheck-selftest", "Assets/Prefab/PartButton.prefab"))
        # A rename shows its old path as a deletion, which no longer
        # resolves; the basename still has to match.
        self.assertTrue(needed("namecheck-selftest", "Assets/Scripts/Game/OldButton/Button.cs"))
        # A docs-only change and a game script the self-test does not name
        # stay out.
        self.assertFalse(needed("namecheck-selftest", "docs/plans/phase-h.md"))
        self.assertFalse(needed("namecheck-selftest", "Assets/Scripts/Game/Ui/ButtonAnimation.cs"))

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


class AnyTests(unittest.TestCase):
    def test_docs_only_needs_nothing(self):
        self.assertFalse(needed("any", "AGENTS.md", "docs/plans/phase-h.md", ".agents/notes/x.md"))

    def test_any_relevant_file_needs_something(self):
        self.assertTrue(needed("any", "AGENTS.md", "Assets/Scripts/A.cs"))
        self.assertTrue(needed("any", "tools/namecheck/Program.cs"))
        self.assertTrue(needed("any"))


class SafetyTests(unittest.TestCase):
    def test_empty_list_runs_everything(self):
        for check in ("unity", "namecheck-selftest", "format-selftests", "actionlint"):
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


    def test_the_removed_level_checks_are_unknown(self):
        # An older local-unity-check.sh asks the tree under test for them and
        # treats the error as "not needed": the level rebake and the parity
        # check went with the binary level data (I3 step (d)).
        for check in ("level-bake", "level-parity"):
            with self.assertRaises(ValueError):
                affected(check, ["Assets/LevelBaked/episode_1/level_05.prefab"])


if __name__ == "__main__":
    unittest.main()
