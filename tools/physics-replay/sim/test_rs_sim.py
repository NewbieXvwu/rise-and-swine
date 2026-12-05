"""Tests for rs_sim.py and guide_header.py; tools/check.py runs them."""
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
import rs_sim

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))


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
        self.assertLess(time.monotonic() - started, 5)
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
        offsets = {rs_sim.Perturbation(seed).launch_offset for seed in range(100, 120)}
        self.assertGreater(len(offsets), 1)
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
            offset = fields.get("launchOffset") or 0
            return {"frame": 0, "events": [], "launchOffset": offset, "launchTicks": (64 + offset) * 100}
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
        sim.step(5)
        sim.gadget("Bellows")
        # Refused by the host, after it drew its delay: a rewind must draw it again.
        with self.assertRaises(rs_sim.SimError):
            sim.gadget("Bogus")
        sim.step(7)
        rewound = sim.rewind(rewind_to) if rewind_to is not None else None
        while sim.frame < 12:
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


class LaunchOffsetTest(unittest.TestCase):
    """The launch offset must reach the host's fresh load, before any action.

    A guide that sends no action got one trajectory for every offset in the
    acceptance runs, as it should (Perturbation); these tests make sure that
    is the game's doing, not a value lost on the way to the host.
    """

    class Recorder(FakeHost):
        def __init__(self, echo=True):
            super().__init__()
            self.echo = echo
            self.requests = []

        def request(self, command, **fields):
            self.requests.append((command, fields))
            reply = super().request(command, **fields)
            if command == "load" and not self.echo:
                reply["launchOffset"] = 0
            return reply

    def seed_with_an_offset(self):
        return next(seed for seed in range(1, 1000) if rs_sim.Perturbation(seed).launch_offset > 0)

    def test_the_offset_goes_with_the_fresh_load(self):
        seed = self.seed_with_an_offset()
        host = self.Recorder()
        perturbation = rs_sim.Perturbation(seed)
        sim = rs_sim.Sim("level", "one-star", seed, connection=host, perturbation=perturbation)
        sim.load()
        sim.gadget("Bellows")
        sim.step(4)
        self.assertEqual([command for command, _ in host.requests[:2]], ["load", "act"])
        load = host.requests[0][1]
        self.assertEqual(load["launchOffset"], perturbation.launch_offset)
        self.assertIs(load["fresh"], True)
        record = perturbation.record()
        self.assertEqual(record["launchOffset"], load["launchOffset"])
        self.assertEqual(record["launchTicks"], (64 + load["launchOffset"]) * 100)
        # A rewind launches again at the same offset.
        sim.rewind(2)
        loads = [fields for command, fields in host.requests if command == "load"]
        self.assertEqual([fields["launchOffset"] for fields in loads], [perturbation.launch_offset] * 2)

    def test_a_host_that_drops_the_offset_is_refused(self):
        seed = self.seed_with_an_offset()
        sim = rs_sim.Sim("level", "one-star", seed, connection=self.Recorder(echo=False),
                         perturbation=rs_sim.Perturbation(seed))
        with self.assertRaises(rs_sim.SimError) as raised:
            sim.load()
        self.assertIn("launchOffset", str(raised.exception))

    def test_an_unperturbed_load_sends_no_offset(self):
        host = self.Recorder()
        rs_sim.Sim("level", "one-star", 1, connection=host).load()
        # Connection.request leaves None fields out of the message.
        self.assertIsNone(host.requests[0][1].get("launchOffset"))

    def test_trajectories_count_distinct_final_hashes(self):
        attempts = [{"hash": "a"}, {"hash": "a"}, {"hash": "b"}, {"hash": None}, {}]
        self.assertEqual(rs_sim.trajectories(attempts), 2)


class GuideProcessTest(unittest.TestCase):
    class FakeSim:
        def __init__(self):
            self.frame = 0
            self.ended = None
            self.acted = []

        def query(self, kinds=None, ids=None, fields=None):
            return [{"kind": "frame", "id": "frame", "frame": self.frame, "time": 12.5, "hash": "ab", "gameState": "Running"},
                    {"kind": "part", "id": "part:0,0:Pig", "type": "Pig", "position": [1.0, 2.0, 0.0],
                     "linearVelocity": [0.0, 0.0, 0.0]}]

        def gadget(self, part_type, direction=None):
            self.acted.append(part_type)

        def touch(self, part, point=None):
            self.acted.append(part)

        def step(self, frames=1, until=()):
            self.frame += frames
            if self.frame >= 3:
                self.ended = "goal"
            return [{"frame": self.frame, "type": "Action", "data": {"issued": 1, "action": {"delay": 3}}},
                    {"frame": self.frame, "type": "Collected", "data": {"x": 1}}]

    def serve(self, body):
        with tempfile.TemporaryDirectory() as directory:
            path = os.path.join(directory, "guide.py")
            with open(path, "w", encoding="utf-8") as handle:
                handle.write(body)
            with tempfile.TemporaryFile() as log:
                guide = rs_sim.GuideProcess("guides/test/guide.py", body, log, rs_sim.time.monotonic() + 60)
                sim = self.FakeSim()
                try:
                    error = rs_sim.serve_guide(guide, sim, 100)
                finally:
                    guide.close()
                return error, sim, rs_sim.tail(log)

    def test_the_guide_sees_only_relative_state(self):
        error, sim, output = self.serve(
            "def play(sim):\n"
            "    frame = sim.state.frame_record\n"
            "    print(sorted(frame), sim.state.pig.y)\n"
            "    sim.gadget('Bellows')\n"
            "    events = sim.step()\n"
            "    print([dict(e) for e in events])\n"
            "    while not sim.ended:\n"
            "        sim.step()\n")
        self.assertIsNone(error, output)
        self.assertEqual(sim.acted, ["Bellows"])
        self.assertIn("['frame', 'gameState', 'id', 'kind'] 2.0", output)
        self.assertNotIn("issued", output)
        self.assertIn("'Collected'", output)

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
            "MIN_PASS = (2, 10)\n": "at least 6 of 10",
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

    def test_every_checked_in_guide_is_valid(self):
        self.assertEqual(guide_header.check_all(ROOT), [])


if __name__ == "__main__":
    unittest.main()
