"""The shared slot cap for sandbox simulation players.

All agents and sub-agents on the VM use the same directory
(/mnt/data/rs-sim-slots by default, or RS_SIM_SLOT_DIR). A slot is an flock on
one of `slot_count()` files, held for the lifetime of a player supervisor. The
kernel releases it if the process dies, so a killed session cannot leave a
slot stuck.

The count follows the machine: one player per CPU, as many as fit in memory
at PLAYER_BYTES each, at most HARD_MAX_SLOTS. RS_SIM_SLOTS overrides it (still
capped); set it for every process on the VM or for none, since each process
reads it for itself.

Each slot also owns a distinct port, save/state root and log file. Two agents
therefore cannot connect to each other's player or share Progress.dat.

    with SlotDirectory() as slots:
        with slots.acquire(timeout=3600) as slot:
            ...start one player on slot.port, root slot.root...
"""
import argparse
import fcntl
import json
import os
import signal
import time

DEFAULT_DIRECTORY = "/mnt/data/rs-sim-slots"
DEFAULT_PORT_BASE = 47610
HARD_MAX_SLOTS = 8
# A player's peak resident memory. The CI smoke (debian:13, 4 CPUs, 4 GiB,
# Mesa llvmpipe) measured 3421 MiB for four players that each rendered a
# 1280x720 frame, 855 MiB each (VmHWM, shared libraries counted in each).
PLAYER_BYTES = 850 << 20
# The controllers, guide processes and the agent's own tools.
RESERVED_BYTES = 256 << 20


def _read(path):
    try:
        with open(path, encoding="ascii") as handle:
            return handle.read().strip()
    except (OSError, UnicodeDecodeError):
        return None


def cpu_count():
    """CPUs this process may use: its affinity, lowered by a cgroup v2 quota."""
    try:
        count = len(os.sched_getaffinity(0))
    except (AttributeError, OSError):
        count = os.cpu_count() or 1
    quota = (_read("/sys/fs/cgroup/cpu.max") or "").split()
    if len(quota) == 2 and quota[0] != "max":
        try:
            count = min(count, max(1, int(int(quota[0]) / int(quota[1]))))
        except (ValueError, ZeroDivisionError):
            pass
    return max(1, count)


def memory_bytes():
    """The machine's memory, lowered by a cgroup limit (a container's --memory)."""
    total = None
    for line in (_read("/proc/meminfo") or "").splitlines():
        if line.startswith("MemTotal:"):
            total = int(line.split()[1]) * 1024
    if total is None:
        try:
            total = os.sysconf("SC_PAGE_SIZE") * os.sysconf("SC_PHYS_PAGES")
        except (AttributeError, ValueError, OSError):
            return None
    for path in ("/sys/fs/cgroup/memory.max", "/sys/fs/cgroup/memory/memory.limit_in_bytes"):
        limit = _read(path)
        if limit and limit.isdigit():
            total = min(total, int(limit))
    return total


def derived_slot_count(cpus, memory):
    by_memory = HARD_MAX_SLOTS if memory is None else (memory - RESERVED_BYTES) // PLAYER_BYTES
    return max(1, min(HARD_MAX_SLOTS, cpus, by_memory))


def slot_count():
    """How many players may run on this VM: RS_SIM_SLOTS, else CPUs and memory."""
    value = os.environ.get("RS_SIM_SLOTS")
    if value:
        try:
            return max(1, min(HARD_MAX_SLOTS, int(value)))
        except ValueError:
            raise ValueError(f"RS_SIM_SLOTS={value!r} is not a number") from None
    return derived_slot_count(cpu_count(), memory_bytes())


SLOT_COUNT = slot_count()


class Slot:
    def __init__(self, index, path, handle):
        self.index = index
        self.path = path
        self.handle = handle
        self.port = int(os.environ.get("RS_SIM_PORT_BASE", DEFAULT_PORT_BASE)) + index
        # RS_SIM_DATA moves the slot roots off /mnt/data (the unit tests do).
        self.root = os.path.join(os.environ.get("RS_SIM_DATA", "/mnt/data"), f"rs-simhost-slot-{index}")
        self.log = os.path.join(self.root, "player.log")
        self.state = os.path.join(self.root, "state.txt")
        self.endpoint = os.path.join(self.root, "endpoint.json")
        self.sessions = os.path.join(self.root, "sessions")

    def write(self, pid=None, pgid=None, ready=False):
        """Publish the supervisor and its process group in the slot file."""
        if self.handle is None:
            return
        current = {"pid": pid or os.getpid(), "port": self.port, "root": self.root,
                   "log": self.log, "state": self.state, "endpoint": self.endpoint,
                   "ready": ready}
        if pgid is not None:
            current["pgid"] = pgid
        self.handle.seek(0)
        self.handle.truncate()
        json.dump(current, self.handle, sort_keys=True)
        self.handle.write("\n")
        self.handle.flush()
        os.fsync(self.handle.fileno())

    def release(self):
        try:
            if os.path.exists(self.endpoint):
                os.remove(self.endpoint)
        except OSError:
            pass
        if self.handle is not None:
            fcntl.flock(self.handle, fcntl.LOCK_UN)
            self.handle.close()
            self.handle = None

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.release()


class SlotDirectory:
    def __init__(self, path=None):
        self.path = path or os.environ.get("RS_SIM_SLOT_DIR") or DEFAULT_DIRECTORY
        self.count = slot_count()
        os.makedirs(self.path, exist_ok=True)

    def free(self):
        """How many slots no supervisor holds right now."""
        free = 0
        for index in range(self.count):
            try:
                handle = open(os.path.join(self.path, f"slot-{index}"), "a+")
            except OSError:
                continue
            with handle:
                try:
                    fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    continue
                fcntl.flock(handle, fcntl.LOCK_UN)
                free += 1
        return free

    def acquire(self, timeout=3600.0, poll=0.25):
        deadline = time.monotonic() + timeout
        while True:
            for index in range(self.count):
                slot_path = os.path.join(self.path, f"slot-{index}")
                handle = open(slot_path, "a+")
                try:
                    fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    handle.close()
                    continue
                handle.seek(0)
                old = {}
                try:
                    old = json.load(handle)
                except ValueError:
                    pass
                slot = Slot(index, slot_path, handle)
                # A previous supervisor died without killing its process group.
                pgid = old.get("pgid") if isinstance(old, dict) else None
                if isinstance(pgid, int) and pgid > 1:
                    try:
                        os.killpg(pgid, 0)
                    except OSError:
                        pass
                    else:
                        try:
                            os.killpg(pgid, signal.SIGKILL)
                        except OSError:
                            pass
                os.makedirs(slot.root, exist_ok=True)
                os.makedirs(slot.sessions, exist_ok=True)
                slot.write()
                return slot
            if time.monotonic() > deadline:
                raise TimeoutError(f"no simulation slot free in {self.path} ({self.count} in use)")
            time.sleep(poll)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--slot-dir", help=f"default {DEFAULT_DIRECTORY}")
    parser.add_argument("--timeout", type=float, default=3600.0)
    parser.add_argument("--hold", type=float, default=0.0, help="seconds to keep the slot (0 = exit at once)")
    parser.add_argument("--count", action="store_true", help="print the slot count and what it was derived from")
    args = parser.parse_args()
    if args.count:
        print(json.dumps({"slots": slot_count(), "override": os.environ.get("RS_SIM_SLOTS"), "cpus": cpu_count(),
                          "memoryBytes": memory_bytes(), "playerBytes": PLAYER_BYTES, "reservedBytes": RESERVED_BYTES,
                          "hardMax": HARD_MAX_SLOTS, "free": SlotDirectory(args.slot_dir).free()}))
        return 0
    with SlotDirectory(args.slot_dir).acquire(args.timeout) as slot:
        print(json.dumps({"slot": slot.index, "port": slot.port, "root": slot.root, "pid": os.getpid()}))
        if args.hold:
            time.sleep(args.hold)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
