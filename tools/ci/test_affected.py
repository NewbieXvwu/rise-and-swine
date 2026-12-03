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
        self.assertTrue(needed("unity", ".gitattributes"))

    def test_unknown_and_nested_markdown_run(self):
        self.assertTrue(needed("unity", "something-new/file.txt"))
        self.assertTrue(needed("unity", "Assets/README.md"))


class ToolTests(unittest.TestCase):
    def test_namecheck_selftest(self):
        self.assertFalse(needed("namecheck-selftest", "Assets/Scripts/A.cs", "docs/x.md"))
        self.assertTrue(needed("namecheck-selftest", "tools/namecheck/YamlChecks.cs"))

    def test_format_selftests_follow_namecheck(self):
        self.assertTrue(needed("format-selftests", "tools/namecheck/YamlChecks.cs"))
        self.assertTrue(needed("format-selftests", "tools/format/SourceProof/Program.cs"))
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


if __name__ == "__main__":
    unittest.main()
