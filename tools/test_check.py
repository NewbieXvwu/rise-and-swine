"""Tests for check.py's file list and untracked whitespace check.

`tools/check.py` runs them with the other tool tests. The name checker's
untracked-style case lives in `tools/namecheck/SelfTest.cs`, where it can run
the real style pass.
"""
import importlib.util
import os
import shutil
import subprocess
import tempfile
import unittest
from unittest import mock

CHECK = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "tools", "check.py")


def load_check():
    spec = importlib.util.spec_from_file_location("rs_check", CHECK)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class CheckTest(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.mkdtemp(prefix="rs-check-test-")
        self.addCleanup(shutil.rmtree, scratch)
        self.root = os.path.join(scratch, "repo")
        os.mkdir(self.root)
        # The maintainer's global config signs commits; keep it out.
        config = os.path.join(scratch, "gitconfig")
        with open(config, "w", encoding="utf-8") as handle:
            handle.write("[user]\n\tname = test\n\temail = test@localhost\n[commit]\n\tgpgsign = false\n")
        env = dict(os.environ, GIT_CONFIG_GLOBAL=config, GIT_CONFIG_NOSYSTEM="1")
        for name in ("GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY",
                     "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_AUTHOR_NAME", "GIT_AUTHOR_EMAIL",
                     "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL"):
            env.pop(name, None)
        patcher = mock.patch.dict(os.environ, env, clear=True)
        patcher.start()
        self.addCleanup(patcher.stop)
        self.git("init", "-q", "-b", "main")
        self.check = load_check()
        self.check.ROOT = self.root
        self.write(".gitignore", "ignored.cs\n")
        self.write("tracked.cs", "// tracked\n")
        self.write("deleted.cs", "// deleted\n")
        self.git("add", ".gitignore", "tracked.cs", "deleted.cs")
        self.git("commit", "-q", "-m", "initial")
        os.remove(os.path.join(self.root, "deleted.cs"))
        self.write("untracked.cs", "// untracked\n")
        self.write("ignored.cs", "// ignored\n")

    def git(self, *args, stdin=None):
        return subprocess.run(
            ["git", "-C", self.root, *args], check=True, capture_output=True, text=True, input=stdin,
        ).stdout.strip()

    def write(self, name, text):
        with open(os.path.join(self.root, name), "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)

    def test_project_files_are_tracked_plus_untracked_not_ignored(self):
        self.assertEqual(self.check.project_files(), {".gitignore", "tracked.cs", "untracked.cs"})

    def test_project_files_match_git_on_a_clean_tree(self):
        self.write("deleted.cs", "// deleted\n")
        os.remove(os.path.join(self.root, "untracked.cs"))
        os.remove(os.path.join(self.root, "ignored.cs"))
        self.assertEqual(self.check.project_files(), set(self.git("ls-files").splitlines()))

    def test_clean_untracked_file_has_no_whitespace_problem(self):
        self.assertEqual(self.check.check_whitespace("HEAD"), [])

    def test_untracked_file_with_trailing_whitespace_is_reported(self):
        self.write("untracked.cs", "// untracked \n")
        problems = self.check.check_whitespace("HEAD")
        self.assertTrue(
            any(problem.startswith("untracked.cs:1:") and "trailing whitespace" in problem for problem in problems),
            problems,
        )


if __name__ == "__main__":
    unittest.main()
