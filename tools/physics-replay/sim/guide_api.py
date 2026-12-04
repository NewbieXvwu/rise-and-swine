"""What a guide sees: state records, and the guide side of acceptance.

The acceptance grader (`rs_sim.py guides`) runs every guide in its own
process: `python3 -I -B guide_api.py <guide.py>`, with an empty environment
and a scratch working directory. The guide gets a GuideSim, which talks to the
grader over the process's stdin and stdout, one JSON object per line:

    guide -> grader                         grader -> guide
    {"op": "observe", "kinds", "ids", "fields"}   {"ok", "frame", "records"}
    {"op": "act", "action": "gadget", "type", "direction"}  {"ok"}
    {"op": "act", "action": "touch", "part", "point"}       {"ok"}
    {"op": "step", "frames", "until"}       {"ok", "frame", "ended", "events"}
    {"op": "end"}  /  {"op": "error", "error"}             (no reply)

That is all a guide can do. The grader alone holds the SimHost connection, the
seed, the perturbation and the score; it answers with frames counted from
launch and state records without the game clock, the trajectory hash, the
seed or the action delays, and there is no get, describe, screenshot or
rewind. A rope is cut by touching it. Anything the guide prints goes to its
log, not to the grader.

Authoring sessions use rs_sim.Sim in-process instead, with the full API.
"""
import importlib.util
import json
import os
import sys
import traceback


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
# absolute game clock ("time", which a launch offset moves) and no trajectory
# hash. Everything else in a frame is counted from launch.
GUIDE_KINDS = ("frame", "part", "body", "collectable", "goal", "trigger", "challenge")
GUIDE_FRAME_FIELDS = ("kind", "id", "frame", "timeElapsed", "gameState", "completed", "completionTime",
                      "movementStopped", "broken", "partsInGoal", "ended")
# Events whose data names the seed, the issued frame or an action's delay.
HARNESS_EVENTS = ("Launch", "Action", "ActionRejected")


def guide_records(records):
    """State records as a guide may see them."""
    seen = []
    for record in records:
        if record.get("kind") == "frame":
            record = {key: value for key, value in record.items() if key in GUIDE_FRAME_FIELDS}
        seen.append(record)
    return seen


def guide_events(events):
    """Events as a guide may see them: the harness's own carry no data."""
    return [{"frame": e["frame"], "type": e["type"]} if e["type"] in HARNESS_EVENTS else e for e in events]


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
        """Presses the run-bar button of this part type (and direction)."""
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


def main():
    """The guide process: load the guide, run play(sim), report how it ended."""
    path = sys.argv[1]
    # The protocol keeps the process's own stdin and stdout; the guide's
    # prints go to stderr (its log) and it reads nothing.
    to_grader = os.fdopen(os.dup(1), "w", encoding="utf-8")
    from_grader = os.fdopen(os.dup(0), "r", encoding="utf-8")
    os.dup2(2, 1)
    null = os.open(os.devnull, os.O_RDONLY)
    os.dup2(null, 0)
    os.close(null)

    def send(message):
        to_grader.write(json.dumps(message, separators=(",", ":")) + "\n")
        to_grader.flush()

    def channel(message):
        send(message)
        line = from_grader.readline()
        if not line:
            raise SystemExit(0)
        return json.loads(line)

    sim = GuideSim(channel)
    try:
        spec = importlib.util.spec_from_file_location("guide", path)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        module.play(sim)
    except SimError as error:
        send({"op": "error", "error": str(error)})
        return 0
    except Exception:
        send({"op": "error", "error": traceback.format_exc(limit=-3)})
        return 0
    send({"op": "end"})
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
