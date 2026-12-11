"""Tests for rs_sim.py and guide_header.py; tools/check.py runs them."""
import ast
import contextlib
import io
import json
import os
import socket
import subprocess
import sys
import tempfile
import threading
import time
import unittest

import guide_header
import jobs
import rs_sim
import telemetry

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "sandbox"))
import slots  # noqa: E402


class Environment:
    """Sets environment variables for a test and puts the old values back."""

    def __init__(self, **values):
        self.values = values
        self.old = {}

    def __enter__(self):
        for key, value in self.values.items():
            self.old[key] = os.environ.get(key)
            os.environ[key] = value
        return self

    def __exit__(self, *exc):
        for key, value in self.old.items():
            if value is None:
                os.environ.pop(key, None)
            else:
                os.environ[key] = value


class PngTest(unittest.TestCase):
    def test_rgb_round_trip(self):
        image = rs_sim.Image(9, 4, (1, 2, 3))
        image.put(0, 0, (255, 0, 0))
        image.put(8, 3, (0, 255, 0))
        image.line((0, 3), (8, 0), (10, 20, 30))
        decoded = rs_sim.Image.from_png(image.to_png())
        self.assertEqual((decoded.width, decoded.height), (9, 4))
        self.assertEqual(decoded.pixels, image.pixels)

    def test_not_a_png_is_refused(self):
        with self.assertRaises(rs_sim.SimError):
            rs_sim.Image.from_png(b"not a png")


class ProjectionTest(unittest.TestCase):
    def test_fit_maps_the_rectangle_to_the_canvas(self):
        project = rs_sim.Projection.fit(-10, -5, 10, 5, 100, 50, margin=0)
        self.assertEqual(project((0, 0)), (50, 25))
        self.assertEqual(project((-10, 5)), (0, 0))
        self.assertEqual(project((10, -5)), (100, 50))

    def test_fit_keeps_a_margin(self):
        project = rs_sim.Projection.fit(0, 0, 10, 10, 100, 100)
        x, y = project((0, 0))
        self.assertGreater(x, 0)
        self.assertLess(y, 100)


class AddressTest(unittest.TestCase):
    def test_explicit_address(self):
        self.assertEqual(rs_sim.parse_address("192.0.2.1:5000"), ("192.0.2.1", 5000))

    def test_missing_ready_file_is_named(self):
        with tempfile.TemporaryDirectory() as root:
            for value in (os.path.join(root, "player-1.json"), "player-1.json"):
                with self.assertRaises(rs_sim.SimError) as raised:
                    rs_sim.parse_address(value)
                self.assertIn("ready file", str(raised.exception))
                self.assertIn("player.py --status", str(raised.exception))

    def test_ready_file_gives_its_address(self):
        with tempfile.TemporaryDirectory() as root:
            path = os.path.join(root, "player-1.json")
            with open(path, "w", encoding="utf-8") as handle:
                handle.write('{"address": "127.0.0.1:47611"}')
            self.assertEqual(rs_sim.parse_address(path), ("127.0.0.1", 47611))


class SupervisorTest(unittest.TestCase):
    """Connecting through a slot's endpoint.json (sandbox/player.py)."""

    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.root = self.directory.name
        self.path = os.path.join(self.root, "endpoint.json")

    def tearDown(self):
        self.directory.cleanup()

    def publish(self, status, port=9, pid=None):
        with open(self.path, "w", encoding="utf-8") as handle:
            json.dump({"address": f"127.0.0.1:{port}", "port": port, "status": status, "root": self.root,
                       "pid": os.getpid() if pid is None else pid}, handle)

    def test_a_stopped_supervisor_fails_at_once(self):
        self.publish("stopped")
        started = time.monotonic()
        with self.assertRaises(rs_sim.HostLost) as raised:
            rs_sim.Connection(self.path, timeout=60)
        # Waiting would take the 60 s timeout.
        self.assertLess(time.monotonic() - started, 30)
        self.assertIn("supervisor stopped", str(raised.exception))

    def test_a_dead_supervisor_is_stopped(self):
        process = subprocess.Popen([sys.executable, "-I", "-c", ""])
        process.wait()
        self.publish("ready", pid=process.pid)
        with self.assertRaises(rs_sim.HostLost):
            rs_sim.Connection(self.path, timeout=60)

    def test_a_ready_file_reads_the_live_endpoint(self):
        self.publish("stopped")
        with tempfile.TemporaryDirectory() as elsewhere:
            ready = os.path.join(elsewhere, "ready.json")
            with open(ready, "w", encoding="utf-8") as handle:
                json.dump({"address": "127.0.0.1:9", "status": "ready", "root": self.root, "pid": os.getpid()}, handle)
            self.assertEqual(rs_sim.supervisor_status(ready), "stopped")

    def test_a_starting_player_is_waited_for_past_the_timeout(self):
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
        self.publish("starting", port)

        def come_up():
            time.sleep(1.5)
            listener.listen()
            self.publish("ready", port)

        thread = threading.Thread(target=come_up)
        thread.start()
        try:
            connection = rs_sim.Connection(self.path, timeout=0.5)
            connection.close()
        finally:
            thread.join()
            listener.close()


class GradeRetryTest(unittest.TestCase):
    class FakeConnection:
        reconnects = 0

        def reconnect(self):
            self.reconnects += 1

    def grade(self, losses):
        calls = []

        def grade_guide(header, source, seed, connection, log):
            calls.append(seed)
            if len(calls) <= losses:
                raise rs_sim.HostLost("The SimHost closed the connection during step")
            log.write(b"printed")
            return {"reached": True}

        original = rs_sim.grade_guide
        rs_sim.grade_guide = grade_guide
        connection = self.FakeConnection()
        try:
            return rs_sim.grade_with_retry(None, "", 7, connection), calls, connection.reconnects
        finally:
            rs_sim.grade_guide = original

    def test_a_lost_host_runs_the_attempt_again(self):
        (run, output), calls, reconnects = self.grade(1)
        self.assertEqual(run, {"reached": True})
        self.assertEqual(output, "printed")
        self.assertEqual((calls, reconnects), ([7, 7], 1))

    def test_a_second_loss_is_not_graded(self):
        with self.assertRaises(rs_sim.HostLost):
            self.grade(2)


class DeliveryTest(unittest.TestCase):
    """`guides` accepts at MIN_PASS (the CI bar) but delivers only when every seed passes."""

    class FakeConnection:
        def __init__(self, host):
            pass

        def request(self, op, **fields):
            return {"blueprints": [{"blueprint": "one-star", "missing": False}]}

        def close(self):
            pass

    def accept(self, passes):
        attempts = []

        def grade_with_retry(header, source, seed, connection):
            attempts.append(seed)
            reached = len(attempts) <= passes
            return {"reached": reached, "ended": "goal" if reached else "maxFrames", "frame": 100, "error": None,
                    "seconds": 0.1, "completionTime": 2.0 if reached else None, "hash": str(seed)}, ""

        # Only the one guide: reading every header rebuilds the level index each time.
        guide = os.path.join(ROOT, "tools", "physics-replay", "guides", "episode_1", "level_05", "bellows-dash.py")
        originals = rs_sim.Connection, rs_sim.grade_with_retry, guide_header.find_guides
        rs_sim.Connection, rs_sim.grade_with_retry = self.FakeConnection, grade_with_retry
        guide_header.find_guides = lambda root: [guide]
        try:
            with tempfile.TemporaryDirectory() as directory, \
                    Environment(RS_SIM_TELEMETRY=os.path.join(directory, "telemetry.jsonl")):
                # The sandbox accepts only after a 10/10 trial of the revision.
                header, _ = guide_header.read_header(guide, ROOT)
                trial = telemetry.begin("command", "trial", guide=header.path, guideSha256=header.sha256,
                                        guideLogicSha256=header.logic_sha256, level=header.level,
                                        blueprint=header.blueprint, target=header.target)
                trial.attempts = rs_sim.TRIAL_SEEDS
                trial.update(passes=rs_sim.TRIAL_SEEDS)
                trial.finish("ok")
                report = os.path.join(directory, "guides.json")
                args = rs_sim.build_parser().parse_args(
                    ["guides", "--filter", "^episode_1/level_05/one-star/bellows-dash$", "--report", report])
                with open(os.devnull, "w", encoding="utf-8") as sink:
                    stdout, sys.stdout = sys.stdout, sink
                    try:
                        code = rs_sim.command_guides(args)
                    finally:
                        sys.stdout = stdout
                with open(report, encoding="utf-8") as handle:
                    entry = json.load(handle)["guides"][0]
        finally:
            rs_sim.Connection, rs_sim.grade_with_retry, guide_header.find_guides = originals
        return code, entry["accepted"], entry["deliverable"]

    def test_only_every_seed_delivers(self):
        self.assertEqual(self.accept(10), (0, True, True))
        self.assertEqual(self.accept(9), (0, True, False))
        self.assertEqual(self.accept(8), (0, True, False))
        self.assertEqual(self.accept(7), (1, False, False))

    def test_the_rule_counts_the_run_not_the_bar(self):
        self.assertTrue(rs_sim.deliverable(12, 12))
        self.assertFalse(rs_sim.deliverable(11, 12))
        self.assertFalse(rs_sim.deliverable(0, 0))
        # A print call is debugging output: the run may pass, the delivery may not.
        self.assertFalse(rs_sim.deliverable(12, 12, 1))


class CoverageTest(unittest.TestCase):
    class Header:
        def __init__(self, path, target):
            self.path = path
            self.target = target

    STRUCTURE = {
        "protoPartTypes": ["Balloons2", "Pig", "WoodenFrame"],
        "runningPartTypes": ["Balloon", "Pig", "WoodenFrame"],
        "challenges": [
            {"number": 1, "class": "DontUsePartChallenge", "partType": "Balloons2"},
            {"number": 2, "class": "DontUsePartChallenge", "partType": "Balloon"},
            {"number": 3, "class": "TransportChallenge", "partType": "Egg"},
            {"number": 4, "class": "TransportChallenge", "partType": "Balloon"},
            {"number": 5, "class": "TimeChallenge", "partType": None},
        ],
    }

    def test_only_structural_rules_rule_a_target_out(self):
        targets = rs_sim.blueprint_targets(self.STRUCTURE, [])
        by_target = {str(t["target"]): t for t in targets}
        self.assertEqual(by_target["goal"]["status"], "open")
        self.assertEqual(by_target["[1]"]["rule"], rs_sim.INFEASIBLE_PROTO_HAS_FORBIDDEN)
        self.assertEqual(by_target["[1]"]["evidence"]["forbiddenPartType"], "Balloons2")
        # The prototype keeps the blueprint's type; only the running copy
        # becomes Balloon, so not using Balloon is still possible here.
        self.assertEqual(by_target["[2]"]["status"], "open")
        self.assertEqual(by_target["[3]"]["rule"], rs_sim.INFEASIBLE_TRANSPORT_ABSENT)
        self.assertEqual(by_target["[3]"]["evidence"]["runningPartTypes"], self.STRUCTURE["runningPartTypes"])
        self.assertEqual(by_target["[4]"]["status"], "open")
        self.assertEqual(by_target["[5]"]["status"], "open")

    def test_primary_targets(self):
        one = rs_sim.blueprint_targets(self.STRUCTURE, [], "one-star")
        self.assertEqual([t["target"] for t in one if t["primary"]], ["goal"])
        three = rs_sim.blueprint_targets(self.STRUCTURE, [], "three-star-2")
        primary = [t for t in three if t["primary"]]
        self.assertEqual([t["target"] for t in primary], [[1, 2, 3, 4, 5]])
        # Challenges 1 and 3 cannot be completed, so neither can all five.
        self.assertEqual(primary[0]["status"], "infeasible")
        self.assertEqual(len(primary[0]["evidence"]["challenges"]), 2)
        single = dict(self.STRUCTURE, challenges=self.STRUCTURE["challenges"][1:2])
        self.assertEqual([t["target"] for t in rs_sim.blueprint_targets(single, [], "three-star") if t["primary"]], [[2]])

    def test_guides_cover_their_targets(self):
        guides = [self.Header("a.py", "goal"), self.Header("b.py", [2, 4])]
        by_target = {str(t["target"]): t for t in rs_sim.blueprint_targets(self.STRUCTURE, guides)}
        self.assertEqual(by_target["goal"]["guides"], ["a.py", "b.py"])
        self.assertEqual(by_target["[2]"]["status"], "guided")
        self.assertEqual(by_target["[4]"]["guides"], ["b.py"])
        self.assertEqual(by_target["[1]"]["status"], "infeasible")


class PartIdTest(unittest.TestCase):
    def test_parts_that_share_a_cell_are_numbered(self):
        state = rs_sim.State([{"kind": "frame", "frame": 1},
                              {"kind": "part", "id": "part:1,0:Balloon:0", "type": "Balloon"},
                              {"kind": "part", "id": "part:1,0:Balloon:1", "type": "Balloon"}])
        self.assertEqual(state.part("part:1,0:Balloon:1")["id"], "part:1,0:Balloon:1")
        with self.assertRaises(rs_sim.SimError) as raised:
            state.part("Balloon")
        self.assertIn("part:1,0:Balloon:0", str(raised.exception))


class PerturbationTest(unittest.TestCase):
    def test_a_seed_gives_the_same_perturbation(self):
        first, second = rs_sim.Perturbation(20261201), rs_sim.Perturbation(20261201)
        self.assertEqual([first.delay() for _ in range(20)], [second.delay() for _ in range(20)])
        self.assertEqual(first.record(), second.record())

    def test_seeds_differ(self):
        seeds = rs_sim.acceptance_seeds(10)
        self.assertEqual(len(set(seeds)), 10)
        self.assertTrue(all(rs_sim.MIN_ACCEPTANCE_SEED <= seed < 1 << 31 for seed in seeds))
        self.assertNotEqual(seeds, rs_sim.acceptance_seeds(10))
        lags = {rs_sim.Perturbation(seed).start_lag for seed in range(100, 120)}
        self.assertGreater(len(lags), 1)
        self.assertTrue(all(0 <= lag <= rs_sim.MAX_START_LAG for lag in lags))
        perturbation = rs_sim.Perturbation(seeds[0])
        delays = [perturbation.delay() for _ in range(50)]
        self.assertTrue(all(0 <= delay <= rs_sim.MAX_REACTION_DELAY for delay in delays))
        self.assertGreater(len(set(delays)), 1)

    def test_rewind_draws_the_same_delays_again(self):
        perturbation = rs_sim.Perturbation(7)
        drawn = [perturbation.delay() for _ in range(6)]
        perturbation.rewind(2)
        self.assertEqual([perturbation.delay() for _ in range(4)], drawn[2:])


class FakeHost:
    """A host that applies delayed actions as SimAttempt does and hashes what it applied."""

    def __init__(self):
        self.frame = 0

    def request(self, command, **fields):
        if command == "load":
            self.frame, self.pending, self.log, self.hashes, self.trajectory = 0, [], [], [], 0
            return {"frame": 0, "events": []}
        if command == "act" and fields.get("type") == "Bogus":
            raise rs_sim.SimError("act: no run-bar button Bogus")
        if command == "act":
            self.pending.append((fields, self.frame + 1, self.frame + 1 + fields.get("delay", 0)))
            return {}
        if command == "step":
            for _ in range(fields.get("frames", 1)):
                self.frame += 1
                for entry in [entry for entry in self.pending if entry[2] <= self.frame]:
                    self.pending.remove(entry)
                    self.log.append({"frame": self.frame, "issued": entry[1], "action": entry[0], "applied": {}})
                    self.trajectory = hash((self.trajectory, self.frame, entry[0]["type"]))
                self.trajectory = hash((self.trajectory, self.frame))
                self.hashes.append(f"{self.trajectory & 0xffffffff:08x}")
            return {"frame": self.frame, "ended": None, "events": []}
        if command == "hashes":
            return {"hashes": list(self.hashes)}
        if command == "result":
            return {"result": {"actions": [dict(entry) for entry in self.log]}}
        return {}

    def reconnect(self):
        pass

    def close(self):
        pass


class RewindTest(unittest.TestCase):
    def seed_with_a_long_first_delay(self):
        """A first delay of 2 or more (a window to rewind into) and a refused
        second draw that differs from the third (so a lost draw shows)."""
        def fits(seed):
            perturbation = rs_sim.Perturbation(seed)
            first, second, third = perturbation.delay(), perturbation.delay(), perturbation.delay()
            return first >= 2 and second != third
        return next(seed for seed in range(1, 1000) if fits(seed))

    def play(self, seed, rewind_to=None):
        host = FakeHost()
        sim = rs_sim.Sim("level", "one-star", seed, connection=host, perturbation=rs_sim.Perturbation(seed))
        sim.load()
        # The guide's frames start after the start lag.
        start = sim.frame
        sim.step(5)
        sim.gadget("Bellows")
        # Refused by the host, after it drew its delay: a rewind must draw it again.
        with self.assertRaises(rs_sim.SimError):
            sim.gadget("Bogus")
        sim.step(7)
        rewound = sim.rewind(start + rewind_to) if rewind_to is not None else None
        while sim.frame < start + 12:
            sim.step()
        sim.gadget("Engine")
        sim.step(8)
        return host.hashes, rewound

    def test_rewind_into_a_pending_delay_restores_the_action(self):
        seed = self.seed_with_a_long_first_delay()
        # The press was issued for frame 6 and waits until frame 8 or later;
        # frame 7 is inside that window.
        original, _ = self.play(seed)
        replayed, rewound = self.play(seed, rewind_to=7)
        self.assertTrue(rewound["exact"], rewound)
        self.assertEqual(replayed, original)


class StartLagTest(unittest.TestCase):
    """The start lag runs after the launch and before the guide takes over.

    It replaced an offset of the game clock that reached the physics only
    through float rounding (Perturbation); here the run itself goes on for
    the lag, so the guide's first action meets a later point of it.
    """

    class Recorder(FakeHost):
        def __init__(self):
            super().__init__()
            self.requests = []

        def request(self, command, **fields):
            self.requests.append((command, fields))
            return super().request(command, **fields)

    def seed_with_a_lag(self):
        return next(seed for seed in range(1, 1000) if rs_sim.Perturbation(seed).start_lag > 0)

    def test_the_lag_runs_before_any_action(self):
        seed = self.seed_with_a_lag()
        host = self.Recorder()
        perturbation = rs_sim.Perturbation(seed)
        sim = rs_sim.Sim("level", "one-star", seed, connection=host, perturbation=perturbation)
        sim.load()
        self.assertEqual(sim.frame, perturbation.start_lag)
        sim.gadget("Bellows")
        sim.step(4)
        self.assertEqual([command for command, _ in host.requests[:3]], ["load", "step", "act"])
        self.assertEqual(host.requests[1][1]["frames"], perturbation.start_lag)
        self.assertNotIn("launchOffset", host.requests[0][1])
        self.assertEqual(perturbation.record()["startLag"], perturbation.start_lag)
        self.assertEqual(host.log[0]["issued"], perturbation.start_lag + 1)
        # A rewind runs the lag again, and cannot go back into it.
        sim.rewind(perturbation.start_lag + 2)
        self.assertEqual([fields.get("frames") for command, fields in host.requests if command == "step"][:3],
                         [perturbation.start_lag, 4, perturbation.start_lag])
        with self.assertRaises(rs_sim.SimError):
            sim.rewind(perturbation.start_lag - 1)

    def test_an_unperturbed_load_runs_no_lag(self):
        host = self.Recorder()
        sim = rs_sim.Sim("level", "one-star", 1, connection=host).load()
        self.assertEqual(sim.frame, 0)
        self.assertEqual([command for command, _ in host.requests], ["load"])

    def test_the_same_frames_meet_another_run_after_another_lag(self):
        # An open-loop guide (press at its frame 7) on two seeds with equal
        # delays and different lags: the host applies the press at different
        # frames of the run, so the trajectories differ.
        def run(seed):
            host = FakeHost()
            sim = rs_sim.Sim("level", "one-star", seed, connection=host, perturbation=rs_sim.Perturbation(seed))
            sim.load()
            sim.step(7)
            sim.gadget("Engine")
            sim.step(30 - sim.frame)
            return host.log[0]["frame"] - host.log[0]["action"]["delay"], host.hashes[-1]
        by_lag = {}
        for seed in range(1, 200):
            perturbation = rs_sim.Perturbation(seed)
            if perturbation.delay() == 0:
                by_lag.setdefault(perturbation.start_lag, seed)
        lags = sorted(by_lag)[:2]
        (first_frame, first_hash), (second_frame, second_hash) = run(by_lag[lags[0]]), run(by_lag[lags[1]])
        self.assertEqual(second_frame - first_frame, lags[1] - lags[0])
        self.assertNotEqual(first_hash, second_hash)

    def test_trajectories_count_distinct_final_hashes(self):
        attempts = [{"hash": "a"}, {"hash": "a"}, {"hash": "b"}, {"hash": None}, {}]
        self.assertEqual(rs_sim.trajectories(attempts), 2)


class GuideProcessTest(unittest.TestCase):
    class FakeSim:
        # Taken over after a start lag of 9 frames.
        def __init__(self):
            self.frame = 9
            self.ended = None
            self.acted = []

        def query(self, kinds=None, ids=None, fields=None):
            return [{"kind": "frame", "id": "frame", "frame": self.frame, "time": 12.5, "timeElapsed": self.frame * 0.02,
                     "hash": "ab", "gameState": "Running"},
                    {"kind": "part", "id": "part:0,0:Pig", "type": "Pig", "position": [1.0, 2.0, 0.0],
                     "linearVelocity": [0.0, 0.0, 0.0]}]

        def gadget(self, part_type, direction=None):
            self.acted.append(part_type)

        def touch(self, part, point=None):
            self.acted.append(part)

        def step(self, frames=1, until=()):
            self.frame += frames
            if self.frame >= 12:
                self.ended = "goal"
            # An EventManager event's data is keyed by the event's field names.
            return [{"frame": self.frame, "type": "Action", "data": {"issued": 1, "action": {"delay": 3}}},
                    {"frame": self.frame, "type": "Collected", "data": {"x": 1}},
                    {"frame": self.frame, "type": "GameStateChanged", "data": {"state": "Running", "prevState": "Building"}}]

    def serve(self, body, stats=None):
        with tempfile.TemporaryDirectory() as directory:
            path = os.path.join(directory, "guide.py")
            with open(path, "w", encoding="utf-8") as handle:
                handle.write(body)
            with tempfile.TemporaryFile() as log:
                guide = rs_sim.GuideProcess("guides/test/guide.py", body, log, rs_sim.time.monotonic() + 60)
                sim = self.FakeSim()
                try:
                    error = rs_sim.serve_guide(guide, sim, 100, stats)
                finally:
                    guide.close()
                return error, sim, rs_sim.tail(log)

    def test_observations_are_counted_from_the_requests(self):
        # sim.state is one request until the next step; sim.query is one each.
        stats = {"observations": 0, "actions": 0}
        error, _, output = self.serve("def play(sim):\n    sim.state\n    sim.state\n    sim.query(kinds=['frame'])\n"
                                      "    sim.step()\n    sim.state.pig\n", stats)
        self.assertIsNone(error, output)
        self.assertEqual(stats, {"observations": 3, "actions": 0})
        stats = {"observations": 0, "actions": 0}
        error, _, output = self.serve("def play(sim):\n    sim.gadget('Engine')\n    sim.touch('part:0,0:Pig')\n    sim.step(2)\n", stats)
        self.assertIsNone(error, output)
        self.assertEqual(stats, {"observations": 0, "actions": 2})

    def test_the_log_line_shows_observations_and_actions(self):
        entry = {"observations": [3, 5, None], "actionsIssued": [0, 0, None], "openLoop": False}
        self.assertEqual(rs_sim.observation_summary(entry), "observations 3-5, actions 0-0 per attempt")
        entry = {"observations": [0], "actionsIssued": [2], "openLoop": True}
        self.assertEqual(rs_sim.observation_summary(entry), "observations 0-0, actions 2-2 per attempt (OPEN_LOOP)")

    def test_a_guide_that_never_observes_must_say_so(self):
        closed = guide_header.GuideHeader("g.py", "episode_1/level_05", "g", "one-star", "goal", (8, 10), 3000)
        flagged = guide_header.GuideHeader("g.py", "episode_1/level_05", "g", "one-star", "goal", (8, 10), 3000, True)
        self.assertIn("OPEN_LOOP = True", rs_sim.observation_error(closed, 0))
        self.assertIsNone(rs_sim.observation_error(closed, 1))
        self.assertIsNone(rs_sim.observation_error(flagged, 0))

    def test_the_guide_sees_only_relative_state(self):
        error, sim, output = self.serve(
            "def play(sim):\n"
            "    frame = sim.state.frame_record\n"
            "    print(sorted(frame), frame['frame'], sim.state.pig.y)\n"
            "    sim.gadget('Bellows')\n"
            "    events = sim.step()\n"
            "    print(sim.frame, [dict(e) for e in events])\n"
            "    while not sim.ended:\n"
            "        sim.step()\n")
        self.assertIsNone(error, output)
        self.assertEqual(sim.acted, ["Bellows"])
        # No clock or level timer, and frames counted from where it took over.
        self.assertIn("['frame', 'gameState', 'id', 'kind'] 0 2.0", output)
        self.assertNotIn("issued", output)
        # Data only where the replay names the keys: no field name of the game reaches a guide.
        self.assertIn("1 [{'frame': 1, 'type': 'Action'}, {'frame': 1, 'type': 'Collected', 'data': {'x': 1}}, "
                      "{'frame': 1, 'type': 'GameStateChanged'}]", output)

    def test_output_reaches_the_log_before_each_request(self):
        # The grader kills the guide as soon as it ends, and Python writes a
        # file's output only at exit: the output must not wait for that.
        seen = []
        with tempfile.TemporaryFile() as log:
            guide = rs_sim.GuideProcess("guides/test/guide.py", "def play(sim):\n    print('before the step')\n    sim.step()\n",
                                        log, rs_sim.time.monotonic() + 60)
            sim = self.FakeSim()
            step = sim.step
            sim.step = lambda frames=1, until=(): seen.append(rs_sim.tail(log)) or step(frames, until)
            try:
                self.assertIsNone(rs_sim.serve_guide(guide, sim, 100))
            finally:
                guide.close()
        self.assertIn("before the step", seen[0])

    def test_the_guide_has_no_rich_api(self):
        error, _, _ = self.serve("def play(sim):\n    sim.describe()\n")
        self.assertIn("describe", error)
        # get and describe are the paths that name a game field.
        error, _, _ = self.serve("def play(sim):\n    sim.get('part:0,0:Pig', 'm_interactiveRadius')\n")
        self.assertIn("AttributeError", error)
        error, _, _ = self.serve("def play(sim):\n    sim.step(0)\n")
        self.assertIn("positive number of frames", error)

    def test_requests_are_limited_per_frame(self):
        error, _, _ = self.serve("def play(sim):\n    for _ in range(60):\n        sim.query(kinds=['frame'])\n")
        self.assertIn("requests in frame 0", error)
        # Stepping starts a new budget.
        error, _, _ = self.serve("def play(sim):\n    for _ in range(3):\n        for _ in range(40):\n            sim.query(kinds=['frame'])\n        sim.step()\n")
        self.assertIsNone(error)

    def test_reporting_an_exception_keeps_the_guard_on(self):
        hostile = ("class Loud:\n    def __str__(self):\n        return open('/etc/hosts').read()\n\n")
        error, _, _ = self.serve(hostile + "def play(sim):\n    raise ValueError(Loud())\n")
        self.assertIn("rejected", error)
        error, _, _ = self.serve(hostile + "class Own(Exception):\n    pass\n\ndef play(sim):\n    raise Own(Loud())\n")
        self.assertEqual(error, "guide exception")
        error, _, _ = self.serve("def play(sim):\n    raise ValueError('bad move')\n")
        self.assertEqual(error, "ValueError: bad move")

    def test_the_guide_has_no_os_access(self):
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        listener.listen(1)
        port = listener.getsockname()[1]
        escape = "[c for c in ().__class__.__base__.__subclasses__() if c.__name__ == '_wrap_close'][0].__init__.__globals__"
        try:
            with tempfile.NamedTemporaryFile("w", suffix=".json") as report:
                report.write('{"seeds": [1]}')
                report.flush()
                routes = {
                    "read the report": f"def play(sim):\n    print(open({report.name!r}).read())\n",
                    "import os": "import os\ndef play(sim):\n    print(os.listdir('.'))\n",
                    "connect to a slot port": f"def play(sim):\n    s = __import__('socket').socket()\n    s.connect(('127.0.0.1', {port}))\n",
                    "read stdin": "def play(sim):\n    print(input())\n",
                    "spawn a process": f"def play(sim):\n    {escape}['system']('true')\n",
                    "list files without importing": f"def play(sim):\n    print({escape}['listdir']('.'))\n",
                    "walk to the grader's objects": "def play(sim):\n    g = (x for x in [1])\n    print(g.gi_frame)\n",
                }
                for route, body in routes.items():
                    error, sim, output = self.serve(body)
                    self.assertIsNotNone(error, f"{route}: {output}")
                    # A guide has no stdin at all (sys.stdin is None, fd 0 is /dev/null).
                    self.assertTrue("rejected" in error or "lost sys.stdin" in error, f"{route}: {error}")
                    self.assertNotIn('"seeds"', output, route)
                    self.assertEqual(sim.acted, [], route)
        finally:
            listener.close()


class RunUntilTest(unittest.TestCase):
    class Fake:
        frame = 0
        ended = None

        def step(self, frames=1, until=()):
            self.frame += 1
            return [{"type": "Goal", "frame": self.frame}] if self.frame == 3 else []

    def test_run_stops_on_the_event_frame(self):
        fake = self.Fake()
        frames = list(rs_sim.Sim.run(fake, max_frames=10, until=("Goal",)))
        self.assertEqual(frames, [1, 2, 3])
        self.assertEqual(fake.frame, 3)


class GuideHeaderTest(unittest.TestCase):
    def write(self, root, text, name="guide.py"):
        directory = os.path.join(root, "tools", "physics-replay", "guides", "episode_1", "level_05")
        os.makedirs(directory)
        loader = os.path.join(root, "Assets", "Resources", "levels", "episode_1")
        os.makedirs(loader)
        open(os.path.join(loader, "level_05_loader.prefab"), "w").close()
        path = os.path.join(directory, name)
        with open(path, "w", encoding="utf-8") as handle:
            handle.write(text)
        return path

    def test_valid_header(self):
        with tempfile.TemporaryDirectory() as root:
            path = self.write(root, '"""Drive right."""\nBLUEPRINT = "one-star"\nTARGET = [1, 2]\n\n'
                                    "def play(sim):\n    sim.step()\n")
            header, problems = guide_header.read_header(path, root)
            self.assertEqual(problems, [])
            self.assertEqual((header.level, header.blueprint, header.target), ("episode_1/level_05", "one-star", [1, 2]))
            self.assertIs(header.open_loop, False)

    def test_open_loop_is_declared_as_a_bool(self):
        with tempfile.TemporaryDirectory() as root:
            path = self.write(root, '"""Fire at once."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\nOPEN_LOOP = True\n\n'
                                    "def play(sim):\n    sim.gadget('Engine')\n")
            header, problems = guide_header.read_header(path, root)
            self.assertEqual(problems, [])
            self.assertIs(header.open_loop, True)

    def test_problems_are_reported(self):
        with tempfile.TemporaryDirectory() as root:
            path = self.write(root, "import os\nBLUEPRINT = 'four-star'\nTARGET = 'goal'\n")
            header, problems = guide_header.read_header(path, root)
            self.assertIsNone(header)
            text = "\n".join(problems)
            self.assertIn("docstring", text)
            self.assertIn("import only", text)
            self.assertIn("BLUEPRINT", text)
            self.assertIn("play(sim)", text)

    def test_recordings_are_refused(self):
        body = '"""Drive right."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n'
        cases = {
            "import collections\n": "may import only math",
            "MIN_PASS = (7, 10)\n": "at least 8 of 10",
            "OPEN_LOOP = 1\n": "OPEN_LOOP must be True or False",
            "MIN_PASS = (5, 5)\n": "at least 10 seeds",
            "FRAMES = [" + ", ".join(str(n) for n in range(17)) + "]\n": "module-level constants",
            "def play(sim):\n    sim.describe()\n": ".describe",
            "def play(sim):\n    sim._perturbation = None\n": "._perturbation",
            "def play(sim):\n    getattr(sim, 'describe')()\n": "getattr is not allowed",
            "def play(sim):\n    sim.__class__\n": ".__class__",
            "def play(sim):\n    __builtins__\n": "__builtins__ is not allowed",
            "TABLE = '" + " ".join(str(n) for n in range(17)) + "'\n": "module-level constants",
            "def play(sim):\n    table = '" + ",".join(str(n) for n in range(17)) + "'\n": "no tables",
            "def play(sim):\n    for x, y in [" + ", ".join(f"({n}, {n})" for n in range(9)) + "]:\n        sim.step()\n": "no tables",
        }
        for index, (extra, message) in enumerate(cases.items()):
            with tempfile.TemporaryDirectory() as root:
                text = body + extra + ("" if "def play" in extra else "\ndef play(sim):\n    sim.step()\n")
                header, problems = guide_header.read_header(self.write(root, text), root)
                self.assertIsNone(header, extra)
                self.assertIn(message, "\n".join(problems), extra)
        with tempfile.TemporaryDirectory() as root:
            text = body + "MIN_PASS = (6, 10)\n\ndef play(sim):\n    sim.step()\n" + "# padding\n" * 3000
            _, problems = guide_header.read_header(self.write(root, text), root)
            self.assertIn("at most 20 KB", "\n".join(problems))

    def test_prints_are_reported_but_not_rejected(self):
        # Existing accepted guides print, so a header check keeps passing;
        # `deliverable` is where a new delivery is refused.
        body = '"""Drive right."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n\n' \
               "def play(sim):\n    print('debug', sim.frame)\n    sim.step()\n"
        with tempfile.TemporaryDirectory() as root:
            header, problems = guide_header.read_header(self.write(root, body), root)
        self.assertEqual(problems, [])
        self.assertEqual(header.print_lines, (6,))

    def test_tuned_constants_need_a_named_constant_and_a_reason(self):
        body = '"""Drive right."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n'
        valid = body + 'TURN = 1.5\nTUNED = {"TURN": "level 47 turns half a span past the goal"}\n\n' \
                       "def play(sim):\n    sim.step()\n"
        with tempfile.TemporaryDirectory() as root:
            _, problems = guide_header.read_header(self.write(root, valid), root)
            self.assertEqual(problems, [])
        cases = {
            "TUNED = [1.5]\n": "must be a dict",
            'TUNED = {"turn": "why"}\nTURN = 1.5\n': "upper-case module constant",
            'TUNED = {"TURN": ""}\nTURN = 1.5\n': "one-line reason",
            'TUNED = {"TURN": "why\\nwhy"}\nTURN = 1.5\n': "one-line reason",
            'TUNED = {"TURN": "why"}\nTURN = "1.5"\n': "not a module-level number",
            'TUNED = {"TURN": "why"}\n': "not a module-level number",
        }
        for extra, message in cases.items():
            with tempfile.TemporaryDirectory() as root:
                header, problems = guide_header.read_header(self.write(root, body + extra + "\ndef play(sim):\n    sim.step()\n"), root)
                self.assertIsNone(header, extra)
                self.assertIn(message, "\n".join(problems), extra)

    def test_tuned_reasons_are_notes_not_numbers(self):
        # A reason may name a level and a factor without spending the tiny
        # per-guide number budget.
        body = '"""Drive right."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n' \
               'TURN = 1.5\nTUNED = {"TURN": "level 47 at 12 34 56 78 90 11 22 33 44 55 66"}\n\n' \
               "def play(sim):\n    sim.step()\n"
        with tempfile.TemporaryDirectory() as root:
            _, problems = guide_header.read_header(self.write(root, body), root)
        self.assertEqual(problems, [])

    def test_logic_sha_ignores_docstrings_comments_and_prints(self):
        base = '"""One."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n\n' \
               'def play(sim):\n    """Step once."""\n    x = 1\n    sim.step()\n'
        cosmetic = '"""Two."""\n# a new comment\nBLUEPRINT = "one-star"\nTARGET = "goal"\n\n' \
                   'def play(sim):\n    """Step a single frame."""\n    x = 1\n    print("debug", x)\n    sim.step()\n'
        changed = base.replace("x = 1", "x = 2")
        self.assertEqual(guide_header.logic_sha256(ast.parse(base)), guide_header.logic_sha256(ast.parse(cosmetic)))
        self.assertNotEqual(guide_header.logic_sha256(ast.parse(base)), guide_header.logic_sha256(ast.parse(changed)))

    def test_a_tuned_reason_is_documentation(self):
        body = '"""One."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\nTURN = 1.5\n' \
               'TUNED = {"TURN": "%s"}\n\ndef play(sim):\n    sim.step()\n'
        self.assertEqual(guide_header.logic_sha256(ast.parse(body % "level 47 needs it")),
                         guide_header.logic_sha256(ast.parse(body % "a different reason")))

    def test_a_print_that_calls_something_is_logic(self):
        # Work hidden in a print argument is not formatting, so it stays in
        # the digest and cannot ride on an earlier acceptance.
        plain = '"""One."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n\n' \
                'def play(sim):\n    print("debug")\n    sim.step()\n'
        working = '"""One."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n\n' \
                  'def play(sim):\n    print("debug", sim.step())\n    sim.step()\n'
        self.assertNotEqual(guide_header.logic_sha256(ast.parse(plain)), guide_header.logic_sha256(ast.parse(working)))

    def test_every_checked_in_guide_is_valid(self):
        self.assertEqual(guide_header.check_all(ROOT), [])


class SlotCountTest(unittest.TestCase):
    GIB = 1 << 30

    def test_the_sandbox_gets_four(self):
        # 4 CPUs and 4 GiB (the Pro sandbox and the CI smoke container), or a
        # MemTotal a little under 4 GiB.
        self.assertEqual(slots.derived_slot_count(4, 4 * self.GIB), 4)
        self.assertEqual(slots.derived_slot_count(4, 4 * self.GIB - 100 * (1 << 20)), 4)

    def test_memory_and_cpus_cap_it(self):
        self.assertEqual(slots.derived_slot_count(4, 3 * self.GIB), 3)
        self.assertEqual(slots.derived_slot_count(2, 32 * self.GIB), 2)
        self.assertEqual(slots.derived_slot_count(1, self.GIB // 2), 1)
        self.assertEqual(slots.derived_slot_count(64, 256 * self.GIB), slots.HARD_MAX_SLOTS)
        self.assertEqual(slots.derived_slot_count(6, None), 6)

    def test_the_override_is_capped(self):
        with Environment(RS_SIM_SLOTS="3"):
            self.assertEqual(slots.slot_count(), 3)
        with Environment(RS_SIM_SLOTS="99"):
            self.assertEqual(slots.slot_count(), slots.HARD_MAX_SLOTS)
        with Environment(RS_SIM_SLOTS="0"):
            self.assertEqual(slots.slot_count(), 1)

    def test_free_counts_unheld_slots(self):
        with tempfile.TemporaryDirectory() as root, Environment(RS_SIM_DATA=root):
            directory = slots.SlotDirectory(root)
            before = directory.free()
            self.assertEqual(before, directory.count)
            with directory.acquire(timeout=1):
                self.assertEqual(directory.free(), before - 1)
            self.assertEqual(directory.free(), before)


class TelemetryTest(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.log = os.path.join(self.directory.name, "telemetry.jsonl")
        self.environment = Environment(RS_SIM_TELEMETRY=self.log)
        self.environment.__enter__()

    def tearDown(self):
        self.environment.__exit__()
        self.directory.cleanup()

    def records(self):
        records, problems = telemetry.read(self.log)
        self.assertEqual(problems, [])
        return records

    def test_idle_gaps_and_overlap(self):
        first = telemetry.begin("command", "step", slot=0)
        first.finish("ok")
        time.sleep(0.2)
        second = telemetry.begin("command", "guides", slot=1)
        # A command that starts while another runs was not preceded by idle time.
        third = telemetry.begin("command", "state", slot=0)
        third.finish("ok")
        second.finish("ok")
        records = self.records()
        self.assertEqual([r["command"] for r in records], ["step", "state", "guides"])
        self.assertIsNone(records[0]["idleBefore"])
        self.assertGreaterEqual(records[2]["idleBefore"], 0.2)
        self.assertEqual(records[1]["idleBefore"], 0.0)
        self.assertEqual(records[1]["concurrent"], 1)
        self.assertEqual([r["seq"] for r in records], [0, 1, 2])

    def test_daemons_do_not_hide_idle_time(self):
        daemon = telemetry.begin("runner", "jobs runner")
        telemetry.begin("command", "step").finish("ok")
        time.sleep(0.1)
        later = telemetry.begin("command", "step")
        later.finish("ok")
        daemon.finish("ok")
        self.assertGreaterEqual(self.records()[1]["idleBefore"], 0.1)

    def test_an_edited_line_breaks_the_chain(self):
        for name in ("a", "b", "c"):
            telemetry.begin("command", name).finish("ok")
        with open(self.log, encoding="utf-8") as handle:
            lines = handle.readlines()
        lines[1] = lines[1].replace('"outcome":"ok"', '"outcome":"accepted"')
        with open(self.log, "w", encoding="utf-8") as handle:
            handle.writelines(lines)
        _, problems = telemetry.read(self.log)
        self.assertEqual(len(problems), 1)
        self.assertIn("line 3", problems[0])
        del lines[1]
        with open(self.log, "w", encoding="utf-8") as handle:
            handle.writelines(lines)
        _, problems = telemetry.read(self.log)
        self.assertTrue(problems)

    def test_frames_and_attempts_count_into_the_command(self):
        command = telemetry.begin("command", "trial", slot=2)
        sim = rs_sim.Sim("level", "one-star", 1, connection=FakeHost())
        sim.load()
        sim.step(5)
        sim.step(7)
        telemetry.count_attempt()
        command.finish("ok")
        record = self.records()[-1]
        self.assertEqual((record["frames"], record["attempts"], record["slot"]), (12, 1, 2))

    def test_summary(self):
        records = [
            {"kind": "command", "command": "guides", "slot": 0, "start": 0, "end": 100, "frames": 26000, "children": True,
             "level": None, "outcome": "ok"},
            {"kind": "guide", "command": "guides", "slot": 0, "start": 0, "end": 60, "frames": 16000,
             "level": "episode_1/level_05", "blueprint": "one-star", "target": "goal", "accepted": True},
            {"kind": "guide", "command": "guides", "slot": 0, "start": 60, "end": 100, "frames": 10000,
             "level": "episode_1/level_14", "blueprint": "three-star", "target": [1, 2], "accepted": False},
            {"kind": "command", "command": "step", "slot": 1, "start": 50, "end": 150, "frames": 1000,
             "level": "episode_1/level_14", "blueprint": "three-star", "outcome": "exit 1"},
            {"kind": "player-restart", "slot": 0, "start": 10, "end": 13},
            {"kind": "command", "command": "jobs status", "start": 400, "end": 401, "outcome": "ok"},
            {"kind": "command", "command": "guides", "slot": 0, "start": 1000, "end": 1100, "frames": 5000, "job": "j1",
             "queueWait": 30, "outcome": "ok"},
        ]
        summary = telemetry.summarize(records)
        self.assertEqual(summary["wall"], 1100)
        self.assertEqual(summary["busy"], 251)
        self.assertEqual(summary["idle"], 849)
        gaps = {bucket["bucket"]: bucket["count"] for bucket in summary["idleGaps"]}
        self.assertEqual(gaps["1-5 min"], 1)
        self.assertEqual(gaps["5-15 min"], 1)
        self.assertEqual(summary["slots"]["0"]["busy"], 200)
        self.assertEqual(summary["slots"]["0"]["framesPerSecond"], 155.0)
        self.assertEqual(summary["slots"]["0"]["restarts"], 1)
        self.assertEqual(summary["slots"]["1"]["framesPerSecond"], 10.0)
        self.assertEqual(summary["commands"]["step"]["failed"], 1)
        self.assertEqual(summary["jobs"], {"count": 1, "queueWaitMean": 30, "queueWaitMax": 30})
        top = summary["topBlueprints"]
        self.assertEqual([entry["blueprint"] for entry in top], ["episode_1/level_14/three-star", "episode_1/level_05/one-star"])
        self.assertEqual(top[0]["seconds"], 140)
        self.assertEqual(top[0]["targets"], [[1, 2]])
        self.assertIn("idle gaps", telemetry.format_summary(self.log, summary, []))

    def test_goal_and_challenge_work_on_one_blueprint(self):
        records = [
            {"kind": "guide", "start": 0, "end": 10, "level": "e/l", "blueprint": "one-star", "target": "goal"},
            {"kind": "guide", "start": 10, "end": 20, "level": "e/l", "blueprint": "one-star", "target": [1]},
            {"kind": "command", "command": "guides", "start": 0, "end": 20, "children": True, "seedSource": "given"},
        ]
        summary = telemetry.summarize(records)
        self.assertEqual(summary["topBlueprints"][0]["targets"], ["goal", [1]])
        self.assertEqual(summary["pinnedSeedAcceptance"], 1)
        self.assertIn("given seeds", telemetry.format_summary(self.log, summary, []))

    def test_blueprint_budget(self):
        records = [
            # Thinking 100 s, then a trial of approach a.
            {"kind": "command", "command": "trial", "start": 100, "end": 160, "idleBefore": 100, "level": "e/l",
             "blueprint": "b", "guide": "g/a.py", "guideSha256": "1"},
            # Work on another blueprint does not count.
            {"kind": "command", "command": "step", "start": 200, "end": 900, "idleBefore": 40, "level": "e/l",
             "blueprint": "other"},
            # Two overlapping acceptance jobs: a's revision and approach b; a job's pause is not counted.
            {"kind": "guide", "start": 1000, "end": 1100, "idleBefore": 500, "job": "j1", "level": "e/l",
             "blueprint": "b", "guide": "g/a.py", "guideSha256": "2", "passes": 4, "accepted": False},
            {"kind": "guide", "start": 1050, "end": 1150, "level": "e/l", "blueprint": "b", "guide": "g/b.py",
             "guideSha256": "3", "passes": 9, "accepted": True, "job": "j2"},
        ]
        budget = telemetry.blueprint_budget(records, "e/l/b")
        self.assertEqual(budget["eligibleSeconds"], 160 + 150)
        self.assertEqual([(a["guide"], a["revisions"], a["trials"], a["acceptances"]) for a in budget["approaches"]],
                         [("g/a.py", 2, 1, 1), ("g/b.py", 1, 0, 1)])
        self.assertFalse(budget["budgetSpent"])
        records.append({"kind": "command", "command": "trial", "start": 2000, "end": 2010, "level": "e/l",
                        "blueprint": "b", "guide": "g/c.py"})
        # Three approaches in 320 s do not spend the budget: the floor is 20 minutes.
        self.assertFalse(telemetry.blueprint_budget(records, "e/l/b")["budgetSpent"])
        records.append({"kind": "command", "command": "trial", "start": 3000, "end": 3900, "level": "e/l",
                        "blueprint": "b", "guide": "g/c.py"})
        self.assertTrue(telemetry.blueprint_budget(records, "e/l/b")["budgetSpent"])
        # 45 minutes spend it with one approach.
        alone = [{"kind": "command", "command": "trial", "start": 0, "end": 45 * 60, "level": "e/l",
                  "blueprint": "b", "guide": "g/a.py"}]
        self.assertTrue(telemetry.blueprint_budget(alone, "e/l/b")["budgetSpent"])

    def test_command_line_writes_a_line(self):
        self.assertEqual(rs_sim.main(["stats", "--telemetry", os.path.join(self.directory.name, "none.jsonl")]), 1)
        record = self.records()[-1]
        self.assertEqual((record["command"], record["outcome"], record["exit"]), ("stats", "exit 1", 1))


class TrialTest(unittest.TestCase):
    def test_trials_use_authoring_seeds(self):
        self.assertEqual(rs_sim.trial_seeds(None, 3), [1, 2, 3])
        self.assertEqual(rs_sim.trial_seeds("4,9", 3), [4, 9])
        for text in (str(rs_sim.MIN_ACCEPTANCE_SEED), "0", "2,2"):
            with self.assertRaises(rs_sim.SimError):
                rs_sim.trial_seeds(text, 3)


class AcceptanceDisciplineTest(unittest.TestCase):
    """The sandbox's acceptance rules, read from the telemetry lines."""

    def header(self, path="tools/physics-replay/guides/episode_1/level_05/g.py", sha256="new", logic="logic"):
        return guide_header.GuideHeader(path, "episode_1/level_05", "g", "one-star", "goal", (8, 10), 3000,
                                        sha256=sha256, logic_sha256=logic)

    def trial(self, passes=10, attempts=10, sha256="new"):
        return {"kind": "command", "command": "trial", "guide": "tools/physics-replay/guides/episode_1/level_05/g.py",
                "guideSha256": sha256, "level": "episode_1/level_05", "blueprint": "one-star", "target": "goal",
                "passes": passes, "attempts": attempts, "outcome": "ok"}

    def acceptance(self, target="goal", seed_source="os.urandom", logic="accepted", sha256="accepted"):
        return {"kind": "guide", "command": "guides", "guide": "tools/physics-replay/guides/episode_1/level_05/g.py",
                "guideSha256": sha256, "guideLogicSha256": logic, "level": "episode_1/level_05",
                "blueprint": "one-star", "target": target, "passes": 10, "attempts": 10, "accepted": True,
                "everySeedPassed": True, "deliverable": True, "seedSource": seed_source, "outcome": "accepted"}

    def test_the_last_trial_must_pass_all_ten(self):
        header = self.header()
        self.assertIn("no trial", rs_sim.acceptance_error(header, []))
        self.assertIsNone(rs_sim.acceptance_error(header, [self.trial()]))
        records = [self.trial(passes=9)]
        self.assertIn("9/10", rs_sim.acceptance_error(header, records))
        # A later 10/10 trial unlocks acceptance; a later failure locks it again.
        records = [self.trial(passes=10), self.trial(passes=9)]
        self.assertIn("9/10", rs_sim.acceptance_error(header, records))
        records = [self.trial(passes=9), self.trial(passes=10)]
        self.assertIsNone(rs_sim.acceptance_error(header, records))
        # Five seeds that all pass are not a ten-seed trial.
        records = [self.trial(passes=5, attempts=5)]
        self.assertIn("10-seed", rs_sim.acceptance_error(header, records))

    def test_a_target_gets_two_acceptance_runs(self):
        header = self.header()
        records = [self.trial(), self.acceptance(), self.acceptance()]
        self.assertIn("2 acceptance runs", rs_sim.acceptance_error(header, records))
        # Another target, and a replay of given seeds, do not count.
        records = [self.trial(), self.acceptance(target=[1]), self.acceptance(target=[1])]
        self.assertIsNone(rs_sim.acceptance_error(header, records))
        records = [self.trial(), self.acceptance(seed_source="given"), self.acceptance(seed_source="given")]
        self.assertIsNone(rs_sim.acceptance_error(header, records))

    def test_an_accepted_revision_with_the_same_logic_needs_no_acceptance(self):
        records = [self.acceptance(logic="same", sha256="old")]
        found = telemetry.accepted_revision(records, self.header().path, "same", "new")
        self.assertEqual(found["guideSha256"], "old")
        self.assertIsNone(telemetry.accepted_revision(records, self.header().path, "other", "new"))
        # A run with given seeds repeats a run; it accepts nothing.
        replay = self.acceptance(logic="same", sha256="replay", seed_source="given")
        self.assertIsNone(telemetry.accepted_revision([replay], self.header().path, "same", "new"))

    def test_an_unchanged_revision_is_deliverable_only_without_prints(self):
        header = self.header()
        accepted = self.acceptance(logic=header.logic_sha256)
        clean = rs_sim.unchanged_entry(header, accepted)
        self.assertTrue(clean["deliverable"])
        printed = rs_sim.unchanged_entry(
            guide_header.GuideHeader(header.path, header.level, header.name, header.blueprint, header.target,
                                     header.min_pass, header.max_frames, sha256="new",
                                     logic_sha256=header.logic_sha256, print_lines=(12, 30)), accepted)
        self.assertFalse(printed["deliverable"])
        self.assertIn("print calls on lines 12, 30", rs_sim.unchanged_line(printed))


class GuidesPolicyTest(unittest.TestCase):
    """`guides` refused or skipped a run from the session telemetry, without a player."""

    LEVEL = "episode_1/level_05"
    GUIDE = "episode_1/level_05/policy.py"
    BASE = '"""Drive right."""\nBLUEPRINT = "one-star"\nTARGET = "goal"\n\n' \
           "def play(sim):\n    sim.step()\n"

    class FakeConnection:
        started = 0

        def __init__(self, host):
            type(self).started += 1

        def request(self, op, **fields):
            return {"blueprints": [{"blueprint": "one-star", "missing": False}]}

        def close(self):
            pass

    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.root = self.directory.name
        index = {"version": 1, "levels": [{"level": self.LEVEL, "loader": "level_05_loader",
                                           "assetBundle": "levels", "assetName": "level_05",
                                           "blueprints": ["one-star"], "challenges": []}]}
        os.makedirs(os.path.join(self.root, "tools", "physics-replay"))
        with open(os.path.join(self.root, "tools", "physics-replay", "level_index.json"), "w",
                  encoding="utf-8") as handle:
            json.dump(index, handle)
        self.path = os.path.join(self.root, "tools", "physics-replay", "guides", *self.GUIDE.split("/"))
        os.makedirs(os.path.dirname(self.path))
        self.environment = Environment(RS_SIM_TELEMETRY=os.path.join(self.root, "telemetry.jsonl"))
        self.environment.__enter__()
        self.originals = rs_sim.ROOT, rs_sim.Connection, rs_sim.grade_with_retry
        rs_sim.ROOT = self.root
        self.FakeConnection.started = 0
        rs_sim.Connection = self.FakeConnection

        def grade(header, source, seed, connection):
            return {"reached": True, "ended": "goal", "frame": 10, "error": None, "seconds": 0.01,
                    "completionTime": 1.0, "hash": str(seed), "observations": 10, "actionsIssued": 1}, ""

        rs_sim.grade_with_retry = grade

    def tearDown(self):
        rs_sim.ROOT, rs_sim.Connection, rs_sim.grade_with_retry = self.originals
        self.environment.__exit__()
        self.directory.cleanup()

    def write(self, text):
        with open(self.path, "w", encoding="utf-8") as handle:
            handle.write(text)

    def header(self):
        header, problems = guide_header.read_header(self.path, self.root)
        self.assertEqual(problems, [])
        return header

    def trial(self, passes=10, attempts=None):
        header = self.header()
        telemetry.append({"kind": "command", "command": "trial", "guide": header.path,
                          "guideSha256": header.sha256, "guideLogicSha256": header.logic_sha256,
                          "level": header.level, "blueprint": header.blueprint, "target": header.target,
                          "passes": passes, "attempts": rs_sim.TRIAL_SEEDS if attempts is None else attempts,
                          "outcome": "ok"})

    def accepted(self):
        header = self.header()
        telemetry.append({"kind": "guide", "command": "guides", "guide": header.path,
                          "guideSha256": header.sha256, "guideLogicSha256": header.logic_sha256,
                          "level": header.level, "blueprint": header.blueprint, "target": header.target,
                          "passes": 10, "attempts": 10, "accepted": True, "everySeedPassed": True,
                          "deliverable": True, "seedSource": "os.urandom", "outcome": "accepted"})

    def no_connection(self):
        class NoConnection:
            def __init__(self, host):
                raise AssertionError("guides connected to a player without a trial")

        rs_sim.Connection = NoConnection

    def run_guides(self, report, *words):
        args = rs_sim.build_parser().parse_args(
            ["guides", "--filter", r"^episode_1/level_05/one-star/policy$", "--report", report, *words])
        output = io.StringIO()
        with contextlib.redirect_stdout(output), contextlib.redirect_stderr(output):
            code = rs_sim.command_guides(args)
        return code, output.getvalue()

    def report(self, name="guides.json"):
        path = os.path.join(self.root, name)
        with open(path, encoding="utf-8") as handle:
            return json.load(handle)

    def test_a_revision_without_a_trial_is_refused(self):
        self.write(self.BASE)
        self.no_connection()
        code, output = self.run_guides(os.path.join(self.root, "guides.json"))
        self.assertEqual(code, 2)
        self.assertIn("no trial of this revision", output)
        self.assertIn("--count 10", output)

    def test_a_trial_below_ten_is_refused(self):
        self.write(self.BASE)
        self.trial(passes=9)
        self.no_connection()
        code, output = self.run_guides(os.path.join(self.root, "guides.json"))
        self.assertEqual(code, 2)
        self.assertIn("9/10", output)

    def test_an_unchanged_revision_is_not_accepted_again(self):
        self.write(self.BASE)
        self.trial()
        self.accepted()
        # A docstring and comment change with one debugging print: same logic.
        self.write('"""Drive right, revised."""\n# the same controller\nBLUEPRINT = "one-star"\n'
                   'TARGET = "goal"\n\ndef play(sim):\n    print("debug", sim.frame)\n    sim.step()\n')
        self.no_connection()
        code, output = self.run_guides(os.path.join(self.root, "guides.json"))
        self.assertEqual(code, 0, output)
        self.assertIn("no new acceptance needed", output)
        report = self.report()
        self.assertEqual(report["guides"], [])
        self.assertEqual(len(report["unchanged"]), 1)
        self.assertFalse(report["unchanged"][0]["deliverable"])
        self.assertEqual(self.FakeConnection.started, 0)

    def test_removing_the_prints_needs_no_new_acceptance(self):
        self.write(self.BASE)
        self.trial()
        self.accepted()
        self.write(self.BASE.replace('"""Drive right."""', '"""Drive right, documented."""'))
        self.no_connection()
        code, output = self.run_guides(os.path.join(self.root, "guides.json"))
        self.assertEqual(code, 0, output)
        self.assertIn("no new acceptance needed", output)
        self.assertTrue(self.report()["unchanged"][0]["deliverable"])

    def test_a_printed_guide_passes_but_is_not_deliverable(self):
        self.write(self.BASE.replace("sim.step()", 'print("debug", sim.frame)\n    sim.step()'))
        self.trial()
        code, output = self.run_guides(os.path.join(self.root, "guides.json"))
        self.assertEqual(code, 0, output)
        self.assertIn("PRNT", output)
        entry = self.report()["guides"][0]
        self.assertTrue(entry["accepted"])
        self.assertTrue(entry["everySeedPassed"])
        self.assertFalse(entry["deliverable"])
        self.assertEqual(entry["printLines"], [6])

    def test_package_acceptance_skips_the_sandbox_trial(self):
        # The CI smoke's package check has no trials; it must still run every
        # guide, and its lines must not spend a sandbox target's two runs.
        self.write(self.BASE)
        code, output = self.run_guides(os.path.join(self.root, "guides.json"), "--package-acceptance")
        self.assertEqual(code, 0, output)
        report = self.report()
        self.assertTrue(report["packageAcceptance"])
        self.assertTrue(report["guides"][0]["accepted"])
        records, problems = telemetry.read(os.environ["RS_SIM_TELEMETRY"])
        self.assertEqual(problems, [])
        header = self.header()
        self.assertEqual(telemetry.acceptance_runs(records, header.level, header.blueprint, header.target), 0)

    def test_a_target_with_two_acceptances_is_refused(self):
        self.write(self.BASE)
        self.trial()
        self.accepted()
        self.accepted()
        # A changed revision has a new logic, so it is not skipped as unchanged.
        self.write(self.BASE.replace("sim.step()", "sim.step()\n    sim.step()"))
        self.trial()
        self.no_connection()
        code, output = self.run_guides(os.path.join(self.root, "guides.json"))
        self.assertEqual(code, 2)
        self.assertIn("2 acceptance runs", output)


class JobsTest(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        root = self.directory.name
        self.slot_dir = os.path.join(root, "slots")
        self.environment = Environment(RS_SIM_JOBS=os.path.join(root, "jobs"), RS_SIM_SLOT_DIR=self.slot_dir,
                                       RS_SIM_SLOTS="2", RS_SIM_TELEMETRY=os.path.join(root, "telemetry.jsonl"),
                                       RS_SIM_DATA=root)
        self.environment.__enter__()
        self.queue = jobs.Queue()

    def tearDown(self):
        self.environment.__exit__()
        self.directory.cleanup()

    def submit(self, words, cwd=None, start_runner=None):
        words, options = jobs.validate(words, rs_sim.build_parser)
        job_id, _ = self.queue.submit(words, cwd=cwd or self.directory.name, options=options, start_runner=start_runner)
        return job_id

    def test_only_player_runs_without_a_host_are_jobs(self):
        words, options = jobs.validate(["--", "guides", "--filter", "x"], rs_sim.build_parser)
        self.assertEqual((words, options.command), (["guides", "--filter", "x"], "guides"))
        # Abbreviations are refused as their full spelling: the checks read the parsed options.
        for words in (["selftest"], ["session", "start", "a", "b"], ["guides", "--shutdown"], ["guides", "--shut"],
                      ["--host", "x", "guides"], ["describe", "l", "b", "o.jsonl", "--screenshot", "s.png"],
                      ["describe", "l", "b", "o.jsonl", "--screen", "s.png"], ["guides", "--no-such-option"], [],
                      ["guides", "--seed-list", "1,2,3,4,5,6,7,8,9,10"], ["guides", "--seed-l", "5"],
                      ["guides", "--package-acceptance"]):
            with self.assertRaises(rs_sim.SimError, msg=words):
                jobs.validate(words, rs_sim.build_parser)
        # Authoring trials name their seeds.
        jobs.validate(["trial", "g.py", "--seeds", "1,2"], rs_sim.build_parser)

    def test_reports_are_per_job_and_never_shared(self):
        first = self.submit(["guides", "--filter", "a"])
        second = self.submit(["guides", "--filter", "b"])
        reports = [self.queue.job(job_id)["args"][-1] for job_id in (first, second)]
        self.assertEqual(reports, [self.queue.job_path(job_id, "report.json") for job_id in (first, second)])
        shared = self.submit(["guides", "--report", "r.json"])
        with self.assertRaises(rs_sim.SimError):
            self.submit(["trial", "g.py", "--report", os.path.join(self.directory.name, "r.json")])
        self.queue.set_status(shared, state="done")
        self.submit(["trial", "g.py", "--report", os.path.join(self.directory.name, "r.json")])

    def test_ids_sort_in_submission_order(self):
        ids = [self.submit(["coverage"]) for _ in range(12)]
        self.assertEqual(self.queue.ids(), ids)

    def test_the_runner_check_happens_under_the_queue_lock(self):
        import fcntl
        held = []

        def start_runner():
            with open(os.path.join(self.queue.path, "queue.lock"), "a+") as handle:
                try:
                    fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
                except BlockingIOError:
                    held.append(True)
                else:
                    fcntl.flock(handle, fcntl.LOCK_UN)
            return "running"

        self.submit(["coverage"], start_runner=start_runner)
        self.assertEqual(held, [True])

    def fake_player(self, ready_file):
        return [sys.executable, "-I", "-B", os.path.join(HERE, "fake_host.py"), "--ready-file", ready_file,
                "--slot-dir", self.slot_dir]

    def test_the_runner_runs_every_job_on_at_most_the_free_slots(self):
        held = slots.SlotDirectory(self.slot_dir).acquire(timeout=1)
        try:
            ids = [self.submit(["coverage", "--filter", "^episode_1/level_05$"]) for _ in range(3)]
            ids.append(self.submit(["describe", "episode_1/level_05", "one-star",
                                    os.path.join(self.directory.name, "d.jsonl")]))
            cancelled = self.submit(["coverage"])
            open(self.queue.job_path(cancelled, "cancel"), "w").close()
            messages = []
            runner = jobs.Runner(self.queue, self.fake_player, 2, slots.SlotDirectory(self.slot_dir).free,
                                 jobs.player_shutdown(rs_sim.Connection), idle_timeout=0.3, linger=0.5,
                                 log=messages.append, poll=0.05)
            self.assertEqual(runner.run(), 0)
        finally:
            held.release()
        for job_id in ids:
            status = self.queue.status(job_id)
            self.assertEqual(status["state"], "done", (job_id, status, messages,
                                                       jobs.tail_lines(self.queue.job_path(job_id, "output.log"), 40)))
            # One slot was held by "an agent": the runner used only the other.
            self.assertEqual(status["slot"], 1)
        for job_id in ids[:3]:
            self.assertTrue(os.path.exists(self.queue.job_path(job_id, "report.json")))
        self.assertEqual(self.queue.status(cancelled)["state"], "cancelled")
        self.assertEqual(slots.SlotDirectory(self.slot_dir).free(), 2)
        records, problems = telemetry.read(os.environ["RS_SIM_TELEMETRY"])
        self.assertEqual(problems, [])
        job_lines = [r for r in records if r.get("job")]
        self.assertEqual(sorted(r["job"] for r in job_lines), sorted(ids))
        self.assertTrue(all(r["slot"] == 1 and r["queueWait"] >= 0 for r in job_lines))

    def test_players_that_never_start_fail_the_queued_jobs(self):
        ids = [self.submit(["coverage"]) for _ in range(2)]
        messages = []
        broken = lambda ready_file: [sys.executable, "-I", "-B", "-c", "raise SystemExit(3)"]
        runner = jobs.Runner(self.queue, broken, 2, lambda: 2, jobs.player_shutdown(rs_sim.Connection),
                             idle_timeout=0.3, linger=0.3, log=messages.append, poll=0.05)
        self.assertEqual(runner.run(), 0)
        for job_id in ids:
            status = self.queue.status(job_id)
            self.assertEqual(status["state"], "failed", messages)
            self.assertIn("player starts failed", status["error"])

    def test_wait_and_result_on_the_command_line(self):
        job_id = self.submit(["coverage"])
        self.queue.set_status(job_id, state="done", exit=0, wall=1.0)
        with open(self.queue.job_path(job_id, "output.log"), "w", encoding="utf-8") as handle:
            handle.write("line 1\nline 2\n")
        self.assertEqual(rs_sim.main(["jobs", "wait", job_id, "--timeout", "1"]), 0)
        self.assertEqual(rs_sim.main(["jobs", "result", job_id, "--tail", "1"]), 0)
        # Running (so wait starts no runner of its own here) and not done in time.
        other = self.submit(["coverage"])
        self.queue.set_status(other, state="running", pid=os.getpid(), started=time.time())
        self.assertEqual(rs_sim.main(["jobs", "wait", other, "--timeout", "0.2"]), 3)
        self.assertEqual(rs_sim.main(["jobs", "cancel", other]), 0)
        self.assertTrue(os.path.exists(self.queue.job_path(other, "cancel")))
        queued = self.submit(["coverage"])
        self.assertEqual(rs_sim.main(["jobs", "cancel", queued]), 0)
        self.assertEqual(self.queue.status(queued)["state"], "cancelled")

if __name__ == "__main__":
    unittest.main()
