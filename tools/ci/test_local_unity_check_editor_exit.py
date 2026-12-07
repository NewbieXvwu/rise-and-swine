"""Tests of tools/ci/local-unity-check.sh, end to end, when the Editor exits
under the check.

The check runs on one pull request against a temporary integration
worktree (a clone of a bare origin that has the PR's head), with stand-ins
for `gh` (statuses are journalled in statuses.txt) and `unity`, and a
stand-in Editor: a process with the worktree open, started apart from the
test so that the system reaps it when it is killed. The stand-in `unity`
answers every request while that process lives and refuses with exit code
12 (EDITOR_UNREACHABLE) once it is gone; FAKE_CRASH_AT names the request
that kills it, and FAKE_READY_LIES makes `status --until-ready` succeed
regardless. No Unity, GitHub or network.
"""

import os
import shutil
import signal
import subprocess
import sys
import tempfile
import unittest

DIRECTORY = os.path.dirname(os.path.abspath(__file__))
CHECK = os.path.join(DIRECTORY, "local-unity-check.sh")

AUDIO = (
    "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!11 &1\nAudioManager:\n"
    "  m_ObjectHideFlags: 0\n  m_Volume: 1\n  m_DisableAudio: 0\n  m_VirtualizeEffects: 1\n"
)

FAKE_GH = r"""#!/usr/bin/env bash
case "$1 $2" in
    "repo view") echo owner/repo ;;
    "pr view") echo "$FAKE_HEAD" ;;
    "api -X")
        sha="${4##*/}" state="" description=""
        shift 4
        while [[ $# -gt 0 ]]; do
            case "$2" in
                state=*) state="${2#state=}" ;;
                description=*) description="${2#description=}" ;;
            esac
            shift 2
        done
        printf '%s %s %s\n' "$sha" "$state" "$description" >>"$FAKE_DIR/statuses.txt" ;;
    *) echo "gh stand-in: $*" >&2; exit 2 ;;
esac
"""

FAKE_UNITY = r"""#!/usr/bin/env bash
printf '%s\n' "$*" >>"$FAKE_DIR/requests.txt"
alive() { ps -p "$(cat "$FAKE_DIR/editor.pid")" -o command= 2>/dev/null | grep -q -- -projectPath; }
crash() { kill -9 "$(cat "$FAKE_DIR/editor.pid")"; while alive; do sleep 0.05; done; }
if [[ "$1" == recompile && "$FAKE_CRASH_AT" == recompile ]]; then crash; fi
if [[ "$1 $2" == "status --until-ready" && -n "$FAKE_READY_LIES" ]]; then exit 0; fi
alive || { echo '{"success":false,"errors":[{"code":"EDITOR_NOT_RUNNING"}]}'; exit 12; }
case "$1 $2 $3" in
    "status --until-ready "*) exit 0 ;;
    "recompile "*) exit 0 ;;
    "command script recompile_status")
        if [[ -n "$FAKE_COMPILE_ERROR" ]]; then
            echo '{"failed":true,"errors":[{"message":"Assets/B.cs(1,1): error CS1002"}]}'
        else
            echo '{"failed":false,"errors":[]}'
        fi ;;
    "command test status") echo '{"status":"completed"}' ;;
    "command editor status") echo '{"status":"ready","playMode":"stopped"}' ;;
    "command script eval") echo ok ;;
    *) exit 0 ;;
esac
"""


class EditorExitTests(unittest.TestCase):
    def setUp(self):
        self.root = os.path.realpath(tempfile.mkdtemp(prefix="rs-editor-exit-test-"))
        self.addCleanup(shutil.rmtree, self.root, True)
        config = os.path.join(self.root, "gitconfig")
        with open(config, "w", encoding="utf-8") as f:
            f.write("[user]\n\tname = test\n\temail = test@localhost\n[commit]\n\tgpgsign = false\n")
        bin_dir = os.path.join(self.root, "bin")
        os.makedirs(bin_dir)
        for name, text in (("gh", FAKE_GH), ("unity", FAKE_UNITY)):
            path = os.path.join(bin_dir, name)
            with open(path, "w", encoding="utf-8") as f:
                f.write(text)
            os.chmod(path, 0o755)
        self.env = dict(os.environ, GIT_CONFIG_GLOBAL=config, GIT_CONFIG_NOSYSTEM="1",
                        PATH=bin_dir + os.pathsep + os.environ.get("PATH", ""), FAKE_DIR=self.root,
                        RS_EDITOR_LOCK_FILE=os.path.join(self.root, "rs-local-check.flock"),
                        RS_EDITOR_LEGACY_LOCK=os.path.join(self.root, "rs-local-check.lock"),
                        RS_EDITOR_LOG=os.path.join(self.root, "int-editor.log"),
                        RS_EDITOR_RESTART_LOG=os.path.join(self.root, "editor-restarts.log"),
                        RS_SAVE_BASELINE=os.path.join(self.root, "no-save-baseline"),
                        HOME=self.root)
        for name in ("GIT_AUTHOR_NAME", "GIT_AUTHOR_EMAIL", "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL",
                     "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "RS_EDITOR_LOCK_HELD", "LOCAL_UNITY_CHECK_FORCE"):
            self.env.pop(name, None)

        # origin: main, and pull request 7 changing a file Unity reads.
        source = os.path.join(self.root, "source")
        self.git(None, "init", "-q", "-b", "main", source)
        self.write(source, ".gitignore", "/Library/\n/Logs/\n/Temp/\n")
        self.write(source, "Assets/A.cs", "a\n")
        self.write(source, "ProjectSettings/AudioManager.asset", AUDIO)
        self.git(source, "add", "-A")
        self.git(source, "commit", "-q", "-m", "base")
        self.base = self.git(source, "rev-parse", "HEAD")
        self.git(source, "checkout", "-q", "-b", "pr")
        self.write(source, "Assets/B.cs", "b\n")
        self.git(source, "add", "-A")
        self.git(source, "commit", "-q", "-m", "pr")
        self.env["FAKE_HEAD"] = self.git(source, "rev-parse", "HEAD")
        origin = os.path.join(self.root, "origin.git")
        self.git(None, "clone", "-q", "--bare", source, origin)
        self.git(origin, "update-ref", "refs/pull/7/head", self.env["FAKE_HEAD"])

        # The integration worktree, and its Editor.
        self.project = os.path.join(self.root, "int")
        self.git(None, "clone", "-q", origin, self.project)
        self.git(self.project, "checkout", "-q", "--detach", "origin/main")
        subprocess.run(["bash", "-c", '"$1" -c "import time; time.sleep(300)" -batchmode -projectPath "$2" '
                        '>/dev/null 2>&1 & echo $! >"$3"',
                        "bash", sys.executable, self.project, os.path.join(self.root, "editor.pid")], check=True)
        self.addCleanup(self.stop_editor)

    def stop_editor(self):
        with open(os.path.join(self.root, "editor.pid"), encoding="utf-8") as f:
            try:
                os.kill(int(f.read()), signal.SIGKILL)
            except ProcessLookupError:
                pass

    def git(self, directory, *args):
        command = ["git", *args] if directory is None else ["git", "-C", directory, *args]
        return subprocess.run(command, env=self.env, check=True, capture_output=True, text=True).stdout.strip()

    @staticmethod
    def write(directory, name, text):
        path = os.path.join(directory, name)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)

    def check(self, **extra):
        """Runs the check on PR 7 as run-check.sh does (output and errors in
        one log); its exit code and output lines."""
        env = dict(self.env, **extra)
        result = subprocess.run(["bash", CHECK, "7", self.project], env=env, stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT, text=True, timeout=120)
        return result.returncode, result.stdout.strip().splitlines()

    def statuses(self):
        path = os.path.join(self.root, "statuses.txt")
        if not os.path.exists(path):
            return []
        with open(path, encoding="utf-8") as f:
            return [line.split(" ", 2)[1:] for line in f.read().splitlines()]

    def assert_worktree_back_on_main(self):
        self.assertEqual(self.git(self.project, "rev-parse", "HEAD"), self.base)
        # Only the audio setting differs, turned off for the next Editor.
        self.assertEqual(self.git(self.project, "status", "--porcelain"), "M ProjectSettings/AudioManager.asset")

    def test_an_editor_that_exits_is_reported_as_such_and_posts_no_failure(self):
        code, lines = self.check(FAKE_CRASH_AT="recompile")
        self.assertEqual(code, 4, "\n".join(lines))
        self.assertEqual(lines[-1], "Unity Editor exited during the recompile (see %s)" % self.env["RS_EDITOR_LOG"])
        self.assertEqual([state for state, _ in self.statuses()], ["pending"])
        self.assert_worktree_back_on_main()

    def test_a_command_that_fails_outside_fail_on_a_dead_editor_is_reported_the_same_way(self):
        # The CLI said ready (it reads files the dead Editor left), and the
        # next request failed under set -e: the exit handler still tells.
        code, lines = self.check(FAKE_CRASH_AT="recompile", FAKE_READY_LIES="1")
        self.assertEqual(code, 4, "\n".join(lines))
        self.assertEqual(lines[-1], "Unity Editor exited during the recompile (see %s)" % self.env["RS_EDITOR_LOG"])
        self.assertEqual([state for state, _ in self.statuses()], ["pending"])
        self.assert_worktree_back_on_main()

    def test_a_failure_with_the_editor_alive_is_still_the_prs(self):
        code, lines = self.check(FAKE_COMPILE_ERROR="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertEqual(self.statuses()[-1][0], "failure")
        self.assertIn("Compile errors", self.statuses()[-1][1])
        self.assert_worktree_back_on_main()


if __name__ == "__main__":
    unittest.main()
