"""Tests for compile-check.py's player configurations, read without Unity.

The compile itself needs the integration worktree's Library; these cover how
the script turns the name checker's player-defines snapshot into the player
configurations it compiles.
"""

import importlib.util
import os
import shutil
import tempfile
import unittest
from pathlib import Path

DIRECTORY = os.path.dirname(os.path.abspath(__file__))
SPEC = importlib.util.spec_from_file_location("compile_check", os.path.join(DIRECTORY, "compile-check.py"))
compile_check = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(compile_check)


class PlayerDefineSetTests(unittest.TestCase):
    def setUp(self):
        self.directory = Path(tempfile.mkdtemp(prefix="rs-compile-check-test-"))
        self.addCleanup(shutil.rmtree, self.directory)

    def sets(self, text):
        path = self.directory / "player-defines.txt"
        path.write_text(text, encoding="utf-8")
        return compile_check.player_define_sets(path)

    def test_distinct_sets_plain_player_first(self):
        sets = self.sets(
            "# Generated header.\n"
            "CaptureBuild DEVELOPMENT_BUILD\n"
            "MacReleaseBuild\n"
            "MacReplayBuild RS_PLAYER_REPLAY\n"
            "OtherReplayBuild RS_PLAYER_REPLAY\n"
            "ProbeBuild RS_B RS_A\n"
        )
        self.assertEqual(sets, [(), ("DEVELOPMENT_BUILD",), ("RS_PLAYER_REPLAY",), ("RS_A", "RS_B")])

    def test_plain_player_without_a_plain_build(self):
        self.assertEqual(self.sets("MacReplayBuild RS_PLAYER_REPLAY\n"), [(), ("RS_PLAYER_REPLAY",)])

    def test_missing_snapshot_cannot_run(self):
        with self.assertRaises(SystemExit) as raised:
            compile_check.player_define_sets(self.directory / "missing.txt")
        self.assertEqual(raised.exception.code, 2)

    def test_config_names(self):
        self.assertEqual(compile_check.player_config(()), "player")
        self.assertEqual(compile_check.player_config(("RS_A", "RS_B")), "player+RS_A+RS_B")

    def test_snapshot_in_repository_has_the_replay_player(self):
        # The build that broke unseen (#278) stays covered.
        self.assertIn(("RS_PLAYER_REPLAY",), compile_check.player_define_sets())


if __name__ == "__main__":
    unittest.main()
