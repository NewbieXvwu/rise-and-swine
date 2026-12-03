"""The shared four-slot cap for sandbox simulation players.

All agents and sub-agents on the VM use the same directory
(/mnt/data/rs-sim-slots by default, or RS_SIM_SLOT_DIR). A slot is an flock on
one of four files, held for the lifetime of a player supervisor. The kernel
releases it if the process dies, so a killed session cannot leave a slot
stuck.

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
import time

DEFAULT_DIRECTORY = "/mnt/data/rs-sim-slots"
DEFAULT_PORT_BASE = 47610
SLOT_COUNT = 4


class Slot:
    def __init__(self, index, path, handle):
        self.index = index
        self.path = path
        self.handle = handle
        self.port = int(os.environ.get("RS_SIM_PORT_BASE", DEFAULT_PORT_BASE)) + index
        self.root = os.path.join("/mnt/data", f"rs-simhost-slot-{index}")
        self.log = os.path.join(self.root, "player.log")
        self.state = os.path.join(self.root, "state.txt")

    def release(self):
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
        os.makedirs(self.path, exist_ok=True)

    def acquire(self, timeout=3600.0, poll=0.25):
        deadline = time.monotonic() + timeout
        while True:
            for index in range(SLOT_COUNT):
                slot_path = os.path.join(self.path, f"slot-{index}")
                handle = open(slot_path, "a+")
                try:
                    fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    handle.close()
                    continue
                handle.seek(0)
                handle.truncate()
                slot = Slot(index, slot_path, handle)
                json.dump({"pid": os.getpid(), "port": slot.port, "root": slot.root},
                          handle, sort_keys=True)
                handle.write("\n")
                handle.flush()
                return slot
            if time.monotonic() > deadline:
                raise TimeoutError(f"no simulation slot free in {self.path} ({SLOT_COUNT} in use)")
            time.sleep(poll)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--slot-dir", help=f"default {DEFAULT_DIRECTORY}")
    parser.add_argument("--timeout", type=float, default=3600.0)
    parser.add_argument("--hold", type=float, default=0.0, help="seconds to keep the slot (0 = exit at once)")
    args = parser.parse_args()
    with SlotDirectory(args.slot_dir).acquire(args.timeout) as slot:
        print(json.dumps({"slot": slot.index, "port": slot.port, "root": slot.root, "pid": os.getpid()}))
        if args.hold:
            time.sleep(args.hold)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
