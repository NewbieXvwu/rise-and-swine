"""Tests for the worktree reset and merges of local-unity-check.sh.

They run the shell functions in local-unity-check-worktree.sh against a
temporary git repository; no Unity, GitHub or network.
"""

import os
import shutil
import subprocess
import tempfile
import unittest

# The shape of ProjectSettings/AudioManager.asset, cut down.
AUDIO = "AudioManager:\n  m_Volume: {volume}\n  Doppler Factor: 1\n  m_DisableAudio: {disable}\n  m_VirtualizeEffects: 1\n"

HELPER = os.path.join(os.path.dirname(os.path.abspath(__file__)), "local-unity-check-worktree.sh")


class WorktreeTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.mkdtemp(prefix="rs-local-check-test-")
        self.addCleanup(shutil.rmtree, scratch)
        self.root = os.path.join(scratch, "worktree")
        os.mkdir(self.root)
        # The maintainer's global config signs commits; keep it out. The
        # identity goes in a config file: GIT_AUTHOR_NAME would override the
        # throwaway identity the merges set with -c.
        config = os.path.join(scratch, "gitconfig")
        with open(config, "w", encoding="utf-8") as f:
            f.write("[user]\n\tname = test\n\temail = test@localhost\n[commit]\n\tgpgsign = false\n")
        self.env = dict(os.environ, GIT_CONFIG_GLOBAL=config, GIT_CONFIG_NOSYSTEM="1")
        for name in ("GIT_AUTHOR_NAME", "GIT_AUTHOR_EMAIL", "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL", "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE"):
            self.env.pop(name, None)
        self.git("init", "-q", "-b", "main")
        self.write(".gitignore", "/Library/\n/Logs/\n")
        self.write("Assets/A.cs", "a\n")
        self.write("Assets/A.cs.meta", "guid: a\n")
        self.write("ProjectSettings/AudioManager.asset", AUDIO.format(volume=1, disable=0))
        self.commit("base")
        self.base = self.rev("HEAD")
        self.git("update-ref", "refs/remotes/origin/main", self.base)

    def git(self, *args):
        return subprocess.run(
            ["git", "-C", self.root, *args], env=self.env, check=True, capture_output=True, text=True
        ).stdout.strip()

    def rev(self, ref):
        return self.git("rev-parse", ref)

    def path(self, name):
        return os.path.join(self.root, name)

    def write(self, name, text):
        os.makedirs(os.path.dirname(self.path(name)) or self.root, exist_ok=True)
        with open(self.path(name), "w", encoding="utf-8") as f:
            f.write(text)

    def read(self, name):
        with open(self.path(name), encoding="utf-8") as f:
            return f.read()

    def commit(self, message):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)

    def branch(self, name, files, start=None):
        """A commit on a new branch from start (origin/main) writing files."""
        self.git("checkout", "-q", "-b", name, start or self.base)
        for file, text in files.items():
            self.write(file, text)
        self.commit(name)
        sha = self.rev("HEAD")
        self.git("checkout", "-q", "--detach", self.base)
        return sha

    def bash(self, script):
        """Runs script after sourcing the helper, as the check script does."""
        result = subprocess.run(
            ["bash", "-c", f'set -euo pipefail; project="$1"; source "$2"; {script}', "bash", self.root, HELPER],
            env=self.env, capture_output=True, text=True,
        )
        return result.returncode, result.stdout.strip(), result.stderr

    def merge(self, sha):
        code, out, _ = self.bash(
            f'rc=0; merge_head {sha} || rc=$?; printf "%s|%s|%s" "$rc" "$merge_conflicts" "$merge_error"'
        )
        self.assertEqual(code, 0)
        rc, conflicts, error = out.split("|", 2)
        return int(rc), conflicts, error

    def assert_clean_at(self, sha):
        self.assertEqual(self.rev("HEAD"), sha)
        self.assertEqual(self.git("status", "--porcelain"), "")
        self.assertFalse(os.path.exists(os.path.join(self.root, ".git", "MERGE_HEAD")))

    def test_reset_removes_leftovers_and_keeps_editor_state(self):
        head = self.branch("pr", {"Assets/New/B.cs": "b\n"})
        self.git("checkout", "-q", "--detach", head)
        # What a run and the Editor leave behind: a rewritten tracked file,
        # a folder .meta and a file in a folder git no longer tracks, and an
        # empty folder.
        self.write("Assets/A.cs.meta", "guid: rewritten\n")
        self.write("Assets/Stray.meta", "guid: stray\n")
        self.write("tools/generated.txt", "x\n")
        os.makedirs(self.path("Assets/Empty"))
        # What must survive: ignored and untracked Editor folders, and the
        # local skip-worktree setting.
        self.write("Library/cache", "keep\n")
        self.write("Logs/local-unity-check/compile.txt", "keep\n")
        self.write("Temp/UnityLockfile", "keep\n")
        self.write("UserSettings/Layouts.dwlt", "keep\n")
        self.write("AgentScripts/Eval.cs", "keep\n")
        self.silence()

        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)

        self.assertEqual(self.rev("HEAD"), self.base)
        self.assertEqual(self.read("Assets/A.cs.meta"), "guid: a\n")
        for gone in ("Assets/New", "Assets/Stray.meta", "tools/generated.txt", "Assets/Empty"):
            self.assertFalse(os.path.exists(self.path(gone)), gone)
        for kept in ("Library/cache", "Logs/local-unity-check/compile.txt", "Temp/UnityLockfile",
                     "UserSettings/Layouts.dwlt", "AgentScripts/Eval.cs"):
            self.assertTrue(os.path.exists(self.path(kept)), kept)
        self.assertEqual(self.read("ProjectSettings/AudioManager.asset"), AUDIO.format(volume=1, disable=1))
        self.assert_hidden("ProjectSettings/AudioManager.asset")

    def silence(self):
        """The integration worktree's local Disable Unity Audio edit."""
        self.git("update-index", "--skip-worktree", "ProjectSettings/AudioManager.asset")
        text = self.read("ProjectSettings/AudioManager.asset").replace("m_DisableAudio: 0", "m_DisableAudio: 1")
        self.write("ProjectSettings/AudioManager.asset", text)

    def assert_hidden(self, name):
        self.assertEqual(self.git("ls-files", "-v", name), f"S {name}")
        self.assertEqual(self.git("status", "--porcelain", "--", name), "")

    def test_reset_carries_the_audio_setting_onto_a_new_version(self):
        main = self.branch("main2", {"ProjectSettings/AudioManager.asset": AUDIO.format(volume=0.5, disable=0)})
        self.git("update-ref", "refs/remotes/origin/main", main)
        self.silence()
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assertEqual(self.rev("HEAD"), main)
        self.assertEqual(self.read("ProjectSettings/AudioManager.asset"), AUDIO.format(volume=0.5, disable=1))
        self.assert_hidden("ProjectSettings/AudioManager.asset")

    def test_reset_keeps_the_audio_setting_when_main_changes_that_line(self):
        changed = AUDIO.format(volume=1, disable=0).replace("m_DisableAudio: 0", "m_DisableAudio: 2")
        main = self.branch("main2", {"ProjectSettings/AudioManager.asset": changed})
        self.git("update-ref", "refs/remotes/origin/main", main)
        self.silence()
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assertEqual(self.rev("HEAD"), main)
        self.assertEqual(self.read("ProjectSettings/AudioManager.asset"), AUDIO.format(volume=1, disable=1))
        self.assert_hidden("ProjectSettings/AudioManager.asset")

    def test_reset_survives_an_abort_the_editor_blocked(self):
        # A conflicting merge in progress, and a second file the merge had
        # already merged cleanly, rewritten by the Editor: `git merge
        # --abort` refuses ("not uptodate").
        ours = self.branch("ours", {"Assets/A.cs": "ours\n"})
        theirs = self.branch("theirs", {"Assets/A.cs": "theirs\n", "Assets/editor.asset": "merged\n"})
        self.git("checkout", "-q", "--detach", ours)
        subprocess.run(["git", "-C", self.root, "merge", "--no-edit", theirs], env=self.env, capture_output=True)
        self.write("Assets/editor.asset", "rewritten by the Editor\n")
        aborted = subprocess.run(["git", "-C", self.root, "merge", "--abort"], env=self.env, capture_output=True)
        self.assertNotEqual(aborted.returncode, 0, "the fixture no longer blocks the abort")
        self.silence()
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assert_clean_at(self.base)
        self.assertEqual(self.read("ProjectSettings/AudioManager.asset"), AUDIO.format(volume=1, disable=1))

    def test_reset_is_detached(self):
        self.git("checkout", "-q", "main")
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        result = subprocess.run(["git", "-C", self.root, "symbolic-ref", "-q", "HEAD"], env=self.env)
        self.assertNotEqual(result.returncode, 0)

    def test_reset_aborts_a_merge_in_progress(self):
        ours = self.branch("ours", {"Assets/A.cs": "ours\n"})
        theirs = self.branch("theirs", {"Assets/A.cs": "theirs\n"})
        self.git("checkout", "-q", "--detach", ours)
        subprocess.run(["git", "-C", self.root, "merge", "--no-edit", theirs], env=self.env, capture_output=True)
        self.assertTrue(os.path.exists(os.path.join(self.root, ".git", "MERGE_HEAD")))
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assert_clean_at(self.base)

    def test_clean_merge(self):
        head = self.branch("pr", {"Assets/B.cs": "b\n"})
        self.assertEqual(self.merge(head), (0, "", ""))
        self.assertEqual(self.git("rev-list", "--parents", "-n", "1", "HEAD").split()[1:], [self.base, head])
        self.assertEqual(self.git("log", "-1", "--format=%an"), "local-unity-check")

    def test_conflict_lists_the_files_and_restores_the_worktree(self):
        main = self.branch("main2", {"Assets/A.cs": "main\n", "tools/check.py": "main\n"})
        self.git("update-ref", "refs/remotes/origin/main", main)
        head = self.branch("pr", {"Assets/A.cs": "pr\n", "tools/check.py": "pr\n", "Assets/C.cs": "c\n"})
        self.git("checkout", "-q", "--detach", main)
        rc, conflicts, _ = self.merge(head)
        self.assertEqual(rc, 1)
        self.assertEqual(conflicts, "Assets/A.cs, tools/check.py")
        self.assert_clean_at(main)

    def test_untracked_file_in_the_way_is_not_a_conflict(self):
        head = self.branch("pr", {"Assets/New.meta": "guid: new\n"})
        self.write("Assets/New.meta", "guid: written by the Editor\n")
        rc, conflicts, error = self.merge(head)
        self.assertEqual(rc, 2)
        self.assertEqual(conflicts, "")
        self.assertIn("untracked working tree files would be overwritten", error)
        self.assertEqual(self.rev("HEAD"), self.base)
        # The reset clears it, and the same merge then succeeds.
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assertEqual(self.merge(head)[0], 0)

    def test_missing_commit_is_an_error_with_gits_message(self):
        rc, conflicts, error = self.merge("0" * 40)
        self.assertEqual(rc, 2)
        self.assertEqual(conflicts, "")
        self.assertNotEqual(error, "")
        self.assert_clean_at(self.base)

    def test_conflict_with_main_versus_with_the_batch(self):
        first = self.branch("first", {"Assets/A.cs": "first\n"})
        second = self.branch("second", {"Assets/A.cs": "second\n"})
        self.assertEqual(self.merge(first)[0], 0)
        rc, conflicts, _ = self.merge(second)
        self.assertEqual((rc, conflicts), (1, "Assets/A.cs"))
        # Against main alone the second PR merges cleanly.
        code, out, _ = self.bash(f'rc=0; merge_conflicts_with origin/main {second} || rc=$?; echo "$rc"')
        self.assertEqual((code, out), (0, "0"))


if __name__ == "__main__":
    unittest.main()
