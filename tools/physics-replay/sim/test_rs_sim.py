"""Tests for rs_sim.py and guide_header.py; tools/check.py runs them."""
import os
import tempfile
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


class PerturbationTest(unittest.TestCase):
    def test_a_seed_gives_the_same_perturbation(self):
        first, second = rs_sim.Perturbation(20261201), rs_sim.Perturbation(20261201)
        self.assertEqual([first.delay() for _ in range(20)], [second.delay() for _ in range(20)])
        self.assertEqual(first.record(), second.record())

    def test_the_held_out_seeds_differ(self):
        offsets = {rs_sim.Perturbation(seed).launch_offset for seed in rs_sim.HELD_OUT_SEEDS}
        self.assertGreater(len(offsets), 1)
        perturbation = rs_sim.Perturbation(rs_sim.HELD_OUT_SEEDS[0])
        delays = [perturbation.delay() for _ in range(50)]
        self.assertTrue(all(0 <= delay <= rs_sim.MAX_REACTION_DELAY for delay in delays))
        self.assertGreater(len(set(delays)), 1)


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
