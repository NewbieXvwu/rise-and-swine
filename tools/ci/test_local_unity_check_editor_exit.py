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
regardless; without it, `status --until-ready` waits its whole --timeout
for a dead Editor, as the CLI does. With no FAKE_* switch the stand-ins
answer a whole passing check: one Edit Mode and one Play Mode test, listed
and run, and a smoke test that reaches the main menu and level 1-1. The
switches each break one step (see the stand-in), the slow ones with a sleep
of an odd length that a test can look for. FAKE_TAG's digits end each such
length, so a test finds its own sleep and not one of a run of these tests
in another checkout at the same time.
of an odd length that a test can look for. FAKE_HEAD_<pr> gives more pull
requests (pull_request()) for the --shortcut-only tests, which run while
another process holds the lock.
"""

import fcntl
import json
import os
import random
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import unittest

DIRECTORY = os.path.dirname(os.path.abspath(__file__))
CHECK = os.path.join(DIRECTORY, "local-unity-check.sh")
HELPER = os.path.join(DIRECTORY, "local-unity-check-worktree.sh")
sys.path.insert(0, DIRECTORY)

import test_reload_flake  # noqa: E402  (the log pieces of 12-11)

AUDIO = (
    "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!11 &1\nAudioManager:\n"
    "  m_ObjectHideFlags: 0\n  m_Volume: 1\n  m_DisableAudio: 0\n  m_VirtualizeEffects: 1\n"
)

FAKE_GH = r"""#!/usr/bin/env bash
case "$1 $2" in
    "repo view") echo owner/repo ;;
    "pr view") head="FAKE_HEAD_$3"; echo "${!head:-$FAKE_HEAD}" ;;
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
        # A status GitHub would refuse (FAKE_STATUS_FAIL names its state).
        [[ "${FAKE_STATUS_FAIL:-}" != "$state" ]] || exit 1
        printf '%s %s %s\n' "$sha" "$state" "$description" >>"$FAKE_DIR/statuses.txt" ;;
    *) echo "gh stand-in: $*" >&2; exit 2 ;;
esac
"""

FAKE_UNITY = r"""#!/usr/bin/env bash
# A CLI that does not stop at the watchdog's SIGALRM, for the late answers
# below: ignored from the first line, before the watchdog can fire.
[[ -z "$FAKE_SMOKE_LATE" && -z "$FAKE_READY_LATE" ]] || trap '' ALRM
printf '%s\n' "$*" >>"$FAKE_DIR/requests.txt"
# The project asked about: the integration worktree, or the second one
# (FAKE_INT2, whose Editor's PID is in $FAKE_INT2.editor.pid).
proj="$FAKE_INT"
args=("$@")
for i in "${!args[@]}"; do [[ "${args[$i]}" != --project-path ]] || proj="${args[$((i + 1))]}"; done
[[ "$1" != recompile ]] || proj="$2"
pidfile="$FAKE_DIR/editor.pid"
[[ "$proj" != "${FAKE_INT2:-}" ]] || pidfile="$FAKE_INT2.editor.pid"
status_file="$proj/Temp/pipeline_test_status.json"
alive() { ps -p "$(cat "$pidfile" 2>/dev/null)" -o command= 2>/dev/null | grep -q -- -projectPath; }
crash() { kill -9 "$(cat "$pidfile")"; while alive; do sleep 0.05; done; }
mode() { while [[ $# -gt 0 && "$1" != --mode ]]; do shift; done; echo "${2:-}"; }
passed() { printf '{"status":"completed","summary":{"total":1,"passed":1,"failed":0,"skipped":0,"inconclusive":0},"results":[{"fullName":"%s","status":"Passed","duration":0.1}]}\n' "$1"; }
# A compile, as Unity does it: the assembly is written only when the
# content of its scripts changed since it was last built; true then.
# FAKE_UNSETTLED names a worktree whose Editor finds more to compile every
# time.
build() {
    local dll="$proj/Library/ScriptAssemblies/Assembly-CSharp.dll" sum
    mkdir -p "$(dirname "$dll")"
    sum="$(cd "$proj" && find Assets -name '*.cs' -type f | LC_ALL=C sort | while read -r f; do echo "$f"; cat "$f"; done | shasum | cut -c1-40)"
    [[ "${FAKE_UNSETTLED:-}" == "$proj" || ! -f "$dll" || "$(cat "$dll")" != "$sum" ]] || return 1
    echo "$sum" >"$dll"
}
# Pipeline's status file of the last compile (Temp/pipeline_recompile_status.json).
compile_status() {
    mkdir -p "$proj/Temp"
    printf '{"status":"%s","failed":false,"errors":[]}\n' "$1" >"$proj/Temp/pipeline_recompile_status.json"
}
if [[ "$1" == recompile && "$FAKE_CRASH_AT" == recompile ]]; then crash; fi
if [[ "$1 $2 $3" == "command test list" && "$FAKE_CRASH_AT" == list ]]; then crash; fi
# Slow in every worktree ("1"), or in the one FAKE_SLOW_RECOMPILE names.
if [[ "$1" == recompile && -n "$FAKE_SLOW_RECOMPILE" && ( "$FAKE_SLOW_RECOMPILE" == 1 || "$FAKE_SLOW_RECOMPILE" == "$proj" ) ]]; then
    exec sleep "66.5$FAKE_TAG"
fi
# A recompile that dies of SIGTERM before the check has it, as when
# editor_lock.py signals the group and the CLI gets it first; the check's own
# SIGTERM follows FAKE_RECOMPILE_DIES_FIRST seconds later. The check started
# the call (interruptibly), so it is the parent.
if [[ "$1" == recompile && -n "$FAKE_RECOMPILE_DIES_FIRST" ]]; then
    (sleep "$FAKE_RECOMPILE_DIES_FIRST"; kill -TERM "$PPID") </dev/null >/dev/null 2>&1 &
    kill -TERM $$
fi
# The reset's wait for the Editor it started.
if [[ "$1 $2" == "status --until-ready" && -n "$FAKE_SLOW_START" ]]; then exec sleep "67.5$FAKE_TAG"; fi
if [[ "$1 $2" == "status --until-ready" && -n "$FAKE_READY_LIES" ]]; then exit 0; fi
# A "ready" that comes after the call's time is up (SIGALRM ignored).
if [[ "$1 $2" == "status --until-ready" && -n "$FAKE_READY_LATE" ]]; then
    sleep "$FAKE_READY_LATE"
    exit 0
fi
# The first ask fails at once (a dialog), later ones succeed.
if [[ "$1 $2" == "status --until-ready" && -n "$FAKE_READY_FIRST_FAILS" && ! -f "$FAKE_DIR/asked" ]]; then
    touch "$FAKE_DIR/asked"
    exit 6
fi
# A live Editor that never gets ready, and a CLI that does not keep to its
# own --timeout: only the check's watchdog ends the call.
if [[ "$1 $2" == "status --until-ready" && -n "$FAKE_READY_HANGS" ]] && alive; then exec sleep "69.5$FAKE_TAG"; fi
# Like the real CLI, `status --until-ready` waits its whole --timeout for an
# Editor that is not there.
if [[ "$1 $2" == "status --until-ready" ]] && ! alive; then
    while [[ $# -gt 0 && "$1" != --timeout ]]; do shift; done
    sleep "${2:-300}"
    exit 6
fi
alive || { echo '{"success":false,"errors":[{"code":"EDITOR_NOT_RUNNING"}]}'; exit 12; }
case "$1 $2 $3" in
    "status --until-ready "*) exit 0 ;;
    # The CLI's recompile. An Editor that refuses it (FAKE_RECOMPILE_REFUSED
    # names its worktree) refuses every request to compile. The CLI loses the
    # Editor in the domain reload that follows a compile and exits 12
    # (FAKE_LOSES_EDITOR, as every compile on 12-10), or finds no Editor
    # before it asks (FAKE_LOST_BEFORE): nothing compiled.
    "recompile "*)
        [[ "${FAKE_RECOMPILE_REFUSED:-}" != "$proj" ]] || exit 6
        no_instance() { echo "Error: No Pipeline instance found for project $proj" >&2; exit 12; }
        [[ "${FAKE_LOST_BEFORE:-}" != "$proj" ]] || no_instance
        build || true
        compile_status completed
        [[ "${FAKE_LOSES_EDITOR:-}" != "$proj" ]] || no_instance
        exit 0 ;;
    # A request to recompile: "compiling" when the scripts changed since the
    # last compile, then "up_to_date", as Pipeline answers.
    "command script recompile")
        [[ "${FAKE_RECOMPILE_REFUSED:-}" != "$proj" ]] || { echo '{"success":false,"errors":[{"code":"BUSY"}]}'; exit 6; }
        if build; then
            compile_status completed
            echo '{"status":"compiling"}'
        else
            compile_status up_to_date
            echo '{"status":"up_to_date"}'
        fi ;;
    "command script recompile_status")
        if [[ -n "$FAKE_COMPILE_ERROR" ]]; then
            echo '{"failed":true,"errors":[{"message":"Assets/B.cs(1,1): error CS1002"}]}'
        else
            cat "$proj/Temp/pipeline_recompile_status.json" 2>/dev/null || echo '{"status":"idle","failed":false,"errors":[]}'
        fi ;;
    "command test run")
        # A request the Editor refuses (FAKE_REFUSE_RUN names its worktree).
        if [[ "${FAKE_REFUSE_RUN:-}" == "$proj" ]]; then echo '{"success":false,"errors":[{"code":"BUSY"}]}'; exit 6; fi
        mkdir -p "$(dirname "$status_file")"
        if [[ "$(mode "$@")" == playmode && -n "$FAKE_PLAYMODE_ZERO" ]]; then
            # What Pipeline answers when its filter selects nothing.
            echo '{"status":"completed","summary":{"total":0,"passed":0,"failed":0,"skipped":0,"inconclusive":0},"results":[]}' >"$status_file"
        elif [[ "$(mode "$@")" == playmode && -n "$FAKE_PLAYMODE_SKIPPED" ]]; then
            # Its one test ends Skipped (an Assert.Ignore): no failure, and a
            # non-empty result.
            echo '{"status":"completed","summary":{"total":1,"passed":0,"failed":0,"skipped":1,"inconclusive":0},"results":[{"fullName":"B.PlayTest","status":"Skipped","message":"Ignored","duration":0.1}]}' >"$status_file"
        elif [[ "$(mode "$@")" == playmode ]]; then
            passed B.PlayTest >"$status_file"
            echo "$proj B.PlayTest" >>"$FAKE_DIR/ran.txt"
        elif [[ " $* " == *" --filter PhysicsReplay "* ]]; then
            # The slow physics replays (FAKE_REPLAY): failing with
            # FAKE_FAIL_REPLAY, in the Editor of that worktree only.
            # FAKE_RELOAD_FLAKE_REPLAY: the first fails as com.unity.pipeline
            # makes a test fail, logging $FAKE_DIR/reload-flake.log to the
            # Editor's log (RS_EDITOR_LOG) and ending as reload-flake.json says.
            if [[ "${FAKE_RELOAD_FLAKE_REPLAY:-}" == "$proj" && ! -f "$FAKE_DIR/reload-flaked" ]]; then
                touch "$FAKE_DIR/reload-flaked"
                cat "$FAKE_DIR/reload-flake.log" >>"$RS_EDITOR_LOG"
                cat "$FAKE_DIR/reload-flake.json" >"$status_file"
            elif [[ "${FAKE_SKIP_REPLAY:-}" == "$proj" ]]; then
                echo '{"status":"completed","summary":{"total":1,"passed":0,"failed":0,"skipped":1,"inconclusive":0},"results":[{"fullName":"C.ReplayTest","status":"Skipped","message":"Ignored","duration":0.1}]}' >"$status_file"
            elif [[ "$FAKE_FAIL_REPLAY" == "$proj" ]]; then
                echo '{"status":"completed","summary":{"total":1,"passed":0,"failed":1,"skipped":0,"inconclusive":0},"results":[{"fullName":"C.ReplayTest","status":"Failed","duration":0.1}]}' >"$status_file"
            else
                passed C.ReplayTest >"$status_file"
            fi
            echo "$proj C.ReplayTest" >>"$FAKE_DIR/ran.txt"
        else
            # FAKE_EDIT_TEST renames the one Edit Mode test, and
            # FAKE_EDIT_STATUS gives it another final status.
            passed "${FAKE_EDIT_TEST:-A.EditTest}" | sed "s/\"status\":\"Passed\"/\"status\":\"${FAKE_EDIT_STATUS:-Passed}\"/" >"$status_file"
            echo "$proj ${FAKE_EDIT_TEST:-A.EditTest}" >>"$FAKE_DIR/ran.txt"
        fi
        echo '{"result":"running"}' ;;
    "command test status")
        if [[ -f "$status_file" ]]; then
            cat "$status_file"
            ! grep -q '"total":0' "$status_file" || exit 1
        else
            echo '{"status":"completed"}'
        fi ;;
    "command editor status")
        # A worktree whose Editor is slow to answer once $FAKE_DIR/slow-exit
        # names it (its check's exit handler then takes a while).
        [[ "$(cat "$FAKE_DIR/slow-exit" 2>/dev/null)" != "$proj" ]] || sleep 15
        echo '{"status":"ready","playMode":"stopped"}' ;;
    "command console status") echo '{"cursor":0}' ;;
    "command console get") echo '{"entries":[]}' ;;
    "command script eval")
        case "$4" in
            *LocalCheckBundles.Key*) printf '%064d\n' 7 ;;
            *LocalCheckBundles.Rebuild*)
                mkdir -p "$proj/Assets/StreamingAssets/AssetBundles"
                echo bundle >"$proj/Assets/StreamingAssets/AssetBundles/levels"
                echo ok ;;
            *GetActiveScene*)
                [[ -z "$FAKE_SMOKE_HANGS" ]] || exec sleep "70.5$FAKE_TAG"
                # An answer that comes after the call's time is up.
                [[ -z "$FAKE_SMOKE_LATE" ]] || sleep "$FAKE_SMOKE_LATE"
                echo MainMenu ;;
            *LevelManager*) echo Building ;;
            # What the Editor compiled (compiled-scripts.eval): the scripts of
            # its checkout, or other scripts (FAKE_OTHER_SCRIPTS names its
            # worktree). An eval that compares file times gets what Unity's
            # answer would be: a script newer than the assembly, which Unity
            # did not write again for the same content, is "stale".
            *CompilationPipeline.GetAssemblies*)
                newer=""
                [[ "$4" != *GetLastWriteTimeUtc* ]] ||
                    newer="$(find "$proj/Assets" -name '*.cs' -newer "$proj/Library/ScriptAssemblies/Assembly-CSharp.dll" 2>/dev/null | head -n 1)"
                if [[ -n "$newer" ]]; then echo "stale: ${newer#"$proj/"} is newer than Assembly-CSharp"
                elif [[ "${FAKE_OTHER_SCRIPTS:-}" == "$proj" ]]; then echo "scripts $(printf 'Assets/Other.cs\n' | shasum -a 256 | cut -c1-64)"
                else echo "scripts $("$FAKE_REAL_GIT" -C "$proj" ls-tree -r --name-only 'HEAD^{tree}' -- Assets | { grep '\.cs$' || true; } | LC_ALL=C sort | shasum -a 256 | cut -c1-64)"; fi ;;
            # Another build target in the second worktree's Editor.
            *activeBuildTarget*) if [[ "$proj" == "${FAKE_INT2:-}" ]]; then echo "${FAKE_TARGET2-StandaloneOSX}"; else echo "${FAKE_TARGET1-StandaloneOSX}"; fi ;;
            # The tests a run leaves out as [Explicit] (explicit-tests.eval):
            # FAKE_EXPLICIT's "assembly:name" entries, hex-encoded with their
            # end line, or an answer cut short with FAKE_EXPLICIT_CUT.
            *ExplicitAttribute*)
                python3 -I -c 'import os
names = [n for n in os.environ.get("FAKE_EXPLICIT", "").split(";") if n]
lines = ["test\t" + n.replace(":", "\t", 1) for n in names] + ([] if os.environ.get("FAKE_EXPLICIT_CUT") else ["end\t%d" % len(names)])
print("rs-explicit:" + "\n".join(lines).encode().hex().upper() + ":rs-explicit-end")' ;;
            *) echo ok ;;
        esac ;;
    "command test list")
        [[ -z "$FAKE_LIST_EXIT" ]] || { echo '{"success":false,"errors":[{"code":"TEST_LIST_FAILED"}]}'; exit "$FAKE_LIST_EXIT"; }
        [[ -z "$FAKE_LIST_EMPTY" ]] || exit 0
        if [[ "$(mode "$@")" == playmode ]]; then
            echo '{"FullName":"B.PlayTest","Mode":"PlayMode","Assembly":"B","Categories":["Uncategorized"],"Explicit":false}'
            # A test of a fixture whose class has [Explicit]: listed as a
            # plain test, left out of every run (Pipeline 1.0.1).
            [[ -z "$FAKE_EXPLICIT_FIXTURE" ]] ||
                echo '{"FullName":"B.SlowFixture.Leaf","Mode":"PlayMode","Assembly":"B","Categories":["Uncategorized"],"Explicit":false}'
            [[ -z "$FAKE_PLAYMODE_LISTS_MORE" ]] ||
                echo '{"FullName":"B.NeverRuns","Mode":"PlayMode","Assembly":"B","Categories":["Uncategorized"],"Explicit":false}'
        else
            echo '{"FullName":"'"${FAKE_EDIT_TEST:-A.EditTest}"'","Mode":"EditMode","Assembly":"A","Categories":["Uncategorized"],"Explicit":false}'
            [[ -z "$FAKE_REPLAY" ]] ||
                echo '{"FullName":"C.ReplayTest","Mode":"EditMode","Assembly":"C","Categories":["PhysicsReplay"],"Explicit":false}'
        fi ;;
    *) exit 0 ;;
esac
"""

# git, slow to fetch with FAKE_SLOW_FETCH, failing to with FAKE_FAIL_FETCH.
FAKE_GIT = r"""#!/usr/bin/env bash
# The check's lock owner changes while it builds the docs batch's tree
# (FAKE_LOSE_LOCK): the test holds the lock itself, gives it up when
# commit-tree starts, takes it with another process, and lets the command
# go. What the check does with the lost lock is the test's subject (P2 of
# #597's review).
if [[ -n "$FAKE_LOSE_LOCK" && " $* " == *" commit-tree "* && ! -f "$FAKE_DIR/commit-tree" ]]; then
    : >"$FAKE_DIR/commit-tree"
    while [[ ! -f "$FAKE_DIR/lock-changed" ]]; do sleep 0.05; done
fi
# origin/main moving while a check runs (FAKE_MAIN_MOVES_TO, in the origin
# FAKE_ORIGIN), after the fetch whose refspec FAKE_MAIN_MOVES_ON names
# (default main) has run: the check has already read the main it had. The
# trigger is found in the arguments, so -q and --quiet both count.
move=0
fetch=0
for arg in "$@"; do
    if [[ "$arg" == fetch ]]; then
        fetch=1
    elif [[ "$fetch" == 1 && "$arg" == "${FAKE_MAIN_MOVES_ON:-main}" ]]; then
        move=1
    fi
done
if [[ -n "$FAKE_MAIN_MOVES_TO" && "$move" == 1 ]]; then
    "$FAKE_REAL_GIT" "$@" || exit $?
    "$FAKE_REAL_GIT" -C "$FAKE_ORIGIN" update-ref refs/heads/main "$FAKE_MAIN_MOVES_TO"
    : >"$FAKE_DIR/main-moved"
    exit 0
fi
# The second worktree reporting another tree than it checked out.
if [[ -n "$FAKE_TREE2" && "$*" == "-C $FAKE_INT2 rev-parse HEAD^{tree}" ]]; then echo "$FAKE_TREE2"; exit 0; fi
if [[ -n "$FAKE_SLOW_FETCH" && " $* " == *" fetch "* ]]; then exec sleep "68.5$FAKE_TAG"; fi
if [[ -n "$FAKE_FAIL_FETCH" && " $* " == *" fetch "* ]]; then echo "fatal: unable to access origin" >&2; exit 128; fi
exec "$FAKE_REAL_GIT" "$@"
"""

# The Editor the reset starts when there is none (RS_UNITY_EDITOR).
FAKE_EDITOR = r"""#!/usr/bin/env bash
echo $$ >"$FAKE_DIR/editor.pid"
exec python3 -c 'import time; time.sleep(300)' "$@"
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
        real_git = shutil.which("git")
        for name, text in (("gh", FAKE_GH), ("unity", FAKE_UNITY), ("git", FAKE_GIT), ("fake-editor", FAKE_EDITOR)):
            path = os.path.join(bin_dir, name)
            with open(path, "w", encoding="utf-8") as f:
                f.write(text)
            os.chmod(path, 0o755)
        self.env = dict(os.environ, TMPDIR=self.root, GIT_CONFIG_GLOBAL=config, GIT_CONFIG_NOSYSTEM="1",
                        PATH=bin_dir + os.pathsep + os.environ.get("PATH", ""), FAKE_DIR=self.root,
                        RS_EDITOR_LOCK_FILE=os.path.join(self.root, "rs-local-check.flock"),
                        RS_EDITOR_LEGACY_LOCK=os.path.join(self.root, "rs-local-check.lock"),
                        RS_EDITOR_LOG=os.path.join(self.root, "int-editor.log"),
                        RS_EDITOR_RESTART_LOG=os.path.join(self.root, "editor-restarts.log"),
                        RS_SAVE_BASELINE=os.path.join(self.root, "no-save-baseline"),
                        HOME=self.root, FAKE_REAL_GIT=real_git, SETTLE_SECONDS="0",
                        UNITY_TEST_FAST_POLL_SECONDS="0.1",
                        RS_UNITY_EDITOR=os.path.join(bin_dir, "fake-editor"),
                        FAKE_TAG="%09d" % random.randrange(10 ** 9))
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
        self.source, self.origin = source, origin
        self.git(None, "clone", "-q", "--bare", source, origin)
        self.git(origin, "update-ref", "refs/pull/7/head", self.env["FAKE_HEAD"])

        # The integration worktree, and its Editor.
        self.project = os.path.join(self.root, "int")
        self.env["FAKE_INT"] = self.project
        self.git(None, "clone", "-q", origin, self.project)
        self.git(self.project, "checkout", "-q", "--detach", "origin/main")
        # More arguments follow the project path, as with Unity, so that
        # editor_identity (which looks for "-projectPath <path> ") finds it
        # and a passed tree's checks key can match again.
        subprocess.run(["bash", "-c", '"$1" -c "import time; time.sleep(300)" -batchmode -projectPath "$2" -logFile - '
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

    def sleep(self, seconds):
        """The command line of the stand-ins' sleep of that odd length."""
        return "sleep %s%s" % (seconds, self.env["FAKE_TAG"])

    def running(self, command):
        return subprocess.run(["pgrep", "-f", command], capture_output=True).returncode == 0

    def check(self, **extra):
        """Runs the check on PR 7 as run-check.sh does (output and errors in
        one log); its exit code and output lines."""
        env = dict(self.env, **extra)
        result = subprocess.run(["bash", CHECK, "7", self.project], env=env, stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT, text=True, timeout=120)
        return result.returncode, result.stdout.strip().splitlines()

    def check_args(self, *args, **extra):
        env = dict(self.env, **extra)
        result = subprocess.run(["bash", CHECK, *args, self.project], env=env, stdout=subprocess.PIPE,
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
        # The ready wait asks the CLI 2 s at a time and looks for the Editor
        # in between: it does not wait out its 600 s for a dead one.
        start = time.monotonic()
        code, lines = self.check(FAKE_CRASH_AT="recompile", READY_SLICE_SECONDS="2")
        self.assertLess(time.monotonic() - start, 60)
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

    def requests(self):
        with open(os.path.join(self.root, "requests.txt"), encoding="utf-8") as f:
            return f.read().splitlines()

    def test_a_test_list_that_fails_fails_the_check(self):
        # GPT's review: a failed list skipped every test of its mode, and the
        # check still posted success.
        code, lines = self.check(FAKE_LIST_EXIT="102")
        self.assertEqual(code, 1, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "failure")
        self.assertIn("Could not list the editor tests", description)
        self.assertFalse([line for line in self.requests() if line.startswith("command test run")])
        self.assert_worktree_back_on_main()

    def test_an_empty_test_list_fails_the_check(self):
        code, lines = self.check(FAKE_LIST_EMPTY="1")
        self.assertEqual(code, 1, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "failure")
        self.assertIn("The Editor listed no editor tests", description)
        self.assertFalse([line for line in self.requests() if line.startswith("command test run")])

    def test_a_test_list_the_editor_died_during_is_not_the_prs_failure(self):
        code, lines = self.check(FAKE_CRASH_AT="list")
        self.assertEqual(code, 4, "\n".join(lines))
        self.assertEqual(lines[-1], "Unity Editor exited during listing the editor tests (see %s)" % self.env["RS_EDITOR_LOG"])
        self.assertEqual([state for state, _ in self.statuses()], ["pending"])

    def test_a_signal_to_the_check_during_a_slow_recompile_is_handled_at_once(self):
        # GPT's review: a TERM to the check's own PID (not through
        # editor_lock.py, which signals the whole group) waited for the
        # recompile, which may take 30 minutes; and nothing the check started
        # may run on once it has exited and the lock is the next holder's.
        check = subprocess.Popen(["bash", CHECK, "7", self.project], env=dict(self.env, FAKE_SLOW_RECOMPILE="1"),
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 60
        while not self.running(self.sleep("66.5")):
            self.assertLess(time.monotonic(), deadline, "the recompile never started")
            time.sleep(0.1)
        # The check runs as editor_lock.py's child (it took the lock itself).
        inner = subprocess.run(["pgrep", "-P", str(check.pid)], capture_output=True, text=True).stdout.split()
        self.assertEqual(len(inner), 1, inner)
        start = time.monotonic()
        os.kill(int(inner[0]), signal.SIGTERM)
        out, _ = check.communicate(timeout=60)
        # Waiting for the recompile would take most of its 66.5 s. The bound
        # leaves room for the exit handler, slow on a loaded machine.
        self.assertLess(time.monotonic() - start, 30, out)
        self.assertEqual(check.returncode, 143, out)
        self.assertFalse(self.running(self.sleep("66.5")), "the recompile still runs after the check exited")
        self.assertEqual([state for state, _ in self.statuses()], ["pending"])
        self.assert_worktree_back_on_main()

    def test_a_signal_that_reaches_the_check_after_the_recompile_died_of_it_stops_the_check(self):
        # 12-09: editor_lock.py signals the whole group, and the CLI can die
        # of the TERM before the check's shell has it. bash 3.2's `wait` then
        # returned the recompile's 143 with no trap pending, and the check
        # went on to its next steps until the signal landed. Here the
        # check's TERM comes 1 s after the recompile died. Before the fix the
        # check asked for the compile result and started the Edit Mode tests
        # in that second; now nothing more is asked of the Editor than the
        # exit handler's requests, no failure is posted, and the worktree is
        # put back.
        code, lines = self.check(FAKE_RECOMPILE_DIES_FIRST="1", UNITY_SIGNAL_GRACE_SECONDS="30")
        self.assertEqual(code, 143, "\n".join(lines))
        with open(os.path.join(self.root, "requests.txt"), encoding="utf-8") as f:
            requests = f.read().splitlines()
        recompile = next(i for i, request in enumerate(requests) if request.startswith("recompile "))
        exit_handler = ("command test status", "command test cancel", "command editor.playmode stop",
                        "command editor status",
                        'command script eval System.Environment.SetEnvironmentVariable("RS_SAVE_DIR", null);')
        after = [request for request in requests[recompile + 1:] if not request.startswith(exit_handler)]
        self.assertEqual(after, [], "the check went on after the recompile")
        self.assertEqual([state for state, _ in self.statuses()], ["pending"])
        self.assert_worktree_back_on_main()

    def test_a_check_with_everything_answered_passes(self):
        # The control for the tests below: the stand-ins can pass a check.
        code, lines = self.check()
        self.assertEqual(code, 0, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "success")
        self.assertIn("1 editor tests passed, 1 playmode tests passed", description)
        self.assert_worktree_back_on_main()

    def test_a_play_mode_request_that_runs_no_test_fails_the_check(self):
        # GPT's review of #352: Pipeline completes a request whose filter
        # selects nothing, with no failure; the check posted success with
        # "0 playmode tests passed". main has the same hole.
        code, lines = self.check(FAKE_PLAYMODE_ZERO="1")
        self.assertEqual(code, 1, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "failure")
        self.assertIn("playmode tests (B) did not run: it ran no test", description)

    def test_a_play_mode_group_whose_only_test_is_skipped_fails_the_check(self):
        # GPT-6.2-Astra's review of #502: the group ran one test, which came
        # back Skipped, and the check posted success.
        code, lines = self.check(FAKE_PLAYMODE_SKIPPED="1")
        self.assertEqual(code, 1, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "failure")
        self.assertIn("did not pass: B.PlayTest (Skipped: Ignored)", description)

    def test_a_test_allowed_not_to_pass_is_named_in_the_summary(self):
        # DeepSeek's review of #506: a pass read as every test passing. The
        # stand-ins have no maintainer's save, so its trace test may skip.
        save = "RiseAndSwine.Tests.Samples.PartSampleTests.MaintainerSaveOperationTraceMatches"
        code, lines = self.check(FAKE_EDIT_TEST=save, FAKE_EDIT_STATUS="Skipped")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn(f"1 allowed not to pass: {save} (Skipped)", lines[-1])
        # Another test may not (forced: the tree passed just above).
        code, lines = self.check(FAKE_EDIT_STATUS="Skipped", LOCAL_UNITY_CHECK_FORCE="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("did not pass: A.EditTest (Skipped)", self.statuses()[-1][1])

    def test_play_mode_requests_that_run_fewer_tests_than_listed_fail_the_check(self):
        code, lines = self.check(FAKE_PLAYMODE_LISTS_MORE="1")
        self.assertEqual(code, 1, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "failure")
        self.assertIn("The Play Mode requests did not run and pass the listed tests: planned but not run: B.NeverRuns", description)

    def requested_timeout(self, request):
        """The --timeout of the one request that starts with request."""
        asked = [line for line in self.requests() if line.startswith(request)]
        self.assertEqual(len(asked), 1, asked)
        return int(asked[0].rsplit("--timeout ", 1)[1].split()[0])

    def test_a_ready_wait_ends_at_its_deadline_whatever_the_cli_does(self):
        # The call is cut at the time left, not 30 s past it. The stand-in
        # hangs past its own --timeout, so only the check's watchdog ends it.
        check = self.start_check_and_wait_for(self.sleep("69.5"), FAKE_READY_HANGS="1", EDITOR_READY_SECONDS="3")
        start = time.monotonic()
        out, _ = check.communicate(timeout=120)
        # Timed from the hang, which starts the 3 s wait: a call given the
        # slice's 30 s would take at least 30 s from here (less only the
        # time pgrep took to see it). The bound leaves room for the exit
        # handler on a loaded machine.
        self.assertLess(time.monotonic() - start, 20, out)
        self.assertEqual(check.returncode, 1, out)
        self.assertIn("The Editor was not ready after the start of the check within 3 s", self.statuses()[-1][1])
        self.assertLessEqual(self.requested_timeout("status --until-ready"), 3)

    def test_a_smoke_test_wait_ends_at_its_deadline_whatever_the_cli_does(self):
        # Each eval gets the time left of the 5 s, not 30 s and a minute. A
        # 5 s wait leaves time for the eval after the first 2 s pause; the
        # stand-in hangs past its --timeout, so only the watchdog ends it.
        check = self.start_check_and_wait_for(self.sleep("70.5"), FAKE_SMOKE_HANGS="1", SMOKE_WAIT_SECONDS="5",
                                              LOCAL_UNITY_CHECK_FORCE="1")
        start = time.monotonic()
        out, _ = check.communicate(timeout=120)
        # A call given 30 s would take at least 30 s from here (less only the
        # time pgrep took to see it); the bound leaves room for the exit
        # handler on a loaded machine.
        self.assertLess(time.monotonic() - start, 20, out)
        self.assertEqual(check.returncode, 1, out)
        self.assertIn("Play mode did not reach the main menu", self.statuses()[-1][1])
        # The pause took 2 of the 5 s.
        self.assertLessEqual(self.requested_timeout("command script eval return UnityEngine.SceneManagement.SceneManager.GetActiveScene"), 3)

    def test_a_fixture_with_explicit_is_not_expected_to_run(self):
        # GPT's third review of #352: test list reports a test of an
        # [Explicit] fixture as a plain test, a run leaves it out, and the
        # Play Mode verification found it "planned but not run". The check
        # asks the Editor which fixtures have [Explicit].
        code, lines = self.check(FAKE_EXPLICIT_FIXTURE="1", FAKE_EXPLICIT="B:B.SlowFixture.Leaf;Other:Other.Fixture.Method")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertEqual(self.statuses()[-1][0], "success")

    def test_a_test_the_run_leaves_out_unexplained_still_fails_the_check(self):
        code, lines = self.check(FAKE_EXPLICIT_FIXTURE="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("planned but not run: B.SlowFixture.Leaf", self.statuses()[-1][1])

    def test_a_name_from_another_assembly_marks_nothing(self):
        # DeepSeek's review of #354: names are keyed by assembly, so the
        # Edit Mode assembly's test of the same name stays expected.
        code, lines = self.check(FAKE_EXPLICIT_FIXTURE="1", FAKE_EXPLICIT="A:B.SlowFixture.Leaf")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("planned but not run: B.SlowFixture.Leaf", self.statuses()[-1][1])

    def test_names_that_empty_a_group_fail_the_check(self):
        # The Play Mode assembly B would be left with nothing to run.
        code, lines = self.check(FAKE_EXPLICIT="B:B.PlayTest")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("leave no test to run in assembly B", self.statuses()[-1][1])

    def test_an_incomplete_explicit_answer_fails_the_check(self):
        # DeepSeek's review of #354: an answer cut short read as a shorter
        # list of names.
        code, lines = self.check(FAKE_EXPLICIT_FIXTURE="1", FAKE_EXPLICIT="B:B.SlowFixture.Leaf", FAKE_EXPLICIT_CUT="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("answer about [Explicit] tests is missing or incomplete", self.statuses()[-1][1])
        self.assertIn("has no end line", "\n".join(lines))

    def test_a_missing_editor_executable_says_so(self):
        # DeepSeek's review of #354: the reset's failure named no reason.
        self.stop_editor()
        missing = os.path.join(self.root, "no-such-unity")
        code, lines = self.check(RS_UNITY_EDITOR=missing)
        self.assertEqual(code, 1, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "failure")
        self.assertIn("could not be made idle: cannot start an Editor", description)
        self.assertIn("no-such-unity is no executable file", "\n".join(lines))

    def test_a_ready_answer_that_comes_back_after_the_deadline_is_not_taken(self):
        # The ask starts in time; its "ready" comes back after the deadline.
        code, lines = self.check(FAKE_READY_LATE="3", EDITOR_READY_SECONDS="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("The Editor was not ready after the start of the check within 1 s", self.statuses()[-1][1])

    def test_a_smoke_answer_that_comes_back_after_the_deadline_is_not_taken(self):
        # A few seconds of window, so a busy machine still starts the stand-in
        # before its watchdog fires; its answer comes well after.
        code, lines = self.check(FAKE_SMOKE_LATE="8", SMOKE_WAIT_SECONDS="5")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("Play mode did not reach the main menu (stuck in no answer within 5 s)", self.statuses()[-1][1])

    def test_a_ready_answer_after_the_deadline_is_not_taken(self):
        # GPT's third review: a first ask that failed at once was followed by
        # a sleep and a second ask that started at the deadline and passed.
        code, lines = self.check(FAKE_READY_FIRST_FAILS="1", EDITOR_READY_SECONDS="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("The Editor was not ready after the start of the check within 1 s", self.statuses()[-1][1])

    def test_a_smoke_test_poll_does_not_start_after_its_deadline(self):
        # GPT's third review: the first lookup started after a 1 s window
        # had closed, and its answer passed the check.
        code, lines = self.check(SMOKE_WAIT_SECONDS="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("Play mode did not reach the main menu", self.statuses()[-1][1])

    def inner_check(self, check):
        """The check's own shell: editor_lock.py's child (it took the lock)."""
        inner = subprocess.run(["pgrep", "-P", str(check.pid)], capture_output=True, text=True).stdout.split()
        self.assertEqual(len(inner), 1, inner)
        return int(inner[0])

    def start_check_and_wait_for(self, pattern, **extra):
        check = subprocess.Popen(["bash", CHECK, "7", self.project], env=dict(self.env, **extra),
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 60
        while not self.running(pattern):
            self.assertLess(time.monotonic(), deadline, "%s never started" % pattern)
            self.assertIsNone(check.poll(), "the check ended before %s started" % pattern)
            time.sleep(0.1)
        return check

    def test_a_signal_to_the_check_during_a_slow_fetch_is_handled_at_once(self):
        # GPT's review: a git fetch that stalls held the lock past a TERM.
        check = self.start_check_and_wait_for(self.sleep("68.5"), FAKE_SLOW_FETCH="1")
        start = time.monotonic()
        os.kill(self.inner_check(check), signal.SIGTERM)
        out, _ = check.communicate(timeout=60)
        # Waiting for the fetch would take most of its 68.5 s. The bound
        # leaves room for the exit handler, slow on a loaded machine.
        self.assertLess(time.monotonic() - start, 30, out)
        self.assertEqual(check.returncode, 143, out)
        self.assertFalse(self.running(self.sleep("68.5")), "the fetch still runs after the check exited")

    def test_a_check_stopped_while_the_reset_starts_an_editor_leaves_that_editor_running(self):
        # GPT's review: the Editor was still the reset's child while the
        # reset waited for it, and the check's exit killed it with the
        # reset, so the next holder had to start one again.
        self.stop_editor()
        os.remove(os.path.join(self.root, "editor.pid"))
        check = self.start_check_and_wait_for(self.sleep("67.5"), FAKE_SLOW_START="1")
        os.kill(self.inner_check(check), signal.SIGTERM)
        out, _ = check.communicate(timeout=60)
        self.assertEqual(check.returncode, 143, out)
        self.assertFalse(self.running(self.sleep("67.5")), "the reset still waits after the check exited")
        alive = subprocess.run([sys.executable, "-I", os.path.join(DIRECTORY, "editor_reset.py"), "--alive", self.project],
                               env=self.env, capture_output=True, text=True)
        self.assertEqual(alive.returncode, 0, "the Editor the reset started did not survive the check: %s" % out)

    def test_a_failure_with_the_editor_alive_is_still_the_prs(self):
        code, lines = self.check(FAKE_COMPILE_ERROR="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertEqual(self.statuses()[-1][0], "failure")
        self.assertIn("Compile errors", self.statuses()[-1][1])
        self.assert_worktree_back_on_main()

    # --shortcut-only: what needs no Unity is decided and posted without
    # the lock, while another check holds it.

    def pull_request(self, number, files):
        """Pull request `number` on origin: main plus `files` ({path: text})."""
        branch = f"pr{number}"
        self.git(self.source, "checkout", "-q", "-b", branch, self.base)
        for name, text in files.items():
            self.write(self.source, name, text)
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", branch)
        head = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.origin, "fetch", "-q", self.source, f"{branch}:refs/pull/{number}/head")
        self.env[f"FAKE_HEAD_{number}"] = head
        return head

    def commit_pr(self, number, branch, files, start):
        """Pull request `number` on origin, on `branch` from `start`, writing
        `files` ({path: text}); returns its head."""
        self.git(self.source, "checkout", "-q", "-b", branch, start)
        for name, text in files.items():
            self.write(self.source, name, text)
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", branch)
        head = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.origin, "fetch", "-q", self.source, f"{branch}:refs/pull/{number}/head")
        self.env[f"FAKE_HEAD_{number}"] = head
        return head

    def docs_rename_batch(self):
        """The P0 fixture of the #597 review: main moves docs/x.cs into
        Assets/ and adds docs/a. PR 8, on that main, changes docs/a. PR 9,
        cut before the move, adds the same docs/a and edits docs/x.cs: alone
        it conflicts with main on docs/a, so its own diff is docs-only, but
        merged after #8 the add/add conflict is gone and its edit follows the
        rename into Assets/x.cs. PR 10, on the new main, changes docs/a once
        more and conflicts with #8, to be reported and left out."""
        self.git(self.source, "checkout", "-q", "-b", "withdoc", self.base)
        self.write(self.source, "docs/x.cs", "class X { }\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "the doc")
        old = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.source, "checkout", "-q", "-b", "moved", old)
        self.git(self.source, "mv", "docs/x.cs", "Assets/x.cs")
        self.write(self.source, "docs/a", "main\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "move the doc into Assets/")
        main = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.origin, "fetch", "-q", self.source, f"+{main}:refs/heads/main")
        eight = self.commit_pr(8, "pr8", {"docs/a": "resolved\n"}, main)
        nine = self.commit_pr(9, "pr9", {"docs/a": "resolved\n", "docs/x.cs": "class X { }\n// edited\n"}, old)
        ten = self.commit_pr(10, "pr10", {"docs/a": "third\n"}, main)
        return eight, nine, ten

    def hold_lock(self):
        """Another check holding the integration Editor's lock."""
        holder = subprocess.Popen([sys.executable, "-I", os.path.join(DIRECTORY, "editor_lock.py"), "--",
                                   "sleep", "60"], env=self.env, start_new_session=True)
        self.addCleanup(holder.wait)
        self.addCleanup(lambda: os.killpg(holder.pid, signal.SIGTERM))
        deadline = time.monotonic() + 10
        while subprocess.run([sys.executable, "-I", "-c", "import fcntl, os, sys\n"
                              "fd = os.open(sys.argv[1], os.O_RDWR | os.O_CREAT)\n"
                              "try: fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)\n"
                              "except BlockingIOError: sys.exit(1)",
                              self.env["RS_EDITOR_LOCK_FILE"]]).returncode == 0:
            self.assertLess(time.monotonic(), deadline, "the holder never took the lock")
            time.sleep(0.05)

    def shortcut(self, *prs, **extra):
        result = subprocess.run(["bash", CHECK, "--shortcut-only", *prs, self.project], env=dict(self.env, **extra),
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, timeout=60)
        return result.returncode, result.stdout.strip().splitlines()

    def merge_tree(self, base, head):
        """The tree of merging head into base, in memory."""
        return subprocess.run(["git", "-C", self.project, "merge-tree", "--write-tree", "--no-messages", base, head],
                              env=self.env, check=True, capture_output=True, text=True).stdout.splitlines()[0]

    def batch_tree(self, base, *heads):
        """The tree of merging the heads into base as the check's batch does."""
        script = f'source "{HELPER}"; project="{self.project}"; batch_merge_tree {base} {" ".join(heads)}'
        return subprocess.run(["bash", "-c", script], env=self.env, check=True, capture_output=True,
                              text=True).stdout.strip()

    def read_tested_line(self, path):
        """The fields of the one TESTED line in path, as a dict."""
        with open(path, encoding="utf-8") as f:
            lines = [line for line in f.read().splitlines() if line.startswith("TESTED ")]
        self.assertEqual(len(lines), 1, lines)
        return dict(field.split("=", 1) for field in lines[0].split()[1:])

    def posted(self):
        """(head, state, description) of every status posted."""
        path = os.path.join(self.root, "statuses.txt")
        if not os.path.exists(path):
            return []
        with open(path, encoding="utf-8") as f:
            return [tuple(line.split(" ", 2)) for line in f.read().splitlines()]

    def assert_untouched(self):
        """No request reached the Editor and the worktree was not written."""
        self.assertFalse(os.path.exists(os.path.join(self.root, "requests.txt")))
        self.assertEqual(self.git(self.project, "rev-parse", "HEAD"), self.base)
        self.assertEqual(self.git(self.project, "status", "--porcelain"), "")

    def assert_no_tests_ran(self):
        """The worktree was not written and no test request was made."""
        self.assertEqual(self.git(self.project, "rev-parse", "HEAD"), self.base)
        self.assertEqual(self.git(self.project, "status", "--porcelain"), "")
        self.assertFalse([r for r in self.requests() if r.startswith("command test run")])

    def test_shortcut_only_posts_a_pr_that_changes_no_file_unity_reads_without_the_lock(self):
        docs = self.pull_request(8, {"docs/a.md": "a\n"})
        self.hold_lock()
        code, lines = self.shortcut("8")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertEqual(lines[-1], "Skipped: the PR changes no file Unity reads")
        self.assertEqual(self.posted(), [(docs, "success", "Skipped: the PR changes no file Unity reads")])
        self.assert_untouched()

    def test_shortcut_only_names_a_pr_that_needs_unity_and_posts_nothing(self):
        self.hold_lock()
        code, lines = self.shortcut("7")
        self.assertEqual(code, 10, "\n".join(lines))
        self.assertEqual(lines[-1], "needs Unity: 7")
        self.assertEqual(self.posted(), [])
        self.assert_untouched()

    def test_shortcut_only_skips_batch_members_only_when_none_needs_unity(self):
        # Once one member needs Unity every member is merged into the tested
        # tree (GPT-6.2-sol's review of #509); a batch of PRs that all change
        # no file Unity reads is skipped whole.
        docs = self.pull_request(8, {"docs/a.md": "a\n"})
        self.pull_request(9, {"Assets/C.cs": "c\n"})
        self.hold_lock()
        code, lines = self.shortcut("8", "7", "9")
        self.assertEqual(code, 10, "\n".join(lines))
        self.assertEqual(lines[-1], "needs Unity: 8 7 9")
        self.assertEqual(self.posted(), [])
        self.assert_untouched()
        docs_too = self.pull_request(11, {"tools/x.txt": "x\n"})
        code, lines = self.shortcut("8", "11")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertEqual([head for head, _, _ in self.posted()], [docs, docs_too])

    def test_a_docs_only_batch_reports_its_conflict_without_running_unity(self):
        # P2 of the #595 review: two PRs that change no file Unity reads and
        # edit the same doc conflict with each other. The batch names the
        # member that cannot enter its tree "run alone" and still skips
        # Unity: before #595 it skipped both without checking.
        first = self.pull_request(8, {"docs/a.md": "first\n"})
        self.pull_request(11, {"docs/a.md": "second\n"})
        result = os.path.join(self.root, "tested-docs-conflict.txt")
        code, lines = self.check_args("8", "11", LOCAL_UNITY_CHECK_RESULT=result)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("#11 conflicts with the batch in docs/a.md, run alone", lines)
        self.assertEqual(self.posted(), [(first, "success", "Skipped: the PR changes no file Unity reads")])
        line = self.read_tested_line(result)
        self.assertEqual(line["tree"], self.merge_tree(self.base, first))
        self.assertEqual(line["members"], f"8:{first}")
        self.assert_no_tests_ran()

    def test_shortcut_only_answers_from_a_tree_that_passed(self):
        # A passing check of PR 7 records its merge with main; the same
        # merge needs no Unity again, alone or with a member that needs none.
        code, lines = self.check(FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        head = self.env["FAKE_HEAD"]
        os.remove(os.path.join(self.root, "requests.txt"))
        self.git(self.project, "checkout", "-q", "--", ".")
        self.hold_lock()
        code, lines = self.shortcut("7")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertTrue(lines[-1].startswith("Skipped: same files as a check that passed: #7 alone"), lines)
        self.assertEqual(self.posted()[-1][:2], (head, "success"))
        docs = self.pull_request(8, {"docs/a.md": "a\n"})
        # With a member that needs no Unity, the batch's merge is another
        # tree: every member is merged and run (GPT-6.2-sol's review of #509).
        posted = len(self.posted())
        code, lines = self.shortcut("7", "8")
        self.assertEqual(code, 10, "\n".join(lines))
        self.assertEqual(lines[-1], "needs Unity: 7 8")
        self.assertNotIn((docs, "success", "Skipped: the PR changes no file Unity reads"), self.posted()[posted:])
        # With a member that needs Unity it is merged into the batch all the
        # same, so the other is tested on top of it.
        self.pull_request(9, {"Assets/C.cs": "c\n"})
        code, lines = self.shortcut("7", "9")
        self.assertEqual(code, 10, "\n".join(lines))
        self.assertEqual(lines[-1], "needs Unity: 7 9")
        self.assertFalse(os.path.exists(os.path.join(self.root, "requests.txt")))
        # #412's review: when main cannot be fetched, the local origin/main
        # may be stale, and a merge with it that passed says nothing.
        posted = len(self.posted())
        self.env["FAKE_FAIL_FETCH"] = "1"
        code, lines = self.shortcut("7")
        self.assertEqual(code, 10, "\n".join(lines))
        self.assertEqual(lines[-1], "needs Unity: 7")
        self.assertEqual(len(self.posted()), posted)

    # R1: every kind of pass writes one TESTED line to the file run-check.sh
    # names in LOCAL_UNITY_CHECK_RESULT; a failure writes none.

    def test_a_full_pass_writes_one_tested_line_for_its_tree_and_member(self):
        result = os.path.join(self.root, "tested-full.txt")
        head = self.env["FAKE_HEAD"]
        code, lines = self.check(LOCAL_UNITY_CHECK_RESULT=result, FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        line = self.read_tested_line(result)
        self.assertEqual(line["result"], "pass")
        self.assertEqual(line["tree"], self.merge_tree(self.base, head))
        self.assertEqual(line["base"], self.base)
        self.assertRegex(line["key"], "^[0-9a-f]{16}$")
        self.assertEqual(line["phases"], "editmode,playmode,strict-replay,smoke")
        self.assertEqual(line["members"], f"7:{head}")
        self.assert_worktree_back_on_main()

    def test_a_batch_pass_writes_one_tested_line_with_every_member(self):
        result = os.path.join(self.root, "tested-batch.txt")
        head = self.env["FAKE_HEAD"]
        docs = self.pull_request(8, {"docs/a.md": "a\n"})
        code, lines = self.check_args("7", "8", LOCAL_UNITY_CHECK_RESULT=result, FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        line = self.read_tested_line(result)
        self.assertEqual(line["tree"], self.batch_tree(self.base, head, docs))
        self.assertEqual(line["base"], self.base)
        self.assertEqual(line["phases"], "editmode,playmode,strict-replay,smoke")
        self.assertEqual(line["members"], f"7:{head},8:{docs}")
        # Only the merge that entered the tree is listed, in its order.
        self.assertNotIn("main:", line["members"])
        self.assert_worktree_back_on_main()

    def test_a_main_check_writes_its_tree_and_no_members(self):
        result = os.path.join(self.root, "tested-main.txt")
        code, lines = self.check_args("main", LOCAL_UNITY_CHECK_RESULT=result, FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        line = self.read_tested_line(result)
        self.assertEqual(line["tree"], self.git(self.project, "rev-parse", f"{self.base}^{{tree}}"))
        self.assertEqual(line["base"], self.base)
        self.assertEqual(line["phases"], "editmode,playmode,strict-replay,smoke")
        self.assertEqual(line["members"], "")

    def test_a_failure_writes_no_tested_line(self):
        result = os.path.join(self.root, "tested-failure.txt")
        code, lines = self.check(LOCAL_UNITY_CHECK_RESULT=result, FAKE_COMPILE_ERROR="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertFalse(os.path.exists(result), "a failure wrote a TESTED line")

    def test_a_failed_success_post_leaves_no_tested_line(self):
        # P3 of the #595 review: the queue takes the TESTED line only with a
        # passing exit code, so the line follows the statuses. A gh failure
        # leaves neither a pass line nor a success status.
        result = os.path.join(self.root, "tested-status-failed.txt")
        code, lines = self.check(LOCAL_UNITY_CHECK_RESULT=result, FAKE_STATUS_FAIL="success")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertFalse(os.path.exists(result), "a failed success post wrote a TESTED line")
        self.assertEqual([state for state, _ in self.statuses()], ["pending"])

    def test_a_failed_status_post_on_a_skipped_pr_leaves_no_tested_line(self):
        self.pull_request(8, {"docs/a.md": "a\n"})
        result = os.path.join(self.root, "tested-skip-status-failed.txt")
        code, lines = self.shortcut("8", LOCAL_UNITY_CHECK_RESULT=result, FAKE_STATUS_FAIL="success")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertFalse(os.path.exists(result), "a failed success post wrote a TESTED line")
        self.assertEqual(self.posted(), [])

    def test_the_second_worktrees_half_writes_no_tested_line(self):
        # The half inherits LOCAL_UNITY_CHECK_RESULT from this run; only the
        # run that posts the statuses writes the line (the note's R1).
        self.second_worktree()
        result = os.path.join(self.root, "tested-partner.txt")
        head = self.env["FAKE_HEAD"]
        code, lines = self.check(LOCAL_UNITY_CHECK_RESULT=result)
        self.assertEqual(code, 0, "\n".join(lines))
        line = self.read_tested_line(result)
        self.assertEqual(line["members"], f"7:{head}")
        self.assertEqual(line["tree"], self.merge_tree(self.base, head))

    def test_a_same_files_shortcut_writes_the_phases_its_record_covered(self):
        # A passing check of PR 7 records its merge with main; the same merge
        # is answered from that record, and its TESTED line carries the tree
        # and phases that stood in for the run.
        head = self.env["FAKE_HEAD"]
        first = os.path.join(self.root, "tested-first.txt")
        code, lines = self.check(LOCAL_UNITY_CHECK_RESULT=first, FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        recorded = self.read_tested_line(first)
        os.remove(os.path.join(self.root, "requests.txt")) if os.path.exists(os.path.join(self.root, "requests.txt")) else None
        second = os.path.join(self.root, "tested-shortcut.txt")
        code, lines = self.check(LOCAL_UNITY_CHECK_RESULT=second)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("same files as a check that passed", lines[-1])
        line = self.read_tested_line(second)
        self.assertEqual(line["tree"], recorded["tree"])
        self.assertEqual(line["base"], self.base)
        self.assertEqual(line["phases"], recorded["phases"])
        self.assertEqual(line["members"], f"7:{head}")
        # Only the build target was read: no test ran.
        requests = []
        if os.path.exists(os.path.join(self.root, "requests.txt")):
            with open(os.path.join(self.root, "requests.txt"), encoding="utf-8") as f:
                requests = f.read().splitlines()
        self.assertFalse([request for request in requests if request.startswith("command test run")],
                         "the shortcut ran tests")

    def test_shortcut_only_writes_one_tested_line_for_each_kind_of_pass(self):
        # A PR that changes no file Unity reads: the pass covers no phase, and
        # names the tree its merge would make.
        docs = self.pull_request(8, {"docs/a.md": "a\n"})
        none = os.path.join(self.root, "tested-none.txt")
        code, lines = self.shortcut("8", LOCAL_UNITY_CHECK_RESULT=none)
        self.assertEqual(code, 0, "\n".join(lines))
        line = self.read_tested_line(none)
        self.assertEqual(line["tree"], self.merge_tree(self.base, docs))
        self.assertEqual(line["base"], self.base)
        self.assertEqual(line["phases"], "none")
        self.assertEqual(line["members"], f"8:{docs}")
        self.assert_untouched()
        # Two members that need no Unity: one pass, named by their batch tree.
        tools = self.pull_request(11, {"tools/x.txt": "x\n"})
        both = os.path.join(self.root, "tested-both.txt")
        code, lines = self.shortcut("8", "11", LOCAL_UNITY_CHECK_RESULT=both)
        self.assertEqual(code, 0, "\n".join(lines))
        line = self.read_tested_line(both)
        self.assertEqual(line["tree"], self.batch_tree(self.base, docs, tools))
        self.assertEqual(line["phases"], "none")
        self.assertEqual(line["members"], f"8:{docs},11:{tools}")
        self.assert_untouched()

    def test_a_batch_is_answered_from_its_tree_without_running_unity_again(self):
        # R2: after a batch passed, its merged tree is a shortcut of its own,
        # even though no member's own merge with main is that tree.
        head = self.env["FAKE_HEAD"]
        docs = self.pull_request(8, {"docs/a.md": "a\n"})
        first = os.path.join(self.root, "tested-batch-first.txt")
        code, lines = self.check_args("7", "8", LOCAL_UNITY_CHECK_RESULT=first, FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        recorded = self.read_tested_line(first)
        self.assertEqual(recorded["tree"], self.batch_tree(self.base, head, docs))
        os.remove(os.path.join(self.root, "requests.txt")) if os.path.exists(os.path.join(self.root, "requests.txt")) else None
        self.git(self.project, "checkout", "-q", "--", ".")
        second = os.path.join(self.root, "tested-batch-second.txt")
        code, lines = self.shortcut("7", "8", LOCAL_UNITY_CHECK_RESULT=second)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("same files as a check that passed", "\n".join(lines))
        line = self.read_tested_line(second)
        self.assertEqual(line["tree"], recorded["tree"])
        self.assertEqual(line["phases"], recorded["phases"])
        self.assertEqual(line["members"], f"7:{head},8:{docs}")
        self.assertFalse(os.path.exists(os.path.join(self.root, "requests.txt")), "the batch ran Unity again")
        self.assert_untouched()

    def test_a_pass_without_the_result_variable_writes_no_file(self):
        result = os.path.join(self.root, "tested-unset.txt")
        code, lines = self.check()
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertFalse(os.path.exists(result))
        # This tree lists no physics replay test, so the record covers three
        # phases, not the four a tree with one covers.
        with open(os.path.join(self.project, "Logs", "local-unity-check", "passed-trees.txt"), encoding="utf-8") as f:
            record = f.read()
        self.assertIn(self.merge_tree(self.base, self.env["FAKE_HEAD"]), record)
        self.assertIn("phases=editmode,playmode,smoke", record)
        self.assertNotIn("strict-replay", record)

    def test_a_pr_whose_merge_changes_a_file_unity_reads_is_not_skipped(self):
        # GPT-6.2-Astra's review of #504: main moves docs/sample.txt into
        # Assets/, the PR (cut before that) edits docs/sample.txt. Its own diff
        # shows docs/ only, but its merge with main changes Assets/.
        self.git(self.source, "checkout", "-q", "-b", "withdoc", self.base)
        self.write(self.source, "docs/sample.txt", "one\ntwo\nthree\nfour\nfive\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "a doc")
        doc = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.source, "checkout", "-q", "-b", "pr12", doc)
        self.write(self.source, "docs/sample.txt", "one\ntwo\nthree\nfour\nfive, edited\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "edit the doc")
        self.env["FAKE_HEAD_12"] = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.origin, "fetch", "-q", self.source, "pr12:refs/pull/12/head")
        self.hold_lock()
        # On a main without the doc, the PR only changes docs/: skipped.
        self.git(self.origin, "fetch", "-q", self.source, f"{doc}:refs/heads/main")
        code, lines = self.shortcut("12")
        self.assertEqual((code, lines[-1]), (0, "Skipped: the PR changes no file Unity reads"), lines)
        # Main moves the doc into Assets/: its merge edits Assets/sample.txt.
        self.git(self.source, "checkout", "-q", "-b", "moved", doc)
        self.git(self.source, "mv", "docs/sample.txt", "Assets/sample.txt")
        self.git(self.source, "commit", "-q", "-m", "move the doc into Assets/")
        self.git(self.origin, "fetch", "-q", self.source, "+moved:refs/heads/main")
        code, lines = self.shortcut("12")
        self.assertEqual((code, lines[-1]), (10, "needs Unity: 12"), lines)

    def batch_moving_a_doc_into_assets(self):
        """origin/main with docs/sample.cs (not read by Unity there); PR 13
        moves it into Assets/, PR 14 edits it where main has it (adds an
        #error). Alone, #14 changes docs/ only; on the batch, Assets/."""
        self.git(self.source, "checkout", "-q", "-b", "withdoc", self.base)
        self.write(self.source, "docs/sample.cs", "class Sample {}\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "a doc")
        doc = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.origin, "fetch", "-q", self.source, f"+{doc}:refs/heads/main")
        self.git(self.source, "checkout", "-q", "-b", "pr13", doc)
        self.git(self.source, "mv", "docs/sample.cs", "Assets/sample.cs")
        self.git(self.source, "commit", "-q", "-m", "move the doc into Assets/")
        self.env["FAKE_HEAD_13"] = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.source, "checkout", "-q", "-b", "pr14", doc)
        self.write(self.source, "docs/sample.cs", "#error broken\nclass Sample {}\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "edit the doc")
        self.env["FAKE_HEAD_14"] = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.origin, "fetch", "-q", self.source, "pr13:refs/pull/13/head", "pr14:refs/pull/14/head")

    def test_a_batch_member_that_needs_no_unity_alone_is_merged_with_one_that_does(self):
        # GPT-6.2-sol's review of #509, both orders: the edit's merge with main
        # changes docs/ only, the batch has the edited Assets/sample.cs.
        self.batch_moving_a_doc_into_assets()
        self.hold_lock()
        code, lines = self.shortcut("14")
        self.assertEqual((code, lines[-1]), (0, "Skipped: the PR changes no file Unity reads"), lines)
        posted = len(self.posted())
        for order in (("13", "14"), ("14", "13")):
            with self.subTest(order):
                code, lines = self.shortcut(*order)
                self.assertEqual((code, lines[-1]), (10, "needs Unity: " + " ".join(order)), lines)
                self.assertEqual(len(self.posted()), posted, "nothing skipped in the batch")

    def test_a_docs_only_batch_whose_merge_changes_assets_needs_unity(self):
        # P0 of the #597 review, without the member that conflicts with the
        # batch: every member's own diff is docs-only, but the merge of #8 and
        # #9 follows main's rename and changes Assets/x.cs. The shortcut must
        # classify the tree it would accept, not the members' diffs.
        eight, nine, _ = self.docs_rename_batch()
        result = os.path.join(self.root, "tested-rename-batch.txt")
        code, lines = self.shortcut("8", "9")
        self.assertEqual((code, lines[-1]), (10, "needs Unity: 8 9"), lines)
        self.assertEqual(self.posted(), [])
        self.assert_untouched()
        code, lines = self.check_args("8", "9", LOCAL_UNITY_CHECK_RESULT=result, FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        line = self.read_tested_line(result)
        tree = self.batch_tree(self.base, eight, nine)
        self.assertEqual(line["tree"], tree)
        self.assertEqual(line["phases"], "editmode,playmode,strict-replay,smoke")
        self.assertEqual(line["members"], f"8:{eight},9:{nine}")
        # What the shortcut missed in the members' own diffs: the tree has
        # main's Assets/x.cs, with #9's edit carried into it.
        changed = self.git(self.project, "diff", "--name-only", "--no-renames", self.base, tree).splitlines()
        self.assertIn("Assets/x.cs", changed)
        self.assertIn("docs/a", changed)
        self.assertEqual([(head, state) for head, state, _ in self.posted()], [(eight, "success"), (nine, "success")])
        self.assertFalse([description for _, _, description in self.posted() if description.startswith("Skipped")])

    def test_a_docs_only_batch_reports_the_member_that_conflicts_with_it_and_runs_unity(self):
        # The same P0 with #10, on the new main, changing docs/a once more: it
        # conflicts with #8 in the batch but merges with main alone, so it is
        # reported "run alone" and the accepted tree of #8 and #9 still runs
        # Unity because of Assets/x.cs.
        eight, nine, ten = self.docs_rename_batch()
        result = os.path.join(self.root, "tested-rename-batch-10.txt")
        code, lines = self.check_args("8", "9", "10", LOCAL_UNITY_CHECK_RESULT=result, FAKE_REPLAY="1")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("#10 conflicts with the batch in docs/a, run alone", lines)
        line = self.read_tested_line(result)
        self.assertEqual(line["tree"], self.batch_tree(self.base, eight, nine))
        self.assertEqual(line["phases"], "editmode,playmode,strict-replay,smoke")
        self.assertEqual(line["members"], f"8:{eight},9:{nine}")
        self.assertEqual([(head, state) for head, state, _ in self.posted()], [(eight, "success"), (nine, "success")])
        self.assertFalse([head for head, _, _ in self.posted() if head == ten])

    def test_a_docs_only_batch_where_every_member_conflicts_with_main_skips_unity(self):
        # Every member is reported as a conflict with main and none enters
        # the tree: the accepted tree is the base itself (an empty diff), and
        # the shortcut still reports the batch empty without an Editor. An
        # empty diff must not be mistaken for a diff that cannot be read.
        self.git(self.source, "checkout", "-q", "-b", "docsmain", self.base)
        self.write(self.source, "docs/a", "base\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "docs/a")
        doc = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.source, "checkout", "-q", "-b", "docsmain2", doc)
        self.write(self.source, "docs/a", "main\n")
        self.git(self.source, "add", "-A")
        self.git(self.source, "commit", "-q", "-m", "main changed docs/a")
        main = self.git(self.source, "rev-parse", "HEAD")
        self.git(self.origin, "fetch", "-q", self.source, f"+{main}:refs/heads/main")
        self.commit_pr(8, "pr8", {"docs/a": "eight\n"}, self.base)
        self.commit_pr(11, "pr11", {"docs/a": "eleven\n"}, self.base)
        result = os.path.join(self.root, "tested-all-conflict.txt")
        code, lines = self.check_args("8", "11", LOCAL_UNITY_CHECK_RESULT=result)
        self.assertEqual(code, 3, "\n".join(lines))
        self.assertEqual(lines[-1], "BATCH EMPTY, run alone:")
        self.assertEqual([state for _, state, _ in self.posted()], ["failure", "failure"])
        self.assertFalse(os.path.exists(result), "a batch that merged nothing wrote a TESTED line")
        # The shortcut did not check out the base or touch the Editor: the
        # worktree is as the setUp left it and no recompile or test ran.
        self.assertEqual(self.git(self.project, "rev-parse", "HEAD"), self.base)
        self.assertEqual(self.git(self.project, "status", "--porcelain"), "")
        self.assertFalse([r for r in self.requests() if r.startswith(("recompile", "command test run"))])

    def test_a_check_that_lost_its_lock_writes_no_tested_line(self):
        # P2 of the #597 review: the check's shell outlives its lock (its
        # wrapper died, another check took it). Nothing may be posted and no
        # TESTED line may be written: the check used to treat the missing
        # post as success and journal a pass for the members it kept.
        self.pull_request(8, {"docs/a.md": "first\n"})
        self.pull_request(11, {"docs/a.md": "second\n"})
        lock = self.env["RS_EDITOR_LOCK_FILE"]
        fd = os.open(lock, os.O_RDWR | os.O_CREAT, 0o644)
        self.addCleanup(os.close, fd)
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        os.ftruncate(fd, 0)
        os.write(fd, f"{os.getpid()}\n".encode())
        result = os.path.join(self.root, "tested-lock-lost.txt")
        env = dict(self.env, RS_EDITOR_LOCK_HELD=f"{lock}:{os.getpid()}", FAKE_LOSE_LOCK="1",
                   LOCAL_UNITY_CHECK_RESULT=result)
        check = subprocess.Popen(["bash", CHECK, "8", "11", self.project], env=env,
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 60
        while not os.path.exists(os.path.join(self.root, "commit-tree")):
            self.assertLess(time.monotonic(), deadline, "the check never built the docs batch's tree")
            self.assertIsNone(check.poll(), "the check ended before its lock was lost")
            time.sleep(0.05)
        # Another check takes the lock while this one is in commit-tree.
        fcntl.flock(fd, fcntl.LOCK_UN)
        holder = subprocess.Popen([sys.executable, "-I", os.path.join(DIRECTORY, "editor_lock.py"), "--",
                                   "sleep", "60"], env=self.env, start_new_session=True)
        self.addCleanup(holder.wait)
        self.addCleanup(lambda: os.killpg(holder.pid, signal.SIGTERM))
        while True:
            with open(lock, encoding="utf-8") as f:
                held = f.read().strip()
            self.assertLess(time.monotonic(), deadline, "nobody took the lock")
            if held.isdigit() and int(held) != os.getpid():
                break
            time.sleep(0.05)
        with open(os.path.join(self.root, "lock-changed"), "w", encoding="utf-8") as f:
            f.write("changed\n")
        out, _ = check.communicate(timeout=60)
        self.assertNotEqual(check.returncode, 0, out)
        self.assertFalse(os.path.exists(result), "a check without its lock wrote a TESTED line")
        self.assertEqual(self.posted(), [])
        self.assertIn("no longer holds the integration Editor's lock", out)

    def test_a_conflict_status_that_cannot_be_posted_fails_without_a_tested_line(self):
        # P3 of the #597 review: #8 conflicts with main and #9 merges cleanly.
        # GitHub rejects #8's failure status; posting success for #9 and
        # journaling a pass for it alone would certify a batch whose member
        # could not be reported.
        main = self.pull_request(15, {"Assets/A.cs": "main\n"})
        self.git(self.origin, "fetch", "-q", self.source, f"+{main}:refs/heads/main")
        self.pull_request(8, {"Assets/A.cs": "pr\n"})
        self.pull_request(9, {"Assets/C.cs": "c\n"})
        result = os.path.join(self.root, "tested-rejected-conflict.txt")
        code, lines = self.check_args("8", "9", LOCAL_UNITY_CHECK_RESULT=result, FAKE_STATUS_FAIL="failure")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("#8 conflicts with main in Assets/A.cs; its status could not be posted", "\n".join(lines))
        self.assertFalse(os.path.exists(result), "a rejected status post wrote a TESTED line")
        self.assertEqual(self.posted(), [])
        self.assertEqual(self.git(self.project, "rev-parse", "HEAD"), main)
        self.assertFalse([r for r in self.requests() if r.startswith("command test run")],
                         "a rejected status post still ran the tests")

    # The second integration worktree (LOCAL_UNITY_CHECK_PARTNER): the slow
    # physics replays run there, the rest here; statuses once, after both.

    def second_worktree(self, executable=None, version=None):
        """rise-and-swine-int2, a worktree of the integration worktree's
        repository (the merge commit is shared), with its Editor running with
        the environment editor_reset.py gives it."""
        int2 = os.path.join(self.root, "rise-and-swine-int2")
        self.git(self.project, "worktree", "add", "-q", "--detach", int2, "origin/main")
        os.makedirs(os.path.join(int2, "Temp"), exist_ok=True)
        home = os.path.join(int2, "Logs", "home")
        os.makedirs(home)
        if version is None:
            # As the real Editor's command line, -logFile after the project
            # (editor_identity looks for "-projectPath <worktree> ").
            command = '"$1" -c "import time; time.sleep(300)" -batchmode -projectPath "$2" -logFile /dev/null >/dev/null 2>&1 & echo $! >"$3"'
            program = sys.executable
        else:
            # Another Unity Editor: an app whose Info.plist says version.
            app = os.path.join(self.root, "Other", "Unity.app")
            os.makedirs(os.path.join(app, "Contents", "MacOS"))
            program = os.path.join(app, "Contents", "MacOS", "Unity")
            shutil.copyfile("/bin/bash", program)
            os.chmod(program, 0o755)
            with open(os.path.join(app, "Contents", "Info.plist"), "w", encoding="utf-8") as f:
                f.write('<?xml version="1.0" encoding="UTF-8"?>\n<plist version="1.0"><dict>'
                        f'<key>CFBundleVersion</key><string>{version}</string></dict></plist>\n')
            command = '"$1" -c "sleep 300; :" -batchmode -projectPath "$2" -logFile /dev/null >/dev/null 2>&1 & echo $! >"$3"'
        subprocess.run(["bash", "-c", command, "bash", program, int2, int2 + ".editor.pid"],
                       check=True, env=dict(self.env, CFFIXED_USER_HOME=home, RS_SIM_PORT="47612"))
        def stop():
            with open(int2 + ".editor.pid", encoding="utf-8") as f:
                try:
                    os.kill(int(f.read()), signal.SIGKILL)
                except ProcessLookupError:
                    pass
        self.addCleanup(stop)
        self.env.update(FAKE_INT2=int2, LOCAL_UNITY_CHECK_PARTNER=int2, FAKE_REPLAY="1")
        return int2

    def ran(self):
        path = os.path.join(self.root, "ran.txt")
        if not os.path.exists(path):
            return []
        with open(path, encoding="utf-8") as f:
            return [tuple(line.split()) for line in f.read().splitlines()]

    def test_the_second_worktree_runs_the_replays_and_both_halves_pass(self):
        int2 = self.second_worktree()
        code, lines = self.check()
        self.assertEqual(code, 0, "\n".join(lines))
        ran = self.ran()
        self.assertIn((int2, "C.ReplayTest"), ran)
        self.assertNotIn((self.project, "C.ReplayTest"), ran)
        self.assertIn((self.project, "A.EditTest"), ran)
        self.assertIn((self.project, "B.PlayTest"), ran)
        self.assertNotIn((int2, "A.EditTest"), ran)
        # Posted once, here, after both halves.
        self.assertEqual([state for state, _ in self.statuses()], ["pending", "success"])
        self.assertIn("2 editor tests passed", self.statuses()[-1][1])
        self.assert_worktree_back_on_main()
        self.assertEqual(self.git(int2, "rev-parse", "HEAD"), self.base)

    def test_a_request_the_second_worktree_retried_is_named_in_the_status(self):
        # #545 after #518: the second worktree's requests go through
        # with_one_reload_retry as this run's do, judged on that worktree's
        # own Editor log; the retry is said in the check's status as if it
        # had run here.
        int2 = self.second_worktree()
        log = os.path.join(self.root, "rs-logs", "int2-editor.log")
        os.makedirs(os.path.dirname(log), exist_ok=True)
        with open(log, "w", encoding="utf-8") as f:
            f.write("Date: 2026-12-11T02:00:00Z\n")
        with open(os.path.join(self.root, "reload-flake.log"), "w", encoding="utf-8") as f:
            f.write(test_reload_flake.run(test_reload_flake.reload(test_reload_flake.PIPELINE_ACCEPT_ERROR)))
        with open(os.path.join(self.root, "reload-flake.json"), "w", encoding="utf-8") as f:
            json.dump(test_reload_flake.status(test_reload_flake.failed("C.ReplayTest")), f)
        code, lines = self.check(FAKE_RELOAD_FLAKE_REPLAY=int2)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertEqual(self.ran().count((int2, "C.ReplayTest")), 2)
        self.assertNotIn((self.project, "C.ReplayTest"), self.ran())
        state, description = self.statuses()[-1]
        self.assertEqual(state, "success")
        self.assertTrue(description.startswith("1 request(s) retried once after Unity's pipeline reload error"), description)

    def test_a_replay_that_fails_in_the_second_worktree_fails_the_check(self):
        int2 = self.second_worktree()
        code, lines = self.check(FAKE_FAIL_REPLAY=int2)
        self.assertEqual(code, 1, "\n".join(lines))
        state, description = self.statuses()[-1]
        self.assertEqual(state, "failure")
        self.assertIn("(in the second worktree)", description)
        self.assertNotIn((self.project, "C.ReplayTest"), self.ran(), "a test failure is not run again here")

    def test_without_the_second_worktree_every_test_runs_here(self):
        self.second_worktree()
        code, lines = self.check(LOCAL_UNITY_CHECK_PARTNER=os.path.join(self.root, "rise-and-swine-int3"))
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())
        self.assertIn("No second integration worktree at", "\n".join(lines))
        self.assertEqual([state for state, _ in self.statuses()], ["pending", "success"])

    def test_a_second_worktree_with_another_build_target_has_its_half_run_here(self):
        int2 = self.second_worktree()
        code, lines = self.check(FAKE_TARGET2="iOS")
        self.assertEqual(code, 0, "\n".join(lines))
        # Found before its tests run (GPT-6.2-sol's review of #509): no
        # result, not a test failure.
        self.assertIn("has build target iOS, not StandaloneOSX): its half runs here", "\n".join(lines))
        self.assertNotIn((int2, "C.ReplayTest"), self.ran())
        self.assertIn((self.project, "C.ReplayTest"), self.ran())
        self.assertEqual([state for state, _ in self.statuses()], ["pending", "success"])

    def test_a_second_worktree_that_tested_another_tree_has_its_half_run_here(self):
        int2 = self.second_worktree()
        code, lines = self.check(FAKE_TREE2="0" * 40)
        self.assertEqual(code, 0, "\n".join(lines))
        # Seen as soon as its scripts do not match the tree it reports, before
        # its tests; or else when its result names the other tree.
        self.assertIn("its half runs here", "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())
        self.assertEqual([state for state, _ in self.statuses()], ["pending", "success"])

    def test_a_check_stopped_while_the_second_worktree_works_stops_it_and_both_are_put_back(self):
        # Through editor_lock.py, as run-check.sh's timeout does: the second
        # worktree's half is waited for, puts its worktree back, and gives
        # its lock up; nothing of either runs on.
        int2 = self.second_worktree()
        check = subprocess.Popen([sys.executable, "-I", os.path.join(DIRECTORY, "editor_lock.py"), "--", "bash", CHECK, "7",
                                  self.project], env=dict(self.env, FAKE_SLOW_RECOMPILE="1"),
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, start_new_session=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 60
        while len(subprocess.run(["pgrep", "-f", self.sleep("66.5")], capture_output=True, text=True).stdout.split()) < 2:
            self.assertLess(time.monotonic(), deadline, "both recompiles never started")
            self.assertIsNone(check.poll(), "the check ended early")
            time.sleep(0.1)
        os.kill(check.pid, signal.SIGTERM)
        out, _ = check.communicate(timeout=120)
        self.assertEqual(check.returncode, 143, out)
        self.assertFalse(self.running(self.sleep("66.5")), "a recompile still runs after the check exited")
        self.assertEqual(self.git(int2, "rev-parse", "HEAD"), self.base)
        self.assertEqual(self.git(self.project, "rev-parse", "HEAD"), self.base)
        status = subprocess.run([sys.executable, "-I", os.path.join(DIRECTORY, "editor_lock.py"), "--worktree", int2, "--status"],
                                env=self.env, capture_output=True, text=True).stdout
        self.assertIn("holder: none", status)

    def test_a_second_worktree_whose_build_target_is_unknown_has_its_half_run_here(self):
        # Unknown on both sides is no match (GPT-6.2-sol's review of #509).
        int2 = self.second_worktree()
        code, lines = self.check(FAKE_TARGET2="", FAKE_TARGET1="")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("its half runs here", "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())
        self.assertIn("build target is unknown: the trees that passed are not recorded", "\n".join(lines))

    def test_a_second_worktree_that_did_not_recompile_has_its_half_run_here(self):
        # GPT-6.2-sol's review of #509: an Editor that refused the recompile
        # answered with the last compile's success.
        int2 = self.second_worktree()
        for switch in ("FAKE_RECOMPILE_REFUSED", "FAKE_UNSETTLED", "FAKE_OTHER_SCRIPTS"):
            with self.subTest(switch):
                os.remove(os.path.join(self.root, "ran.txt")) if os.path.exists(os.path.join(self.root, "ran.txt")) else None
                code, lines = self.check(LOCAL_UNITY_CHECK_FORCE="1", **{switch: int2})
                self.assertEqual(code, 0, "\n".join(lines))
                self.assertIn("its half runs here", "\n".join(lines))
                self.assertNotIn((int2, "C.ReplayTest"), self.ran())
                self.assertIn((self.project, "C.ReplayTest"), self.ran())

    def test_a_check_whose_own_editor_did_not_recompile_fails(self):
        for switch, text in (("FAKE_RECOMPILE_REFUSED", "The Editor did not confirm a compile of this checkout (it answered nothing"),
                             ("FAKE_UNSETTLED", "The Editor did not confirm a compile of this checkout (it answered compiling"),
                             ("FAKE_OTHER_SCRIPTS", "The Editor's assemblies are not built from this checkout's scripts")):
            with self.subTest(switch):
                code, lines = self.check(LOCAL_UNITY_CHECK_FORCE="1", **{switch: self.project})
                self.assertEqual(code, 1, "\n".join(lines))
                self.assertIn(text, self.statuses()[-1][1])

    def test_a_recompile_whose_cli_loses_the_editor_passes(self):
        # 12-10, after #509 merged: the CLI exits 12 ("no Pipeline instance")
        # when the domain reload after a compile takes the Editor's
        # descriptor away, so its exit code says nothing about the compile.
        # Unity's own answers decide, in either worktree; and a CLI that
        # finds no Editor before it asks leaves the compile to the request
        # that confirms it.
        int2 = self.second_worktree()
        for switch, worktree in (("FAKE_LOSES_EDITOR", self.project), ("FAKE_LOSES_EDITOR", int2),
                                 ("FAKE_LOST_BEFORE", self.project), ("FAKE_LOST_BEFORE", int2)):
            with self.subTest(switch=switch, worktree=worktree):
                os.remove(os.path.join(self.root, "ran.txt")) if os.path.exists(os.path.join(self.root, "ran.txt")) else None
                code, lines = self.check(LOCAL_UNITY_CHECK_FORCE="1", **{switch: worktree})
                self.assertEqual(code, 0, "\n".join(lines))
                self.assertNotIn("its half runs here", "\n".join(lines))
                self.assertIn((int2, "C.ReplayTest"), self.ran())
                self.assertEqual(self.statuses()[-1][0], "success")

    def test_scripts_back_at_the_content_the_editor_built_pass(self):
        # 12-10, after #509 merged: a PR checked in a batch and then alone
        # has its scripts written again with the content each Editor built
        # them from, and Unity leaves the assemblies as they were. A script
        # is then newer than its assembly, which is up to date: the file
        # times compiled-scripts.eval compared failed every such check.
        int2 = self.second_worktree()
        code, lines = self.check()
        self.assertEqual(code, 0, "\n".join(lines))
        time.sleep(1.1)
        os.remove(os.path.join(self.root, "ran.txt"))
        assemblies = {worktree: os.path.getmtime(os.path.join(worktree, "Library", "ScriptAssemblies", "Assembly-CSharp.dll"))
                      for worktree in (self.project, int2)}
        code, lines = self.check(LOCAL_UNITY_CHECK_FORCE="1")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertNotIn("its half runs here", "\n".join(lines))
        self.assertIn((int2, "C.ReplayTest"), self.ran())
        self.assertIn((self.project, "A.EditTest"), self.ran())
        for worktree, built in assemblies.items():
            # The case itself: the stand-in Editor did not write the assembly
            # again, after the checkout had written B.cs (main has none).
            self.assertEqual(os.path.getmtime(os.path.join(worktree, "Library", "ScriptAssemblies", "Assembly-CSharp.dll")), built)

    def test_a_replay_that_is_only_skipped_in_the_second_worktree_fails_the_check(self):
        # GPT-6.2-sol's review of #509: its results go through the same
        # "every planned test Passed" check (#506) as this run's.
        int2 = self.second_worktree()
        code, lines = self.check(FAKE_SKIP_REPLAY=int2)
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertIn("did not pass: C.ReplayTest (Skipped", self.statuses()[-1][1])

    def test_a_test_request_the_second_worktree_refuses_has_its_half_run_here(self):
        int2 = self.second_worktree()
        code, lines = self.check(FAKE_REFUSE_RUN=int2)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("its half runs here", "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())

    def test_a_second_worktree_with_another_editor_has_its_half_run_here(self):
        # DeepSeek's review of #509: the Editors' identities (version and
        # executable) must be the same, not only the tree and the target.
        int2 = self.second_worktree(version="7000.0.0a1")
        code, lines = self.check()
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("The second worktree ran another Editor (7000.0.0a1", "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())

    def test_a_main_check_never_takes_the_same_files_shortcut(self):
        # DeepSeek's review of #509: main selects every phase, and a record of
        # its tree may come from a PR alone that selected fewer.
        code, lines = self.check_args("main")
        self.assertEqual(code, 0, "\n".join(lines))
        os.remove(os.path.join(self.root, "ran.txt"))
        code, lines = self.check_args("main")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertNotIn("same files as a check that passed", "\n".join(lines).lower())
        self.assertIn((self.project, "A.EditTest"), self.ran())

    def test_a_second_signal_ends_the_second_worktrees_half_too(self):
        # DeepSeek's review of #509: the exit handler's KILL spared that half,
        # which then kept its lock and could still write a result.
        int2 = self.second_worktree()
        check = subprocess.Popen(["bash", CHECK, "7", self.project], env=dict(self.env, FAKE_SLOW_RECOMPILE="1"),
                                 stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, start_new_session=True)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 60
        while len(subprocess.run(["pgrep", "-f", self.sleep("66.5")], capture_output=True, text=True).stdout.split()) < 2:
            self.assertLess(time.monotonic(), deadline, "both recompiles never started")
            time.sleep(0.1)
        with open(os.path.join(self.root, "slow-exit"), "w", encoding="utf-8") as f:
            f.write(int2)
        inner = subprocess.run(["pgrep", "-P", str(check.pid)], capture_output=True, text=True).stdout.split()
        target = int(inner[0]) if inner else check.pid
        os.kill(target, signal.SIGTERM)
        time.sleep(2)
        os.kill(target, signal.SIGTERM)
        check.communicate(timeout=60)
        # Gone when the check is: it no longer holds that worktree's lock.
        status = subprocess.run([sys.executable, "-I", os.path.join(DIRECTORY, "editor_lock.py"), "--worktree", int2, "--status"],
                                env=self.env, capture_output=True, text=True).stdout
        self.assertIn("holder: none", status, "the second worktree's half still runs after the check exited")

    def lock_status(self, worktree):
        return subprocess.run([sys.executable, "-I", os.path.join(DIRECTORY, "editor_lock.py"), "--worktree", worktree, "--status"],
                              env=self.env, capture_output=True, text=True).stdout

    def test_the_second_worktrees_half_ends_when_the_check_is_killed_outright(self):
        # GPT-6.2-sol's review of #509 (round 3): a SIGKILL never runs the
        # check's exit handler, which is what signals that half; it ran on in
        # its own process group, holding that worktree's lock.
        int2 = self.second_worktree()
        check = subprocess.Popen(["bash", CHECK, "7", self.project], env=dict(
            self.env, FAKE_SLOW_RECOMPILE="1", LOCAL_UNITY_CHECK_WATCH_SECONDS="0.5"),
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, start_new_session=True)
        self.addCleanup(lambda: subprocess.run(["pkill", "-f", self.sleep("66.5")]))
        self.addCleanup(check.stdout.close)
        self.addCleanup(check.wait)
        self.addCleanup(check.kill)
        deadline = time.monotonic() + 60
        while len(subprocess.run(["pgrep", "-f", self.sleep("66.5")], capture_output=True, text=True).stdout.split()) < 2:
            self.assertLess(time.monotonic(), deadline, "both recompiles never started")
            time.sleep(0.1)
        self.assertIn("holder: pid", self.lock_status(int2))
        # The check itself (editor_lock.py's child), then its lock helper.
        inner = subprocess.run(["pgrep", "-P", str(check.pid)], capture_output=True, text=True).stdout.split()
        self.assertEqual(len(inner), 1, inner)
        os.kill(int(inner[0]), signal.SIGKILL)
        os.kill(check.pid, signal.SIGKILL)
        deadline = time.monotonic() + 40
        while "holder: none" not in self.lock_status(int2):
            self.assertLess(time.monotonic(), deadline, "the second worktree's half still holds its lock")
            time.sleep(0.5)
        self.assertEqual(self.git(int2, "rev-parse", "HEAD"), self.base, "that half put its worktree back")
        with open(os.path.join(self.project, "Logs", "local-unity-check", "partner.log"), encoding="utf-8") as f:
            self.assertIn("The check that started this half is gone: stopping", f.read())

    def test_a_second_worktree_whose_setup_takes_too_long_has_its_half_run_here(self):
        # GPT-6.2-sol's review of #509 (round 3): its setup (here a recompile
        # that does not end) has a time limit of its own.
        int2 = self.second_worktree()
        code, lines = self.check(FAKE_SLOW_RECOMPILE=int2, LOCAL_UNITY_CHECK_PART_SETUP_SECONDS="3",
                                 LOCAL_UNITY_CHECK_WATCH_SECONDS="0.5")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("The second worktree gave no result", "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())
        self.assertNotIn((int2, "C.ReplayTest"), self.ran())
        with open(os.path.join(self.project, "Logs", "local-unity-check", "partner.log"), encoding="utf-8") as f:
            self.assertIn("This half did not reach its tests within 3 s: stopping", f.read())
        self.assertFalse(self.running(self.sleep("66.5")), "its recompile still runs")
        self.assertIn("holder: none", self.lock_status(int2))

    def test_a_failing_half_from_another_editor_is_run_here_not_taken(self):
        # GPT-6.2-sol's review of #509: the Editor is compared on a failure
        # too; a test that failed in another Editor says nothing of the PRs.
        int2 = self.second_worktree(version="7000.0.0a1")
        code, lines = self.check(FAKE_FAIL_REPLAY=int2)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("The second worktree gave no result", "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())

    def test_a_second_worktree_held_by_someone_else_has_its_half_run_here(self):
        int2 = self.second_worktree()
        holder = subprocess.Popen([sys.executable, "-I", os.path.join(DIRECTORY, "editor_lock.py"), "--worktree", int2, "--",
                                   "sleep", "60"], env=self.env, start_new_session=True)
        self.addCleanup(holder.wait)
        self.addCleanup(lambda: os.killpg(holder.pid, signal.SIGTERM))
        time.sleep(1)
        code, lines = self.check(LOCAL_UNITY_CHECK_PARTNER_WAIT="1")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertIn("The second worktree gave no result", "\n".join(lines))
        self.assertIn((self.project, "C.ReplayTest"), self.ran())
        self.assertNotIn((int2, "C.ReplayTest"), self.ran())

    def test_a_main_check_posts_on_the_commit_it_tested_when_main_moves(self):
        # GPT-6.2-sol's review of #509: main moved after the check read it;
        # the pass was recorded for the new tree, the status put on the old
        # commit. Now both are the commit read first.
        moved = self.pull_request(15, {"Assets/M.cs": "m\n"})
        result = os.path.join(self.root, "tested-main-moved.txt")
        code, lines = self.check_args("main", FAKE_MAIN_MOVES_TO=moved, FAKE_ORIGIN=self.origin,
                                      LOCAL_UNITY_CHECK_RESULT=result)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertTrue(os.path.exists(os.path.join(self.root, "main-moved")), "the hook never moved main")
        self.assertEqual(self.git(self.origin, "rev-parse", "main"), moved)
        with open(os.path.join(self.root, "statuses.txt"), encoding="utf-8") as f:
            self.assertTrue(all(line.startswith(self.base + " ") for line in f.read().splitlines()))
        line = self.read_tested_line(result)
        self.assertEqual(line["base"], self.base)
        self.assertEqual(line["tree"], self.git(self.project, "rev-parse", self.base + "^{tree}"))
        with open(os.path.join(self.project, "Logs", "local-unity-check", "passed-trees.txt"), encoding="utf-8") as f:
            self.assertEqual(f.read().split()[0], line["tree"])

    def test_a_pr_check_keeps_the_main_it_read_when_main_moves(self):
        # The commit read first is the TESTED line's base, even when main
        # moves while the PR's head is fetched: the merge and the record stay
        # on the base the queue read before the take.
        moved = self.pull_request(15, {"Assets/M.cs": "m\n"})
        head = self.env["FAKE_HEAD"]
        result = os.path.join(self.root, "tested-pr-moved.txt")
        code, lines = self.check(LOCAL_UNITY_CHECK_RESULT=result, FAKE_MAIN_MOVES_ON="refs/pull/7/head",
                                 FAKE_MAIN_MOVES_TO=moved, FAKE_ORIGIN=self.origin)
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertTrue(os.path.exists(os.path.join(self.root, "main-moved")), "the hook never moved main")
        self.assertEqual(self.git(self.origin, "rev-parse", "main"), moved)
        line = self.read_tested_line(result)
        self.assertEqual(line["base"], self.base)
        self.assertEqual(line["tree"], self.merge_tree(self.base, head))
        self.assertEqual(line["members"], f"7:{head}")
        self.assertEqual(self.posted()[-1][:2], (head, "success"))
        self.assert_worktree_back_on_main()

    def test_a_single_pr_whose_main_fetch_fails_posts_the_reason(self):
        # P3 of the #595 review: the pinned base made this exit 1 without a
        # status; a lone PR fails with the fetch as its reason, as before.
        code, lines = self.check(FAKE_FAIL_FETCH="1")
        self.assertEqual(code, 1, "\n".join(lines))
        self.assertEqual(lines[-1], "FAILED: could not fetch origin/main")
        self.assertEqual(self.statuses(), [["failure", "could not fetch origin/main"]])
        self.assert_no_tests_ran()

    def test_a_batch_whose_main_fetch_fails_is_reported_as_a_batch_failure(self):
        # A batch's fetch failure is no PR's test result: exit 2 with the
        # members to run alone, as a failed batch, and no status.
        self.pull_request(8, {"docs/a.md": "a\n"})
        code, lines = self.check_args("7", "8", FAKE_FAIL_FETCH="1")
        self.assertEqual(code, 2, "\n".join(lines))
        self.assertEqual(lines[-1], "BATCH FAILED, run alone: #7 #8")
        self.assertEqual(self.posted(), [])
        self.assert_no_tests_ran()

    def test_main_itself_is_checked_with_its_status_on_its_head(self):
        code, lines = self.check_args("main")
        self.assertEqual(code, 0, "\n".join(lines))
        self.assertEqual([state for state, _ in self.statuses()], ["pending", "success"])
        with open(os.path.join(self.root, "statuses.txt"), encoding="utf-8") as f:
            self.assertTrue(all(line.startswith(self.base + " ") for line in f.read().splitlines()))


if __name__ == "__main__":
    unittest.main()
