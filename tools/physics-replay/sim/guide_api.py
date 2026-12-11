"""What a guide sees: state records, and the guide side of acceptance.

The acceptance grader (`rs_sim.py guides`) runs every guide in its own
process: `python3 -I -B guide_api.py <in-fd> <out-fd>`, with an empty
environment, a scratch working directory, no stdin, capped file size and
memory, and an audit hook (Guard) that ends the process on any file, import
other than math, network, process, native-code or frame access. The grader
sends the guide's checked source; the guide gets a GuideSim, which talks to
the grader over two private pipes, one JSON object per line:

    guide -> grader                         grader -> guide
    {"op": "observe", "kinds", "ids", "fields"}   {"ok", "frame", "records"}
    {"op": "act", "action": "gadget", "type", "direction"}  {"ok"}
    {"op": "act", "action": "touch", "part", "point"}       {"ok"}
    {"op": "step", "frames", "until"}       {"ok", "frame", "ended", "events"}
    {"op": "end"}  /  {"op": "error", "error"}             (no reply)

That is all a guide can do. The grader alone holds the SimHost connection, the
seed, the perturbation and the score; it answers with frames counted from
where the guide takes over (after the start lag) and state records without
the game clock, the level timer, the trajectory hash, the seed or the action
delays, events with data only where the replay names the keys itself
(OBSERVER_EVENTS), and there is no get, describe, screenshot or
rewind: nothing a guide sees is keyed by a game field's name. A rope is cut by touching it. Anything the guide prints goes to its
log, not to the grader.

Authoring sessions use rs_sim.Sim in-process instead, with the full API.
"""
import json
import math  # noqa: F401  loaded before the Guard, so a guide's import math opens no file
import os
import sys


class SimError(Exception):
    """The host refused a command, or the attempt went wrong."""


class Record(dict):
    """A host record with attribute access (record.position, record.enabled)."""

    __getattr__ = dict.get

    @property
    def x(self):
        return self["position"][0]

    @property
    def y(self):
        return self["position"][1]

    @property
    def vx(self):
        return self["linearVelocity"][0]

    @property
    def vy(self):
        return self["linearVelocity"][1]


class State:
    """The records of one frame (kinds: frame, part, body, collectable, challenge)."""

    def __init__(self, records):
        self.records = [Record(r) for r in records]
        self.frame_record = next((r for r in self.records if r["kind"] == "frame"), Record())
        self.parts = [r for r in self.records if r["kind"] == "part"]
        self.bodies = [r for r in self.records if r["kind"] == "body"]
        self.collectables = [r for r in self.records if r["kind"] == "collectable"]
        self.challenges = [r for r in self.records if r["kind"] == "challenge"]

    def __getattr__(self, name):
        if name in self.frame_record:
            return self.frame_record[name]
        raise AttributeError(name)

    @property
    def pig(self):
        return self.part("Pig")

    def part(self, key):
        """A part by id ("part:1,0:Bellows") or by type when only one has it."""
        if ":" in key:
            found = [p for p in self.parts if p["id"] == key]
        else:
            found = [p for p in self.parts if p["type"] == key]
        if len(found) != 1:
            raise SimError(f"{len(found)} parts match {key}: {[p['id'] for p in found] or 'none'}; "
                           f"frame {self.frame_record.get('frame')} has {[p['id'] for p in self.parts] or 'no parts'}")
        return found[0]

    def parts_of(self, part_type):
        return [p for p in self.parts if p["type"] == part_type]

    def get(self, record_id):
        return next((r for r in self.records if r.get("id") == record_id), None)


# The kinds a guide may observe, and the frame record's fields it sees: no
# game clock ("time"), no level timer ("timeElapsed", which counts from the
# launch and so would give away the start lag) and no trajectory hash.
GUIDE_KINDS = ("frame", "part", "body", "collectable", "goal", "trigger", "challenge")
GUIDE_FRAME_FIELDS = ("kind", "id", "frame", "gameState", "completed", "completionTime",
                      "movementStopped", "broken", "partsInGoal", "ended")
# Events the replay records itself, under keys it writes by hand (SimWorld's
# observers and SimAttempt's End): a guide sees their data. It sees only the
# type and frame of every other event: the harness's own (Launch, Action,
# ActionRejected), whose data names the seed, the issued frame or an action's
# delay, and the EventManager events, whose data SimAttempt.EventData writes
# under the names of the event's fields. Those names are diagnostic output
# that follows the game's code (a renamed field renames its key;
# reflection-sites.txt [field-names]), so no accepted guide can depend on a
# field's name.
OBSERVER_EVENTS = ("End", "PartEnabled", "PartDetached", "JointBroken", "Collected", "PartInGoal")


def guide_records(records, base=0):
    """State records as a guide may see them, with frames counted from `base`."""
    seen = []
    for record in records:
        if record.get("kind") == "frame":
            record = {key: value for key, value in record.items() if key in GUIDE_FRAME_FIELDS}
            if "frame" in record:
                record["frame"] -= base
        seen.append(record)
    return seen


def guide_events(events, base=0):
    """Events as a guide may see them, with frames counted from `base`: only the observers' carry data."""
    return [dict(e, frame=e["frame"] - base) if e["type"] in OBSERVER_EVENTS else {"frame": e["frame"] - base, "type": e["type"]}
            for e in events]


class GuideSim:
    """The Sim a guide gets in acceptance: observe, act, step; nothing else."""

    def __init__(self, channel):
        self._channel = channel
        self.frame = 0
        self.ended = None
        self.events = []
        self.new_events = []
        self._state = None
        self._handlers = {}

    def _request(self, message):
        reply = self._channel(message)
        if not reply.get("ok"):
            raise SimError(reply.get("error"))
        return reply

    # Stepping.

    def step(self, frames=1, until=()):
        """Runs up to `frames` frames; stops after a frame with an `until` event."""
        if self.ended:
            raise SimError(f"The attempt has ended ({self.ended})")
        reply = self._request({"op": "step", "frames": frames, "until": list(until)})
        self.frame = reply["frame"]
        self.ended = reply["ended"]
        self.new_events = [Record(e) for e in reply["events"]]
        self.events += self.new_events
        self._state = None
        for event in self.new_events:
            for handler in self._handlers.get(event["type"], []) + self._handlers.get("*", []):
                handler(event)
        return self.new_events

    def run(self, max_frames=None, until=()):
        """Steps one frame at a time; yields the frame number, stopping on `until`."""
        limit = self.frame + max_frames if max_frames else None
        while not self.ended and (limit is None or self.frame < limit):
            events = self.step(1, until)
            yield self.frame
            if until and any(event["type"] in until for event in events):
                return

    def finish(self, limit):
        """Steps without acting until the attempt ends or reaches frame `limit`."""
        while not self.ended and self.frame < limit:
            self.step(min(500, limit - self.frame))

    def on(self, event_type, handler):
        """Calls handler(event) for every event of this type ("*" for all)."""
        self._handlers.setdefault(event_type, []).append(handler)

    # Observing.

    @property
    def state(self):
        if self._state is None:
            self._state = State(self._request({"op": "observe"})["records"])
        return self._state

    def query(self, kinds=None, ids=None, fields=None):
        return [Record(r) for r in self._request({"op": "observe", "kinds": kinds, "ids": ids, "fields": fields})["records"]]

    # Acting.

    def gadget(self, part_type, direction=None):
        """Presses the run-bar button of this part type (and direction).

        The part is the name the host prints ("Bellows"), or its resource ID
        ("rs:bellows"); either way the records name it "Bellows".
        """
        self._request({"op": "act", "action": "gadget", "type": part_type, "direction": direction})

    def touch(self, part_id, point=None):
        """Taps a part, at its centre or at a world point [x, y]; a rope is cut by touching it."""
        self._request({"op": "act", "action": "touch", "part": part_id,
                       "point": list(point) if point is not None else None})

    # Breakpoints stop authoring sessions only; here they do nothing.

    def breakpoint(self, label=""):
        pass

    def break_on(self, event_type, when=None):
        pass

    def break_at(self, frame):
        pass


# Audit events a guide must never raise. The guide gets no OS access at all:
# no files, no imports but math, no network, no processes, no native code,
# no new code, no frames (gi_frame, tb_frame: the way to this module's
# objects) and no second hook. The first one ends the process at once, so a
# guide cannot catch it.
BLOCKED_EVENTS = ("open", "compile", "exec", "sys.addaudithook", "builtins.input", "object.__getattr__",
                  "code.__new__", "function.__new__", "marshal.", "pickle.", "ctypes.", "socket.", "subprocess.",
                  "os.system", "os.exec", "os.spawn", "os.fork", "os.posix_spawn", "os.kill", "os.putenv",
                  "os.unsetenv", "os.remove", "os.rename", "os.rmdir", "os.mkdir", "os.listdir", "os.scandir",
                  "os.chdir", "os.truncate", "shutil.", "sys._getframe", "sys._current_frames", "gc.", "urllib.",
                  "http.", "ftplib.", "smtplib.", "webbrowser.", "mmap.", "fcntl.", "resource.", "signal.")
ALLOWED_IMPORTS = ("math",)


class Guard:
    """The audit hook that confines guide code (installed after the guide is compiled)."""

    def __init__(self, abort):
        self.abort = abort
        self.active = False
        self.exec_allowed = 0

    def __call__(self, event, args):
        if not self.active:
            return
        if event == "exec" and self.exec_allowed > 0:
            self.exec_allowed -= 1
            return
        if event == "import":
            if args[0] in ALLOWED_IMPORTS:
                return
            self.abort(f"the guide tried to import {args[0]}")
        if any(event == blocked or (blocked.endswith(".") and event.startswith(blocked)) for blocked in BLOCKED_EVENTS):
            self.abort(f"the guide tried {event}")


def main():
    """The guide process: load the guide, run play(sim), report how it ended.

    argv: the file descriptors the grader reads from and writes to. The
    guide's stdin is /dev/null and sys.stdin is None; what it prints goes to
    its log. The grader sends the guide's checked source first, and that
    exact text is what runs.
    """
    from_grader = os.fdopen(int(sys.argv[1]), "r", encoding="utf-8")
    to_grader = os.fdopen(int(sys.argv[2]), "w", encoding="utf-8")
    sys.stdin = None
    # The guide's output goes to a file, so Python buffers it until exit; the
    # grader kills the process group as soon as it reads "end" or "error".
    # Every message flushes what the guide printed before it, so the log
    # keeps it however the process ends (CI lost it on Linux). Past the log
    # cap (RLIMIT_FSIZE) the write fails and the rest is dropped.
    outputs = (sys.stdout, sys.stderr)

    def send(message):
        for output in outputs:
            try:
                output.flush()
            except OSError:
                pass
        to_grader.write(json.dumps(message, separators=(",", ":")) + "\n")
        to_grader.flush()

    def abort(reason):
        try:
            send({"op": "error", "error": "rejected: " + reason})
        finally:
            os._exit(70)

    def channel(message):
        send(message)
        line = from_grader.readline()
        if not line:
            os._exit(0)
        return json.loads(line)

    load = json.loads(from_grader.readline())
    code = compile(load["source"], load["path"], "exec", dont_inherit=True)
    module = {"__name__": "guide", "__builtins__": __builtins__}
    sim = GuideSim(channel)
    guard = Guard(abort)
    sys.addaudithook(guard)
    guard.active = True
    # The hook stays on to the end: everything below runs with it, the
    # reporting of the guide's own exceptions included.
    try:
        guard.exec_allowed = 1
        exec(code, module)
        play = module.get("play")
        if not callable(play):
            raise SimError("the guide defines no play(sim)")
        play(sim)
    except SimError as error:
        flush_output()
        send({"op": "error", "error": str(error)})
        return 0
    except BaseException as error:
        flush_output()
        send({"op": "error", "error": describe_exception(error)})
        return 0
    # The grader may end the process once it has the last message; what the
    # guide printed must be in its log first.
    flush_output()
    send({"op": "end"})
    return 0


def flush_output():
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.flush()
        except (OSError, ValueError):
            pass


def describe_exception(error):
    """A guide's exception as the grader may see it: the type's name and, for
    a built-in type, its message. A guide's own exception class could run
    code in __str__; it is named, not printed."""
    kind = type(error)
    if kind.__module__ != "builtins":
        return "guide exception"
    try:
        message = str(error)
    except BaseException:
        message = ""
    return f"{kind.__name__}: {message}"[:2000]


if __name__ == "__main__":
    raise SystemExit(main())
