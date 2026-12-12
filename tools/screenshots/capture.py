#!/usr/bin/env python3
"""Takes the screenshots that compare.py compares (see README.md).

Usage:
  Editor (batch mode or locked screen; offscreen composite):
    python3 -I tools/screenshots/capture.py --editor --project-path . --out <dir>
  Player (needs an unlocked desktop; reads the real back buffer):
    python3 -I tools/screenshots/capture.py --app "Builds/capture/Rise and Swine Capture.app" --out <dir>

Options:
  --sizes 1920x1080,1440x1080   one run per window size, written to <out>/<size>
  --filter REGEX                only target ids that match (see targets.txt)
  --extra "ARGS"                more ScreenshotCapture arguments, for example
                                "-rs-capture-msaa 0 -rs-capture-rcas 0"
  --timeout SECONDS             per size (default 4 hours)
  --front                       (player) bring the window to the front once it
                                has started; macOS stops drawing a window that
                                is completely covered, and the player with it

The Editor must already be running for --project-path, with the Pipeline
package (see AGENTS.md, "Unity"). An Editor capture runs under the
integration Editor's lock (tools/ci/editor_lock.py): started without it, it
runs itself again under it and waits for it. Runs with different filters
start from different save states, so compare runs that used the same filter.
"""
import argparse
import glob
import json
import os
import shlex
import signal
import subprocess
import sys
import time


def count_pngs(directory):
    return len(glob.glob(os.path.join(directory, "**", "*.png"), recursive=True))


def unity(project, *args, timeout=600):
    try:
        result = subprocess.run(
            ["unity", *args, "--project-path", project, "--no-banner"], capture_output=True, text=True, timeout=timeout
        )
    except subprocess.TimeoutExpired:
        return None, "", "unity %s did not return within %d s" % (" ".join(args[:3]), timeout)
    return result.returncode, result.stdout.strip(), result.stderr.strip()


def play_mode(project):
    code, out, _ = unity(project, "command", "editor", "status", "--format", "json", timeout=120)
    if code != 0:
        return None
    try:
        return json.loads(out).get("playMode")
    except ValueError:
        return None


def clear_run(out):
    """Removes what an earlier run left in its own output directory, so
    nothing of it can pass for this run's result."""
    for path in glob.glob(os.path.join(out, "**", "*.png"), recursive=True):
        os.remove(path)
    for name in ("capture.json", "player.log", "targets.txt"):
        if os.path.exists(os.path.join(out, name)):
            os.remove(os.path.join(out, name))


def finished(out, started):
    """True when this run wrote its capture.json."""
    path = os.path.join(out, "capture.json")
    return os.path.exists(path) and os.path.getmtime(path) >= started


def check_result(out):
    path = os.path.join(out, "capture.json")
    with open(path, encoding="utf-8") as stream:
        run = json.load(stream)
    if run.get("failed") or any(shot.get("timedOut") for shot in run.get("captures", [])):
        sys.exit("A capture failed or timed out; see %s" % path)


def capture_editor(project, out, size, pattern, extra, timeout):
    def quote(text):
        return '"' + text.replace("\\", "\\\\").replace('"', '\\"') + '"'

    clear_run(out)
    started = time.time()
    code = "return RiseAndSwine.EditorTools.CaptureInEditor.Start(%s, %s, %s, %s);" % (quote(out), quote(size), quote(pattern or ""), quote(extra or ""))
    rc, stdout, stderr = unity(project, "command", "script", "eval", code, timeout=300)
    if rc != 0 or "started" not in stdout:
        sys.exit("Could not start the capture in the Editor:\n%s\n%s" % (stdout, stderr))
    start = time.time()
    last = -1
    poll = float(os.environ.get("RS_CAPTURE_POLL_SECONDS", "10"))
    while True:
        time.sleep(poll)
        done = finished(out, started)
        state = play_mode(project)
        count = count_pngs(out)
        if count != last:
            print("  %s: %d images, %.0f s" % (size, count, time.time() - start), flush=True)
            last = count
        if done and state == "stopped":
            return
        # A crashed Editor answers nothing, which would read as "still
        # capturing", or as never leaving Play mode once capture.json is
        # written, until the timeout (4 hours by default), with the lock held.
        if editor_gone(project):
            sys.exit("Unity Editor exited during the capture (see %s)" % editor_log())
        if time.time() - start > timeout:
            stop_editor_capture(project)
            sys.exit("Capture timed out after %d s (%d images)" % (timeout, count))
        # capture.json may have appeared since `done` was read.
        done = finished(out, started)
        if state == "stopped" and not done and time.time() - start > 60:
            sys.exit("Play mode stopped before the capture finished (%d images); see the Editor log." % count)


def capture_player(app, out, size, pattern, extra, timeout, front):
    executable = app
    if app.endswith(".app"):
        name = os.path.splitext(os.path.basename(app))[0]
        executable = os.path.join(app, "Contents", "MacOS", name)
    width, height = size.split("x")
    args = [
        executable,
        "-screen-fullscreen", "0",
        "-screen-width", width,
        "-screen-height", height,
        "-logFile", os.path.join(out, "player.log"),
        "-rs-capture", out,
        "-rs-capture-size", size,
        "-rs-capture-fresh",
    ]
    if pattern:
        args += ["-rs-capture-filter", pattern]
    args += shlex.split(extra or "")
    clear_run(out)
    started = time.time()
    process = subprocess.Popen(args)
    if front and app.endswith(".app"):
        time.sleep(3)
        # Once only: the player must not keep taking the focus away.
        subprocess.run(["osascript", "-e", 'tell application "%s" to activate' % os.path.abspath(app)], check=False)
    try:
        returncode = process.wait(timeout=timeout)
    except subprocess.TimeoutExpired:
        process.kill()
        sys.exit("Capture timed out after %d s (%d images)" % (timeout, count_pngs(out)))
    log = os.path.join(out, "player.log")
    if returncode != 0:
        sys.exit("The player exited with code %d; see %s" % (returncode, log))
    if not finished(out, started):
        sys.exit("The player quit without finishing the capture; see %s" % log)


EDITOR_LOCK = os.path.join(os.path.dirname(os.path.abspath(__file__)), os.pardir, "ci", "editor_lock.py")


class Interrupted(Exception):
    """A signal ended the capture (editor_lock.py passes its own on)."""


def interrupt(signum, _frame):
    raise Interrupted(signum)


def stop_editor_capture(project):
    """Best effort on the way out: leaves Play mode, which ends the Editor's
    capture, and waits up to RS_CAPTURE_STOP_POLLS polls for the Editor to
    say it has stopped. The next lock holder makes sure the Editor is idle
    before it uses it (tools/ci/editor_reset.py)."""
    polls = int(os.environ.get("RS_CAPTURE_STOP_POLLS", "30"))
    seconds = float(os.environ.get("RS_CAPTURE_STOP_SECONDS", "2"))
    if editor_gone(project):
        return True
    unity(project, "command", "editor.playmode", "stop")
    for _ in range(polls):
        if play_mode(project) == "stopped" or editor_gone(project):
            return True
        time.sleep(seconds)
    print("The Editor did not say it left Play mode; the next lock holder resets it", file=sys.stderr, flush=True)
    return False


EDITOR_RESET = os.path.join(os.path.dirname(os.path.abspath(__file__)), os.pardir, "ci", "editor_reset.py")


def editor_gone(project):
    """No process has the project open any more: the Editor crashed or was
    killed (editor_reset.py --alive; "cannot tell" is not gone)."""
    return subprocess.run([sys.executable, "-I", EDITOR_RESET, "--alive", project], capture_output=True).returncode == 1


def editor_log():
    return os.path.expanduser(os.environ.get("RS_EDITOR_LOG", "~/rs-logs/int-editor.log"))


def under_editor_lock():
    """Runs this capture again under the integration Editor's lock unless an
    ancestor holds it: a local Unity check and a capture must not drive the
    Editor at the same time."""
    held = subprocess.run([sys.executable, "-I", EDITOR_LOCK, "--check"], capture_output=True)
    if held.returncode != 0:
        os.execv(sys.executable, [sys.executable, "-I", EDITOR_LOCK, "--", sys.executable, "-I", os.path.abspath(__file__), *sys.argv[1:]])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--editor", action="store_true")
    mode.add_argument("--app")
    parser.add_argument("--project-path", default=".")
    parser.add_argument("--out", required=True)
    parser.add_argument("--sizes", default="1920x1080,1440x1080")
    parser.add_argument("--filter", default=None)
    parser.add_argument("--extra", default=None)
    parser.add_argument("--timeout", type=int, default=4 * 3600)
    parser.add_argument("--front", action="store_true")
    args = parser.parse_args()
    if args.editor:
        under_editor_lock()
        # The real path, the one the reset below resolves and starts the
        # Editor on: every unity CLI call names the path the Editor has open.
        args.project_path = os.path.realpath(args.project_path)
        # Under the lock, this process is editor_lock.py's child: it holds
        # the lock until this capture has stopped the Editor's and exited.
        for signum in (signal.SIGTERM, signal.SIGINT, signal.SIGHUP):
            signal.signal(signum, interrupt)
        # Whatever the last lock holder left in the Editor must not overlap
        # with this capture.
        if subprocess.run([sys.executable, "-I", EDITOR_RESET, os.path.abspath(args.project_path)]).returncode != 0:
            sys.exit("The Editor for %s could not be made idle" % args.project_path)
    try:
        capture_all(args)
    except Interrupted as stop:
        signum = stop.args[0]
        print("Stopped by signal %d" % signum, file=sys.stderr, flush=True)
        for other in (signal.SIGTERM, signal.SIGINT, signal.SIGHUP):
            signal.signal(other, signal.SIG_IGN)
        if args.editor:
            stop_editor_capture(os.path.abspath(args.project_path))
        sys.exit(128 + signum)


def capture_all(args):
    for size in args.sizes.split(","):
        out = os.path.abspath(os.path.join(args.out, size))
        os.makedirs(out, exist_ok=True)
        print("Capturing %s into %s" % (size, out), flush=True)
        started = time.time()
        if args.editor:
            capture_editor(os.path.abspath(args.project_path), out, size, args.filter, args.extra, args.timeout)
        else:
            capture_player(args.app, out, size, args.filter, args.extra, args.timeout, args.front)
        check_result(out)
        print("  done: %d images in %.0f s" % (count_pngs(out), time.time() - started), flush=True)


if __name__ == "__main__":
    main()
