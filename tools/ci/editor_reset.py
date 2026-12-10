#!/usr/bin/env python3
"""Makes sure the integration Editor does nothing before the lock holder uses it.

Usage:
    python3 -I tools/ci/editor_reset.py [--fresh-after-reloads N] <project folder>
    python3 -I tools/ci/editor_reset.py --alive <project folder>

Run under the integration Editor's lock (tools/ci/editor_lock.py), right
after taking it and before any work on the Editor or its worktree:
tools/ci/local-unity-check.sh and tools/screenshots/capture.py --editor do.
Whatever an earlier holder left running (a test it did not cancel, Play
mode, an Editor that hangs) cannot then overlap with this holder's work,
however that holder ended. Releasing the lock cannot promise as much: the
Editor is a separate, long-lived process.

The Editor is idle when it answers both status requests: the test runner
reports a finished run ("completed" or "error"), "no_tests", or no run at
all, whatever the exit code; and the Editor is "ready" with Play mode
"stopped". "cancelled" is not idle: the status is written when the cancel is
asked for, and the test framework then tears the run down over several
frames and restores the scenes. When it is not idle, this cancels a running
test and stops Play mode, and waits RS_EDITOR_RESET_POLLS polls (default 24,
5 s apart) for an explicit finished state. When it
is still not idle, or answers nothing, or no Editor has the project open, it
terminates the Editor that has the project open (TERM, then KILL) and starts
a fresh batch-mode one the way ~/rs-logs/run-check.sh does, and waits until
it is ready and idle. Exits 0 when the Editor is idle, 1 otherwise.

With --fresh-after-reloads N, an idle Editor whose log shows N or more
domain reloads is replaced too: asked to quit (EditorApplication.Exit), then
terminated if it has not quit within RS_EDITOR_QUIT_WAIT seconds (default
120), and a fresh one started. Every reload takes longer than the one
before in a long-lived Editor (the integration Editor, 2026-12-06: 1.7, 3.1,
6.4, 13.3 and 25.1 minutes for each successive hundred), and one local
check makes about 125 (each physics replay batch enters and leaves Play
mode), so a check in an old Editor spent half its time reloading. A fresh
Editor starts in under a minute on its warm Library. The count is read from
the Editor's log (RS_EDITOR_LOG), which a start rotates.

The project is its real path: a symlink to it (the merge queue's
/private/tmp/rise-and-swine-int) is resolved first. A running process has
the project open when its `-projectPath` is the same directory
(os.path.samefile: a symlink or another spelling on a case-insensitive
volume is the same). A second Editor on the same project (and its Library)
is never started: one starts only when no process has the project open. A
process that may or may not have it open (see opens_project) stops the
reset, with nothing signalled or started.

With --alive, nothing is reset and no lock is needed: it exits 0 while an
Editor has the project open, 1 when none has (the Editor crashed or was
killed), 2 when that cannot be told: the process list could not be read, or
a process may or may not have the project open (see opens_project). Only
the Editor itself counts, not its import workers (AssetImportWorker, started
with -parentPid), which can outlive it. The local check's waits ask it
between polls (tools/ci/unity-test-run.sh, editor_gone), so a dead Editor
ends them at once instead of at their time limit.

Each integration worktree has its own lock (editor_lock.py): the reset
must run under the lock of the folder it resets, the first integration
worktree's for any folder not named rise-and-swine-int<N>. The Editor of a
worktree named rise-and-swine-int<N> starts with its own user folder,
<worktree>/Logs/home (CFFIXED_USER_HOME, see user_home), and its own SimHost
port (RS_SIM_PORT), so two checks at once share neither the game's save
folder nor the port; one running without them is replaced.

RS_UNITY_EDITOR (the Editor executable; default: the Hub's Editor for the
project's ProjectSettings/ProjectVersion.txt), RS_EDITOR_LOG (default
~/rs-logs/int-editor.log, or ~/rs-logs/int<N>-editor.log for the merge
queue's worktree rise-and-swine-int<N>; the old one kept as .prev.log),
RS_EDITOR_RESTART_LOG (default ~/rs-logs/editor-restarts.log),
RS_EDITOR_RESET_SECONDS, RS_EDITOR_KILL_WAIT and RS_EDITOR_START_TIMEOUT
change the rest (tests).
"""

import json
import os
import re
import signal
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import editor_lock  # noqa: E402


def env_number(name, default):
    return float(os.environ.get(name, default))


def unity(project, *args, timeout=60):
    """Runs the unity CLI on the project; (exit code, stdout, stderr), and
    (None, "", "") when it does not return in time."""
    try:
        result = subprocess.run(["unity", *args, "--project-path", project, "--no-banner"],
                                capture_output=True, text=True, timeout=timeout)
    except subprocess.TimeoutExpired:
        return None, "", ""
    return result.returncode, result.stdout.strip(), result.stderr.strip()


def parse(text):
    try:
        return json.loads(text) if text else None
    except ValueError:
        return None


IDLE_STATUSES = ("completed", "error", "no_tests")


def test_runner_state(project):
    """"idle", "running" (or any other unfinished status, "cancelled"
    included), or None when the Editor does not answer."""
    code, out, err = unity(project, "command", "test", "status", "--format", "json")
    status = parse(out)
    if isinstance(status, dict):
        state = status.get("status")
        return "idle" if state is None or state in IDLE_STATUSES else state
    if out == "null":
        return "idle"
    # The pipeline answers "no run" and some failures with an error and a
    # non-zero exit code; those are answers too.
    if code is not None and re.search(r"\b(no_tests|no test run)\b", out + " " + err, re.IGNORECASE):
        return "idle"
    return None


def editor_state(project):
    code, out, _ = unity(project, "command", "editor", "status", "--format", "json")
    status = parse(out)
    return status if isinstance(status, dict) else None


def is_idle(project):
    if not editor_processes(project):
        return False
    runner = test_runner_state(project)
    editor = editor_state(project)
    return runner == "idle" and editor is not None and editor.get("status") == "ready" and editor.get("playMode") == "stopped"


# A -projectPath option (Unity takes options in any case; the Hub writes
# -projectpath) and where its argument starts.
PROJECT_OPTION = re.compile(r"(?:^|\s)-projectPath\s+", re.IGNORECASE)


class UnclearProcess(Exception):
    """A process may or may not have the project open: it is neither
    signalled nor ignored, and the reset stops."""


def project_arguments(command):
    """Every way a -projectPath argument in the command line could end. ps
    joins the arguments with spaces, so a path that contains " -" (a
    checkout called "int -backup") cannot be told from the next option: each
    " -" after the option is a possible end, and so is the end of the line."""
    for option in PROJECT_OPTION.finditer(command):
        rest = command[option.end():]
        cuts = [i for i in range(len(rest)) if rest.startswith(" -", i)] + [len(rest)]
        yield [rest[:cut] for cut in cuts]


def opens_project(command, project):
    """Whether the process has the project open, by file identity
    (os.path.samefile), so a symlink, or another spelling on a case-insensitive
    volume, is the same project. Only possible ends that are existing
    directories count. Raises UnclearProcess when one of them is the project
    and another is a different directory."""
    found = False
    for candidates in project_arguments(command):
        folders = [c for c in candidates if os.path.isabs(c) and os.path.isdir(c)]
        ours = [c for c in folders if os.path.samefile(c, project)]
        if ours and len(ours) < len(folders):
            raise UnclearProcess("cannot tell which folder this process has open: %s" % command)
        found = found or bool(ours)
    return found


class ProbeError(Exception):
    """The process list could not be read."""


# An import worker's options: the Editor starts each one with its own name
# and its PID.
IMPORT_WORKER = re.compile(r"(?:^|\s)-(?:name\s+AssetImportWorker|parentPid\s)", re.IGNORECASE)


def editor_processes(project, editor_only=False):
    """The processes that have the project open: the Editor and its import
    workers, or with editor_only the Editor alone. A process whose
    -projectPath is no existing directory that is the project is never
    counted, so never signalled. Raises ProbeError when ps fails."""
    if not os.path.isdir(project):
        return []
    try:
        result = subprocess.run(["ps", "-A", "-ww", "-o", "pid=,command="], capture_output=True, text=True)
    except OSError as error:
        raise ProbeError("ps could not be started: %s" % error)
    if result.returncode != 0 or not result.stdout.strip():
        raise ProbeError("ps exited with %d: %s" % (result.returncode, result.stderr.strip()))
    pids = []
    for line in result.stdout.splitlines():
        pid, _, command = line.strip().partition(" ")
        if editor_only and IMPORT_WORKER.search(command):
            continue
        if pid.isdigit() and int(pid) != os.getpid() and opens_project(command, project):
            pids.append(int(pid))
    return pids


def terminate(project):
    wait = env_number("RS_EDITOR_KILL_WAIT", 60)
    for sig, grace in ((signal.SIGTERM, wait), (signal.SIGKILL, 10)):
        for pid in editor_processes(project):
            try:
                os.kill(pid, sig)
            except ProcessLookupError:
                pass
        deadline = time.monotonic() + grace
        while time.monotonic() < deadline:
            if not editor_processes(project):
                return True
            time.sleep(0.5)
    return not editor_processes(project)


def editor_executable(project):
    """The Editor to start: RS_UNITY_EDITOR, an executable or a Unity.app
    bundle (the path the Hub shows), or the Hub's Editor for the project's
    version."""
    configured = os.environ.get("RS_UNITY_EDITOR")
    if configured:
        if configured.rstrip("/").endswith(".app") and os.path.isdir(configured):
            return os.path.join(configured, "Contents", "MacOS", "Unity")
        return configured
    with open(os.path.join(project, "ProjectSettings", "ProjectVersion.txt"), encoding="utf-8") as f:
        version = re.search(r"^m_EditorVersion:\s*(\S+)", f.read(), re.MULTILINE).group(1)
    return "/Applications/Unity/Hub/Editor/%s/Unity.app/Contents/MacOS/Unity" % version


def editor_log(project):
    """The log the Editor of the project writes: one per integration
    worktree, so a reset counts its own Editor's reloads and rotates its
    own log."""
    configured = os.environ.get("RS_EDITOR_LOG")
    if configured:
        return os.path.expanduser(configured)
    number = editor_lock.worktree_number(project)
    return os.path.expanduser("~/rs-logs/int%s-editor.log" % (number or ""))


def user_home(project):
    """The user folder the Editor of a further integration worktree runs with
    (CFFIXED_USER_HOME), or None for the first one and any other folder.

    Every Editor of the project otherwise shares ~/Library/Application
    Support/NewbieXvwu/Rise and Swine (Application.persistentDataPath): the
    saves and settings tests and the smoke test write, and the TestResults.xml
    of every test run. Two checks at once then see each other's files
    (12-10: PhysicsReplayTests.SimHostInvariance failed in the second worktree
    on the first one's TestResults.xml). macOS takes the home folder from
    CFFIXED_USER_HOME, so persistentDataPath and Unity's per-user caches move
    into the worktree's Logs/ (kept by its reset, ignored by git); HOME, the
    licence and PlayerPrefs (cfprefsd) stay the user's."""
    if editor_lock.worktree_number(project) is None:
        return None
    return os.path.join(project, "Logs", "home")


# The port the physics replay tests' SimHost listens on (RS_SIM_PORT; the
# tests' default is 47610). Two checks at once both bound the default (12-10:
# SimHostInvariance failed with "Address already in use"), so the Editor of
# rise-and-swine-int<N> gets 47610 + N.
SIM_PORT_BASE = 47610


def own_environment(project):
    """What the Editor of the project must have in its environment on top of
    the caller's: nothing for the first integration worktree."""
    number = editor_lock.worktree_number(project)
    if number is None:
        return {}
    return {"CFFIXED_USER_HOME": user_home(project), "RS_SIM_PORT": str(SIM_PORT_BASE + int(number))}


def editor_environment(project):
    env = dict(os.environ)
    own = own_environment(project)
    for name in ("CFFIXED_USER_HOME", "RS_SIM_PORT"):
        env.pop(name, None)
    env.update(own)
    if "CFFIXED_USER_HOME" in own:
        os.makedirs(own["CFFIXED_USER_HOME"], exist_ok=True)
    return env


def note(line):
    print("editor_reset: " + line, file=sys.stderr, flush=True)
    log = os.path.expanduser(os.environ.get("RS_EDITOR_RESTART_LOG", "~/rs-logs/editor-restarts.log"))
    try:
        with open(log, "a", encoding="utf-8") as f:
            f.write("%s %s\n" % (time.strftime("%Y-%m-%d %H:%M:%S"), line))
    except OSError:
        pass


def open_elsewhere(project, before):
    others = editor_processes(project)
    if others:
        note("not %s for %s: process %s has it open" % (before, project, ", ".join(map(str, others))))
    return bool(others)


def start(project):
    """Starts a batch-mode Editor on the project; False, starting nothing,
    while any process still has the project open.

    The project is looked at again right before the old Editor's files are
    deleted and right before the launch. An Editor started outside the
    lock (the Hub, by hand) between the last look and the launch is not
    seen; only scripts that hold the lock start Editors on the integration
    worktree, so that window is accepted.

    An executable that is not there starts nothing and changes nothing, and
    an Editor that exits while it is waited for ends the wait: both return
    False at once. The launch below cannot report either itself (the shell
    that starts the Editor in the background has exited by then), and the
    wait for the Editor would otherwise last RS_EDITOR_START_TIMEOUT
    (GPT's review of #352)."""
    executable = editor_executable(project)
    if not (os.path.isfile(executable) and os.access(executable, os.X_OK)):
        note("cannot start an Editor for %s: %s is no executable file" % (project, executable))
        return False
    if open_elsewhere(project, "deleting the old Editor's lock file"):
        return False
    # The old Editor is gone: its lock file, and the test runner's request
    # and status files, which a fresh Editor would otherwise report as a
    # running or cancelled run.
    for name in ("UnityLockfile", "pipeline_test_status.json", "pipeline_test_request.json", "pipeline_test_partial.json"):
        path = os.path.join(project, "Temp", name)
        if os.path.exists(path):
            os.remove(path)
    log = editor_log(project)
    if os.path.exists(log):
        os.replace(log, log[:-len(".log")] + ".prev.log" if log.endswith(".log") else log + ".prev")
    if open_elsewhere(project, "starting a second Editor"):
        return False
    # Its own session, and not this process's child: a shell starts it in the
    # background and exits, so launchd adopts it at once. It outlives this
    # lock holder and is no part of it; a check that is stopped while this
    # reset waits for the Editor ends the reset and everything below it
    # (local-unity-check.sh, end_descendants), which must not include the
    # Editor (GPT's review of #352).
    # The shell prints the Editor's PID, so the wait can tell when it exits.
    launched = subprocess.run(["/bin/sh", "-c", 'exec "$@" </dev/null >/dev/null 2>&1 & echo $!', "sh",
                               executable, "-batchmode", "-projectPath", project, "-logFile", log],
                              stdin=subprocess.DEVNULL, capture_output=True, text=True,
                              start_new_session=True, check=True, env=editor_environment(project))
    pid = int(launched.stdout.strip())
    # Asked RS_EDITOR_START_SLICE seconds at a time, with a look at the
    # Editor in between. Whatever the answer at the end, the callers wait for
    # it to be idle.
    deadline = time.monotonic() + env_number("RS_EDITOR_START_TIMEOUT", 900)
    while True:
        left = deadline - time.monotonic()
        if left <= 0:
            # The callers wait for it to be idle; one that has exited will
            # not be, so say so now (DeepSeek's review of #354).
            if not running(pid):
                note("the Editor started for %s (process %d) exited before it was ready; see %s" % (project, pid, log))
                return False
            return True
        wait = max(1, int(min(env_number("RS_EDITOR_START_SLICE", 10), left)))
        code, _, _ = unity(project, "status", "--until-ready", "--timeout", str(wait), timeout=wait + 30)
        if code == 0:
            return True
        if not running(pid):
            note("the Editor started for %s (process %d) exited before it was ready; see %s" % (project, pid, log))
            return False


def running(pid):
    """Whether the process still runs. The Editor is launchd's child, not
    this process's, so it is never left as a zombie here."""
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        pass
    return True


def domain_reloads(project):
    """The domain reloads in the Editor's log: the Editor started on it has
    made at least this many."""
    log = editor_log(project)
    try:
        with open(log, encoding="utf-8", errors="replace") as f:
            return sum(1 for line in f if line.startswith("Domain Reload Profiling:"))
    except OSError:
        return 0


def quit_editor(project):
    """Asks the Editor to quit, which leaves its Library as an orderly exit
    does, and terminates it if it has not quit in time."""
    unity(project, "command", "script", "eval", "UnityEditor.EditorApplication.Exit(0); return \"ok\";", timeout=60)
    deadline = time.monotonic() + env_number("RS_EDITOR_QUIT_WAIT", 120)
    while time.monotonic() < deadline:
        if not editor_processes(project):
            return True
        time.sleep(0.5)
    return terminate(project)


def replace(project, why):
    note("the Editor for %s %s: starting a fresh one" % (project, why))
    if not quit_editor(project):
        note("the Editor for %s did not exit" % project)
        return False
    if not start(project):
        return False
    for _ in range(int(env_number("RS_EDITOR_RESET_POLLS", 24))):
        if is_idle(project):
            return True
        time.sleep(env_number("RS_EDITOR_RESET_SECONDS", 5))
    note("the fresh Editor for %s is not idle" % project)
    return False


def own_environment_missing(project):
    """Why the Editor of a further integration worktree does not run with
    its own environment (one started before own_environment, or by hand),
    or None. macOS shows a process's environment to its user (`ps -E`)."""
    own = own_environment(project)
    if not own:
        return None
    for pid in editor_processes(project, editor_only=True):
        env = process_environment(pid)
        missing = [f"{name}={value}" for name, value in sorted(own.items()) if f"{name}={value}" not in env]
        if missing:
            return "runs without " + " ".join(missing)
    return None


def process_environment(pid):
    """The "NAME=value" entries of the process's environment: /proc on Linux
    (the tests on GitHub's runners), `ps -E` on macOS, which prints them after
    the command line, separated by spaces (none of the values checked here
    has one)."""
    try:
        with open(f"/proc/{pid}/environ", "rb") as f:
            return set(f.read().decode("utf-8", "replace").split("\0"))
    except OSError:
        pass
    out = subprocess.run(["ps", "-E", "-ww", "-o", "command=", "-p", str(pid)], capture_output=True,
                         text=True, check=False).stdout
    return set(out.split())


def reset(project, fresh_after_reloads=None):
    if not reset_to_idle(project):
        return False
    why = own_environment_missing(project)
    if why is not None:
        return replace(project, why)
    reloads = domain_reloads(project)
    if fresh_after_reloads is not None and reloads >= fresh_after_reloads:
        return replace(project, "has reloaded its domain %d times" % reloads)
    return True


def reset_to_idle(project):
    if is_idle(project):
        return True
    seconds = env_number("RS_EDITOR_RESET_SECONDS", 5)
    if editor_processes(project) and editor_state(project) is not None:
        if test_runner_state(project) == "running":
            unity(project, "command", "test", "cancel")
        unity(project, "command", "editor.playmode", "stop")
        for _ in range(int(env_number("RS_EDITOR_RESET_POLLS", 24))):
            if is_idle(project):
                note("stopped what the Editor for %s still ran" % project)
                return True
            time.sleep(seconds)
    note("the Editor for %s is not idle or does not answer: starting a fresh one" % project)
    if not terminate(project):
        note("the Editor for %s did not exit" % project)
        return False
    if not start(project):
        return False
    for _ in range(int(env_number("RS_EDITOR_RESET_POLLS", 24))):
        if is_idle(project):
            return True
        time.sleep(seconds)
    note("the fresh Editor for %s is not idle" % project)
    return False


def main(argv):
    args = argv[1:]
    if len(args) == 2 and args[0] == "--alive":
        project = os.path.realpath(args[1])
        if not os.path.isdir(project):
            print("editor_reset: %s is no folder" % project, file=sys.stderr)
            return 2
        try:
            return 0 if editor_processes(project, editor_only=True) else 1
        except (UnclearProcess, ProbeError) as unclear:
            print("editor_reset: %s" % unclear, file=sys.stderr)
            return 2
    fresh_after_reloads = None
    if len(args) == 3 and args[0] == "--fresh-after-reloads" and args[1].isdigit():
        fresh_after_reloads = int(args[1])
        args = args[2:]
    if len(args) != 1:
        print(__doc__.strip(), file=sys.stderr)
        return 2
    # The lock of this folder, not whichever the caller holds.
    reason = editor_lock.held_by_ancestor(args[0])
    if reason is not None:
        print("editor_reset: run it under tools/ci/editor_lock.py (%s)" % reason, file=sys.stderr)
        return 2
    # The real path: a fresh Editor is started on it, so every unity CLI
    # call names the path the Editor has open.
    project = os.path.realpath(args[0])
    if project != os.path.abspath(args[0]):
        print("editor_reset: %s is %s" % (args[0], project), file=sys.stderr, flush=True)
    try:
        return 0 if reset(project, fresh_after_reloads) else 1
    except UnclearProcess as unclear:
        note("%s: nothing is signalled or started; stop it, or rename the folders" % unclear)
        return 1
    except ProbeError as error:
        note("%s: nothing is signalled or started" % error)
        return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
