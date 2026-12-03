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


class TargetTest(unittest.TestCase):
    def result(self, completed=True, numbers=()):
        return {"completed": completed, "challenges": [{"number": n, "completed": True} for n in numbers]}

    def test_goal(self):
        self.assertTrue(rs_sim.target_reached(self.result(), "goal"))
        self.assertFalse(rs_sim.target_reached(self.result(completed=False), "goal"))

    def test_challenges(self):
        self.assertTrue(rs_sim.target_reached(self.result(numbers=[1, 2]), [1, 2]))
        self.assertFalse(rs_sim.target_reached(self.result(numbers=[2]), [1, 2]))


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

    def test_every_checked_in_guide_is_valid(self):
        self.assertEqual(guide_header.check_all(ROOT), [])


if __name__ == "__main__":
    unittest.main()
