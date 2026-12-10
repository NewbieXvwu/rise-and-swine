#!/usr/bin/env python3
"""The integration Editor's lock: one process at a time drives the Editor.

Usage:
    python3 -I tools/ci/editor_lock.py [--worktree PATH] [--wait SECONDS] [--priority high|normal] -- COMMAND [ARGS...]
    python3 -I tools/ci/editor_lock.py [--worktree PATH] --check
    python3 -I tools/ci/editor_lock.py [--worktree PATH] --status

Each integration worktree has its own Editor and its own lock. Without
--worktree (or RS_EDITOR_LOCK_WORKTREE), and for the first integration
worktree, <checkout parent>/rise-and-swine-int, the lock is the one
described below, which every other user of "the integration Editor"
(screenshot captures, agents' one-off sessions, snapshot-main.sh) takes.
The merge queue's further integration worktrees, named
rise-and-swine-int<N> (rise-and-swine-int2, ...), each have a lock of
their own, the lock file's name with "-int<N>" added before ".flock"
(/tmp/rs-local-check-int2.flock), with its own ticket directory, and no
legacy directory. Any other folder takes the first one's lock. The name
decides, not the variable alone, so a worktree's holder can only be its
own: tools/ci/editor_reset.py and local-unity-check.sh pass the folder they
work on. COMMAND and everything it starts see RS_EDITOR_LOCK_WORKTREE set to
the worktree whose lock they hold (or unset for the first one), so a nested
--check without --worktree checks that lock.

The first form takes an exclusive flock on /tmp/rs-local-check.flock (a plain
file, made if missing), runs COMMAND as a child with the lock held, gives the
lock back and exits with COMMAND's exit code. It waits for the lock as long as
it takes, or SECONDS with --wait, and then exits 75 without running COMMAND.
The kernel releases a flock when its holder dies, so there is no owner PID to
read, no stale lock to take over and no reused PID to wait on.

Waiters take turns. On arrival a waiter writes a ticket into the directory
/tmp/rs-local-check.flock.queue (written to a hidden file first and renamed,
so nobody reads half a ticket), named by its priority, its arrival number
(from the file `counter` there, counted up under its own flock: no clock is
comparable across Python interpreters) and its PID, and holding its PID and
its process start time (from ps, in UTC and the C locale whatever the
caller's TZ). Only the waiter whose ticket comes first may try the flock:
high-priority tickets come before normal ones, and arrival order decides
within a priority. Having taken the flock, a waiter reads the queue again and lets the
flock go if a ticket that comes first has appeared meanwhile; a ticket
written after that look comes after the new holder. A waiter gives its
ticket back once it has the flock, when --wait runs out, and when SIGTERM,
SIGINT, SIGHUP or SIGALRM ends its wait (it then exits 128 + the signal, as
for SIGTERM after SIGALRM, without running COMMAND). A ticket whose process
is gone, is a zombie, or started at another time than the ticket says (its
PID was reused) is removed by whoever sees it; a waiter that finds its own
ticket gone writes it again. A hidden ticket's name carries its writer's
start time too, and one whose writer is gone (killed while writing it) is
removed. A stopped waiter (kill -STOP) keeps its ticket, and its hidden one,
but is passed over until it continues. The queue only orders waiters: a
high-priority one never takes the lock from its holder. An editor_lock.py
older than the queue (another checkout) takes no ticket and tries the flock
directly, racing only the first ticket.

--priority high, or RS_EDITOR_LOCK_PRIORITY=high, is for the merge queue
alone (~/rs-logs/queue.sh, through run-check.sh and snapshot-main.sh): it
merges what every other check waits for. Everything else waits as normal.
The variable is not passed on to COMMAND.

--status prints the holder, the old lock directory's owner and the waiting
tickets in the order they will get the lock, removing dead tickets on the
way. It takes no lock. While a waiter that has just taken the flock reads
the queue again, the lock file still names the previous holder, which
--status then shows as gone.

COMMAND and everything it starts see RS_EDITOR_LOCK_HELD=<lock file>:<pid of
this process>, and the holder writes its PID into the lock file once it has
the lock. A nested call (a check started by a script that already holds the
lock) runs its COMMAND at once instead of waiting for itself, with no ticket.
--check exits 0 when the caller holds the lock that way: the variable names
this lock file and the PID recorded in it, that process is the caller's
ancestor, and the lock is held; it exits 1 otherwise.

Until ~/rs-logs/run-check.sh has moved to this lock (when the PR that adds it
merges), it also keeps the old convention, and nothing more:
with the flock held it makes the directory /tmp/rs-local-check.lock with its
PID in `pid`, and removes it when COMMAND ends. It waits while a live process
that is not its ancestor owns that directory (an agent or script still on the
old convention), and removes one whose owner has died; only the flock holder
ever removes it, so two waiters cannot both take it over.

COMMAND runs in its own process group. SIGTERM, SIGINT, SIGHUP and SIGALRM
(the timeout of `perl -e 'alarm ...'`) are passed to that whole group
(SIGALRM as SIGTERM), so a wrapper that dies at once (run-check.sh) and the
check it runs both get them. The lock is held until COMMAND has exited and,
after such a signal, until the rest of its group has too, for at most
RS_EDITOR_LOCK_DRAIN seconds (default 120), so an exit handler (putting the
worktree back) still runs alone. A SIGKILL of this process releases the
lock while COMMAND may still run: kill COMMAND, not this process.

Releasing the lock promises nothing about the Unity Editor, a separate,
long-lived process: the next holder makes sure it is idle before using it
(tools/ci/editor_reset.py).

RS_EDITOR_LOCK_FILE and RS_EDITOR_LEGACY_LOCK move the two paths (tests); the
ticket directory is always the lock file's path plus ".queue".
"""

import fcntl
import hashlib
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import time

DEFAULT_LOCK = "/tmp/rs-local-check.flock"
# The first integration worktree's folder name; rise-and-swine-int<N>
# names the merge queue's further ones.
FIRST_WORKTREE = "rise-and-swine-int"
DEFAULT_LEGACY = "/tmp/rs-local-check.lock"
HELD = "RS_EDITOR_LOCK_HELD"
PRIORITY = "RS_EDITOR_LOCK_PRIORITY"
WORKTREE = "RS_EDITOR_LOCK_WORKTREE"
# Ticket names start with the rank, so high-priority tickets sort first.
RANKS = {"high": 0, "normal": 1}
EXIT_TIMEOUT = 75
POLL_SECONDS = 0.5
# A waiter behind others lists the processes once per poll; it has no
# reason to look more often than this.
QUEUE_POLL_SECONDS = 1.0
WAIT_SIGNALS = (signal.SIGTERM, signal.SIGINT, signal.SIGHUP, signal.SIGALRM)
# A legacy lock directory whose owner has not written its PID yet is being
# taken; it is stale only when it has had no PID for this long.
LEGACY_NO_PID_SECONDS = 10
# The file in the ticket directory that hands out arrival numbers.
COUNTER = "counter"
# ps prints start times in local time and the caller's locale. Every caller
# runs it with the same zone and locale, whatever it inherited, so the time a
# waiter records and the one another waiter reads compare equal (a waiter
# with another TZ once took a live ticket for a reused PID and removed it).
PS_ENV = {"PATH": os.environ.get("PATH", os.defpath), "TZ": "UTC0", "LC_ALL": "C"}


def worktree_number(worktree):
    """N for a folder named rise-and-swine-int<N>, None for any other (the
    first integration worktree included). Its real path's name decides: the
    merge queue reaches the first one through a symlink."""
    if not worktree:
        return None
    name = os.path.basename(os.path.realpath(worktree).rstrip("/"))
    match = re.fullmatch(re.escape(FIRST_WORKTREE) + r"([0-9]+)", name)
    return match.group(1) if match else None


# The worktree given with --worktree; main() sets it. None: the variable.
selected_worktree = None


def selected():
    return selected_worktree if selected_worktree is not None else os.environ.get(WORKTREE) or None


def lock_path(worktree=None):
    """The lock file of the worktree (default: the selected one)."""
    first = os.path.realpath(os.environ.get("RS_EDITOR_LOCK_FILE", DEFAULT_LOCK))
    number = worktree_number(worktree if worktree is not None else selected())
    if number is None:
        return first
    root, ext = os.path.splitext(first)
    return f"{root}-int{number}{ext}"


def is_first_lock(path):
    return path == lock_path(FIRST_WORKTREE)


def legacy_path():
    return os.environ.get("RS_EDITOR_LEGACY_LOCK", DEFAULT_LEGACY)


def queue_path():
    return lock_path() + ".queue"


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


def start_time(pid):
    """When the process started, as ps prints it, or None."""
    out = subprocess.run(["ps", "-o", "lstart=", "-p", str(pid)], capture_output=True, text=True, check=False,
                         env=PS_ENV).stdout
    return " ".join(out.split()) or None


def processes():
    """{pid: (state, start time)} of every process, or None when ps fails
    (then nobody's ticket is judged dead)."""
    try:
        result = subprocess.run(["ps", "-A", "-o", "pid=,stat=,lstart="], capture_output=True, text=True, check=False,
                                env=PS_ENV)
    except OSError:
        return None
    table = {}
    for line in result.stdout.splitlines():
        fields = line.split(None, 2)
        if len(fields) == 3 and fields[0].isdigit():
            table[int(fields[0])] = (fields[1], " ".join(fields[2].split()))
    if result.returncode != 0 or os.getpid() not in table:
        return None
    return table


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


def held_by_ancestor(worktree=None):
    """Returns None when an ancestor of this process holds the lock of the
    worktree (default: the selected one), or why not: the variable must name
    this lock file and the PID the holder wrote into it, that process must
    be an ancestor, and the lock must be held."""
    lock = lock_path(worktree)
    value = os.environ.get(HELD, "")
    path, _, pid = value.rpartition(":")
    if not value or not pid.isdigit():
        return f"{HELD} is not set"
    if os.path.realpath(path) != lock:
        return f"{HELD} names {path}, not {lock}"
    holder = recorded_holder(lock)
    if holder != int(pid):
        return f"{HELD} names process {pid}, but {lock} was taken by {holder}"
    if int(pid) not in ancestors(os.getpid()):
        return f"process {pid} from {HELD} is not an ancestor of this process"
    if not lock_is_held(lock):
        return f"nobody holds {lock}"
    return None


class Interrupted(Exception):
    """A signal ended the wait for the lock."""


def interrupt(signum, _frame):
    raise Interrupted(signum)


def ticket_key(name):
    """(rank, arrival in ns, pid) from a ticket's name, the order in which
    waiters get the lock; None for anything else in the directory (hidden
    files are tickets still being written)."""
    parts = name.split("-")
    if len(parts) != 3 or not all(part.isdigit() for part in parts):
        return None
    return tuple(int(part) for part in parts)


def writer_tag(start):
    """What a hidden ticket's name says about its writer's start time."""
    return hashlib.sha256((start or "unknown").encode()).hexdigest()[:16]


def next_arrival(directory):
    """The next arrival number, from the counter file under its own flock.
    No clock is comparable across interpreters (Apple's Python 3.9 counts
    time.monotonic() from its own start), so arrivals are counted."""
    for attempt in range(3):
        os.makedirs(directory, exist_ok=True)
        try:
            fd = os.open(os.path.join(directory, COUNTER), os.O_RDWR | os.O_CREAT, 0o666)
            break
        except FileNotFoundError:
            # The folder went away between the two calls (removed by hand).
            if attempt == 2:
                raise
    try:
        fcntl.flock(fd, fcntl.LOCK_EX)
        text = os.pread(fd, 64, 0).decode("ascii", "replace").strip()
        last = int(text) if text.isdigit() else 0
        # A counter lost with its file still comes after every ticket there is.
        for name in os.listdir(directory):
            key = ticket_key(name)
            if key is not None:
                last = max(last, key[1])
        # The new number goes over the old one before the rest is cut off,
        # so a signal between the two leaves a number, not an empty counter
        # that would hand out numbers below one already taken.
        text = f"{last + 1}\n".encode()
        os.pwrite(fd, text, 0)
        os.ftruncate(fd, len(text))
        return last + 1
    finally:
        os.close(fd)


def write_ticket(directory, name, record):
    """Writes the ticket to a hidden file named after it and its writer's
    start time, then renames it into place."""
    hidden = os.path.join(directory, f".{name}.{writer_tag(record.get('start'))}")
    for attempt in range(3):
        try:
            os.makedirs(directory, exist_ok=True)
            with open(hidden, "w", encoding="utf-8") as f:
                json.dump(record, f)
            os.replace(hidden, os.path.join(directory, name))
            return
        except FileNotFoundError:
            # The hidden file or the folder went away meanwhile (removed by
            # hand, or by someone who took this writer for dead): again.
            if attempt == 2:
                raise
        except BaseException:
            # A signal between the two leaves no half-made ticket behind.
            try:
                os.remove(hidden)
            except FileNotFoundError:
                pass
            raise


def remove_dead_hidden(directory, table):
    """Removes hidden tickets whose writer is gone (a SIGKILL while it
    wrote): its PID is not running, is a zombie, or started at another time
    than the name says. A stopped writer's stays."""
    try:
        names = os.listdir(directory)
    except FileNotFoundError:
        return
    for name in names:
        ticket, _, tag = name[1:].rpartition(".")
        key = ticket_key(ticket) if name.startswith(".") else None
        if key is None:
            continue
        state, started = table.get(key[2], ("Z", None))
        if state.startswith("Z") or tag not in (writer_tag(started), writer_tag(None)):
            try:
                os.remove(os.path.join(directory, name))
            except FileNotFoundError:
                continue


def read_queue(directory):
    """The tickets as (key, name, record) in the order they get the lock;
    record is None when the file is no ticket this script wrote."""
    try:
        names = os.listdir(directory)
    except FileNotFoundError:
        return []
    tickets = []
    for name in names:
        key = ticket_key(name)
        if key is None:
            continue
        try:
            with open(os.path.join(directory, name), encoding="utf-8") as f:
                record = json.load(f)
        except FileNotFoundError:
            continue
        except (OSError, ValueError):
            record = None
        if not isinstance(record, dict) or record.get("pid") != key[2]:
            record = None
        tickets.append((key, name, record))
    tickets.sort(key=lambda ticket: ticket[0])
    return tickets


def ticket_state(record, table):
    """"live", "stopped" or "dead" for the ticket's process in table."""
    if record is None or record["pid"] not in table:
        return "dead"
    state, started = table[record["pid"]]
    if state.startswith("Z") or (record.get("start") is not None and record["start"] != started):
        return "dead"
    return "stopped" if state.startswith("T") else "live"


def remove_dead(directory, tickets, own=None):
    """Removes the tickets of dead waiters and returns the rest, each with its
    state. The tickets were read before the processes are listed: a waiter
    writes its ticket while it runs, so one that is still running shows up."""
    table = processes()
    if table is None:
        return [(ticket, "live") for ticket in tickets]
    remove_dead_hidden(directory, table)
    kept = []
    for ticket in tickets:
        _, name, record = ticket
        state = "live" if name == own else ticket_state(record, table)
        if state != "dead":
            kept.append((ticket, state))
            continue
        try:
            os.remove(os.path.join(directory, name))
        except FileNotFoundError:
            continue
        print(f"editor_lock: removed the ticket {name} of a waiter that is gone", file=sys.stderr, flush=True)
    return kept


def live_ahead(directory, tickets, key):
    """The live tickets that come before key, after removing dead ones."""
    ahead = [ticket for ticket in tickets if ticket[0] < key]
    if not ahead:
        return []
    return [ticket for ticket, state in remove_dead(directory, ahead) if state == "live"]


def take_flock(path, deadline, priority, command):
    """Waits for this ticket's turn and takes the flock; None on timeout. The
    ticket is gone again when this returns or raises."""
    directory = queue_path()
    pid = os.getpid()
    key = (RANKS[priority], next_arrival(directory), pid)
    name = "-".join(str(part) for part in key)
    record = {"pid": pid, "start": start_time(pid), "priority": priority, "arrived": time.time(),
              "cwd": os.getcwd(), "command": command}
    fd = os.open(path, os.O_RDWR | os.O_CREAT, 0o666)
    told = None
    try:
        write_ticket(directory, name, record)
        while True:
            tickets = read_queue(directory)
            if name not in (ticket[1] for ticket in tickets):
                write_ticket(directory, name, record)
                continue
            ahead = live_ahead(directory, tickets, key)
            if not ahead:
                try:
                    fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    pass
                else:
                    # The queue was read before the flock: a waiter that came
                    # first since then (a high-priority one) goes first. With
                    # the flock held, whoever writes a ticket after this look
                    # comes after this holder.
                    ahead = live_ahead(directory, read_queue(directory), key)
                    if not ahead:
                        break
                    fcntl.flock(fd, fcntl.LOCK_UN)
            if told != len(ahead):
                where = "next in line" if not ahead else f"{len(ahead)} waiting ahead"
                print(f"editor_lock: waiting for {path} ({priority} priority, {where})", file=sys.stderr, flush=True)
                told = len(ahead)
            if deadline is not None and time.monotonic() >= deadline:
                os.close(fd)
                return None
            time.sleep(QUEUE_POLL_SECONDS if ahead else POLL_SECONDS)
    except BaseException:
        os.close(fd)
        raise
    finally:
        try:
            os.remove(os.path.join(directory, name))
        except FileNotFoundError:
            pass
    # --check compares this with the PID in RS_EDITOR_LOCK_HELD.
    os.ftruncate(fd, 0)
    os.pwrite(fd, f"{pid}\n".encode(), 0)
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


def run_locked(command, wait, priority):
    if held_by_ancestor() is None:
        # Nested: the lock is already this process tree's.
        os.execvp(command[0], command)
    deadline = None if wait is None else time.monotonic() + wait
    # Until COMMAND starts, a signal ends the wait and gives the ticket back.
    for signum in WAIT_SIGNALS:
        signal.signal(signum, interrupt)
    fd = None
    legacy = legacy_path()
    made = False
    try:
        fd = take_flock(lock_path(), deadline, priority, command)
        if fd is None:
            print(f"editor_lock: {lock_path()} still held after {wait} s", file=sys.stderr)
            return EXIT_TIMEOUT
        # Only the first integration worktree has ever had the old directory.
        made = take_legacy(legacy, deadline) if is_first_lock(lock_path()) else False
        if made is None:
            print(f"editor_lock: {legacy} still owned after {wait} s", file=sys.stderr)
            return EXIT_TIMEOUT
        return run_command(command)
    except Interrupted as stop:
        signum = signal.SIGTERM if stop.args[0] == signal.SIGALRM else stop.args[0]
        print(f"editor_lock: {signal.Signals(signum).name} before {command[0]} started; it did not run",
              file=sys.stderr, flush=True)
        return 128 + signum
    finally:
        if made:
            release_legacy(legacy)
        if fd is not None:
            os.close(fd)


def run_command(command):
    env = dict(os.environ)
    env[HELD] = f"{lock_path()}:{os.getpid()}"
    # The priority was this wait's; nested calls do not wait.
    env.pop(PRIORITY, None)
    # A nested --check without --worktree checks the lock held here.
    if worktree_number(selected()) is None:
        env.pop(WORKTREE, None)
    else:
        env[WORKTREE] = os.path.realpath(selected())
    drain = float(os.environ.get("RS_EDITOR_LOCK_DRAIN", "120"))
    started = []
    pending = []
    signalled = []

    def forward(signum, _frame):
        signum = signal.SIGTERM if signum == signal.SIGALRM else signum
        signalled.append(signum)
        if not started:
            pending.append(signum)
            return
        try:
            os.killpg(started[0].pid, signum)
        except ProcessLookupError:
            pass

    for signum in WAIT_SIGNALS:
        signal.signal(signum, forward)
    # Its own process group, which forward() signals as a whole.
    started.append(subprocess.Popen(command, env=env, start_new_session=True))
    child = started[0]
    for signum in pending:
        os.killpg(child.pid, signum)
    code = child.wait()
    if signalled:
        # What the signal ended may still be cleaning up below COMMAND.
        deadline = time.monotonic() + drain
        while group_alive(child.pid) and time.monotonic() < deadline:
            time.sleep(POLL_SECONDS)
    return 128 - code if code < 0 else code


def group_alive(pgid):
    try:
        os.killpg(pgid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


def describe(pid):
    """The process's running time and command line, as ps prints them."""
    out = subprocess.run(["ps", "-o", "etime=,command=", "-p", str(pid)], capture_output=True, text=True,
                         check=False).stdout.strip()
    return f"pid {pid}, " + (f"running {out}" if out else "gone")


def status():
    path = lock_path()
    held = lock_is_held(path)
    holder = recorded_holder(path) if held else None
    print(f"holder: {describe(holder) if holder is not None else 'unknown' if held else 'none'}")
    if not is_first_lock(path):
        print(f"lock: {path}")
    owner = read_pid(legacy_path())
    # The holder keeps the old directory too; only another owner is news.
    if is_first_lock(path) and os.path.isdir(legacy_path()) and (owner is None or owner != holder):
        print(f"old lock directory {legacy_path()}: {describe(owner) if owner is not None else 'no pid'}")
    directory = queue_path()
    tickets = remove_dead(directory, read_queue(directory))
    if not tickets:
        print("waiting: nobody")
        return 0
    print("waiting, in the order they get the lock:")
    now = time.time()
    for place, ((_, name, record), state) in enumerate(tickets, 1):
        if record is None:
            # Only when ps failed, so nothing was judged dead.
            print(f"{place}. {name}: not a ticket this script wrote")
            continue
        waited = int(now - record.get("arrived", now))
        note = ", stopped (passed over)" if state == "stopped" else ""
        command = " ".join(str(part) for part in record.get("command", []))
        print(f"{place}. {record.get('priority')} pid {record['pid']}, waiting {waited} s{note}, "
              f"in {record.get('cwd')}: {command}")
    return 0


def main(argv):
    global selected_worktree
    args = argv[1:]
    if len(args) >= 2 and args[0] == "--worktree":
        selected_worktree = args[1]
        args = args[2:]
    if args == ["--check"]:
        reason = held_by_ancestor()
        if reason is not None:
            print(f"editor_lock: not held: {reason}", file=sys.stderr)
            return 1
        return 0
    if args == ["--status"]:
        return status()
    wait = None
    priority = os.environ.get(PRIORITY) or "normal"
    while len(args) >= 2 and args[0] in ("--wait", "--priority", "--worktree"):
        if args[0] == "--wait":
            wait = float(args[1])
        elif args[0] == "--worktree":
            selected_worktree = args[1]
        else:
            priority = args[1]
        args = args[2:]
    if args[:1] != ["--"] or len(args) < 2:
        print(__doc__.strip(), file=sys.stderr)
        return 2
    if priority not in RANKS:
        print(f"editor_lock: unknown priority {priority!r} (from --priority or {PRIORITY}); "
              f"use one of {', '.join(RANKS)}", file=sys.stderr)
        return 2
    return run_locked(args[1:], wait, priority)


if __name__ == "__main__":
    sys.exit(main(sys.argv))
