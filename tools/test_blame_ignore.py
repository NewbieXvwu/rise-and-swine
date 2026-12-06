"""Tests for blame_ignore.py; tools/check.py runs them."""
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import blame_ignore  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))


class BlameIgnoreTest(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.mkdtemp(prefix="rs-blame-ignore-test-")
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
        self.write("file.txt", "text\n")
        self.git("add", "file.txt")
        self.git("commit", "-q", "-m", "initial")
        self.commit = self.git("rev-parse", "HEAD")
        self.blob = self.git("hash-object", "-w", "--stdin", stdin="blob\n")

    def git(self, *args, stdin=None):
        return subprocess.run(
            ["git", "-C", self.root, *args], check=True, capture_output=True, text=True, input=stdin,
        ).stdout.strip()

    def write(self, name, text):
        with open(os.path.join(self.root, name), "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)

    def check(self, text):
        self.write(blame_ignore.PATH, text)
        return blame_ignore.check(self.root)

    def test_comments_blank_lines_and_full_hashes_pass(self):
        self.assertEqual(self.check(
            "# Mechanical commits that git blame should skip.\n"
            "\n"
            f"{self.commit}\n"
            "# A second entry.\n"
            f"{self.commit}\n"
        ), [])

    def test_abbreviated_hash_reports_the_line_and_value(self):
        problems = self.check(
            "# header\n"
            "\n"
            f"{self.commit}\n"
            f"{self.commit[:8]}\n"
        )
        self.assertEqual(len(problems), 1)
        self.assertIn(f"{blame_ignore.PATH}:4:", problems[0])
        self.assertIn(self.commit[:8], problems[0])
        self.assertIn("40-character", problems[0])

    def test_non_hash_entries_fail(self):
        for entry in (self.commit.upper(), self.commit[:39], self.commit + "0", "g" + self.commit[1:]):
            with self.subTest(entry=entry):
                problems = self.check(entry + "\n")
                self.assertEqual(len(problems), 1)
                self.assertIn(f"{blame_ignore.PATH}:1:", problems[0])
                self.assertIn(entry, problems[0])

    def test_object_that_is_not_a_commit_fails(self):
        problems = self.check(self.blob + "\n")
        self.assertEqual(len(problems), 1)
        self.assertIn("blob", problems[0])
        self.assertIn("not a commit", problems[0])

    def test_missing_object_is_accepted(self):
        self.assertEqual(self.check("0" * 40 + "\n"), [])


class CheckedInFileTest(unittest.TestCase):
    def test_checked_in_file_is_valid(self):
        self.assertEqual(blame_ignore.check(ROOT), [])
