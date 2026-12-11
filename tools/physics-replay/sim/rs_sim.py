#!/usr/bin/env python3
"""Controller library and command line for the game's SimHost.

The SimHost (Assets/Scripts/Game/Replay/SimHost.cs) runs one
attempt of a level in lockstep: it runs a frame only when the controller
asks, and waits otherwise. This module talks to it over a local TCP socket,
one JSON object per line. Standard library only.

    from rs_sim import Sim
    with Sim("episode_1/level_05", "one-star", seed=3) as sim:
        sim.gadget("Bellows")
        for frame in sim.run(600):
            if sim.state.pig.vx < 0.5:
                sim.gadget("Bellows")
    print(sim.result)

Command line (python3 -I rs_sim.py --help):
    guides     run every guide on new, perturbed seeds (the acceptance run)
    selftest   pause, breakpoint, screenshot and rewind invariance checks
    describe   write a level's full description as JSONL
    session    start, inspect and drive a paused attempt across separate
               commands: session start, step, state, events, screenshot,
               act, eval, continue, rewind, result, status, stop
    trial      run one guide under the acceptance jitter on authoring seeds
    jobs       queue guides/trial/coverage/describe runs on every free slot:
               jobs submit, status, wait, result, cancel, runner
    stats      summarize the session telemetry (where the wall time went)
See tools/physics-replay/README.md and sandbox/README.md.
"""
import argparse
import base64
import fcntl
import importlib.util
import json
import os
import random
import re
import select
import shutil
import signal
import socket
import struct
import subprocess
import sys
import tempfile
import threading
import time
import traceback
import zlib

# Never write __pycache__ next to the guides: the Unity Editor watches the
# project folder, and a handful of new .pyc files makes it force a script
# recompile in the middle of a Play session (which fails the host test).
sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, HERE)
import guide_header  # noqa: E402
import level_index  # noqa: E402
import telemetry  # noqa: E402
from guide_api import GUIDE_KINDS, Record, SimError, State, guide_events, guide_records  # noqa: E402,F401

DEFAULT_HOST = "127.0.0.1:47610"
# Acceptance draws new seeds for every run (acceptance_seeds) and records
# them in the report, so nobody can know them while writing a guide. Authoring
# uses small seeds (1, 2, 3, ...), below the acceptance range.
ACCEPTANCE_SEEDS = 10
MIN_ACCEPTANCE_SEED = 1 << 20
# The selftest's fixed seed: it compares runs with each other, not with a bar.
SELFTEST_SEED = 20261201
GUIDE_RUNNER = os.path.join(HERE, "guide_api.py")
# Bounds of one guide process: how long it may think between two messages
# and in all, how large a message and its log may be, how much memory it
# may use, and how many requests it may send per frame.
GUIDE_TIMEOUT = 300.0
GUIDE_ATTEMPT_SECONDS = 1800.0
GUIDE_MESSAGE_BYTES = 1 << 20
GUIDE_LOG_BYTES = 1 << 20
GUIDE_MEMORY_BYTES = 1 << 30
GUIDE_REQUESTS_PER_FRAME = 50
# The acceptance run moves every attempt as two tries of a real player
# differ: the guide takes over 0..MAX_START_LAG frames after the launch, and
# every action applies after a reaction delay of 0..MAX_REACTION_DELAY frames
# (Perturbation).
MAX_START_LAG = 15
MAX_REACTION_DELAY = 3
# Pumps the bellows at many frames, so the rewind replays several actions.
SELFTEST_GUIDE = "episode_1/level_05/bellows-dash.py"
# A bird level: sleeping birds add up the noise of sounds that are playing,
# and the sound repeat limiter reads the real-time clock, so a wall-clock
# pause would show up here first (tools/physics-replay/README.md).
BIRD_LEVEL = "episode_4/scenario_56"
BIRD_BLUEPRINT = "one-star"
BIRD_FRAMES = 1000


class RestartNeeded(SimError):
    """The host's game clock has run an attempt; a fresh one needs a new session."""


class HostLost(SimError):
    """The SimHost went away without a restart reply, or did not come back.

    An infrastructure failure, never the result of a guide: acceptance runs
    the attempt again once, then stops (exit 3) instead of grading it."""


def _address_value(text):
    return text or os.environ.get("RS_SIM_ENDPOINT") or os.environ.get("RS_SIM_HOST")


def _endpoint_candidate(value):
    # A slot's endpoint lives in its root (sandbox/slots.py, Slot.root).
    if value.startswith("slot:") or value.startswith("slot-"):
        return os.path.join(os.environ.get("RS_SIM_DATA", "/mnt/data"), f"rs-simhost-slot-{value[5:]}", "endpoint.json")
    return value


def supervisor_status(text):
    """What the slot's supervisor (sandbox/player.py) says of its player:
    "ready", "starting" or "stopped", read from the slot's live endpoint.json
    (a ready file names that slot's root). None for a host:port address or a
    supervisor that does not publish a status."""
    value = _address_value(text)
    if not value:
        return None
    candidate = _endpoint_candidate(value)
    try:
        with open(candidate, encoding="utf-8") as handle:
            endpoint = json.load(handle)
        live = os.path.join(endpoint.get("root") or "", "endpoint.json")
        if endpoint.get("root") and os.path.abspath(live) != os.path.abspath(candidate):
            with open(live, encoding="utf-8") as handle:
                endpoint = json.load(handle)
    except (OSError, ValueError):
        return None
    status = endpoint.get("status")
    if status is None:
        return None
    try:
        os.kill(int(endpoint["pid"]), 0)
    except PermissionError:
        pass
    except (OSError, KeyError, TypeError, ValueError):
        # The supervisor itself is gone: nothing will restart the player.
        return "stopped"
    return status


def resolve_address(text):
    """An endpoint file, a slot name, or host:port. Never guess a fixed port."""
    value = _address_value(text)
    if value:
        candidate = _endpoint_candidate(value)
        if os.path.isfile(candidate):
            with open(candidate, encoding="utf-8") as handle:
                endpoint = json.load(handle)
            if "address" in endpoint:
                return endpoint["address"]
        if value.startswith("slot:") or value.startswith("slot-"):
            raise SimError(f"slot endpoint {candidate} does not exist")
        # An endpoint or ready file that is not there yet must not fall
        # through to host:port parsing ("invalid literal for int()").
        if "/" in value or value.endswith(".json"):
            raise SimError(f"ready file {value} not found; is the player running? "
                           "check player.py --status --ready-file <path>")
    if not value:
        raise SimError("pass --host <endpoint.json|slot:N|host:port>; never guess a fixed port")
    return value


def parse_address(text):
    host, _, port = resolve_address(text).rpartition(":")
    return host or "127.0.0.1", int(port)


def host_slot(text):
    """The sandbox slot behind --host, for telemetry; None when it is not known."""
    value = text or os.environ.get("RS_SIM_ENDPOINT") or os.environ.get("RS_SIM_HOST")
    if not value:
        return None
    if value.startswith("slot:") or value.startswith("slot-"):
        return int(value[5:]) if value[5:].isdigit() else None
    try:
        if os.path.isfile(value):
            with open(value, encoding="utf-8") as handle:
                slot = json.load(handle).get("slot")
            return slot if isinstance(slot, int) else None
        port = int(value.rpartition(":")[2])
    except (OSError, ValueError, AttributeError):
        return None
    index = port - int(os.environ.get("RS_SIM_PORT_BASE", 47610))
    return index if 0 <= index < 64 else None


class Connection:
    """One controller connection to the SimHost."""

    def __init__(self, address=None, timeout=120.0):
        self.address = address
        self.timeout = timeout
        # A monotonic time by which every reply must have come (an
        # acceptance attempt's deadline), or None to wait as long as it takes.
        self.deadline = None
        telemetry.ensure_library_command()
        self.connect()

    def connect(self):
        """Connects to the host. Behind a slot's supervisor it waits as long
        as the supervisor says a player is starting (the supervisor gives up
        on a player that does not listen), and fails at once when it says
        none will come; otherwise it waits up to `timeout` seconds."""
        host, port = parse_address(self.address)
        deadline = time.monotonic() + self.timeout
        while True:
            status = supervisor_status(self.address)
            if status == "stopped":
                raise HostLost(f"No SimHost at {host}:{port}: its supervisor stopped (see the slot's player.log "
                               "and unity.log)")
            if status == "starting":
                deadline = time.monotonic() + self.timeout
            else:
                try:
                    self.socket = socket.create_connection((host, port), timeout=5)
                    break
                except OSError:
                    pass
            if time.monotonic() > deadline:
                raise HostLost(f"No SimHost at {host}:{port} (start one: tools/physics-replay/README.md)")
            time.sleep(0.2)
        self.socket.settimeout(None)
        self.socket.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        self.file = self.socket.makefile("rwb")

    def request(self, command, **fields):
        message = {"cmd": command}
        message.update({key: value for key, value in fields.items() if value is not None})
        self.socket.settimeout(None if self.deadline is None else max(0.1, self.deadline - time.monotonic()))
        try:
            self.file.write((json.dumps(message, separators=(",", ":")) + "\n").encode("utf-8"))
            self.file.flush()
            line = self.file.readline()
        except TimeoutError:
            # A reply that may still come would answer the next request:
            # start over on a new connection (the host ends the attempt).
            self.deadline = None
            self.reconnect()
            raise SimError(f"The SimHost did not answer {command} before the attempt's deadline") from None
        except OSError as error:
            raise HostLost(f"The SimHost connection broke during {command}: {error}") from None
        if not line:
            # A host that ends its session replies "restart" first
            # (RestartNeeded); one that just goes away has crashed or hung.
            raise HostLost(f"The SimHost closed the connection during {command}")
        reply = json.loads(line)
        if not reply.get("ok"):
            if reply.get("restart"):
                raise RestartNeeded(reply.get("error"))
            raise SimError(f"{command}: {reply.get('error')}")
        return reply

    def reconnect(self):
        """Waits for the host's next session (the Editor starts one) and connects to it."""
        self.close()
        time.sleep(0.5)
        self.connect()

    def close(self):
        try:
            self.file.close()
            self.socket.close()
        except OSError:
            pass


class Perturbation:
    """The seeded jitter of one acceptance attempt.

    The seed alone changes only Contraption.GameplayRandom, which most
    contraptions never draw from: every held-out seed would replay one
    trajectory, and a guide timed to that trajectory would pass them all.
    Here the seed also draws a start lag and a delay for each action, as a
    player's reactions vary. Drawn with Python's own generator from the
    seed, so an attempt still repeats exactly; the game's random sequence is
    untouched.

    The start lag is how long after the launch the guide first sees the
    level: the attempt runs that many frames without input (Sim.load), and
    the guide counts its frames from where it takes over (serve_guide). A
    press at the guide's frame 7 is issued 7 to 22 frames after the launch,
    so a guide timed from the launch meets a different run each attempt, while
    a guide that waits for the state it needs acts at the same moment
    whatever the lag. It replaced an offset of the game clock at launch,
    which the game makes nearly inert: the level and the contraption both
    start at Play, so only the float rounding of `Time.time - start` in
    self-timed parts moved, and 382 of 426 attempt pairs with equal delays
    ended with equal hashes (PR #297).
    """

    def __init__(self, seed):
        self.seed = seed
        self.rewind(0)

    def rewind(self, count):
        """Back to the state after drawing the start lag and `count` delays."""
        self.random = random.Random(f"rs-sim-acceptance:{self.seed}")
        self.start_lag = self.random.randint(0, MAX_START_LAG)
        self.delays = []
        for _ in range(count):
            self.delay()

    def delay(self):
        delay = self.random.randint(0, MAX_REACTION_DELAY)
        self.delays.append(delay)
        return delay

    def record(self):
        return {"startLag": self.start_lag, "delays": list(self.delays)}


class Sim:
    """One attempt on a SimHost: load, step, observe, act.

    interactive=True makes breakpoints stop the script (used by sessions);
    otherwise breakpoints do nothing, so guides may keep them.

    fresh=True (the default) launches at the fixed clock tick of a new host
    session, so the attempt repeats bit for bit; fresh=False loads at the
    host's current clock: quicker for exploring, but not repeatable.

    perturbation=Perturbation(seed) runs the attempt as acceptance does
    (`guides`): load() also runs the start lag, so `frame` starts there;
    without it, nothing is delayed.
    """

    def __init__(self, level, blueprint, seed, address=None, max_frames=None, interactive=False, connection=None, fresh=True,
                 perturbation=None):
        self.level = level
        self.blueprint = blueprint
        self.seed = seed
        self.max_frames = max_frames
        self.fresh = fresh
        self.perturbation = perturbation
        self.interactive = interactive
        self.connection = connection or Connection(address)
        self.frame = 0
        self.ended = None
        self.events = []
        self.new_events = []
        self.handlers = {}
        self.break_events = []
        self.break_frames = set()
        self.on_break = None
        self._state = None
        self._trace = None
        self.loaded = False
        # Every action sent in this attempt, with the frame it was issued for
        # and its delay: a rewind sends them again, pending ones included.
        self.queued = []

    def __enter__(self):
        self.load()
        return self

    def __exit__(self, *exc):
        self.close()

    def request(self, command, **fields):
        return self.connection.request(command, **fields)

    def load(self):
        while True:
            try:
                reply = self.request("load", level=self.level, blueprint=self.blueprint, seed=self.seed,
                                     maxFrames=self.max_frames, fresh=self.fresh)
                break
            except RestartNeeded:
                self.connection.reconnect()
        self.loaded = True
        self.frame = reply["frame"]
        self.ended = None
        self.events = []
        self.queued = []
        self._take(reply["events"])
        if self.perturbation and self.perturbation.start_lag:
            # The run goes on without input until the guide takes over.
            self.step(self.perturbation.start_lag)
        return self

    def close(self):
        if self.loaded:
            try:
                self.request("end")
            except (SimError, OSError):
                pass
            self.loaded = False
        if self._trace:
            self._trace.close()
            self._trace = None
        self.connection.close()

    def _take(self, events):
        self.new_events = [Record(e) for e in events]
        self.events += self.new_events
        self._state = None
        for event in self.new_events:
            if event["type"] == "ActionRejected":
                raise SimError(f"frame {event['frame']}: {event['data']['rejected']}")
        for event in self.new_events:
            for handler in self.handlers.get(event["type"], []) + self.handlers.get("*", []):
                handler(event)

    # Stepping.

    def step(self, frames=1, until=()):
        """Runs up to `frames` frames; stops after a frame with an `until` event."""
        if self.ended:
            raise SimError(f"The attempt has ended ({self.ended})")
        reply = self.request("step", frames=frames, until=list(until) or None)
        telemetry.count_frames(reply["frame"] - self.frame)
        self.frame = reply["frame"]
        self.ended = reply["ended"]
        self._take(reply["events"])
        if self._trace:
            self._trace.write(self)
        self._check_breaks()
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
        self.handlers.setdefault(event_type, []).append(handler)

    # Observing.

    @property
    def state(self):
        if self._state is None:
            self._state = State(self.request("state")["records"])
        return self._state

    def query(self, kinds=None, ids=None, fields=None):
        return [Record(r) for r in self.request("state", kinds=kinds, ids=ids, fields=fields)["records"]]

    def get(self, object_id, path=None):
        """A field (or engine property) at a path below an object id."""
        return self.request("get", id=object_id, path=path)["value"]

    def describe(self, kinds=None, path=None):
        """Everything physics and goal logic see, as records; also writes JSONL to path."""
        records = [Record(r) for r in self.request("describe", kinds=kinds)["records"]]
        if path:
            with open(path, "w", encoding="utf-8") as handle:
                for record in records:
                    handle.write(json.dumps(record, separators=(",", ":"), sort_keys=True) + "\n")
        return records

    def screenshot(self, path, width=1280, height=720, camera="follow", rect=None, overlay=False):
        """Renders the current frame with the game's cameras to a PNG file."""
        with RenderSlot():
            reply = self.request("screenshot", width=width, height=height, camera=camera, rect=rect)
            png = base64.b64decode(reply["png"])
            if overlay:
                image = Image.from_png(png)
                draw_overlay(image, reply["worldToClip"], self.describe(["collider", "goal", "collectable"]), self.state)
                png = image.to_png()
        with open(path, "wb") as handle:
            handle.write(png)
        return reply

    @property
    def result(self):
        return self.request("result")["result"]

    def hashes(self):
        return self.request("hashes")["hashes"]

    def trace(self, path, kinds=None, ids=None, fields=None):
        """Writes the state records of every later frame to a JSONL file."""
        self._trace = Trace(path, kinds, ids, fields)

    # Acting: what a player can do. Applied in the next frame's input phase.

    def _delay(self):
        return self.perturbation.delay() if self.perturbation else None

    def _act(self, **fields):
        fields = {key: value for key, value in fields.items() if value is not None}
        # Recorded whether or not the host takes it: a refused action has
        # drawn its delay too, and a rewind must draw the same sequence.
        entry = {"issued": self.frame + 1, "fields": fields, "accepted": False}
        self.queued.append(entry)
        self.request("act", **fields)
        entry["accepted"] = True

    def gadget(self, part_type, direction=None):
        """Presses the run-bar button of this part type (and direction).

        The part is the name the host prints ("Bellows"), or its resource ID
        ("rs:bellows", which a mod's part needs); the host replies with the name.
        """
        self._act(action="gadget", type=part_type, direction=direction, delay=self._delay())

    def touch(self, part_id, point=None):
        """Taps a part, at its centre or at a world point [x, y]; a rope is cut by touching it."""
        self._act(action="touch", part=part_id, point=list(point) if point is not None else None, delay=self._delay())

    def rewind(self, frame):
        """Re-runs the attempt from launch to `frame`, with the actions issued up to there.

        Every action issued for a frame up to `frame` is sent again at the
        frame it was issued for, with its own delay, so an action still
        waiting out its delay at `frame` is pending again; the perturbation
        is wound back to draw the same delays for the actions that follow.
        Returns {"exact": ..., "firstMismatch": ...}: whether every frame's
        trajectory hash and every action outcome up to `frame` matched the
        first run's.
        """
        first = self.perturbation.start_lag if self.perturbation else 0
        if frame < first or frame > self.frame:
            raise SimError(f"rewind to a frame between {first} (the start lag) and {self.frame}")
        original = [entry for entry in self.result["actions"] if entry["frame"] <= frame]
        issued = [entry for entry in self.queued if entry["issued"] <= frame]
        actions = [entry for entry in issued if entry.get("accepted", True)]
        original_rejected = any("rejected" in entry for entry in original)
        before = self.hashes()[:frame]
        self.request("end")
        self.loaded = False
        self.load()
        if self.perturbation:
            # One delay per action issued, the refused ones included.
            self.perturbation.rewind(len(issued))
        self.queued = [entry for entry in issued if not entry.get("accepted", True)]
        replayed = 0
        replay_error = None
        while self.frame < frame and not self.ended:
            while replayed < len(actions) and actions[replayed]["issued"] == self.frame + 1:
                try:
                    self.request("act", **actions[replayed]["fields"])
                except (SimError, OSError) as error:
                    replay_error = error
                    break
                self.queued.append(actions[replayed])
                replayed += 1
            if replay_error is not None:
                break
            reply = self.request("step", frames=1)
            telemetry.count_frames(reply["frame"] - self.frame)
            self.frame = reply["frame"]
            self.ended = reply["ended"]
            self.events += [Record(e) for e in reply["events"]]
            self._state = None
        after = self.hashes()[:frame]
        mismatch = next((i + 1 for i, (a, b) in enumerate(zip(before, after)) if a != b), None)
        if mismatch is None and len(before) != len(after):
            mismatch = min(len(before), len(after)) + 1

        def signature(entry):
            return (entry["frame"], json.dumps(entry.get("action"), sort_keys=True),
                    "applied" in entry, json.dumps(entry.get("applied"), sort_keys=True),
                    entry.get("rejected"))

        replayed_actions = [entry for entry in self.result["actions"] if entry["frame"] <= frame]
        actions_match = [signature(entry) for entry in original] == [signature(entry) for entry in replayed_actions]
        exact = (mismatch is None and not original_rejected and replay_error is None
                 and replayed == len(actions) and actions_match)
        return {"frame": self.frame, "exact": exact, "firstMismatch": mismatch,
                "replayedActions": replayed, "replayError": None if replay_error is None else str(replay_error)}

    # Breakpoints: stop the script here when interactive, else nothing.

    def breakpoint(self, label=""):
        if self.interactive and self.on_break:
            self.on_break(label)

    def break_on(self, event_type, when=None):
        self.break_events.append((event_type, when))

    def break_at(self, frame):
        self.break_frames.add(frame)

    def _check_breaks(self):
        if not (self.interactive and self.on_break):
            return
        if self.frame in self.break_frames:
            self.on_break(f"frame {self.frame}")
        for event in self.new_events:
            for event_type, when in self.break_events:
                if event["type"] == event_type and (when is None or when(event)):
                    self.on_break(f"{event_type} at frame {event['frame']}")


class RenderSlot:
    """Limit concurrent screenshots across the four sandbox players.

    Four players rendering 1600x900 at once can exceed the 4 GiB VM. This is a
    package-only guard: on a machine without /mnt/data it quietly does nothing.
    """

    def __init__(self):
        self.handle = None

    def __enter__(self):
        directory = os.environ.get("RS_SIM_RENDER_SLOTS", "/mnt/data/rs-sim-render-slots")
        try:
            os.makedirs(directory, exist_ok=True)
            for index in range(2):
                handle = open(os.path.join(directory, f"render-{index}"), "a+")
                try:
                    fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    handle.close()
                    continue
                self.handle = handle
                break
        except OSError:
            self.handle = None
        return self

    def __exit__(self, *exc):
        if self.handle is not None:
            fcntl.flock(self.handle, fcntl.LOCK_UN)
            self.handle.close()
            self.handle = None


class Trace:
    def __init__(self, path, kinds, ids, fields):
        self.handle = open(path, "w", encoding="utf-8")
        self.filter = {"kinds": kinds, "ids": ids, "fields": fields}

    def write(self, sim):
        records = sim.request("state", **{k: v for k, v in self.filter.items() if v is not None})["records"]
        for record in records:
            record["frame"] = sim.frame
            self.handle.write(json.dumps(record, separators=(",", ":"), sort_keys=True) + "\n")

    def close(self):
        self.handle.close()


# PNG images, drawing and the overlay, standard library only.


class Image:
    def __init__(self, width, height, background=(0, 0, 0)):
        self.width = width
        self.height = height
        self.pixels = bytearray(bytes(background) * (width * height))

    @classmethod
    def from_png(cls, data):
        if data[:8] != b"\x89PNG\r\n\x1a\n":
            raise SimError("not a PNG")
        offset = 8
        chunks = []
        header = None
        while offset < len(data):
            length, kind = struct.unpack(">I4s", data[offset:offset + 8])
            body = data[offset + 8:offset + 8 + length]
            offset += 12 + length
            if kind == b"IHDR":
                header = struct.unpack(">IIBBBBB", body)
            elif kind == b"IDAT":
                chunks.append(body)
        width, height, depth, color, _, _, interlace = header
        if depth != 8 or color not in (2, 6) or interlace:
            raise SimError("only 8-bit RGB or RGBA PNGs are read")
        channels = 3 if color == 2 else 4
        raw = zlib.decompress(b"".join(chunks))
        stride = width * channels
        image = cls(width, height)
        previous = bytearray(stride)
        position = 0
        for y in range(height):
            kind = raw[position]
            line = bytearray(raw[position + 1:position + 1 + stride])
            position += 1 + stride
            for i in range(stride):
                left = line[i - channels] if i >= channels else 0
                up = previous[i]
                corner = previous[i - channels] if i >= channels else 0
                if kind == 1:
                    line[i] = (line[i] + left) & 255
                elif kind == 2:
                    line[i] = (line[i] + up) & 255
                elif kind == 3:
                    line[i] = (line[i] + (left + up) // 2) & 255
                elif kind == 4:
                    p = left + up - corner
                    pa, pb, pc = abs(p - left), abs(p - up), abs(p - corner)
                    predictor = left if pa <= pb and pa <= pc else up if pb <= pc else corner
                    line[i] = (line[i] + predictor) & 255
            previous = line
            for x in range(width):
                source = x * channels
                target = (y * width + x) * 3
                image.pixels[target:target + 3] = line[source:source + 3]
        return image

    def to_png(self):
        rows = b"".join(b"\x00" + bytes(self.pixels[y * self.width * 3:(y + 1) * self.width * 3]) for y in range(self.height))

        def chunk(kind, body):
            return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

        return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", self.width, self.height, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(rows, 6)) + chunk(b"IEND", b""))

    def put(self, x, y, color):
        if 0 <= x < self.width and 0 <= y < self.height:
            index = (y * self.width + x) * 3
            self.pixels[index:index + 3] = bytes(color)

    def line(self, a, b, color):
        x0, y0 = int(round(a[0])), int(round(a[1]))
        x1, y1 = int(round(b[0])), int(round(b[1]))
        if max(abs(x0), abs(y0), abs(x1), abs(y1)) > 100000:
            return
        dx, dy = abs(x1 - x0), -abs(y1 - y0)
        sx, sy = (1 if x0 < x1 else -1), (1 if y0 < y1 else -1)
        error = dx + dy
        while True:
            self.put(x0, y0, color)
            if x0 == x1 and y0 == y1:
                return
            twice = 2 * error
            if twice >= dy:
                error += dy
                x0 += sx
            if twice <= dx:
                error += dx
                y0 += sy

    def circle(self, centre, radius, color):
        steps = max(12, int(radius * 2))
        points = [(centre[0] + radius * _cos(i, steps), centre[1] + radius * _sin(i, steps)) for i in range(steps + 1)]
        for a, b in zip(points, points[1:]):
            self.line(a, b, color)

    def text(self, x, y, text, color, scale=2):
        for character in text.upper():
            glyph = FONT.get(character, FONT["?"])
            for row, bits in enumerate(glyph):
                for column in range(3):
                    if bits & (4 >> column):
                        for i in range(scale):
                            for j in range(scale):
                                self.put(int(x) + column * scale + i, int(y) + row * scale + j, color)
            x += 4 * scale


def _cos(i, steps):
    import math
    return math.cos(2 * math.pi * i / steps)


def _sin(i, steps):
    import math
    return math.sin(2 * math.pi * i / steps)


# A 3x5 pixel font: each glyph is five rows of three bits.
FONT = {
    " ": (0, 0, 0, 0, 0), "?": (6, 1, 2, 0, 2), ":": (0, 2, 0, 2, 0), ",": (0, 0, 0, 2, 4), ".": (0, 0, 0, 0, 2),
    "-": (0, 0, 7, 0, 0), "_": (0, 0, 0, 0, 7), "/": (1, 1, 2, 4, 4), "#": (5, 7, 5, 7, 5), "[": (6, 4, 4, 4, 6),
    "]": (3, 1, 1, 1, 3), "(": (2, 4, 4, 4, 2), ")": (2, 1, 1, 1, 2),
    "0": (7, 5, 5, 5, 7), "1": (2, 6, 2, 2, 7), "2": (7, 1, 7, 4, 7), "3": (7, 1, 3, 1, 7), "4": (5, 5, 7, 1, 1),
    "5": (7, 4, 7, 1, 7), "6": (7, 4, 7, 5, 7), "7": (7, 1, 2, 2, 2), "8": (7, 5, 7, 5, 7), "9": (7, 5, 7, 1, 7),
    "A": (2, 5, 7, 5, 5), "B": (6, 5, 6, 5, 6), "C": (3, 4, 4, 4, 3), "D": (6, 5, 5, 5, 6), "E": (7, 4, 6, 4, 7),
    "F": (7, 4, 6, 4, 4), "G": (3, 4, 5, 5, 3), "H": (5, 5, 7, 5, 5), "I": (7, 2, 2, 2, 7), "J": (1, 1, 1, 5, 2),
    "K": (5, 5, 6, 5, 5), "L": (4, 4, 4, 4, 7), "M": (5, 7, 7, 5, 5), "N": (6, 5, 5, 5, 5), "O": (2, 5, 5, 5, 2),
    "P": (6, 5, 6, 4, 4), "Q": (2, 5, 5, 6, 3), "R": (6, 5, 6, 5, 5), "S": (3, 4, 2, 1, 6), "T": (7, 2, 2, 2, 2),
    "U": (5, 5, 5, 5, 7), "V": (5, 5, 5, 5, 2), "W": (5, 5, 7, 7, 5), "X": (5, 5, 2, 5, 5), "Y": (5, 5, 2, 2, 2),
    "Z": (7, 1, 2, 4, 7),
}

COLORS = {
    "solid": (255, 220, 0), "trigger": (0, 200, 255), "goal": (255, 0, 255), "collectable": (0, 255, 80),
    "part": (255, 60, 60), "trajectory": (255, 255, 255),
}


class Projection:
    """World point -> pixel, from a 4x4 world-to-clip matrix (row-major)."""

    def __init__(self, matrix, width, height):
        self.m = matrix
        self.width = width
        self.height = height

    def __call__(self, point):
        x, y = point[0], point[1]
        z = point[2] if len(point) > 2 else 0.0
        m = self.m
        cx = m[0] * x + m[1] * y + m[2] * z + m[3]
        cy = m[4] * x + m[5] * y + m[6] * z + m[7]
        cw = m[12] * x + m[13] * y + m[14] * z + m[15]
        cw = cw or 1.0
        return ((cx / cw + 1) / 2 * self.width, (1 - cy / cw) / 2 * self.height)

    @classmethod
    def fit(cls, xmin, ymin, xmax, ymax, width, height, margin=0.05):
        """An orthographic projection that shows the rectangle."""
        w, h = (xmax - xmin) or 1.0, (ymax - ymin) or 1.0
        xmin, xmax, ymin, ymax = xmin - w * margin, xmax + w * margin, ymin - h * margin, ymax + h * margin
        scale = min(width / (xmax - xmin), height / (ymax - ymin))
        cx, cy = (xmin + xmax) / 2, (ymin + ymax) / 2
        sx, sy = 2 * scale / width, 2 * scale / height
        return cls([sx, 0, 0, -cx * sx, 0, sy, 0, -cy * sy, 0, 0, 1, 0, 0, 0, 0, 1], width, height)


def draw_colliders(image, project, records):
    goals = {v for r in records if r["kind"] in ("goal", "collectable") for v in r.get("volumes", [])}
    for record in records:
        if record["kind"] != "collider" or not record.get("enabled") or record.get("layer") in ("UI", "GUI", "HUD"):
            continue
        color = COLORS["goal"] if record["id"] in goals else COLORS["trigger"] if record["isTrigger"] else COLORS["solid"]
        if "worldCorners" in record:
            corners = [project(c) for c in record["worldCorners"]]
            for i in range(8):
                for bit in (1, 2, 4):
                    if not i & bit:
                        image.line(corners[i], corners[i | bit], color)
        elif "worldRadius" in record:
            centre = project(record["worldCenter"])
            edge = project([record["worldCenter"][0] + record["worldRadius"], record["worldCenter"][1], record["worldCenter"][2]])
            image.circle(centre, abs(edge[0] - centre[0]), color)
        elif "worldVertices" in record:
            vertices = [project(v) for v in record["worldVertices"]]
            triangles = record["triangles"]
            seen = set()
            for t in range(0, len(triangles), 3):
                for a, b in ((0, 1), (1, 2), (2, 0)):
                    edge = tuple(sorted((triangles[t + a], triangles[t + b])))
                    if edge not in seen:
                        seen.add(edge)
                        image.line(vertices[edge[0]], vertices[edge[1]], color)
    for record in records:
        if record["kind"] in ("goal", "collectable"):
            x, y = project(record["position"])
            image.text(x + 4, y - 14, record["kind"] if record["kind"] == "goal" else "box" + (" ok" if record.get("collected") else ""),
                       COLORS[record["kind"]])


def draw_overlay(image, matrix, records, state):
    project = Projection(matrix, image.width, image.height)
    draw_colliders(image, project, records)
    for part in state.parts:
        x, y = project(part["position"])
        image.circle((x, y), 3, COLORS["part"])
        image.text(x + 4, y + 4, part["id"].split(":", 1)[1], COLORS["part"], scale=1)


def plot(path, describe_records, trace_records, width=1600, height=900):
    """Geometry and trajectories of a trace as a PNG, for a reader without the game."""
    points = [r["position"] for r in trace_records if r.get("kind") == "part" and "position" in r]
    solids = [c for r in describe_records if r["kind"] == "collider" and r.get("enabled") and not r["isTrigger"]
              for c in r.get("worldCorners", [])]
    xs = [p[0] for p in points + solids] or [0, 1]
    ys = [p[1] for p in points + solids] or [0, 1]
    if points:
        # Frame the trajectory with some of the level around it.
        xs = [p[0] for p in points]
        ys = [p[1] for p in points]
        pad = max(max(xs) - min(xs), max(ys) - min(ys), 10) * 0.3
        xs += [min(xs) - pad, max(xs) + pad]
        ys += [min(ys) - pad, max(ys) + pad]
    project = Projection.fit(min(xs), min(ys), max(xs), max(ys), width, height)
    image = Image(width, height, (24, 24, 32))
    draw_colliders(image, project, describe_records)
    paths = {}
    for record in trace_records:
        if record.get("kind") == "part" and "position" in record:
            paths.setdefault(record["id"], []).append(project(record["position"]))
    for part_id, track in sorted(paths.items()):
        color = COLORS["trajectory"] if part_id.endswith(":Pig") else (120, 120, 160)
        for a, b in zip(track, track[1:]):
            image.line(a, b, color)
    with open(path, "wb") as handle:
        handle.write(image.to_png())


# Guides.


def load_guide(header):
    spec = importlib.util.spec_from_file_location(f"guide_{abs(hash(header.path))}", os.path.join(ROOT, header.path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def target_reached(result, target):
    if not result["completed"]:
        return False
    if target == "goal":
        return True
    done = {c["number"] for c in result["challenges"] if c["completed"]}
    return all(number in done for number in target)


def run_guide(header, seed, address=None, connection=None):
    """One trusted, unperturbed attempt in this process (the selftest's).

    Acceptance never runs a guide here: grade_guide runs it in its own
    process with the perturbation.
    """
    module = load_guide(header)
    sim = Sim(header.level, header.blueprint, seed, address=address, max_frames=header.max_frames, connection=connection)
    telemetry.count_attempt()
    started = time.monotonic()
    try:
        sim.load()
        error = None
        try:
            module.play(sim)
            sim.finish(header.max_frames)
        except HostLost:
            raise
        except SimError as failure:
            error = str(failure)
        result = sim.result
        result["error"] = error
        result["hashes"] = sim.hashes()
        result["reached"] = error is None and target_reached(result, header.target)
        result["seconds"] = round(time.monotonic() - started, 3)
        return result
    finally:
        if sim.loaded:
            try:
                sim.request("end")
            except SimError:
                pass
            sim.loaded = False


def acceptance_seeds(count):
    """New seeds for one acceptance run, from the OS: known only once drawn."""
    seeds = []
    while len(seeds) < count:
        seed = MIN_ACCEPTANCE_SEED + int.from_bytes(os.urandom(4), "big") % ((1 << 31) - MIN_ACCEPTANCE_SEED)
        if seed not in seeds:
            seeds.append(seed)
    return seeds


def _guide_preexec(grader):
    """preexec_fn of a guide process: cap what it can write and allocate, and
    die with the grader.

    On Linux (the sandbox) the kernel kills the guide when the grader exits
    however it exits (PR_SET_PDEATHSIG survives exec); macOS has neither
    that nor RLIMIT_AS, and a development run there goes on without them.
    The grader also kills the guide's process group on every way out.
    """
    def preexec():
        import resource
        resource.setrlimit(resource.RLIMIT_FSIZE, (GUIDE_LOG_BYTES, GUIDE_LOG_BYTES))
        if not sys.platform.startswith("linux"):
            return
        resource.setrlimit(resource.RLIMIT_AS, (GUIDE_MEMORY_BYTES, GUIDE_MEMORY_BYTES))
        import ctypes
        if ctypes.CDLL(None, use_errno=True).prctl(1, signal.SIGKILL) != 0:  # PR_SET_PDEATHSIG
            os._exit(71)
        if os.getppid() != grader:
            os._exit(72)
    return preexec


class GuideProcess:
    """One guide running in its own Python process (guide_api.py).

    The guide talks to the grader over two private pipes; its stdin is
    /dev/null and its output goes to `log`. It starts in a scratch directory
    with an empty environment, at most GUIDE_LOG_BYTES of file writes and
    GUIDE_MEMORY_BYTES of memory, and guide_api.Guard confines it further.
    Every message has a deadline for the whole line and for the reply, and
    a size limit; the attempt has a deadline of its own.
    """

    def __init__(self, path, source, log, deadline):
        self.directory = tempfile.mkdtemp(prefix="rs-sim-guide-")
        self.deadline = deadline
        self.buffer = b""
        to_guide_read, self.to_guide = os.pipe()
        self.from_guide, from_guide_write = os.pipe()
        try:
            self.process = subprocess.Popen(
                [sys.executable, "-I", "-B", GUIDE_RUNNER, str(to_guide_read), str(from_guide_write)],
                cwd=self.directory, env={"PATH": os.defpath, "LC_ALL": "C.UTF-8"}, stdin=subprocess.DEVNULL,
                stdout=log, stderr=log, pass_fds=(to_guide_read, from_guide_write), start_new_session=True,
                preexec_fn=_guide_preexec(os.getpid()))
        finally:
            os.close(to_guide_read)
            os.close(from_guide_write)
        os.set_blocking(self.to_guide, False)
        os.set_blocking(self.from_guide, False)
        self.reply({"op": "load", "path": path, "source": source})

    def _left(self, timeout):
        return min(timeout, self.deadline - time.monotonic())

    def receive(self, timeout=GUIDE_TIMEOUT):
        """The guide's next message, None when it exited, or an error message."""
        end = time.monotonic() + self._left(timeout)
        while b"\n" not in self.buffer:
            left = end - time.monotonic()
            if left <= 0:
                return {"op": "error", "error": "the guide ran out of time" if time.monotonic() >= self.deadline
                        else f"the guide sent no message within {timeout:.0f} s"}
            if not select.select([self.from_guide], [], [], left)[0]:
                continue
            chunk = os.read(self.from_guide, 65536)
            if not chunk:
                return None
            self.buffer += chunk
            if len(self.buffer) > GUIDE_MESSAGE_BYTES:
                return {"op": "error", "error": f"the guide sent a message over {GUIDE_MESSAGE_BYTES} bytes"}
        line, _, self.buffer = self.buffer.partition(b"\n")
        try:
            message = json.loads(line)
        except ValueError:
            return {"op": "error", "error": "the guide broke the protocol"}
        return message if isinstance(message, dict) else {"op": "error", "error": "the guide broke the protocol"}

    def reply(self, message, timeout=GUIDE_TIMEOUT):
        """Sends one message: True, False when the guide does not take it in
        time, None when it is over GUIDE_MESSAGE_BYTES (nothing is sent)."""
        data = (json.dumps(message, separators=(",", ":")) + "\n").encode("utf-8")
        if len(data) > GUIDE_MESSAGE_BYTES:
            return None
        end = time.monotonic() + self._left(timeout)
        while data:
            left = end - time.monotonic()
            if left <= 0:
                return False
            if not select.select([], [self.to_guide], [], left)[1]:
                continue
            try:
                data = data[os.write(self.to_guide, data):]
            except BlockingIOError:
                continue
            except OSError:
                return False
        return True

    def close(self, grace=2.0):
        """Ends the guide process; returns its exit status.

        A guide that sent `end` or `error` is exiting: it gets `grace` seconds
        to flush its output to the log before it is killed."""
        if grace > 0 and self.process.poll() is None:
            try:
                self.process.wait(timeout=grace)
            except subprocess.TimeoutExpired:
                pass
        if self.process.poll() is None:
            try:
                os.killpg(self.process.pid, 9)
            except OSError:
                self.process.kill()
        status = self.process.wait()
        for descriptor in (self.to_guide, self.from_guide):
            try:
                os.close(descriptor)
            except OSError:
                pass
        shutil.rmtree(self.directory, ignore_errors=True)
        return status


def serve_guide(guide, sim, max_frames, stats=None):
    """Answers one guide process until it ends; returns its error or None.

    The guide counts frames from where it takes over, after the start lag
    (Perturbation): its frames and events are shifted back by that. Each
    observe request (`sim.state`, `sim.query`) counts in stats["observations"],
    each gadget or touch it sends in stats["actions"].
    """
    base = sim.frame
    requests, requests_frame = 0, sim.frame
    while True:
        message = guide.receive()
        if message is None:
            return "the guide exited without finishing"
        op = message.get("op")
        if op == "end":
            return None
        if op == "error":
            return str(message.get("error"))
        if sim.frame != requests_frame:
            requests, requests_frame = 0, sim.frame
        requests += 1
        try:
            if requests > GUIDE_REQUESTS_PER_FRAME:
                raise SimError(f"the guide sent over {GUIDE_REQUESTS_PER_FRAME} requests in frame {sim.frame - base}")
            if op == "observe":
                kinds = message.get("kinds") or list(GUIDE_KINDS)
                if not isinstance(kinds, list) or any(kind not in GUIDE_KINDS for kind in kinds):
                    raise SimError(f"a guide observes only {', '.join(GUIDE_KINDS)}")
                records = sim.query(kinds=kinds, ids=message.get("ids"), fields=message.get("fields"))
                if stats is not None:
                    stats["observations"] += 1
                answer = {"ok": True, "frame": sim.frame - base, "records": guide_records(records, base)}
            elif op == "act" and message.get("action") in ("gadget", "touch"):
                if stats is not None:
                    stats["actions"] += 1
                if message["action"] == "gadget":
                    sim.gadget(str(message.get("type")), message.get("direction"))
                else:
                    sim.touch(str(message.get("part")), message.get("point"))
                answer = {"ok": True}
            elif op == "step":
                frames, until = message.get("frames", 1), message.get("until") or []
                if type(frames) is not int or frames < 1 or not isinstance(until, list) or \
                        not all(isinstance(event, str) for event in until):
                    raise SimError("step takes a positive number of frames and a list of event types")
                if sim.frame >= max_frames:
                    raise SimError(f"the guide used its MAX_FRAMES ({max_frames})")
                events = sim.step(min(frames, max_frames - sim.frame), until)
                answer = {"ok": True, "frame": sim.frame - base, "ended": sim.ended, "events": guide_events(events, base)}
            else:
                raise SimError(f"a guide can observe, act, step and end, not {json.dumps(message)[:80]}")
        except HostLost:
            raise
        except SimError as error:
            guide.reply({"ok": False, "error": str(error)})
            return str(error)
        result = guide.reply(answer)
        if result is None:
            error = f"a reply over {GUIDE_MESSAGE_BYTES} bytes; observe fewer kinds, ids or fields"
            guide.reply({"ok": False, "error": error})
            return error
        if not result:
            return "the guide did not take a reply in time"


def tail(log, limit=4000):
    """The last `limit` bytes of a log file, read from the end."""
    log.seek(0, os.SEEK_END)
    size = log.tell()
    log.seek(max(0, size - limit))
    return log.read().decode("utf-8", "replace")


def observation_error(header, observations):
    """The error of an attempt in which the guide never observed, unless its header says OPEN_LOOP = True.

    An open-loop guide may be accepted if it holds under the perturbation,
    but it must say so, so the report and its reviewers can tell it from a
    guide that watches the game. Counted at run time from the requests the
    guide actually sent, not read from its source.
    """
    if observations == 0 and not header.open_loop:
        return ("the guide made no observation in this attempt; a guide that never reads sim.state "
                "must declare OPEN_LOOP = True in its header")
    return None


def grade_guide(header, source, seed, connection, log):
    """One acceptance attempt: the checked guide source runs in its own process, then no input until the end."""
    perturbation = Perturbation(seed)
    sim = Sim(header.level, header.blueprint, seed, max_frames=header.max_frames, connection=connection,
              perturbation=perturbation)
    telemetry.count_attempt()
    started = time.monotonic()
    deadline = started + GUIDE_ATTEMPT_SECONDS
    guide = None
    stats = {"observations": 0, "actions": 0}
    # The deadline covers the host too: a step that never answers ends the
    # attempt (Connection.request).
    connection.deadline = deadline
    try:
        sim.load()
        guide = GuideProcess(header.path, source, log, deadline)
        error = serve_guide(guide, sim, header.max_frames, stats)
        status = guide.close()
        guide = None
        if error is None:
            try:
                sim.finish(header.max_frames)
            except HostLost:
                raise
            except SimError as failure:
                error = str(failure)
        error = error or observation_error(header, stats["observations"])
        try:
            result = sim.result
        except HostLost:
            raise
        except SimError as failure:
            # The host connection was reset (the attempt's deadline): no
            # host result, and the attempt failed.
            result = {"level": header.level, "blueprint": header.blueprint, "frame": sim.frame, "ended": "deadline",
                      "completed": False, "completionTime": None, "challenges": [], "actions": []}
            error = error or str(failure)
        result["error"] = error
        result["guideExit"] = status
        result["observations"] = stats["observations"]
        result["actionsIssued"] = stats["actions"]
        result["reached"] = error is None and target_reached(result, header.target)
        result["seconds"] = round(time.monotonic() - started, 3)
        result["perturbation"] = perturbation.record()
        return result
    finally:
        if guide is not None:
            guide.close(grace=0)
        connection.deadline = None
        if sim.loaded:
            try:
                sim.request("end")
            except (SimError, OSError):
                pass
            sim.loaded = False


def observation_summary(entry):
    """The guide's observations and actions per attempt for its log line, and whether it declares itself open-loop.

    A guide with no action in any attempt replays the game as it is: its
    passes say the target needs no play, not that the guide plays it.
    """
    def span(name):
        counts = [count for count in entry[name] if count is not None]
        return f"{min(counts)}-{max(counts)}" if counts else "-"
    return (f"observations {span('observations')}, actions {span('actionsIssued')} per attempt"
            + (" (OPEN_LOOP)" if entry["openLoop"] else ""))


TRIAL_SEEDS = 10
TARGET_ACCEPTANCE_RUNS = 2


def deliverable(passes, runs, prints=0):
    """Whether a sandbox report delivers its guide: every acceptance seed passed and it does not print.

    MIN_PASS and the CI bar (8 of 10) stay as they are; the margin above
    them absorbs CI's own seeds and CPU. Guides accepted at 8 or 9 of 10
    flapped across CI runs under the start lag, one down to 7 of 10
    (guides-unaccepted/README.md, sandbox/PRO_TASK.md). A print call is
    debugging output: the trial and acceptance reports already keep the
    guide's output, and the sandbox's 2026-12-11 session produced 123 prints
    in 39 guides. Existing accepted guides may print; the rule is for what
    is delivered.
    """
    return runs > 0 and passes >= runs and not prints


def acceptance_error(header, records):
    """Why this revision may not be accepted yet, or None.

    A target gets two acceptance runs before it must use the best report it
    has; the sandbox trial is the cheap pre-check before each of them: an
    acceptance run may only follow a trial of the exact revision (guide path
    and SHA-256) that passed all ten authoring seeds. The CI smoke passes
    --package-acceptance, so it is not bound by a sandbox's trials."""
    runs = telemetry.acceptance_runs(records, header.level, header.blueprint, header.target)
    if runs >= TARGET_ACCEPTANCE_RUNS:
        return (f"the target already had {runs} acceptance runs and gets at most {TARGET_ACCEPTANCE_RUNS}; "
                "use the best report it has, and record it unsolved only if none reached 10/10")
    trial = telemetry.trial_of(records, header.path, header.sha256)
    if trial is None:
        return (f"no trial of this revision is recorded; run `rs_sim.py trial {header.path} "
                f"--count {TRIAL_SEEDS}` and reach {TRIAL_SEEDS}/{TRIAL_SEEDS} before acceptance")
    passes, attempts = trial.get("passes"), trial.get("attempts")
    if not isinstance(attempts, int) or attempts < TRIAL_SEEDS or not isinstance(passes, int):
        return (f"the last trial of this revision has no {TRIAL_SEEDS}-seed result; run "
                f"`rs_sim.py trial {header.path} --count {TRIAL_SEEDS}`")
    if passes < attempts:
        return (f"the last trial of this revision reached {passes}/{attempts}; a {TRIAL_SEEDS}-seed trial "
                f"must pass {TRIAL_SEEDS}/{TRIAL_SEEDS} before acceptance")
    return None


def unchanged_entry(header, accepted):
    """The report entry for a revision whose logic an accepted revision already has."""
    return {
        "key": header.key, "guide": header.path, "level": header.level, "blueprint": header.blueprint,
        "target": header.target, "sha256": header.sha256, "logicSha256": header.logic_sha256,
        "printLines": list(header.print_lines), "acceptedSha256": accepted.get("guideSha256"),
        "acceptedLogicSha256": accepted.get("guideLogicSha256"), "acceptedAt": accepted.get("end"),
        "passes": accepted.get("passes"), "runs": accepted.get("attempts"), "everySeedPassed": True,
        "deliverable": not header.print_lines,
        "reason": (f"the guide logic is unchanged since the accepted revision "
                   f"{str(accepted.get('guideSha256'))[:8]}; no new acceptance needed"),
    }


def unchanged_line(entry):
    """One line for a revision that needs no new acceptance."""
    if entry["printLines"]:
        return (f"same {entry['key']}: the guide logic is unchanged since the accepted revision "
                f"{str(entry['acceptedSha256'])[:8]}; no new acceptance needed; remove the print calls on lines "
                f"{', '.join(map(str, entry['printLines']))} before delivery")
    return (f"same {entry['key']}: the guide logic is unchanged since the accepted revision "
            f"{str(entry['acceptedSha256'])[:8]}; no new acceptance needed")


def trajectories(attempts):
    """How many different trajectories the attempts took (distinct final hashes).

    One trajectory for every seed means the perturbation never reached the
    physics: a guide that sends no action is judged on a single run, however
    many seeds pass.
    """
    return len({attempt["hash"] for attempt in attempts if attempt.get("hash")})

def grade_with_retry(header, source, seed, connection):
    """grade_guide and the guide's output. A lost host is the infrastructure
    failing, not the guide: the same seed runs once more on a new connection
    (the supervisor restarts the player), and a second loss stops acceptance
    (HostLost, exit 3) without grading the attempt."""
    for retry in range(2):
        with tempfile.TemporaryFile() as log:
            try:
                run = grade_guide(header, source, seed, connection, log)
            except HostLost as lost:
                if retry:
                    raise
                progress(f"    the SimHost was lost ({lost}); running the attempt again")
                connection.reconnect()
                continue
            return run, tail(log)


def progress(text):
    """One line of a long command's progress, flushed at once: a tool call in
    the sandbox has a time limit, so these commands run in the background and
    their log tail shows where they are."""
    print(f"[{time.strftime('%H:%M:%S')}] {text}", flush=True)


def write_report(path, report):
    """Write a JSON report atomically, so a killed session leaves a valid file."""
    directory = os.path.dirname(os.path.abspath(path))
    os.makedirs(directory, exist_ok=True)
    temporary = path + ".tmp"
    with open(temporary, "w", encoding="utf-8") as handle:
        json.dump(report, handle, indent=1, sort_keys=True)
        handle.write("\n")
    os.replace(temporary, path)


def append_event(path, event):
    """Append one finished attempt/guide as JSONL, flushed before the next."""
    directory = os.path.dirname(os.path.abspath(path))
    os.makedirs(directory, exist_ok=True)
    with open(path, "a", encoding="utf-8") as handle:
        handle.write(json.dumps(event, sort_keys=True, separators=(",", ":")) + "\n")
        handle.flush()
        os.fsync(handle.fileno())


def command_guides(args):
    if args.seeds < 1:
        raise SimError("--seeds must be at least 1")
    every, problems, sources = [], [], {}
    pattern = re.compile(args.filter) if args.filter else None
    for path in guide_header.find_guides(ROOT):
        # The text checked here is the text the guide process runs.
        with open(path, encoding="utf-8") as handle:
            text = handle.read()
        header, found = guide_header.read_header(path, ROOT, text)
        if header is None:
            # A broken header can still be selected by its path; only fail for it.
            if pattern is None or pattern.search(os.path.relpath(path, guide_header.guides_root(ROOT)).replace(os.sep, "/")):
                problems += found
            continue
        if pattern is not None and not pattern.search(header.key):
            continue
        every.append(header)
        sources[header.path] = text
        problems += found
    if args.seed_list:
        seeds = [int(seed) for seed in args.seed_list.split(",")]
        source = "given"
    else:
        seeds = acceptance_seeds(args.seeds)
        source = "os.urandom"
    if len(set(seeds)) != len(seeds) or len(seeds) < max((h.min_pass[1] for h in every), default=0):
        raise SimError(f"{len(seeds)} distinct seeds are below MIN_PASS for the selected guides")
    if problems:
        print("\n".join(problems), file=sys.stderr)
        return 2

    # The sandbox's telemetry is the record of the trials and acceptances
    # already run: a revision is accepted only after its own 10/10 trial, a
    # target stops after two acceptance runs, and a revision whose logic an
    # accepted one already has needs no new acceptance. Off the sandbox there
    # is no log (`telemetry.path()` is None), so CI can accept the package.
    # The CI smoke reruns the package's own acceptance under /mnt/data too;
    # it is the maintainer's check, not an authoring session, and says so.
    log = None if args.package_acceptance else telemetry.path()
    records = []
    if log:
        try:
            records, _ = telemetry.read(log)
        except OSError:
            records = []
    unchanged = []
    if log:
        for header in list(every):
            accepted = telemetry.accepted_revision(records, header.path, header.logic_sha256, header.sha256)
            if accepted is not None:
                every.remove(header)
                unchanged.append(unchanged_entry(header, accepted))
                continue
            refusal = acceptance_error(header, records)
            if refusal is not None:
                problems.append(f"{header.path}: {refusal}")
        if problems:
            print("\n".join(problems), file=sys.stderr)
            return 2

    # The seeds are drawn now and kept in memory: the report gets them, and
    # each attempt's seed and perturbation, only once every guide has run,
    # so no guide of this run can read them. Afterwards --seed-list repeats
    # the run.
    report = {"seedSource": source, "planned": [h.path for h in every], "guides": [], "unguided": [],
              "unchanged": unchanged, "packageAcceptance": args.package_acceptance or None}
    for entry in unchanged:
        print(unchanged_line(entry))
    if not every and unchanged:
        report["seeds"] = seeds
        if args.report:
            write_report(args.report, report)
        return 0
    connection = Connection(args.host)
    failed = 0
    try:
        for level in sorted({h.level for h in every}):
            inventory = connection.request("inventory", level=level)["blueprints"]
            guided = {h.blueprint for h in every if h.level == level}
            for slot in inventory:
                key = f"{level}/{slot['blueprint']}"
                if slot["missing"]:
                    report["unguided"].append({"blueprint": key, "reason": "missing blueprint"})
                elif slot["blueprint"] not in guided:
                    report["unguided"].append({"blueprint": key, "reason": "no guide"})
            for header in every:
                if header.level == level and header.blueprint not in {s["blueprint"] for s in inventory if not s["missing"]}:
                    raise SimError(f"{header.path}: {level} has no blueprint {header.blueprint}")
        if args.report:
            write_report(args.report, report)
        for header in every:
            if len(seeds) < header.min_pass[1]:
                raise SimError(f"{header.key}: --seeds {len(seeds)} is below MIN_PASS {header.min_pass}")
            needed = -(-header.min_pass[0] * len(seeds) // header.min_pass[1])
            entry = {
                "guide": header.path, "level": header.level, "blueprint": header.blueprint,
                "target": header.target, "minPass": list(header.min_pass), "openLoop": header.open_loop,
                "logicSha256": header.logic_sha256, "printLines": list(header.print_lines),
                "observations": [], "actionsIssued": [], "passes": 0, "runs": len(seeds), "passRate": 0.0,
                "trajectories": 0, "everySeedPassed": False, "deliverable": False, "accepted": False, "attempts": [],
            }
            report["guides"].append(entry)
            command = telemetry.current()
            guide_start, guide_frames = time.time(), command.frames if command else 0
            # The pause before the command belongs to the first guide it grades
            # (the per-target budget, `stats --blueprint`).
            thought = command.fields.get("idleBefore") if command and header is every[0] else None
            for index, seed in enumerate(seeds):
                progress(f"guide {every.index(header) + 1}/{len(every)} {header.key}: attempt {index + 1}/{len(seeds)}")
                run, output = grade_with_retry(header, sources[header.path], seed, connection)
                if output:
                    run["guideOutput"] = output
                run["attempt"] = index
                progress(f"    {'reached' if run['reached'] else 'missed'} the target, ended {run['ended']} at frame "
                         f"{run.get('frame')}{'; ' + str(run['error'])[:200] if run['error'] else ''}")
                entry["attempts"].append(run)
                entry["passes"] = sum(attempt["reached"] for attempt in entry["attempts"])
                entry["accepted"] = entry["passes"] >= needed
                entry["everySeedPassed"] = deliverable(entry["passes"], len(seeds))
                entry["deliverable"] = deliverable(entry["passes"], len(seeds), len(header.print_lines))
                entry["passRate"] = round(entry["passes"] / len(entry["attempts"]), 3)
                entry["trajectories"] = trajectories(entry["attempts"])
                entry["observations"] = [attempt.get("observations") for attempt in entry["attempts"]]
                entry["actionsIssued"] = [attempt.get("actionsIssued") for attempt in entry["attempts"]]
                if args.report:
                    write_report(args.report, without_seeds(report))
                    append_event(args.report + ".jsonl", {"event": "attempt", "guide": header.path,
                                                           "result": without_seeds(run)})
            accepted = entry["accepted"]
            failed += not accepted
            runs = entry["attempts"]
            # The guide's own line: `stats` counts its time for its blueprint.
            telemetry.append({"kind": "guide", "command": "guides", "guide": header.path, "level": header.level,
                              "blueprint": header.blueprint, "target": header.target, "slot": host_slot(args.host),
                              "start": round(guide_start, 3), "end": round(time.time(), 3),
                              "wall": round(time.time() - guide_start, 3),
                              "frames": (command.frames if command else 0) - guide_frames, "attempts": len(runs),
                              "passes": entry["passes"], "accepted": accepted,
                              "everySeedPassed": entry["everySeedPassed"], "deliverable": entry["deliverable"],
                              "guideLogicSha256": header.logic_sha256, "printLines": list(header.print_lines),
                              "outcome": "accepted" if accepted else "failed", "idleBefore": thought,
                              "guideSha256": header.sha256, "packageAcceptance": args.package_acceptance or None,
                              "seedSource": source, "job": os.environ.get("RS_SIM_JOB_ID")})
            times = [run["completionTime"] for run in runs if run["reached"]]
            label = "FAIL" if not accepted else "ok  " if entry["deliverable"] else (
                "PRNT" if entry["everySeedPassed"] else "MARG")
            note = ""
            if entry["everySeedPassed"] and entry["printLines"]:
                note = (f"; calls print at lines {', '.join(map(str, entry['printLines']))}; "
                        "a delivered guide must not print")
            print(f"{label} {header.key}: target {header.target} reached {entry['passes']}/{len(runs)} "
                  f"(needs {needed}, {len(seeds)} to deliver) on {entry['trajectories']} trajectories; "
                  f"completion {min(times) if times else '-'}-{max(times) if times else '-'} s; "
                  f"ends {sorted({run['ended'] for run in runs})}; {observation_summary(entry)}; "
                  f"{sum(run['seconds'] for run in runs):.1f} s wall{note}")
            for run in runs:
                if run["error"]:
                    print(f"     attempt {run['attempt']}: {run['error']}")
            if args.report:
                append_event(args.report + ".jsonl", {"event": "guide", "guide": header.path, "accepted": accepted,
                                                       "everySeedPassed": entry["everySeedPassed"],
                                                       "deliverable": entry["deliverable"],
                                                       "passes": entry["passes"], "runs": len(runs), "target": header.target})
        for entry in report["unguided"]:
            print(f"none {entry['blueprint']}: {entry['reason']}")
    finally:
        if args.shutdown:
            try:
                connection.request("shutdown")
            except (SimError, OSError):
                pass
        connection.close()
        # Every guide of the run has finished (or the run stopped): now the
        # seeds and the perturbations may be written.
        report["seeds"] = seeds
        if args.report:
            write_report(args.report, report)
    return 1 if failed else 0


def trial_seeds(text, count):
    """Authoring seeds for a trial: given ones or 1..count, all below the acceptance range."""
    seeds = [int(seed) for seed in text.split(",")] if text else list(range(1, count + 1))
    if not seeds or len(set(seeds)) != len(seeds):
        raise SimError("a trial needs distinct seeds")
    if any(seed < 1 or seed >= MIN_ACCEPTANCE_SEED for seed in seeds):
        raise SimError(f"trial seeds are authoring seeds from 1 to {MIN_ACCEPTANCE_SEED - 1}; "
                       "acceptance (`guides`) draws its own")
    return seeds


def command_trial(args):
    """One guide, graded as acceptance grades it (own process, jitter) on authoring seeds.

    For authoring: it says how a revision does under the jitter, without the
    acceptance run's fresh seeds, and it accepts nothing."""
    path = os.path.abspath(args.guide)
    with open(path, encoding="utf-8") as handle:
        text = handle.read()
    header, problems = guide_header.read_header(path, ROOT, text)
    if problems or header is None:
        print("\n".join(problems), file=sys.stderr)
        return 2
    seeds = trial_seeds(args.seeds, args.count)
    command = telemetry.current()
    if command:
        command.update(level=header.level, blueprint=header.blueprint, target=header.target, guide=header.path,
                       guideSha256=header.sha256, guideLogicSha256=header.logic_sha256)
    connection = Connection(args.host)
    report = {"trial": True, "guide": header.path, "level": header.level, "blueprint": header.blueprint,
              "target": header.target, "logicSha256": header.logic_sha256,
              "printLines": list(header.print_lines), "seeds": seeds, "attempts": []}
    try:
        for index, seed in enumerate(seeds):
            progress(f"trial {header.key}: seed {seed} ({index + 1}/{len(seeds)})")
            with tempfile.TemporaryFile() as log:
                run = grade_guide(header, text, seed, connection, log)
                output = tail(log)
            if output:
                run["guideOutput"] = output
            run["seed"] = seed
            report["attempts"].append(run)
            progress(f"    {'reached' if run['reached'] else 'missed'} the target, ended {run['ended']} at frame "
                     f"{run.get('frame')}{'; ' + str(run['error'])[:200] if run['error'] else ''}")
            if args.report:
                write_report(args.report, report)
    finally:
        connection.close()
    passes = sum(run["reached"] for run in report["attempts"])
    report["passes"] = passes
    if args.report:
        write_report(args.report, report)
    if command:
        command.update(passes=passes)
    bar = ("; the trial bar is met for this revision" if passes == len(seeds) and len(seeds) >= TRIAL_SEEDS
           else "")
    print(f"trial {header.key}: target {header.target} reached {passes}/{len(seeds)} on authoring seeds "
          f"{','.join(map(str, seeds))}; this is not acceptance{bar}")
    return 0 if passes == len(seeds) else 1


PRIVATE_FIELDS = ("seed", "seeds", "perturbation")


def without_seeds(value):
    """A report or attempt without the seeds and perturbations of the running acceptance."""
    if isinstance(value, dict):
        return {key: without_seeds(item) for key, item in value.items() if key not in PRIVATE_FIELDS}
    if isinstance(value, list):
        return [without_seeds(item) for item in value]
    return value


# Coverage: every level/blueprint the package knows about, with the guide's target.

# Rules that prove a challenge target impossible from the attempt's structure
# (SimAttempt.Structure) alone. Each holds whatever the allowed actions do
# (gadget, touch, rope cut): DontUsePartChallenge.IsCompleted reads the fixed
# prototype, which no action builds on, and TransportChallenge looks for its
# part type among the running contraption's parts, which after launch only
# lose parts. Do not add a rule that depends on how a run goes.
INFEASIBLE_PROTO_HAS_FORBIDDEN = "fixed_prototype_contains_forbidden_type"
INFEASIBLE_TRANSPORT_ABSENT = "transport_type_absent_from_initial_running_parts"


def infeasibility(challenge, structure):
    """The rule and evidence that rule a challenge out, or None."""
    kind, part = challenge.get("class"), challenge.get("partType")
    if kind == "DontUsePartChallenge" and part in structure["protoPartTypes"]:
        return {"rule": INFEASIBLE_PROTO_HAS_FORBIDDEN,
                "evidence": {"challenge": challenge["number"], "challengeClass": kind, "forbiddenPartType": part,
                             "protoPartTypes": structure["protoPartTypes"]}}
    if kind == "TransportChallenge" and part not in structure["runningPartTypes"]:
        return {"rule": INFEASIBLE_TRANSPORT_ABSENT,
                "evidence": {"challenge": challenge["number"], "challengeClass": kind, "transportPartType": part,
                             "runningPartTypes": structure["runningPartTypes"]}}
    return None


def blueprint_targets(structure, matching, blueprint="one-star"):
    """The goal and each challenge of one blueprint, with guides and status.

    The blueprint's design target is `primary`: the goal for the one-star
    blueprint, every challenge at once for a three-star one (one more
    target when it has several, ruled out when any of them is).
    """
    def entry(target, guides):
        return {"target": target, "guides": guides, "status": "guided" if guides else "open", "primary": False}

    # Every guide completes the level, whatever else its target asks for.
    targets = [entry("goal", [h.path for h in matching])]
    for challenge in structure["challenges"]:
        number = challenge["number"]
        target = entry([number], [h.path for h in matching if h.target != "goal" and number in h.target])
        target["challengeClass"] = challenge["class"]
        verdict = infeasibility(challenge, structure)
        if verdict:
            target.update(verdict)
            target["status"] = "infeasible"
        targets.append(target)
    numbers = [challenge["number"] for challenge in structure["challenges"]]
    if not blueprint.startswith("three-star") or not numbers:
        targets[0]["primary"] = True
    elif len(numbers) == 1:
        targets[1]["primary"] = True
    else:
        every = entry(numbers, [h.path for h in matching if h.target != "goal" and set(numbers) <= set(h.target)])
        ruled_out = [t for t in targets[1:] if t["status"] == "infeasible"]
        if ruled_out:
            every.update(status="infeasible", rule=ruled_out[0]["rule"],
                         evidence={"challenges": [t["evidence"] for t in ruled_out]})
        every["primary"] = True
        targets.append(every)
    return targets


def probe_structure(connection, level, blueprint):
    """Launches a blueprint once at the current clock and reads its structure."""
    reply = connection.request("load", level=level, blueprint=blueprint, seed=1, maxFrames=1, fresh=False)
    try:
        return reply["structure"]
    finally:
        connection.request("end")


def command_coverage(args):
    headers = []
    for path in guide_header.find_guides(ROOT):
        header, _ = guide_header.read_header(path, ROOT)
        if header:
            headers.append(header)
    connection = Connection(args.host)
    report = {"levels": [], "guides": [], "errors": [], "rules": [INFEASIBLE_PROTO_HAS_FORBIDDEN, INFEASIBLE_TRANSPORT_ABSENT]}
    for header in headers:
        report["guides"].append({"guide": header.path, "level": header.level, "blueprint": header.blueprint,
                                 "target": header.target, "minPass": list(header.min_pass)})
    pattern = re.compile(args.filter) if args.filter else None
    try:
        for level in guide_header.find_levels(ROOT):
            if pattern is not None and not pattern.search(level):
                continue
            inventory = connection.request("inventory", level=level)["blueprints"]
            blueprints = []
            for slot in inventory:
                matching = [h for h in headers if h.level == level and h.blueprint == slot["blueprint"]]
                entry = {"blueprint": slot["blueprint"], "missing": slot["missing"],
                         "guides": [h.path for h in matching], "targets": []}
                if not slot["missing"]:
                    # A non-fresh load: quick, and the structure does not
                    # depend on the clock.
                    progress(f"coverage {level} {slot['blueprint']}")
                    try:
                        structure = probe_structure(connection, level, slot["blueprint"])
                    except HostLost:
                        raise
                    except SimError as error:
                        # Without its structure the blueprint's challenges and
                        # primary target are unknown: an error, not a goal-only
                        # blueprint.
                        entry["error"] = str(error)
                        report["errors"].append({"level": level, "blueprint": slot["blueprint"], "error": str(error)})
                        print(f"error: {level}/{slot['blueprint']}: {error}", file=sys.stderr, flush=True)
                    else:
                        entry["targets"] = blueprint_targets(structure, matching, slot["blueprint"])
                blueprints.append(entry)
            report["levels"].append({"level": level, "blueprints": blueprints})
            print(f"{level}: {sum(len(b['targets']) for b in blueprints)} targets", file=sys.stderr, flush=True)
    finally:
        connection.close()
    targets = [t for l in report["levels"] for b in l["blueprints"] for t in b["targets"]]
    counts = {status: sum(t["status"] == status for t in targets) for status in ("open", "guided", "infeasible")}
    primary = [t for t in targets if t["primary"]]
    report["summary"] = dict(counts, targets=len(targets), rules={
        rule: sum(t.get("rule") == rule for t in targets) for rule in report["rules"]},
        primary={status: sum(t["status"] == status for t in primary) for status in ("open", "guided", "infeasible")})
    if args.report:
        write_report(args.report, report)
    print(f"{len(report['levels'])} levels, {sum(len(l['blueprints']) for l in report['levels'])} blueprints, "
          f"{len(targets)} targets: {counts['guided']} guided, {counts['infeasible']} infeasible, {counts['open']} open; "
          f"primary: {report['summary']['primary']}")
    if report["errors"]:
        print(f"{len(report['errors'])} blueprints could not be probed; their targets are unknown (see errors)", file=sys.stderr)
        return 1
    return 0


# Self-test: pauses, breakpoints, screenshots and rewinds leave the trajectory alone.


def run_plain(level, blueprint, seed, frames, connection, gadget=None):
    """One attempt with at most one run-bar press, for the invariance comparisons."""
    sim = Sim(level, blueprint, seed, max_frames=frames, connection=connection)
    try:
        sim.load()
        if gadget:
            sim.gadget(gadget)
        sim.finish(frames)
        result = sim.result
        result["hashes"] = sim.hashes()
        return result
    finally:
        if sim.loaded:
            try:
                sim.request("end")
            except SimError:
                pass
            sim.loaded = False


def command_selftest(args):
    path = os.path.join(guide_header.guides_root(ROOT), *SELFTEST_GUIDE.split("/"))
    header, problems = guide_header.read_header(path, ROOT)
    if problems:
        print("\n".join(problems), file=sys.stderr)
        return 2
    connection = Connection(args.host)
    failures = []
    try:
        hello = connection.request("hello")
        mod_session = hello.get("modSession")
        if isinstance(mod_session, dict):
            progress(f"modSession={mod_session.get('kind')} loadedMods={len(mod_session.get('loadedModIds') or [])}")
            if mod_session.get("kind") != "Automation" or mod_session.get("loadedModIds"):
                failures.append(f"unexpected simhost mod session: {mod_session!r}")
        seed = SELFTEST_SEED
        progress(f"selftest 1/8: plain run of {SELFTEST_GUIDE} (a fresh load restarts the player)")
        plain = run_guide(header, seed, connection=connection)
        print(f"plain run: {plain['frame']} frames, ended {plain['ended']}, hash {plain['hash']}")

        progress("selftest 2/8: the same guide with pauses, observations and screenshots")
        # The same guide with breakpoints that pause, look and render.
        module = load_guide(header)
        sim = Sim(header.level, header.blueprint, seed, max_frames=header.max_frames, interactive=True, connection=connection)
        pauses = []

        def pause(label):
            pauses.append(label)
            time.sleep(args.pause)
            sim.state
            sim.query(kinds=["part"], fields=["position"])
            sim.get(sim.state.pig["id"], "m_interactiveRadius")
            sim.describe(["collider", "part"])
            with tempfile.TemporaryDirectory() as directory:
                sim.screenshot(os.path.join(directory, "frame.png"), 320, 180, overlay=True)
                sim.screenshot(os.path.join(directory, "level.png"), 320, 180, camera="level")

        sim.on_break = pause
        for frame in (1, 40, 200):
            sim.break_at(frame)
        sim.break_on("PartEnabled")
        sim.load()
        pause("launch")
        module.play(sim)
        sim.finish(header.max_frames)
        paused = sim.result
        hashes = sim.hashes()
        print(f"paused run: {len(pauses)} pauses of {args.pause} s, ended {paused['ended']}, hash {paused['hash']}")
        if hashes != plain["hashes"]:
            failures.append("pausing, breakpoints and screenshots changed the trajectory")

        progress("selftest 3/8: rewind")
        # Rewind past the last action and run on: the same frames again.
        last = max([entry["frame"] for entry in paused["actions"]] or [0])
        middle = (last + paused["frame"]) // 2
        rewound = sim.rewind(middle)
        print(f"rewind to {middle}: exact {rewound['exact']}, replayed {rewound['replayedActions']} actions")
        if not rewound["exact"]:
            failures.append(f"rewind to {middle} was not exact (first mismatch {rewound['firstMismatch']})")
        sim.finish(header.max_frames)
        if sim.hashes() != plain["hashes"]:
            failures.append("running on after the rewind did not repeat the trajectory")
        early = sim.rewind(max(1, last - 5))
        if not early["exact"]:
            failures.append(f"rewind before the last action was not exact (first mismatch {early['firstMismatch']})")
        sim.request("end")
        sim.loaded = False

        progress(f"selftest 4/8: plain run of the bird level {BIRD_LEVEL}")
        # A bird level, where sleeping birds add up the noise of the sounds that
        # are playing: the sound repeat limiter reads the real-time clock, so a
        # wall-clock pause between frames would change when the bird wakes.
        bird_plain = run_plain(BIRD_LEVEL, BIRD_BLUEPRINT, seed, BIRD_FRAMES, connection, gadget="Engine")
        print(f"bird plain run: {bird_plain['frame']} frames, ended {bird_plain['ended']}, hash {bird_plain['hash']}")
        bird = Sim(BIRD_LEVEL, BIRD_BLUEPRINT, seed, max_frames=BIRD_FRAMES, interactive=True, connection=connection)
        bird_pauses = []

        def bird_pause(label):
            bird_pauses.append(label)
            time.sleep(args.pause)
            bird.state
            bird.query(kinds=["part"], fields=["position"])
            bird.describe(["collider", "part"])
            with tempfile.TemporaryDirectory() as directory:
                bird.screenshot(os.path.join(directory, "frame.png"), 320, 180, overlay=True)
                bird.screenshot(os.path.join(directory, "level.png"), 320, 180, camera="level")

        bird.on_break = bird_pause
        end = max(2, bird_plain["frame"])
        for frame in sorted({1, end // 4, end // 2, max(1, end - 1)}):
            bird.break_at(frame)
        bird.break_on("BirdWakeUpEvent")
        bird.load()
        bird_pause("launch")
        progress("selftest 5/8: the bird level with pauses")
        # The engine's noise wakes the sleeping birds around frame 117.
        bird.gadget("Engine")
        for _ in bird.run(BIRD_FRAMES):
            pass
        bird_paused = bird.result
        bird_hashes = bird.hashes()
        progress("selftest 6/8: bird level rewind")
        print(f"bird paused run: {len(bird_pauses)} pauses of {args.pause} s, ended {bird_paused['ended']}, hash {bird_paused['hash']}")
        if bird_hashes != bird_plain["hashes"]:
            failures.append("pausing at bird-level frames changed the trajectory")
        if len(bird_pauses) < 2:
            failures.append("the bird-level breakpoints never stopped the run")
        middle = bird_paused["frame"] // 2
        rewound = bird.rewind(middle)
        print(f"bird rewind to {middle}: exact {rewound['exact']}, replayed {rewound['replayedActions']} actions")
        if not rewound["exact"]:
            failures.append(f"bird rewind to {middle} was not exact (first mismatch {rewound['firstMismatch']})")
        bird.finish(BIRD_FRAMES)
        if bird.hashes() != bird_plain["hashes"]:
            failures.append("running on after the bird rewind did not repeat the trajectory")
        bird.request("end")
        bird.loaded = False

        progress("selftest 7/8: stable ids")
        # An id must not depend on when it is observed. Run the same attempt
        # twice, describing it in the middle of the second one; the state ids
        # must match at every sample.
        def id_snapshots(with_describe):
            run = Sim(header.level, header.blueprint, seed, max_frames=header.max_frames, connection=connection)
            samples = []
            run.load()
            for frame in range(1, 121):
                if run.ended:
                    break
                run.step()
                if frame in (20, 60, 100):
                    if with_describe and frame == 60:
                        run.describe()
                    records = run.query(kinds=["part", "body"], fields=["id"])
                    samples.append(sorted(record["id"] for record in records))
            run.request("end")
            run.loaded = False
            return samples

        quiet_ids = id_snapshots(False)
        described_ids = id_snapshots(True)
        print(f"id snapshots: {len(quiet_ids)} samples")
        if quiet_ids != described_ids:
            failures.append("describe() changed ids observed at the same frames")

        progress("selftest 8/8: refused actions")
        # A malformed action is refused when queued, before any frame runs.
        invalid = Sim(header.level, header.blueprint, seed, max_frames=50, connection=connection)
        invalid.load()
        for action in (dict(action="gadget", type="NoSuchPart"),
                       dict(action="touch", part="part:0,0:Rope", point=[1])):
            try:
                invalid.request("act", **action)
            except SimError:
                pass
            else:
                failures.append(f"malformed action was accepted: {action}")
        invalid.request("end")
        invalid.loaded = False

        # A rejected action makes a rewind inexact even when the hashes match.
        rejected = Sim(header.level, header.blueprint, seed, max_frames=50, connection=connection)
        rejected.load()
        rejected.request("act", action="touch", part="not-a-part")
        try:
            rejected.step()
        except SimError:
            pass
        rewind = rejected.rewind(rejected.frame)
        if rewind["exact"]:
            failures.append("rewind reported exact after a rejected action")
        rejected.request("end")
        rejected.loaded = False
    finally:
        if args.shutdown:
            try:
                connection.request("shutdown")
            except (SimError, OSError):
                pass
        connection.close()
    for failure in failures:
        print(f"FAIL {failure}")
    if not failures:
        print("selftest passed")
    return 1 if failures else 0


def command_describe(args):
    with Sim(args.level, args.blueprint, args.seed, address=args.host) as sim:
        records = sim.describe(path=args.output)
        if args.screenshot:
            sim.screenshot(args.screenshot, camera="level", width=1600, height=900, overlay=True)
    print(f"{len(records)} records")
    return 0


# Sessions: a paused attempt that separate commands drive.


def session_file(name):
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*", name or ""):
        raise SimError("a session name is letters, digits, '.', '-' and '_'")
    directory = os.environ.get("RS_SIM_SESSIONS") or os.path.join(tempfile.gettempdir(), "rs_sim")
    os.makedirs(directory, exist_ok=True)
    return os.path.join(directory, f"{name}.json")


class SessionServer:
    """The daemon behind `session start`: holds the Sim and the script thread."""

    def __init__(self, options):
        self.options = options
        self.sim = Sim(options["level"], options["blueprint"], options["seed"], address=options.get("host"),
                       max_frames=options.get("maxFrames"), interactive=True,
                       perturbation=Perturbation(options["seed"]) if options.get("perturb") else None)
        self.sim.on_break = self.suspend
        self.lock = threading.Condition()
        self.script_state = "none"  # none, running, break, finished, failed, detached
        self.break_label = None
        self.break_frame = None
        self.script_error = None
        self.resume = False
        self.reported = 0

    def suspend(self, label):
        """Called on the script thread at a breakpoint: wait for `continue`."""
        frame = sys._getframe(1)
        while frame and frame.f_code.co_filename == __file__:
            frame = frame.f_back
        with self.lock:
            if self.script_state == "detached":
                raise SystemExit
            self.script_state, self.break_label, self.break_frame, self.resume = "break", label, frame, False
            self.lock.notify_all()
            while not self.resume:
                self.lock.wait()
            if self.script_state == "detached":
                raise SystemExit
            self.script_state = "running"

    def run_script(self, path):
        header, problems = guide_header.read_header(path, ROOT)
        if problems:
            raise SimError("; ".join(problems))
        module = load_guide(header)

        def body():
            try:
                module.play(self.sim)
                state = "finished"
            except SystemExit:
                return
            except Exception:
                self.script_error = traceback.format_exc()
                state = "failed"
            with self.lock:
                if self.script_state != "detached":
                    self.script_state = state
                self.lock.notify_all()

        self.script_state = "running"
        threading.Thread(target=body, daemon=True).start()
        self.wait_script()

    def wait_script(self):
        with self.lock:
            while self.script_state == "running":
                self.lock.wait()

    def status(self):
        return {"frame": self.sim.frame, "ended": self.sim.ended, "script": self.script_state, "break": self.break_label,
                "error": self.script_error}

    def handle(self, request):
        command = request.get("cmd")
        if command not in ("status", "stop") and self.script_state == "running":
            raise SimError("the script is running; wait for its breakpoint")
        if command == "status":
            return self.status()
        if command == "step":
            self.sim.step(request.get("frames", 1), request.get("until") or ())
            return dict(self.status(), events=self.sim.new_events)
        if command == "state":
            return {"frame": self.sim.frame, "records": self.sim.query(request.get("kinds"), request.get("ids"), request.get("fields"))}
        if command == "events":
            since = request.get("since")
            events = self.sim.events[since:] if since is not None else self.sim.events[self.reported:]
            self.reported = len(self.sim.events)
            return {"frame": self.sim.frame, "events": events}
        if command == "screenshot":
            reply = self.sim.screenshot(request["path"], request.get("width", 1280), request.get("height", 720),
                                        request.get("camera", "follow"), request.get("rect"), request.get("overlay", False))
            return {"frame": self.sim.frame, "path": request["path"], "camera": reply["camera"]}
        if command == "describe":
            records = self.sim.describe(request.get("kinds"), request.get("path"))
            return {"frame": self.sim.frame, "records": len(records), "path": request.get("path")}
        if command == "act":
            if request["action"] == "gadget":
                self.sim.gadget(request["type"], request.get("direction"))
            else:
                self.sim.touch(request["part"], request.get("point"))
            return {"frame": self.sim.frame, "queued": request}
        if command == "get":
            return {"value": self.sim.get(request["id"], request.get("path"))}
        if command == "eval":
            frame = self.break_frame
            if frame is None:
                namespace = {"sim": self.sim, "state": self.sim.state}
                return {"value": repr(eval(request["expr"], namespace))}
            return {"value": repr(eval(request["expr"], frame.f_globals, dict(frame.f_locals)))}
        if command == "continue":
            if self.script_state != "break":
                raise SimError(f"no script is stopped at a breakpoint (script: {self.script_state})")
            with self.lock:
                self.resume = True
                self.script_state = "running"
                self.lock.notify_all()
            self.wait_script()
            return self.status()
        if command == "rewind":
            if self.script_state in ("break", "running"):
                # The script's own variables belong to the later frame.
                with self.lock:
                    self.script_state = "detached"
                    self.resume = True
                    self.lock.notify_all()
            reply = self.sim.rewind(request["frame"])
            return dict(self.status(), exact=reply["exact"], firstMismatch=reply["firstMismatch"])
        if command == "result":
            return {"result": self.sim.result}
        raise SimError(f"unknown session command {command}")

    def serve(self, path):
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        listener.listen()
        self.sim.load()
        if self.options.get("script"):
            self.run_script(self.options["script"])
        with open(path + ".tmp", "w", encoding="utf-8") as handle:
            json.dump({"port": listener.getsockname()[1], "pid": os.getpid(), "options": self.options}, handle)
        os.replace(path + ".tmp", path)
        try:
            while True:
                client, _ = listener.accept()
                with client, client.makefile("rwb") as stream:
                    line = stream.readline()
                    if not line:
                        continue
                    request = json.loads(line)
                    command = telemetry.current()
                    before = command.frames if command else 0
                    try:
                        reply = {"ok": True, **self.handle(request)} if request.get("cmd") != "stop" else {"ok": True}
                    except Exception as error:
                        reply = {"ok": False, "error": f"{type(error).__name__}: {error}"}
                    # Frames this request ran, for the calling command's telemetry.
                    reply["simulated"] = (command.frames if command else 0) - before
                    stream.write((json.dumps(reply, default=str) + "\n").encode("utf-8"))
                    stream.flush()
                    if request.get("cmd") == "stop":
                        break
        finally:
            listener.close()
            self.sim.close()
            if os.path.exists(path):
                os.remove(path)


def session_request(name, request):
    path = session_file(name)
    if not os.path.exists(path):
        raise SimError(f"no session {name} (start one with: rs_sim.py session start)")
    with open(path, encoding="utf-8") as handle:
        port = json.load(handle)["port"]
    with socket.create_connection(("127.0.0.1", port)) as client, client.makefile("rwb") as stream:
        stream.write((json.dumps(request) + "\n").encode("utf-8"))
        stream.flush()
        reply = json.loads(stream.readline())
    if not reply.pop("ok"):
        raise SimError(reply["error"])
    return reply


def command_session(args):
    if args.action == "start":
        path = session_file(args.name)
        if os.path.exists(path):
            stale = False
            try:
                with open(path, encoding="utf-8") as handle:
                    pid = json.load(handle).get("pid")
                if isinstance(pid, int):
                    try:
                        os.kill(pid, 0)
                    except OSError:
                        stale = True
            except (OSError, ValueError):
                stale = True
            if not stale:
                raise SimError(f"session {args.name} is running; stop it first")
            for suffix in (".json", ".log"):
                try:
                    os.remove(path[:-5] + suffix)
                except OSError:
                    pass
        options = {"level": args.level, "blueprint": args.blueprint, "seed": args.seed, "host": args.host,
                   "script": os.path.abspath(args.script) if args.script else None, "maxFrames": args.max_frames,
                   "perturb": args.perturb}
        log = path[:-5] + ".log"
        with open(log, "w") as output:
            subprocess.Popen([sys.executable, "-I", "-B", os.path.abspath(__file__), "_serve", args.name, json.dumps(options)],
                             stdout=output, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL, start_new_session=True)
        deadline = time.monotonic() + args.timeout
        while not os.path.exists(path):
            if time.monotonic() > deadline:
                with open(log) as handle:
                    raise SimError(f"the session did not start:\n{handle.read()}")
            time.sleep(0.1)
        reply = session_request(args.name, {"cmd": "status"})
    else:
        reply = session_request(args.name, {"cmd": "stop"})
    print(json.dumps(reply, indent=1, default=str))
    return 0


def command_stats(args):
    log = args.telemetry or telemetry.path() or telemetry.DEFAULT_PATH
    if not os.path.exists(log):
        raise SimError(f"no telemetry at {log}")
    records, problems = telemetry.read(log)
    if args.blueprint:
        print(json.dumps(dict(telemetry.blueprint_budget(records, args.blueprint), telemetry=log,
                              chainProblems=problems), indent=1, sort_keys=True))
        return 0
    summary = telemetry.summarize(records, top=args.top)
    if args.json:
        print(json.dumps(dict(summary, telemetry=log, chainProblems=problems), indent=1, sort_keys=True))
    else:
        print(telemetry.format_summary(log, summary, problems))
    return 0


def build_parser():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--host", help=f"SimHost address (default $RS_SIM_HOST or {DEFAULT_HOST})")
    commands = parser.add_subparsers(dest="command", required=True)

    guides = commands.add_parser("guides", help="run every guide on new, perturbed seeds in its own process")
    guides.add_argument("--filter", help="regular expression over <level>/<blueprint>/<name>")
    guides.add_argument("--seeds", type=int, default=ACCEPTANCE_SEEDS, help="how many new seeds to draw")
    guides.add_argument("--seed-list", help="comma-separated seeds of an earlier report, to repeat that run")
    guides.add_argument("--report", help="write the JSON report here")
    guides.add_argument("--shutdown", action="store_true", help="stop the host afterwards")
    guides.add_argument("--package-acceptance", action="store_true",
                        help="the CI smoke's package check: no sandbox trials or telemetry acceptance rules")

    coverage = commands.add_parser("coverage", help="list every level, blueprint and guide target")
    coverage.add_argument("--report", help="write the JSON checklist here")
    coverage.add_argument("--filter", help="regular expression over the level name")

    selftest = commands.add_parser("selftest", help="pause, breakpoint, screenshot and rewind invariance")
    selftest.add_argument("--pause", type=float, default=2.0, help="seconds each breakpoint waits")
    selftest.add_argument("--shutdown", action="store_true")

    describe = commands.add_parser("describe", help="write a level's description as JSONL")
    describe.add_argument("level")
    describe.add_argument("blueprint")
    describe.add_argument("output")
    describe.add_argument("--seed", type=int, default=1)
    describe.add_argument("--screenshot", help="also write a whole-level screenshot with the overlay")

    session = commands.add_parser("session", help="start a paused attempt that later commands drive")
    session.add_argument("action", choices=["start", "stop"])
    session.add_argument("level", nargs="?")
    session.add_argument("blueprint", nargs="?")
    session.add_argument("--seed", type=int, default=1)
    session.add_argument("--script", help="a guide to run; its breakpoints stop it")
    session.add_argument("--max-frames", type=int)
    session.add_argument("--name", default="default")
    session.add_argument("--timeout", type=float, default=120)
    session.add_argument("--perturb", action="store_true",
                         help="lag the start and delay actions as acceptance does for this seed")

    def attach(name, help_text):
        sub = commands.add_parser(name, help=help_text)
        sub.add_argument("--name", default="default")
        return sub

    step = attach("step", "run frames in the session")
    step.add_argument("frames", nargs="?", type=int, default=1)
    step.add_argument("--until", help="comma-separated event types")
    state = attach("state", "print the state records")
    state.add_argument("--kinds")
    state.add_argument("--ids")
    state.add_argument("--fields")
    events = attach("events", "print the events since the last call (or --since N)")
    events.add_argument("--since", type=int)
    shot = attach("screenshot", "render the current frame")
    shot.add_argument("path")
    shot.add_argument("--camera", default="follow", choices=["follow", "level", "rect"])
    shot.add_argument("--rect", help="xMin,yMin,xMax,yMax for --camera rect")
    shot.add_argument("--size", default="1280x720")
    shot.add_argument("--overlay", action="store_true")
    desc = attach("session-describe", "write the session's description as JSONL")
    desc.add_argument("path")
    act = attach("act", "queue a player action: gadget TYPE [DIRECTION] | touch PART [X Y]")
    act.add_argument("words", nargs="+")
    get = attach("get", "read a field below an object id")
    get.add_argument("id")
    get.add_argument("path", nargs="?")
    evaluate = attach("eval", "evaluate a Python expression in the stopped script's context")
    evaluate.add_argument("expr")
    attach("continue", "resume the script until its next breakpoint")
    rewind = attach("rewind", "re-run the attempt to an earlier frame")
    rewind.add_argument("frame", type=int)
    attach("result", "print the attempt's result")
    attach("status", "print the session's status")

    serve = commands.add_parser("_serve")
    serve.add_argument("name")
    serve.add_argument("options")

    trial = commands.add_parser("trial", help="grade one guide under the acceptance jitter on authoring seeds")
    trial.add_argument("guide", help="the guide's .py file under tools/physics-replay/guides/")
    trial.add_argument("--seeds", help="comma-separated authoring seeds (below 2^20); default 1..--count")
    trial.add_argument("--count", type=int, default=5, help="seeds 1..COUNT when --seeds is not given")
    trial.add_argument("--report", help="write the JSON trial report here")

    jobs = commands.add_parser("jobs", help="queue runs on every free slot and keep working while they run")
    jobs.add_argument("action", choices=["submit", "status", "wait", "result", "cancel", "runner"])
    jobs.add_argument("words", nargs=argparse.REMAINDER,
                      help="submit: [--name N] -- <rs_sim command and arguments>; wait/result/cancel: job ids")

    stats = commands.add_parser("stats", help="summarize the session telemetry")
    stats.add_argument("--telemetry", help=f"the telemetry file (default $RS_SIM_TELEMETRY or {telemetry.DEFAULT_PATH})")
    stats.add_argument("--top", type=int, default=15, help="how many blueprints to list by time spent")
    stats.add_argument("--json", action="store_true", help="print the summary as JSON")
    stats.add_argument("--blueprint", help="<level>/<blueprint>: the work spent on it (the per-target budget), as JSON")
    return parser


SESSION_COMMANDS = ("step", "state", "events", "screenshot", "session-describe", "act", "get", "eval", "continue",
                    "rewind", "result", "status")


def telemetry_fields(args):
    """(kind, command name, fields) of a command's telemetry line."""
    if args.command == "_serve":
        options = json.loads(args.options)
        return "session-daemon", "session-daemon", {
            "slot": host_slot(options.get("host")), "level": options.get("level"), "blueprint": options.get("blueprint"),
            "session": args.name}
    if args.command == "jobs":
        return ("runner" if args.action == "runner" else "command"), f"jobs {args.action}", {}
    if args.command in SESSION_COMMANDS or args.command == "session":
        options = {}
        if args.command == "session" and args.action == "start":
            options = {"host": args.host, "level": args.level, "blueprint": args.blueprint}
        else:
            try:
                with open(session_file(args.name), encoding="utf-8") as handle:
                    options = json.load(handle).get("options") or {}
            except (OSError, ValueError, SimError):
                pass
        name = f"session {args.action}" if args.command == "session" else args.command
        return "command", name, {"slot": host_slot(options.get("host")), "level": options.get("level"),
                                 "blueprint": options.get("blueprint"), "session": args.name}
    fields = {"slot": host_slot(args.host) if args.command != "stats" else None}
    if args.command == "describe":
        fields.update(level=args.level, blueprint=args.blueprint)
    if args.command == "guides":
        # Each graded guide gets its own line; this one is not counted again per blueprint.
        fields.update(children=True, filter=args.filter, seedSource="given" if args.seed_list else "os.urandom",
                      packageAcceptance=args.package_acceptance or None)
    return "command", args.command, fields


def main(argv=None):
    # Every line reaches a log at once (commands run in the background with
    # their output in a file; see sandbox/PRO_TASK.md).
    sys.stdout.reconfigure(line_buffering=True)
    parser = build_parser()
    args = parser.parse_args(argv)
    kind, name, fields = telemetry_fields(args)
    submitted = os.environ.get("RS_SIM_JOB_SUBMITTED")
    job = os.environ.get("RS_SIM_JOB_ID") if args.command != "jobs" else None
    command = telemetry.begin(kind, name, argv=list(sys.argv[1:] if argv is None else argv), job=job, **fields)
    if job and submitted:
        try:
            command.update(queueWait=round(command.start - float(submitted), 3))
        except ValueError:
            pass
    code, outcome = 1, "error"
    try:
        code = run(parser, args)
        outcome = "ok" if code == 0 else f"exit {code}"
        return code
    except SystemExit as exit_:
        code = exit_.code if isinstance(exit_.code, int) else 1
        outcome = "ok" if code == 0 else f"exit {code}"
        raise
    except KeyboardInterrupt:
        outcome = "interrupted"
        raise
    finally:
        command.finish(outcome, exit=code)


def run(parser, args):
    split = (lambda text: text.split(",") if text else None)
    try:
        if args.command == "guides":
            return command_guides(args)
        if args.command == "trial":
            return command_trial(args)
        if args.command == "stats":
            return command_stats(args)
        if args.command == "jobs":
            import jobs
            return jobs.command(args, ROOT, build_parser, Connection)
        if args.command == "coverage":
            return command_coverage(args)
        if args.command == "selftest":
            return command_selftest(args)
        if args.command == "describe":
            return command_describe(args)
        if args.command == "_serve":
            SessionServer(json.loads(args.options)).serve(session_file(args.name))
            return 0
        if args.command == "session":
            if args.action == "start" and not (args.level and args.blueprint):
                parser.error("session start needs a level and a blueprint")
            return command_session(args)
        requests = {
            "step": lambda: {"cmd": "step", "frames": args.frames, "until": split(args.until)},
            "state": lambda: {"cmd": "state", "kinds": split(args.kinds), "ids": split(args.ids), "fields": split(args.fields)},
            "events": lambda: {"cmd": "events", "since": args.since},
            "screenshot": lambda: {"cmd": "screenshot", "path": os.path.abspath(args.path), "camera": args.camera,
                                   "rect": [float(v) for v in args.rect.split(",")] if args.rect else None,
                                   "width": int(args.size.split("x")[0]), "height": int(args.size.split("x")[1]),
                                   "overlay": args.overlay},
            "session-describe": lambda: {"cmd": "describe", "path": os.path.abspath(args.path)},
            "act": lambda: ({"cmd": "act", "action": "gadget", "type": args.words[1],
                             "direction": args.words[2] if len(args.words) > 2 else None} if args.words[0] == "gadget" else
                            {"cmd": "act", "action": "touch", "part": args.words[1],
                             "point": [float(v) for v in args.words[2:4]] if len(args.words) > 3 else None}),
            "get": lambda: {"cmd": "get", "id": args.id, "path": args.path},
            "eval": lambda: {"cmd": "eval", "expr": args.expr},
            "continue": lambda: {"cmd": "continue"},
            "rewind": lambda: {"cmd": "rewind", "frame": args.frame},
            "result": lambda: {"cmd": "result"},
            "status": lambda: {"cmd": "status"},
        }
        reply = session_request(args.name, requests[args.command]())
        telemetry.count_frames(reply.get("simulated") or 0)
        print(json.dumps(reply, indent=1, default=str))
        return 0
    except HostLost as error:
        # Exit 3: the host failed, not a guide; run the command again.
        print(f"error: the SimHost was lost (infrastructure, not a guide failure): {error}", file=sys.stderr)
        return 3
    except SimError as error:
        print(f"error: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
