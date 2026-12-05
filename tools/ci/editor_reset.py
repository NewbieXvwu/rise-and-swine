#!/usr/bin/env python3
"""Makes sure the integration Editor does nothing before the lock holder uses it.

Usage:
    python3 -I tools/ci/editor_reset.py <project folder>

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

The project is its real path: a symlink to it (the merge queue's
/private/tmp/rise-and-swine-int) is resolved first, and the Editor's own
`-projectPath`, of every running process that has one, is resolved too
before the two are compared. A second Editor on the same project (and its
Library) is never started: one starts only when no process has the project
open.

RS_UNITY_EDITOR (the Editor executable; default: the Hub's Editor for the
project's ProjectSettings/ProjectVersion.txt), RS_EDITOR_LOG (default
~/rs-logs/int-editor.log, the old one kept as .prev.log),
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


# A process's -projectPath (Unity takes options in any case; the Hub writes
# -projectpath): everything up to the next option or the end of the command
# line, which ps prints with the arguments joined by spaces.
PROJECT_ARGUMENT = re.compile(r"(?:^|\s)-projectPath\s+(.+?)(?=\s+-[A-Za-z]|$)", re.IGNORECASE)


def editor_processes(project):
    """The processes that have the project open: the Editor and its import
    workers. Both paths are compared by their real path, so an Editor started
    through a symlink to the project (or this script given one) still counts."""
    project = os.path.realpath(project)
    out = subprocess.run(["ps", "-A", "-ww", "-o", "pid=,command="], capture_output=True, text=True).stdout
    pids = []
    for line in out.splitlines():
        pid, _, command = line.strip().partition(" ")
        match = PROJECT_ARGUMENT.search(command)
        if pid.isdigit() and match and os.path.realpath(match.group(1)) == project:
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
    configured = os.environ.get("RS_UNITY_EDITOR")
    if configured:
        return configured
    with open(os.path.join(project, "ProjectSettings", "ProjectVersion.txt"), encoding="utf-8") as f:
        version = re.search(r"^m_EditorVersion:\s*(\S+)", f.read(), re.MULTILINE).group(1)
    return "/Applications/Unity/Hub/Editor/%s/Unity.app/Contents/MacOS/Unity" % version


def note(line):
    print("editor_reset: " + line, file=sys.stderr, flush=True)
    log = os.path.expanduser(os.environ.get("RS_EDITOR_RESTART_LOG", "~/rs-logs/editor-restarts.log"))
    try:
        with open(log, "a", encoding="utf-8") as f:
            f.write("%s %s\n" % (time.strftime("%Y-%m-%d %H:%M:%S"), line))
    except OSError:
        pass


def start(project):
    """Starts a batch-mode Editor on the project; False, starting nothing,
    while any process still has the project open."""
    others = editor_processes(project)
    if others:
        note("not starting a second Editor for %s: process %s has it open" % (project, ", ".join(map(str, others))))
        return False
    log = os.path.expanduser(os.environ.get("RS_EDITOR_LOG", "~/rs-logs/int-editor.log"))
    if os.path.exists(log):
        os.replace(log, log[:-len(".log")] + ".prev.log" if log.endswith(".log") else log + ".prev")
    # The old Editor is gone: its lock file, and the test runner's request
    # and status files, which a fresh Editor would otherwise report as a
    # running or cancelled run.
    for name in ("UnityLockfile", "pipeline_test_status.json", "pipeline_test_request.json", "pipeline_test_partial.json"):
        path = os.path.join(project, "Temp", name)
        if os.path.exists(path):
            os.remove(path)
    # Its own session: it outlives this lock holder and is no part of it.
    subprocess.Popen([editor_executable(project), "-batchmode", "-projectPath", project, "-logFile", log],
                     stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                     start_new_session=True)
    timeout = env_number("RS_EDITOR_START_TIMEOUT", 900)
    unity(project, "status", "--until-ready", timeout=timeout)
    return True


def reset(project):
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
    if len(argv) != 2:
        print(__doc__.strip(), file=sys.stderr)
        return 2
    reason = editor_lock.held_by_ancestor()
    if reason is not None:
        print("editor_reset: run it under tools/ci/editor_lock.py (%s)" % reason, file=sys.stderr)
        return 2
    # The real path: a fresh Editor is started on it, so every unity CLI
    # call names the path the Editor has open.
    project = os.path.realpath(argv[1])
    if project != os.path.abspath(argv[1]):
        print("editor_reset: %s is %s" % (argv[1], project), file=sys.stderr, flush=True)
    return 0 if reset(project) else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
