"""Tests for player_statistical.py; tools/check.py runs them.

A fake player stands in for the replay app: like PhysicsReplay.RunBatch it
reads `-rsReplaySession <session> <batch>`, appends that batch's rows to the
session file, and the last batch writes the report.
"""

import io
import json
import os
from contextlib import redirect_stdout
from pathlib import Path
import plistlib
import stat
import sys
import tempfile
import textwrap
import unittest
import unittest.mock

import player_statistical as player


def plan(levels, samples=10):
    return {
        "statistical": True, "record": True, "writeReport": True, "steps": 1000, "samples": samples,
        "SampleSlots": 50, "levelCount": len(levels), "platform": "osxeditor-arm64", "selection": ".*",
        "timestep": 0.02, "totalSeconds": 0.0, "outputPath": "", "profileRoot": "", "results": [],
        "batches": [{"startLevelIndex": index, "levelIndices": [index],
                     "loaderPaths": [f"Assets/Resources/levels/{level}_loader.prefab"]}
                    for index, level in enumerate(levels)],
    }


FAKE_PLAYER = textwrap.dedent("""\
    import json, os, sys
    args = sys.argv
    index = args.index("-rsReplaySession")
    path, batch = args[index + 1], int(args[index + 2])
    session = json.load(open(path))
    loader = session["batches"][batch]["loaderPaths"][0]
    level = loader[len("Assets/Resources/levels/"):-len("_loader.prefab")]
    if level == os.environ.get("FAKE_CRASH_LEVEL"):
        sys.exit(1)
    session["results"].append({"key": level + "/one-star", "missing": False, "runs": session["samples"],
                               "passes": 1, "CompletionSteps": [500]})
    json.dump(session, open(path, "w"))
    if batch == len(session["batches"]) - 1:
        report = {"unity": "6000.7.0b11", "platform": session["platform"], "selection": session["selection"],
                  "steps": session["steps"], "timestep": session["timestep"], "seconds": 1.0,
                  "results": session["results"]}
        json.dump(report, open(session["outputPath"], "w"))
    """)


class ShardTests(unittest.TestCase):
    def test_shards_and_workers_cover_every_batch_once(self):
        replay = plan([f"episode_1/level_{n:02}" for n in range(11)])
        seen = []
        for shard in range(3):
            for indices in player.shard_batches(replay, shard, 3, 2):
                self.assertTrue(indices)
                seen.extend(indices)
        self.assertEqual(sorted(seen), list(range(11)))

    def test_a_worker_without_batches_is_dropped(self):
        self.assertEqual(player.shard_batches(plan(["episode_1/level_01"]), 0, 1, 4), [[0]])

    def test_worker_session_narrows_the_plan(self):
        replay = plan(["episode_1/level_01", "episode_1/level_02", "episode_1/level_03"])
        session = player.worker_session(replay, [0, 2], "IL2CPP", Path("/r.json"), Path("/p"))
        self.assertEqual([batch["startLevelIndex"] for batch in session["batches"]], [0, 2])
        self.assertEqual(session["levelCount"], 2)
        self.assertEqual(session["platform"], "osxplayer-arm64-il2cpp")
        self.assertEqual(session["outputPath"], "/r.json")
        self.assertEqual(session["SampleSlots"], 50)
        self.assertEqual(len(replay["batches"]), 3)

    def test_missing_levels(self):
        replay = plan(["episode_1/level_01", "episode_1/sandbox_02"])
        report = {"results": [{"key": "episode_1/level_01/one-star"}]}
        self.assertEqual(player.missing_levels(replay["batches"], report), ["episode_1/sandbox_02"])
        self.assertEqual(player.missing_levels(replay["batches"], None), ["episode_1/level_01", "episode_1/sandbox_02"])


    def test_short_rows(self):
        report = {"results": [{"key": "e/l1/one-star", "runs": 10}, {"key": "e/l1/three-star", "runs": 7},
                              {"key": "e/l1/three-star-2", "missing": True, "runs": 0}]}
        self.assertEqual(player.short_rows(report, 10), ["e/l1/three-star"])


class RunTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.root = Path(self.directory.name)
        app = self.root / "Replay.app"
        (app / "Contents/MacOS").mkdir(parents=True)
        with (app / "Contents/Info.plist").open("wb") as info:
            plistlib.dump({"CFBundleExecutable": "Replay"}, info)
        script = self.root / "fake_player.py"
        script.write_text(FAKE_PLAYER)
        executable = app / "Contents/MacOS/Replay"
        executable.write_text(f"#!/bin/sh\nexec {sys.executable} -I {script} \"$@\"\n")
        executable.chmod(executable.stat().st_mode | stat.S_IEXEC)
        self.app = app
        self.levels = [f"episode_1/level_{n:02}" for n in range(1, 8)]
        self.plan = self.root / "plan.json"
        self.plan.write_text(json.dumps(plan(self.levels)))

    def tearDown(self):
        self.directory.cleanup()

    def run_shard(self, shard, shards, workers=2):
        out = self.root / "out"
        with redirect_stdout(io.StringIO()):
            player.main(["run", str(self.app), str(self.plan), str(out), "--shard", str(shard),
                         "--shards", str(shards), "--workers", str(workers)])
        return out

    def test_shards_write_reports_that_cover_the_plan(self):
        for shard in range(2):
            out = self.run_shard(shard, 2)
        reports = sorted(out.glob("*.statistical.json"))
        self.assertEqual([path.name for path in reports],
                         ["IL2CPP-s0-w0.statistical.json", "IL2CPP-s0-w1.statistical.json",
                          "IL2CPP-s1-w0.statistical.json", "IL2CPP-s1-w1.statistical.json"])
        keys = sorted(row["key"] for path in reports for row in json.loads(path.read_text())["results"])
        self.assertEqual(keys, sorted(f"{level}/one-star" for level in self.levels))
        self.assertTrue(all(json.loads(path.read_text())["platform"] == "osxplayer-arm64-il2cpp" for path in reports))

    def test_a_failed_batch_makes_the_shard_incomplete(self):
        os.environ["FAKE_CRASH_LEVEL"] = self.levels[2]
        try:
            with self.assertRaises(SystemExit) as raised:
                self.run_shard(0, 1, workers=1)
        finally:
            del os.environ["FAKE_CRASH_LEVEL"]
        self.assertEqual(raised.exception.code, 1)
        errors = (self.root / "out" / "errors-s0.txt").read_text()
        self.assertIn(f"batch 3/7 ({self.levels[2]}) exited with 1", errors)
        self.assertIn(f"1 planned level(s) have no row, first {self.levels[2]}", errors)

    def test_no_workers_is_refused(self):
        with redirect_stdout(io.StringIO()), self.assertRaises(SystemExit) as raised, \
                unittest.mock.patch("sys.stderr", io.StringIO()):
            self.run_shard(0, 1, workers=0)
        self.assertEqual(raised.exception.code, 2)

    def test_a_strict_plan_is_refused(self):
        self.plan.write_text(json.dumps(dict(plan(self.levels), statistical=False)))
        with self.assertRaises(SystemExit) as raised:
            self.run_shard(0, 1)
        self.assertIn("not a statistical plan", str(raised.exception.code))


if __name__ == "__main__":
    unittest.main()
