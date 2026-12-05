#!/usr/bin/env python3
"""The integration Editor's lock: one process at a time drives the Editor.

Usage:
    python3 -I tools/ci/editor_lock.py [--wait SECONDS] -- COMMAND [ARGS...]
    python3 -I tools/ci/editor_lock.py --check

The first form takes an exclusive flock on /tmp/rs-local-check.flock (a plain
file, made if missing), runs COMMAND as a child with the lock held, gives the
lock back and exits with COMMAND's exit code. It waits for the lock as long as
it takes, or SECONDS with --wait, and then exits 75 without running COMMAND.
The kernel releases a flock when its holder dies, so there is no owner PID to
read, no stale lock to take over and no reused PID to wait on.

COMMAND and everything it starts see RS_EDITOR_LOCK_HELD=<lock file>:<pid of
this process>, and the holder writes its PID into the lock file once it has
the lock. A nested call (a check started by a script that already holds the
lock) runs its COMMAND at once instead of waiting for itself. --check exits
0 when the caller holds the lock that way: the variable names this lock file
and the PID recorded in it, that process is the caller's ancestor, and the
lock is held; it exits 1 otherwise.

Until ~/rs-logs/run-check.sh has moved to this lock (when the PR that adds it
merges), it also keeps the old convention, and nothing more:
with the flock held it makes the directory /tmp/rs-local-check.lock with its
PID in `pid`, and removes it when COMMAND ends. It waits while a live process
that is not its ancestor owns that directory (an agent or script still on the
old convention), and removes one whose owner has died; only the flock holder
ever removes it, so two waiters cannot both take it over.

SIGTERM, SIGINT, SIGHUP and SIGALRM (the timeout of `perl -e 'alarm ...'`)
are passed to COMMAND (SIGALRM as SIGTERM), and the lock is held until
COMMAND has exited, so its exit handler (stopping a Unity test, putting the
worktree back) still runs alone. COMMAND runs in its own process group; if
it has not exited RS_EDITOR_LOCK_GRACE seconds (default 900) after the first
signal, the whole group is killed, and the lock is released only once
COMMAND is gone. A SIGKILL of this process releases the lock while COMMAND
may still run: kill COMMAND, not this process.

RS_EDITOR_LOCK_FILE and RS_EDITOR_LEGACY_LOCK move the two paths (tests).
"""

import fcntl
import os
import shutil
import signal
import subprocess
import sys
import time

DEFAULT_LOCK = "/tmp/rs-local-check.flock"
DEFAULT_LEGACY = "/tmp/rs-local-check.lock"
HELD = "RS_EDITOR_LOCK_HELD"
EXIT_TIMEOUT = 75
POLL_SECONDS = 0.5
# A legacy lock directory whose owner has not written its PID yet is being
# taken; it is stale only when it has had no PID for this long.
LEGACY_NO_PID_SECONDS = 10


def lock_path():
    return os.path.realpath(os.environ.get("RS_EDITOR_LOCK_FILE", DEFAULT_LOCK))


def legacy_path():
    return os.environ.get("RS_EDITOR_LEGACY_LOCK", DEFAULT_LEGACY)


def parent_of(pid):
    try:
        out = subprocess.run(["ps", "-o", "ppid=", "-p", str(pid)], capture_output=True, text=True, check=False).stdout
        return int(out.strip())
    except ValueError:
        return None


def ancestors(pid):
    """The process's ancestors, its parent first, up to init."""
    chain = []
    current = parent_of(pid)
    while current and current > 1 and current not in chain:
        chain.append(current)
        current = parent_of(current)
    return chain


def alive(pid):
    """Whether the process runs: a zombie (dead, not yet reaped by its
    parent) holds nothing."""
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        pass
    state = subprocess.run(["ps", "-o", "stat=", "-p", str(pid)], capture_output=True, text=True, check=False).stdout
    return bool(state.strip()) and not state.strip().startswith("Z")


def lock_is_held(path):
    """Whether some process holds the flock on path (without taking it)."""
    try:
        fd = os.open(path, os.O_RDWR)
    except FileNotFoundError:
        return False
    try:
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        return True
    finally:
        os.close(fd)
    return False


def recorded_holder(path):
    """The PID the holder wrote into the lock file once it had the lock."""
    try:
        with open(path, encoding="utf-8") as f:
            text = f.read().strip()
    except OSError:
        return None
    return int(text) if text.isdigit() else None


def held_by_ancestor():
    """Returns None when an ancestor of this process holds the lock, or why
    not: the variable must name this lock file and the PID the holder wrote
    into it, that process must be an ancestor, and the lock must be held."""
    value = os.environ.get(HELD, "")
    path, _, pid = value.rpartition(":")
    if not value or not pid.isdigit():
        return f"{HELD} is not set"
    if os.path.realpath(path) != lock_path():
        return f"{HELD} names {path}, not {lock_path()}"
    holder = recorded_holder(lock_path())
    if holder != int(pid):
        return f"{HELD} names process {pid}, but {lock_path()} was taken by {holder}"
    if int(pid) not in ancestors(os.getpid()):
        return f"process {pid} from {HELD} is not an ancestor of this process"
    if not lock_is_held(lock_path()):
        return f"nobody holds {lock_path()}"
    return None


def take_flock(path, deadline):
    fd = os.open(path, os.O_RDWR | os.O_CREAT, 0o666)
    told = False
    while True:
        try:
            fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
            break
        except BlockingIOError:
            if not told:
                print(f"editor_lock: waiting for {path}", file=sys.stderr, flush=True)
                told = True
            if deadline is not None and time.monotonic() >= deadline:
                os.close(fd)
                return None
            time.sleep(POLL_SECONDS)
    # --check compares this with the PID in RS_EDITOR_LOCK_HELD.
    os.ftruncate(fd, 0)
    os.pwrite(fd, f"{os.getpid()}\n".encode(), 0)
    return fd


def read_pid(directory):
    try:
        with open(os.path.join(directory, "pid"), encoding="utf-8") as f:
            text = f.read().strip()
    except OSError:
        return None
    return int(text) if text.isdigit() else None


def take_legacy(directory, deadline):
    """Makes the legacy lock directory, with the flock held. Returns True when
    this process made it, False when an ancestor owns it, None on timeout."""
    told = False
    mine = ancestors(os.getpid())
    while True:
        try:
            os.mkdir(directory)
        except FileExistsError:
            owner = read_pid(directory)
            if owner is not None and owner in mine:
                return False
            if owner is not None and not alive(owner):
                shutil.rmtree(directory, ignore_errors=True)
                continue
            if owner is None:
                try:
                    age = time.time() - os.stat(directory).st_mtime
                except FileNotFoundError:
                    continue
                if age > LEGACY_NO_PID_SECONDS:
                    shutil.rmtree(directory, ignore_errors=True)
                    continue
            if not told:
                print(f"editor_lock: waiting for {directory} (owner {owner})", file=sys.stderr, flush=True)
                told = True
            if deadline is not None and time.monotonic() >= deadline:
                return None
            time.sleep(POLL_SECONDS)
            continue
        with open(os.path.join(directory, "pid"), "w", encoding="utf-8") as f:
            f.write(f"{os.getpid()}\n")
        return True


def release_legacy(directory):
    if read_pid(directory) == os.getpid():
        shutil.rmtree(directory, ignore_errors=True)


def run_locked(command, wait):
    if held_by_ancestor() is None:
        # Nested: the lock is already this process tree's.
        os.execvp(command[0], command)
    deadline = None if wait is None else time.monotonic() + wait
    fd = take_flock(lock_path(), deadline)
    if fd is None:
        print(f"editor_lock: {lock_path()} still held after {wait} s", file=sys.stderr)
        return EXIT_TIMEOUT
    legacy = legacy_path()
    made = False
    try:
        made = take_legacy(legacy, deadline)
        if made is None:
            print(f"editor_lock: {legacy} still owned after {wait} s", file=sys.stderr)
            return EXIT_TIMEOUT
        env = dict(os.environ)
        env[HELD] = f"{lock_path()}:{os.getpid()}"
        grace = float(os.environ.get("RS_EDITOR_LOCK_GRACE", "900"))
        started = []
        pending = []
        signalled = []

        def forward(signum, _frame):
            signum = signal.SIGTERM if signum == signal.SIGALRM else signum
            if not signalled:
                signalled.append(time.monotonic())
            if not started:
                pending.append(signum)
                return
            try:
                started[0].send_signal(signum)
            except ProcessLookupError:
                pass

        for signum in (signal.SIGTERM, signal.SIGINT, signal.SIGHUP, signal.SIGALRM):
            signal.signal(signum, forward)
        # Its own process group, so that the whole of it can be killed when
        # it outstays the grace; signals reach it through forward().
        started.append(subprocess.Popen(command, env=env, start_new_session=True))
        child = started[0]
        for signum in pending:
            child.send_signal(signum)
        while True:
            try:
                code = child.wait(timeout=POLL_SECONDS)
                break
            except subprocess.TimeoutExpired:
                if signalled and time.monotonic() - signalled[0] > grace:
                    print(f"editor_lock: {command[0]} did not exit {grace:g} s after it was told to stop; killing it",
                          file=sys.stderr, flush=True)
                    try:
                        os.killpg(child.pid, signal.SIGKILL)
                    except ProcessLookupError:
                        pass
                    code = child.wait()
                    break
        return 128 - code if code < 0 else code
    finally:
        if made:
            release_legacy(legacy)
        os.close(fd)


def main(argv):
    args = argv[1:]
    if args == ["--check"]:
        reason = held_by_ancestor()
        if reason is not None:
            print(f"editor_lock: not held: {reason}", file=sys.stderr)
            return 1
        return 0
    wait = None
    if args[:1] == ["--wait"] and len(args) >= 2:
        wait = float(args[1])
        args = args[2:]
    if args[:1] != ["--"] or len(args) < 2:
        print(__doc__.strip(), file=sys.stderr)
        return 2
    return run_locked(args[1:], wait)


if __name__ == "__main__":
    sys.exit(main(sys.argv))
