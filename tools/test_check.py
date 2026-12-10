"""Tests for check.py's file list, untracked whitespace check and tool test runs.

`tools/check.py` runs them with the other tool tests. The name checker's
untracked-style case lives in `tools/namecheck/SelfTest.cs`, where it can run
the real style pass.
"""
import importlib.util
import os
import shutil
import subprocess
import sys
import tempfile
import threading
import time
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


class ToolTestsTest(unittest.TestCase):
    """check_tool_tests runs one process per test file and reports as one per folder did."""

    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="rs-check-tools-")
        self.addCleanup(shutil.rmtree, self.root)
        self.check = load_check()
        self.check.ROOT = self.root
        self.check.TOOL_TEST_DIRS = ["a", "b", "missing"]

    def write(self, name, text):
        path = os.path.join(self.root, name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)

    def write_case(self, name, body):
        self.write(name, f"import unittest\n\nclass T(unittest.TestCase):\n    def test_it(self):\n        {body}\n")

    def test_one_run_per_test_file_and_folder_runs_where_there_is_none(self):
        self.write_case("a/test_two.py", "pass")
        self.write_case("a/test_one.py", "pass")
        self.write("a/helper.py", "")
        self.write("a/test_not-a-module.py", "")
        os.mkdir(os.path.join(self.root, "a", "test_folder.py"))
        os.mkdir(os.path.join(self.root, "b"))
        self.assertEqual(self.check.tool_test_runs(), [
            ("a", "test_one.py"), ("a", "test_two.py"), ("b", "test_*.py"), ("missing", "test_*.py"),
        ])

    def test_failures_are_reported_in_file_order_with_their_folder(self):
        self.check.TOOL_TEST_DIRS = ["a", "b"]
        self.write_case("a/test_one.py", "self.fail('one')")
        self.write_case("a/test_two.py", "pass")
        self.write_case("b/test_three.py", "raise RuntimeError('three')")
        problems = self.check.check_tool_tests(set())
        self.assertEqual([p.split(" ")[:3] for p in problems],
                         [["a:", "FAIL:", "test_it"], ["a:", "test_one.py:", "FAILED"],
                          ["b:", "ERROR:", "test_it"], ["b:", "test_three.py:", "FAILED"]], problems)
        self.assertIn("test_one.T", problems[0])
        self.assertIn("test_three.T", problems[2])

    def test_passing_files_report_nothing(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        self.write_case("a/test_one.py", "pass")
        self.write_case("a/test_two.py", "pass")
        self.assertEqual(self.check.check_tool_tests(set()), [])

    def test_a_folder_with_a_package_runs_as_one_discovery(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        self.write_case("a/test_one.py", "pass")
        self.write("a/pkg/__init__.py", "")
        self.write_case("a/pkg/test_nested.py", "self.fail('nested')")
        self.assertEqual(self.check.tool_test_runs(), [("a", "test_*.py")])
        problems = self.check.check_tool_tests(set())
        self.assertTrue(any("test_nested" in p for p in problems), problems)

    def test_a_folder_that_is_a_package_runs_as_one_discovery(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        self.write("a/__init__.py", "")
        self.write_case("a/test_one.py", "pass")
        self.assertEqual(self.check.tool_test_runs(), [("a", "test_*.py")])

    def test_a_file_without_tests_passes_beside_one_with_tests(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        self.write_case("a/test_one.py", "pass")
        self.write("a/test_empty.py", "x = 1\n")
        self.assertEqual(self.check.check_tool_tests(set()), [])

    def test_a_folder_where_no_file_has_tests_fails(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        self.write("a/test_empty.py", "x = 1\n")
        self.write("a/test_other.py", "y = 2\n")
        self.assertEqual(self.check.check_tool_tests(set()), ["a: NO TESTS RAN"])

    def test_a_killed_test_process_is_reported_with_its_file(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        self.write_case("a/test_killed.py", "import os, signal; os.kill(os.getpid(), signal.SIGKILL)")
        self.assertEqual(self.check.check_tool_tests(set()),
                         ["a: test_killed.py: exited with -9 without unittest's summary of a passing run"])

    def test_an_exit_before_the_summary_fails_naming_the_file(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        self.write_case("a/test_one.py", "pass")
        self.write("a/test_quits.py", "import sys, unittest\n\ndef setUpModule():\n    sys.exit(0)\n\n"
                   "class T(unittest.TestCase):\n    def test_it(self):\n        self.fail('never runs')\n")
        self.write("a/test_exits.py", "import os, unittest\n\nclass T(unittest.TestCase):\n"
                   "    def test_it(self):\n        os._exit(0)\n")
        problems = self.check.check_tool_tests(set())
        self.assertTrue(any("test_quits.py" in p for p in problems), problems)
        self.assertTrue(any("test_exits.py" in p for p in problems), problems)
        self.assertFalse(any("test_one.py" in p for p in problems), problems)

    def test_stopping_kills_the_running_tests_and_what_they_started(self):
        self.check.TOOL_TEST_DIRS = ["a"]
        # The grandchild keeps the test process's output pipes open.
        self.write_case("a/test_slow.py", "import subprocess, sys, time; "
                        "subprocess.Popen([sys.executable, '-c', 'import time; time.sleep(60)']); time.sleep(60)")
        result = {}
        worker = threading.Thread(target=lambda: result.update(problems=self.check.check_tool_tests(set())))
        started = time.monotonic()
        worker.start()
        while not self.check._children and time.monotonic() - started < 30:
            time.sleep(0.05)
        self.check.stop_children()
        worker.join(30)
        self.assertFalse(worker.is_alive())
        self.assertLess(time.monotonic() - started, 30)
        self.assertTrue(result["problems"], result)
        with self.assertRaises(KeyboardInterrupt):
            self.check.run_child([sys.executable, "-c", "pass"])

    def test_a_missing_folder_still_fails(self):
        self.check.TOOL_TEST_DIRS = ["missing"]
        problems = self.check.check_tool_tests(set())
        self.assertTrue(problems and all(p.startswith("missing: ") for p in problems), problems)


if __name__ == "__main__":
    unittest.main()
