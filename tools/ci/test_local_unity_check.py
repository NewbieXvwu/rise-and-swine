"""Tests for the worktree reset, merges and audio setting of local-unity-check.sh.

They run the shell functions in local-unity-check-worktree.sh, and
unity_audio.py, against a temporary git repository; no Unity, GitHub or
network.
"""

import os
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import unittest

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "format"))

import snapshot_inputs  # noqa: E402

# ProjectSettings/AudioManager.asset, cut down.
AUDIO = (
    "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!11 &1\nAudioManager:\n"
    "  m_ObjectHideFlags: 0\n  m_Volume: {volume}\n  Doppler Factor: 1\n  m_EnableOutputSuspension: 1\n"
    "  m_SpatializerPlugin: \n  m_DisableAudio: {disable}\n  m_VirtualizeEffects: 1\n"
)
SETTINGS = "ProjectSettings/AudioManager.asset"

DIRECTORY = os.path.dirname(os.path.abspath(__file__))
HELPER = os.path.join(DIRECTORY, "local-unity-check-worktree.sh")
RESULT_HELPER = os.path.join(DIRECTORY, "local-unity-check-result.sh")
AUDIO_TOOL = os.path.join(DIRECTORY, "unity_audio.py")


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
        self.write(SETTINGS, AUDIO.format(volume=1, disable=0))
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
        """Runs script after sourcing the helpers, as the check script does."""
        result = subprocess.run(
            ["bash", "-c", f'set -euo pipefail; project="$1"; source "$2"; source "$3"; {script}',
             "bash", self.root, RESULT_HELPER, HELPER],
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
        # What must survive: ignored and untracked Editor folders.
        self.write("Library/cache", "keep\n")
        self.write("Logs/local-unity-check/compile.txt", "keep\n")
        self.write("Temp/UnityLockfile", "keep\n")
        self.write("UserSettings/Layouts.dwlt", "keep\n")
        self.write("AgentScripts/Eval.cs", "keep\n")

        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)

        self.assertEqual(self.rev("HEAD"), self.base)
        self.assertEqual(self.read("Assets/A.cs.meta"), "guid: a\n")
        for gone in ("Assets/New", "Assets/Stray.meta", "tools/generated.txt", "Assets/Empty"):
            self.assertFalse(os.path.exists(self.path(gone)), gone)
        for kept in ("Library/cache", "Logs/local-unity-check/compile.txt", "Temp/UnityLockfile",
                     "UserSettings/Layouts.dwlt", "AgentScripts/Eval.cs"):
            self.assertTrue(os.path.exists(self.path(kept)), kept)

    # Disable Unity Audio. The reset leaves the file exactly as git has it,
    # the run turns the setting on after its merges, and the EXIT trap
    # (worktree_reset, then worktree_silence) leaves it on between runs.

    def assert_silenced(self, volume=1):
        self.assertEqual(self.read(SETTINGS), AUDIO.format(volume=volume, disable=1))
        self.assertEqual(self.git("ls-files", "-v", SETTINGS), f"H {SETTINGS}")

    def assert_as_git_has_it(self, sha):
        self.assert_clean_at(sha)
        self.assertEqual(self.git("ls-files", "-v", SETTINGS), f"H {SETTINGS}")

    def hide_silenced(self):
        """The old local setup: the edit, hidden with skip-worktree."""
        self.git("update-index", "--skip-worktree", SETTINGS)
        self.write(SETTINGS, self.read(SETTINGS).replace("m_DisableAudio: 0", "m_DisableAudio: 1"))

    def run_check(self, *heads):
        """What a run does to the worktree: reset, merge each head, silence."""
        merges = " ".join(f"merge_head {sha};" for sha in heads)
        code, _, err = self.bash(f"worktree_reset; {merges} worktree_silence")
        self.assertEqual(code, 0, err)

    def exit_trap(self):
        code, _, err = self.bash("worktree_reset || true; worktree_silence")
        self.assertEqual(code, 0, err)

    def test_reset_drops_the_old_hidden_setting(self):
        self.hide_silenced()
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assert_as_git_has_it(self.base)
        self.exit_trap()
        self.assert_silenced()

    def test_a_main_change_elsewhere_in_the_settings_survives(self):
        # Like a798b5ecf, which resaved the project settings: main changes
        # other lines of the file the worktree has silenced.
        self.exit_trap()
        changed = AUDIO.format(volume=0.5, disable=0).replace("m_EnableOutputSuspension: 1", "m_EnableOutputSuspension: 0")
        main = self.branch("main2", {SETTINGS: changed})
        self.git("update-ref", "refs/remotes/origin/main", main)
        self.run_check()
        self.assertEqual(self.rev("HEAD"), main)
        self.assertEqual(self.read(SETTINGS), changed.replace("m_DisableAudio: 0", "m_DisableAudio: 1"))

    def test_the_old_hidden_setting_does_not_block_a_main_change(self):
        main = self.branch("main2", {SETTINGS: AUDIO.format(volume=0.5, disable=0)})
        self.git("update-ref", "refs/remotes/origin/main", main)
        self.hide_silenced()
        self.run_check()
        self.assertEqual(self.rev("HEAD"), main)
        self.assert_silenced(volume=0.5)

    def test_a_pr_that_changes_the_settings_merges(self):
        self.exit_trap()
        head = self.branch("pr", {SETTINGS: AUDIO.format(volume=0.25, disable=0)})
        self.run_check(head)
        self.assertEqual(self.git("rev-list", "--parents", "-n", "1", "HEAD").split()[1:], [self.base, head])
        self.assert_silenced(volume=0.25)

    def test_a_kill_at_any_point_is_repaired_by_the_next_run(self):
        head = self.branch("pr", {SETTINGS: AUDIO.format(volume=0.25, disable=0), "Assets/A.cs": "pr\n"})
        main = self.branch("main2", {"Assets/A.cs": "main\n"})
        self.git("update-ref", "refs/remotes/origin/main", main)
        states = {
            # Killed after clearing the old flag, before the checkout.
            "flag cleared": lambda: (self.hide_silenced(), self.git("update-index", "--no-skip-worktree", SETTINGS)),
            # Killed after the checkout, before the silencing.
            "checked out": lambda: self.git("checkout", "-q", "--force", "--detach", main),
            # Killed in a merge, silenced by the previous run.
            "mid-merge": lambda: (
                self.git("checkout", "-q", "--force", "--detach", main),
                self.exit_trap(),
                subprocess.run(["git", "-C", self.root, "merge", "--no-edit", head], env=self.env, capture_output=True),
            ),
        }
        for name, leave in states.items():
            with self.subTest(name):
                self.git("checkout", "-q", "--force", "--detach", self.base)
                leave()
                self.exit_trap()
                self.assert_silenced()
                self.assertEqual(self.rev("HEAD"), main)
                self.assertFalse(os.path.exists(os.path.join(self.root, ".git", "MERGE_HEAD")))

    def test_audio_is_off_after_every_path(self):
        clean = self.branch("clean", {"Assets/B.cs": "b\n"})
        main = self.branch("main2", {"Assets/A.cs": "main\n"})
        conflicting = self.branch("conflicting", {"Assets/A.cs": "pr\n"})
        self.git("update-ref", "refs/remotes/origin/main", main)
        # A merged run.
        self.run_check(clean)
        self.assert_silenced()
        # A run whose merge fails exits through the trap.
        for sha in (conflicting, "0" * 40):
            with self.subTest(sha):
                code, _, err = self.bash(f"worktree_reset; merge_head {sha} || true")
                self.assertEqual(code, 0, err)
                self.exit_trap()
                self.assert_silenced()
                self.assertEqual(self.rev("HEAD"), main)
        # The trap after a passing run.
        self.run_check(clean)
        self.exit_trap()
        self.assert_silenced()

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
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assert_clean_at(self.base)

    def test_reset_survives_origin_main_moving_under_it(self):
        # #412's review: a fetch without the Editor's lock can move origin/main
        # between the reset's checkout and its check that HEAD is origin/main,
        # which failed the holder's check. The reset keeps to the commit it
        # resolved first; the next reset takes the new main.
        later = self.branch("later", {"Assets/B.cs": "b\n"})
        self.git("checkout", "-q", "main")
        code, _, err = self.bash(
            'git() { command git "$@"; local rc=$?; '
            f'if [[ " $* " == *" checkout "* ]]; then command git -C "$project" update-ref refs/remotes/origin/main {later}; fi; '
            'return $rc; }; worktree_reset')
        self.assertEqual(code, 0, err)
        self.assert_clean_at(self.base)
        self.assertEqual(self.rev("origin/main"), later)
        code, _, err = self.bash("worktree_reset")
        self.assertEqual(code, 0, err)
        self.assert_clean_at(later)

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

    def test_merge_that_cannot_be_undone_is_its_own_failure(self):
        # A git that refuses both ways back, as when the Editor holds the
        # index: the worktree keeps the half-done merge, and the caller must
        # not treat it like a merge that was skipped.
        shims = tempfile.mkdtemp(prefix="rs-local-check-shim-")
        self.addCleanup(shutil.rmtree, shims)
        with open(os.path.join(shims, "git"), "w", encoding="utf-8") as f:
            f.write(
                "#!/bin/sh\n"
                'case " $* " in *" merge --abort "*|*" reset "*) exit 1 ;; esac\n'
                f'exec "{shutil.which("git")}" "$@"\n'
            )
        os.chmod(os.path.join(shims, "git"), 0o755)
        main = self.branch("main2", {"Assets/A.cs": "main\n"})
        self.git("update-ref", "refs/remotes/origin/main", main)
        head = self.branch("pr", {"Assets/A.cs": "pr\n"})
        self.git("checkout", "-q", "--detach", main)
        # merge_conflicts_with would report the conflict before merging; a
        # batch member conflicting only with an earlier member is the case
        # that reaches the real merge, so skip the in-memory check here.
        self.env["PATH"] = shims + os.pathsep + self.env.get("PATH", "")
        code, out, err = self.bash(
            f'merge_conflicts_with() {{ return 0; }}; rc=0; merge_head {head} || rc=$?; printf "%s|%s" "$rc" "$merge_error"'
        )
        self.assertEqual(code, 0, err)
        rc, error = out.split("|", 1)
        self.assertEqual(rc, "3")
        self.assertIn("could not undo", error)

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

    def passed_trees(self, script):
        ledger = os.path.join(self.root, "Logs", "passed-trees.txt")
        os.makedirs(os.path.dirname(ledger), exist_ok=True)
        return self.bash(f'passed_trees="{ledger}"; {script}')

    def test_the_tree_a_check_tests_is_found_again_from_the_merged_branch(self):
        # A PR passes on its merge with main; its branch then merges the same
        # main (catch-up.sh): the new head has exactly the files tested.
        head = self.branch("pr", {"Assets/B.cs": "b\n"})
        self.assertEqual(self.merge(head)[0], 0)
        tested = self.rev("HEAD^{tree}")
        code, out, _ = self.bash(f"clean_merge_tree origin/main {head}")
        self.assertEqual((code, out), (0, tested))
        self.passed_trees(f'record_passed_tree {tested} key1 "$FULL_PHASES" "#1 alone on 12-07 00:00"')
        self.git("checkout", "-q", "--detach", head)
        self.git("merge", "-q", "--no-ff", "--no-edit", self.base)
        caught_up = self.rev("HEAD")
        self.git("checkout", "-q", "--detach", self.base)
        self.assertEqual(self.passed_trees(f'head_passed {caught_up} key1 "$FULL_PHASES"')[:2], (0, "#1 alone on 12-07 00:00"))
        # The old head as well: its merge with main is the tree tested.
        self.assertEqual(self.passed_trees(f'head_passed {head} key1 "$FULL_PHASES"')[:2], (0, "#1 alone on 12-07 00:00"))

    def test_other_check_scripts_or_another_main_need_a_new_check(self):
        head = self.branch("pr", {"Assets/B.cs": "b\n"})
        tree = self.bash(f"clean_merge_tree origin/main {head}")[1]
        self.passed_trees(f'record_passed_tree {tree} key1 "$FULL_PHASES" "#1 alone"')
        # Other check scripts.
        self.assertEqual(self.passed_trees(f'head_passed {head} key2 "$FULL_PHASES"')[0], 1)
        # Main has moved: the head would now be tested on another tree, even
        # though its own tree is still the one that passed, and so would a
        # head that merges the new main.
        main = self.branch("main2", {"Assets/A.cs": "main\n"})
        self.git("update-ref", "refs/remotes/origin/main", main)
        self.assertEqual(self.passed_trees(f'head_passed {head} key1 "$FULL_PHASES"')[0], 1)
        self.git("checkout", "-q", "--detach", head)
        self.git("merge", "-q", "--no-ff", "--no-edit", main)
        caught_up = self.rev("HEAD")
        self.git("checkout", "-q", "--detach", self.base)
        self.assertEqual(self.passed_trees(f'head_passed {caught_up} key1 "$FULL_PHASES"')[0], 1)
        # A head that conflicts with main has no merged tree.
        conflicting = self.branch("pr2", {"Assets/A.cs": "pr\n"})
        self.assertEqual(self.bash(f"clean_merge_tree origin/main {conflicting}")[0], 1)
        self.assertEqual(self.passed_trees(f'head_passed {conflicting} key1 "$FULL_PHASES"')[0], 1)
        # A commit that is not there.
        self.assertEqual(self.passed_trees(f'head_passed {"0" * 40} key1 "$FULL_PHASES"')[0], 1)

    def fake_editor(self, version, binary="/bin/bash"):
        """An Editor with the test's worktree open: a copy of a shell in an app
        whose Info.plist says version, waiting in `-c`."""
        app = os.path.join(tempfile.mkdtemp(prefix="rs-local-check-editor-"), "Unity.app")
        self.addCleanup(shutil.rmtree, os.path.dirname(app))
        os.makedirs(os.path.join(app, "Contents", "MacOS"))
        executable = os.path.join(app, "Contents", "MacOS", "Unity")
        shutil.copyfile(binary, executable)
        os.chmod(executable, 0o755)
        with open(os.path.join(app, "Contents", "Info.plist"), "w", encoding="utf-8") as f:
            f.write('<?xml version="1.0" encoding="UTF-8"?>\n<plist version="1.0"><dict>'
                    f'<key>CFBundleVersion</key><string>{version}</string>'
                    '<key>UnityBuildNumber</key><string>abc</string></dict></plist>\n')
        editor = subprocess.Popen([executable, "-c", "sleep 300; :", "-projectPath", self.root, "-logFile", "/dev/null"], start_new_session=True)
        def stop():
            try:
                os.killpg(editor.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
            editor.wait()
        self.addCleanup(stop)
        deadline = time.monotonic() + 10
        while self.bash("editor_identity")[0] != 0:
            self.assertLess(time.monotonic(), deadline, "the fake Editor never showed up")
            time.sleep(0.05)
        return stop

    def checks_key(self, scripts):
        code, out, err = self.bash(f'checks_key "{scripts}"')
        self.assertEqual(code, 0, err)
        return out

    def test_the_checks_key_names_the_editor_by_its_version_and_executable(self):
        # GPT's review of #442: the key took the version from a Hub folder
        # name, so two custom installs of different versions shared it.
        scripts = tempfile.mkdtemp(prefix="rs-local-check-scripts-")
        self.addCleanup(shutil.rmtree, scripts)
        for name in ("local-unity-check.sh", "local-unity-check-worktree.sh", "local-unity-check-result.sh",
                     "unity-test-run.sh", "reload_flake.py",
                     "unity_test_plan.py", "explicit-tests.eval", "compiled-scripts.eval", "staged_bundles.py", "affected.py",
                     "editor_reset.py",
                     "unity_audio.py"):
            with open(os.path.join(scripts, name), "w", encoding="utf-8") as f:
                f.write(name)
        # No Editor: a key that matches no other, so nothing is reused.
        self.assertNotEqual(self.checks_key(scripts), self.checks_key(scripts))
        stop = self.fake_editor("6000.7.0b11")
        first = self.checks_key(scripts)
        self.assertEqual(self.checks_key(scripts), first)
        stop()
        stop = self.fake_editor("6000.7.0b12")
        self.assertNotEqual(self.checks_key(scripts), first, "another version at another path")
        stop()
        self.fake_editor("6000.7.0b11", "/bin/sh")
        self.assertNotEqual(self.checks_key(scripts), first, "the same version, another executable")

    def test_the_checks_key_follows_the_scripts_and_the_save_baseline(self):
        self.fake_editor("6000.7.0b11")
        scripts = tempfile.mkdtemp(prefix="rs-local-check-scripts-")
        self.addCleanup(shutil.rmtree, scripts)
        for name in ("local-unity-check.sh", "local-unity-check-worktree.sh", "local-unity-check-result.sh",
                     "unity-test-run.sh", "reload_flake.py",
                     "unity_test_plan.py", "explicit-tests.eval", "compiled-scripts.eval", "staged_bundles.py", "affected.py",
                     "editor_reset.py",
                     "unity_audio.py"):
            with open(os.path.join(scripts, name), "w", encoding="utf-8") as f:
                f.write(name)
        save = os.path.join(scripts, "save-baseline")

        def key():
            code, out, err = self.bash(f'RS_SAVE_BASELINE="{save}" checks_key "{scripts}"')
            self.assertEqual(code, 0, err)
            self.assertRegex(out, "^[0-9a-f]{16}$")
            return out

        absent = key()
        self.assertEqual(key(), absent)
        os.makedirs(os.path.join(save, "save"))
        with open(os.path.join(save, "expected.txt"), "w", encoding="utf-8") as f:
            f.write("a\n")
        present = key()
        self.assertNotEqual(present, absent)
        with open(os.path.join(save, "save", "Progress.dat"), "w", encoding="utf-8") as f:
            f.write("x")
        saved = key()
        self.assertNotEqual(saved, present)
        with open(os.path.join(save, "expected.txt"), "w", encoding="utf-8") as f:
            f.write("b\n")
        self.assertNotEqual(key(), saved)
        with open(os.path.join(scripts, "affected.py"), "a", encoding="utf-8") as f:
            f.write("changed")
        changed = key()
        self.assertNotEqual(changed, saved)
        with open(os.path.join(scripts, "reload_flake.py"), "a", encoding="utf-8") as f:
            f.write("changed")
        self.assertNotEqual(key(), changed)
        # The Editor's build target, as the run read it from the live Editor
        # (build_target_answer): another target compiles other code.
        code, mac, err = self.bash(f'build_target_answer=StandaloneOSX; RS_SAVE_BASELINE="{save}" checks_key "{scripts}"')
        self.assertEqual(code, 0, err)
        code, ios, err = self.bash(f'build_target_answer=iOS; RS_SAVE_BASELINE="{save}" checks_key "{scripts}"')
        self.assertEqual(code, 0, err)
        self.assertNotEqual(mac, ios)
        self.assertNotEqual(mac, changed)

    def test_no_record_means_no_pass(self):
        head = self.branch("pr", {"Assets/B.cs": "b\n"})
        self.assertEqual(self.passed_trees(f'head_passed {head} key1 "$FULL_PHASES"')[0], 1)

    def test_the_record_keeps_the_newest_entries(self):
        code, _, err = self.passed_trees(
            'PASSED_TREES_KEEP=3; for i in 1 2 3 4 5; do record_passed_tree tree$i key "$FULL_PHASES" "run $i"; done; '
            'passed_tree tree5 key "$FULL_PHASES"; passed_tree tree1 key "$FULL_PHASES" || echo gone')
        self.assertEqual(code, 0, err)
        self.assertEqual(self.passed_trees("wc -l <\"$passed_trees\" | tr -d ' '")[1], "3")
        self.assertEqual(self.passed_trees('passed_tree tree5 key "$FULL_PHASES"; passed_tree tree1 key "$FULL_PHASES" || echo gone')[1], "run 5\ngone")

    def test_needed_phases_are_chosen_from_the_changed_files_before_the_shortcut(self):
        code, out, err = self.bash('needed_phases <<<"docs/a.md"')
        self.assertEqual((code, out), (0, "none"), err)
        code, out, err = self.bash('needed_phases <<<"Assets/B.cs"')
        self.assertEqual((code, out), (0, "editmode,playmode,strict-replay,smoke"), err)
        # What cannot be read means "run everything", as in affected.py.
        code, out, err = self.bash("needed_phases </dev/null")
        self.assertEqual((code, out), (0, "editmode,playmode,strict-replay,smoke"), err)
        # LOCAL_UNITY_CHECK_FORCE runs the check whatever the files say.
        code, out, err = self.bash('LOCAL_UNITY_CHECK_FORCE=1 needed_phases <<<"docs/a.md"')
        self.assertEqual((code, out), (0, "editmode,playmode,strict-replay,smoke"), err)

    def test_a_pass_writes_one_tested_line_only_when_the_result_file_is_named(self):
        tree, base = "a" * 40, "b" * 40
        result = os.path.join(self.root, "result.txt")
        code, out, err = self.bash(
            f'unset LOCAL_UNITY_CHECK_RESULT; write_tested "none" {tree} {base} key1 7:head7; echo done')
        self.assertEqual((code, out), (0, "done"), err)
        self.assertFalse(os.path.exists(result))
        code, out, err = self.bash(
            f'LOCAL_UNITY_CHECK_RESULT="{result}"; '
            f'write_tested "editmode,playmode" {tree} {base} key1 7:head7 8:head8; '
            f'write_tested "none" {tree} {base} key1 9:head9; cat "$LOCAL_UNITY_CHECK_RESULT"')
        self.assertEqual(code, 0, err)
        self.assertEqual(out.splitlines(), [
            f"TESTED result=pass tree={tree} base={base} key=key1 phases=editmode,playmode members=7:head7,8:head8",
            f"TESTED result=pass tree={tree} base={base} key=key1 phases=none members=9:head9",
        ])

    def test_a_record_without_a_phase_does_not_cover_a_check_that_needs_it(self):
        tree = "1" * 40
        self.passed_trees(f'record_passed_tree {tree} key1 "editmode,playmode" "the quick phases"')
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key1 "editmode,playmode"')[1], "the quick phases")
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key1 "editmode,playmode,level-parity"')[0], 1)
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key1 "level-parity"')[0], 1)
        self.assertEqual(self.passed_trees(f'passed_tree_phases {tree} key1 "editmode"')[1], "editmode,playmode")
        self.passed_trees(f'record_passed_tree {tree} key2 "editmode,playmode,strict-replay,smoke,level-parity" "every phase"')
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key2 "$FULL_PHASES"')[1], "every phase")
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key2 "editmode,level-parity"')[1], "every phase")
        self.assertEqual(self.passed_trees(f'passed_tree_phases {tree} key2 "level-parity"')[1],
                         "editmode,playmode,strict-replay,smoke,level-parity")
        # A pass that covered no phase covers no check that needs one.
        self.passed_trees(f'record_passed_tree {tree} key3 none "no phase at all"')
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key3 editmode')[0], 1)
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key3 none')[1], "no phase at all")

    def test_an_old_record_without_phases_covers_only_the_full_check(self):
        # What a check wrote before the phases field: its description is the
        # fourth field. It says nothing about an optional phase (the level
        # parity and rebake of the old checks), so it cannot stand in for one.
        tree = "2" * 40
        self.passed_trees(f'printf \'%s\\n\' "{tree} key1 1 #1 alone on 12-07 00:00" >> "$passed_trees"')
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key1 "$FULL_PHASES"')[1], "#1 alone on 12-07 00:00")
        self.assertEqual(self.passed_trees(f'passed_tree_phases {tree} key1 "$FULL_PHASES"')[1],
                         "editmode,playmode,strict-replay,smoke")
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key1 "editmode,level-parity"')[0], 1)
        self.assertEqual(self.passed_trees(f'passed_tree {tree} key1 level-parity')[0], 1)

    def test_a_recorded_tree_without_the_parity_phase_does_not_shortcut_a_run_that_needs_parity(self):
        head = self.branch("pr", {"Assets/B.cs": "b\n"})
        tree = self.bash(f"clean_merge_tree origin/main {head}")[1]
        self.passed_trees(f'record_passed_tree {tree} key1 "editmode,playmode" "quick phases only"')
        self.assertEqual(self.passed_trees(f'head_passed {head} key1 "editmode,playmode"')[0], 0)
        self.assertEqual(self.passed_trees(f'head_passed {head} key1 "editmode,playmode,level-parity"')[0], 1)
        self.passed_trees(f'record_passed_tree {tree} key2 "editmode,playmode,strict-replay,smoke,level-parity" "all phases"')
        self.assertEqual(self.passed_trees(f'head_passed {head} key2 "editmode,playmode,level-parity"')[0], 0)
        self.assertEqual(self.passed_trees(f'head_passed {head} key2 "editmode,level-parity"')[1], "all phases")

    def test_a_batch_tree_is_found_again_and_needs_every_recorded_phase(self):
        first = self.branch("first", {"Assets/B.cs": "b\n"})
        second = self.branch("second", {"Assets/C.cs": "c\n"})
        code, tree, err = self.bash(f"batch_merge_tree {self.base} {first} {second}")
        self.assertEqual(code, 0, err)
        # The same tree the worktree's merge of both, in that order, makes.
        self.git("checkout", "-q", "--detach", self.base)
        self.git("merge", "-q", "--no-ff", "--no-edit", first)
        self.git("merge", "-q", "--no-ff", "--no-edit", second)
        self.assertEqual(tree, self.rev("HEAD^{tree}"))
        self.git("checkout", "-q", "--detach", self.base)
        self.passed_trees(f'record_passed_tree {tree} key1 "editmode,playmode" "a batch without parity"')
        self.assertEqual(
            self.passed_trees(f'batch_passed_entry {self.base} key1 "editmode,playmode" {first} {second}; '
                              'printf "%s|%s|%s" "$batch_tree" "$passed_phases" "$passed_text"')[1],
            f"{tree}|editmode,playmode|a batch without parity")
        # A check that needs parity is not answered by that record.
        self.assertEqual(
            self.passed_trees(f'batch_passed_entry {self.base} key1 "editmode,level-parity" {first} {second}')[0], 1)
        self.passed_trees(f'record_passed_tree {tree} key2 "editmode,playmode,strict-replay,smoke,level-parity" "a batch with parity"')
        self.assertEqual(
            self.passed_trees(f'batch_passed_entry {self.base} key2 "editmode,level-parity" {first} {second}; '
                              'printf "%s|%s" "$batch_tree" "$passed_text"')[1],
            f"{tree}|a batch with parity")
        # A member that does not merge cleanly has no batch tree to look up.
        conflicting = self.branch("conflicting", {"Assets/B.cs": "other\n"})
        self.assertEqual(self.passed_trees(f"batch_merge_tree {self.base} {first} {conflicting}")[0], 1)

    def test_a_batch_status_keeps_the_retry_note_within_140_characters(self):
        note = "1 request(s) retried once after Unity's pipeline reload error"
        short = f"{note}; compiled, retried: X"
        long = f"{note}; compiled, 430 editor tests passed, 92 playmode tests passed, every level rebaked to the same bytes"

        def description(others, summary, retry_note):
            code, out, err = self.bash(f'batch_description "{others}" "{summary}" "{retry_note}"')
            self.assertEqual(code, 0, err)
            self.assertLessEqual(len(out), 140)
            return out

        self.assertEqual(description(" #2", short, note), f"passed in batch with #2: {short}")
        self.assertEqual(description(" #2 #3", long, note), f"{note}; passed in batch with #2 #3")
        self.assertEqual(description(" #2", "compiled" + "x" * 140, ""), "passed in batch with #2")
        self.assertEqual(description("", "compiled", ""), "passed in batch: compiled")
        self.assertTrue(description(" #1" * 40, long, note).startswith(note))

    def test_a_snapshot_lets_the_audio_setting_through_and_nothing_else(self):
        # snapshot_inputs.py create reads the worktree this script leaves
        # with audio disabled.
        subprocess.run([sys.executable, "-I", AUDIO_TOOL, "disable", self.root], check=True)
        self.assertEqual(snapshot_inputs.local_changes(self.root), "")
        self.write("Assets/A.cs", "changed\n")
        self.assertEqual(snapshot_inputs.local_changes(self.root), "M Assets/A.cs")
        self.git("checkout", "-q", "--", "Assets/A.cs")
        self.write(SETTINGS, AUDIO.format(volume=0, disable=1))
        self.assertEqual(snapshot_inputs.local_changes(self.root), f"M {SETTINGS}")


class AudioToolTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="rs-local-check-test-")
        self.addCleanup(shutil.rmtree, self.root)
        os.mkdir(os.path.join(self.root, "ProjectSettings"))
        self.path = os.path.join(self.root, SETTINGS)

    def write(self, data):
        with open(self.path, "wb") as f:
            f.write(data)

    def read(self):
        with open(self.path, "rb") as f:
            return f.read()

    def disable(self):
        return subprocess.run(
            [sys.executable, "-I", AUDIO_TOOL, "disable", self.root], capture_output=True, text=True
        )

    def test_only_the_key_changes(self):
        # Windows line endings and a byte order mark, which Unity does not
        # write, would still come back unchanged.
        original = ("\ufeff" + AUDIO.format(volume=1, disable=0)).replace("\n", "\r\n").encode("utf-8")
        self.write(original)
        result = self.disable()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(self.read(), original.replace(b"m_DisableAudio: 0", b"m_DisableAudio: 1"))

    def test_an_already_silenced_file_is_not_rewritten(self):
        self.write(AUDIO.format(volume=1, disable=1).encode("utf-8"))
        os.utime(self.path, (1, 1))
        result = self.disable()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(os.stat(self.path).st_mtime, 1)

    def test_a_missing_key_fails_loudly(self):
        original = AUDIO.format(volume=1, disable=0).replace("  m_DisableAudio: 0\n", "").encode("utf-8")
        self.write(original)
        result = self.disable()
        self.assertEqual(result.returncode, 1)
        self.assertIn("m_DisableAudio", result.stderr)
        self.assertEqual(self.read(), original)

    def test_a_key_in_a_nested_mapping_does_not_count(self):
        original = AUDIO.format(volume=1, disable=0).replace(
            "  m_DisableAudio: 0\n", "  m_Nested:\n    m_DisableAudio: 0\n"
        ).encode("utf-8")
        self.write(original)
        self.assertEqual(self.disable().returncode, 1)
        self.assertEqual(self.read(), original)


if __name__ == "__main__":
    unittest.main()
