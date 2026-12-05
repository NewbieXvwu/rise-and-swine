"""Run a long CI command with its output in a file, a heartbeat, and a stall watchdog.

    python3 -I .github/scripts/watchdog.py --label NAME --log FILE \
        [--silence SECONDS] [--timeout SECONDS] -- COMMAND [ARGS...]

The command's stdout and stderr go to FILE, not to the job log: a Unity player
build writes megabytes, and the strict replay run of PR #246 lost the end of
its step log after about 9 MB. Every minute the job log gets one heartbeat line
with the elapsed time, the log size, free disk space and the log's last line.

When the log has not grown for --silence seconds, or the command has run for
--timeout seconds, the watchdog writes FILE.stall.txt (the process tree, disk,
memory, a 3 s `sample` of every process in the tree, the log's tail), prints
it, stops and reaps the process group and exits with 124. Otherwise it exits
with the command's status, and prints the log's tail when that is not 0.
"""

import argparse
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys
import time


HEARTBEAT = 60
POLL = 5


def tail(path, lines):
    try:
        with path.open("rb") as log:
            log.seek(0, os.SEEK_END)
            log.seek(max(0, log.tell() - 256 * 1024))
            text = log.read().decode("utf-8", "replace")
    except OSError:
        return ""
    return "\n".join(text.splitlines()[-lines:])


def free_disk():
    usage = shutil.disk_usage(".")
    return f"{usage.free / 2**30:.1f} GB free"


def run(command):
    try:
        return subprocess.run(command, capture_output=True, text=True, timeout=60).stdout
    except (OSError, subprocess.TimeoutExpired) as error:
        return f"{command[0]}: {error}\n"


def descendants(root):
    """The pids of root and every process under it."""
    children = {}
    for line in run(["ps", "-A", "-o", "pid=,ppid="]).splitlines():
        pid, _, ppid = line.strip().partition(" ")
        if pid.isdigit() and ppid.strip().isdigit():
            children.setdefault(int(ppid), []).append(int(pid))
    found, pending = [], [root]
    while pending:
        pid = pending.pop()
        found.append(pid)
        pending += children.get(pid, [])
    return found


def diagnose(process, log, reason):
    pids = descendants(process.pid)
    parts = [f"== {reason}", f"== processes ({len(pids)})",
             run(["ps", "-o", "pid,ppid,etime,time,%cpu,rss,state,command", "-p", ",".join(map(str, pids))]),
             "== disk", run(["df", "-h", "."]), "== memory", run(["vm_stat"])]
    if shutil.which("sample"):
        for pid in pids:
            parts += [f"== sample {pid}", run(["sample", str(pid), "3"])]
    parts += [f"== last 80 lines of {log}", tail(log, 80)]
    report = "\n".join(parts) + "\n"
    log.with_name(log.name + ".stall.txt").write_text(report)
    print(report, flush=True)


def group_alive(group):
    """Whether any process is still in the process group."""
    try:
        os.killpg(group, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


def wait_for_group(group, process, seconds):
    """Waits up to `seconds` for the group to empty and reaps the leader on the way."""
    deadline = time.monotonic() + seconds
    while True:
        try:
            process.wait(timeout=0.1)
        except subprocess.TimeoutExpired:
            pass
        if not group_alive(group):
            return True
        if time.monotonic() >= deadline:
            return False


def stop(process, grace=30, kill_wait=30):
    """Stops and reaps the whole process group, not only its leader."""
    try:
        for sig, wait in ((signal.SIGTERM, grace), (signal.SIGKILL, kill_wait)):
            try:
                os.killpg(process.pid, sig)
            except ProcessLookupError:
                break
            if wait_for_group(process.pid, process, wait):
                break
    finally:
        # Reap the leader even when something in the group outlived SIGKILL.
        try:
            process.wait(timeout=1)
        except subprocess.TimeoutExpired:
            pass


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--label", required=True)
    parser.add_argument("--log", required=True, type=Path)
    parser.add_argument("--silence", type=int, default=900)
    parser.add_argument("--timeout", type=int, default=0)
    parser.add_argument("command", nargs=argparse.REMAINDER)
    args = parser.parse_args()
    command = args.command[1:] if args.command[:1] == ["--"] else args.command
    if not command:
        parser.error("no command")

    args.log.parent.mkdir(parents=True, exist_ok=True)
    started = time.monotonic()
    print(f"[{args.label}] started, {free_disk()}, log {args.log}", flush=True)
    with args.log.open("wb") as output:
        process = subprocess.Popen(command, stdout=output, stderr=subprocess.STDOUT, start_new_session=True)
    size, grown, beat = 0, started, started
    while process.poll() is None:
        time.sleep(POLL)
        now = time.monotonic()
        current = args.log.stat().st_size if args.log.exists() else 0
        if current != size:
            size, grown = current, now
        reason = None
        if now - grown >= args.silence:
            reason = f"no output for {now - grown:.0f} s"
        elif args.timeout and now - started >= args.timeout:
            reason = f"still running after {args.timeout} s"
        if reason:
            print(f"::error::{args.label}: {reason}; stopping it.", flush=True)
            try:
                diagnose(process, args.log, f"{args.label}: {reason}")
            finally:
                # A failed diagnostic write must not leave the build running.
                stop(process)
            return 124
        if now - beat >= HEARTBEAT:
            beat = now
            last = tail(args.log, 1).strip()[:160]
            print(f"[{args.label}] {(now - started) / 60:.0f} min, log {size / 2**20:.1f} MB, "
                  f"{free_disk()}: {last}", flush=True)
    code = process.returncode
    print(f"[{args.label}] exited with {code} after {(time.monotonic() - started) / 60:.1f} min, {free_disk()}", flush=True)
    if code != 0:
        print(f"[{args.label}] last 150 lines of {args.log}:\n{tail(args.log, 150)}", flush=True)
    return code


if __name__ == "__main__":
    sys.exit(main())
