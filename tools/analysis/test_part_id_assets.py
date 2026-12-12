"""Tests of part_id_assets, I2-7b's rewrite of part integers in Unity YAML
into resource IDs, on a small tree of scripts, templates and a baked level."""
import contextlib
import io
import os
import sys
import tempfile
import textwrap
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import part_id_assets  # noqa: E402

LEVEL_MANAGER = "1" * 32
PART_BOX = "2" * 32
GOAL_BOX = "3" * 32
PART_BOX_PREFAB = "4" * 32
LEVEL_MANAGER_PREFAB = "5" * 32
WRAPPER_PREFAB = "6" * 32
UNTRACKED_PREFAB = "7" * 32

FIELDS = """\
Assets/Scripts/LevelManager.cs m_partTypeCounts[].PartType|type LevelManager+PartCount.PartType
Assets/Scripts/LevelManager.cs m_partsToUnlockOnCompletion[].PartType|type LevelManager+PartCount.PartType
Assets/Scripts/PartBox.cs partType PartBox.partType
Assets/Scripts/GoalBox.cs m_extraTargetPart Goal.m_extraTargetPart
"""

IDS = """\
# integer name id
1 Balloon rs:balloon
10 Pig rs:pig
28 Spring rs:spring
37 JetEngine rs:jet_engine
"""

NAMES = """\
Balloon = 1
JetEngine = 37
MAX = 49
Pig = 10
Spring = 28
Unknown = 0
"""

HEADER = "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n"

LEVEL_MANAGER_YAML = HEADER + f"""\
--- !u!114 &100
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {LEVEL_MANAGER}, type: 3}}
  m_Name:
  m_partTypeCounts:
  - type: 10
    count: 5
  - type: 37
    count: 0
  m_partsToUnlockOnCompletion: []
"""

PART_BOX_YAML = HEADER + f"""\
--- !u!114 &200
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {PART_BOX}, type: 3}}
  m_Name:
  partType: 1
  m_wobble: 3
--- !u!114 &201
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_Script: {{fileID: 11500000, guid: {GOAL_BOX}, type: 3}}
  m_Name:
  m_extraTargetPart: 0
"""

# A prefab whose part box comes from a nested instance of PartBox_0: the
# stripped object stands for it, so an override of it resolves through.
WRAPPER_YAML = HEADER + f"""\
--- !u!114 &300 stripped
MonoBehaviour:
  m_CorrespondingSourceObject: {{fileID: 200, guid: {PART_BOX_PREFAB}, type: 3}}
  m_PrefabInstance: {{fileID: 301}}
--- !u!1001 &301
PrefabInstance:
  m_ObjectHideFlags: 0
  m_Modification:
    m_Modifications: []
  m_SourcePrefab: {{fileID: 100100000, guid: {PART_BOX_PREFAB}, type: 3}}
"""

LEVEL_YAML = HEADER + f"""\
--- !u!1001 &400
PrefabInstance:
  m_ObjectHideFlags: 0
  m_Modification:
    m_TransformParent: {{fileID: 0}}
    m_Modifications:
    - target: {{fileID: 100, guid: {LEVEL_MANAGER_PREFAB}, type: 3}}
      propertyPath: m_partTypeCounts.Array.size
      value: 2
      objectReference: {{fileID: 0}}
    - target: {{fileID: 100, guid: {LEVEL_MANAGER_PREFAB}, type: 3}}
      propertyPath: m_partTypeCounts.Array.data[1].PartType
      value: 28
      objectReference: {{fileID: 0}}
    - target: {{fileID: 100, guid: {LEVEL_MANAGER_PREFAB}, type: 3}}
      propertyPath: 'm_partsToUnlockOnCompletion.Array.data[0].PartType'
      value: 37
      objectReference: {{fileID: 0}}
    - target: {{fileID: 100, guid: {LEVEL_MANAGER_PREFAB}, type: 3}}
      propertyPath: m_partTypeCounts.Array.data[1].Count
      value: 3
      objectReference: {{fileID: 0}}
  m_SourcePrefab: {{fileID: 100100000, guid: {LEVEL_MANAGER_PREFAB}, type: 3}}
--- !u!1001 &401
PrefabInstance:
  m_ObjectHideFlags: 0
  m_Modification:
    m_TransformParent: {{fileID: 0}}
    m_Modifications:
    - target: {{fileID: 300, guid: {WRAPPER_PREFAB}, type: 3}}
      propertyPath: partType
      value: 28
      objectReference: {{fileID: 0}}
  m_SourcePrefab: {{fileID: 100100000, guid: {WRAPPER_PREFAB}, type: 3}}
"""


def meta(guid):
    return f"fileFormatVersion: 2\nguid: {guid}\n"


class Fixture:
    def __init__(self, root):
        self.root = root
        self.write("Assets/Scripts/LevelManager.cs.meta", meta(LEVEL_MANAGER))
        self.write("Assets/Scripts/PartBox.cs.meta", meta(PART_BOX))
        self.write("Assets/Scripts/GoalBox.cs.meta", meta(GOAL_BOX))
        self.write("Assets/Prefab/LevelManager.prefab", LEVEL_MANAGER_YAML, bom=True)
        self.write("Assets/Prefab/LevelManager.prefab.meta", meta(LEVEL_MANAGER_PREFAB))
        self.write("Assets/Prefab/PartBox_0.prefab", PART_BOX_YAML)
        self.write("Assets/Prefab/PartBox_0.prefab.meta", meta(PART_BOX_PREFAB))
        self.write("Assets/Prefab/Wrapper.prefab", WRAPPER_YAML)
        self.write("Assets/Prefab/Wrapper.prefab.meta", meta(WRAPPER_PREFAB))
        self.write("Assets/LevelBaked/episode_1/level_01.prefab", LEVEL_YAML)
        self.write("Assets/LevelBaked/episode_1/level_01.prefab.meta", meta("8" * 32))
        self.write("tools/namecheck/expected/legacy-part-ids.txt", IDS)
        self.write("tools/namecheck/expected/part-types.txt", NAMES)
        self.write("fields.txt", FIELDS)

    def path(self, relative):
        return os.path.join(self.root, relative)

    def write(self, relative, text, bom=False):
        os.makedirs(os.path.dirname(self.path(relative)), exist_ok=True)
        with open(self.path(relative), "wb") as handle:
            handle.write((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))

    def read(self, relative):
        with open(self.path(relative), "rb") as handle:
            return handle.read()

    def main(self, *extra):
        output = io.StringIO()
        with contextlib.redirect_stdout(output):
            code = part_id_assets.main(["--root", self.root, "--fields", self.path("fields.txt"), *extra])
        return code, output.getvalue()


class PartIdAssetsTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.fixture = Fixture(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def test_dry_run_counts_every_value_and_writes_nothing(self):
        before = {name: self.fixture.read(name) for name in ("Assets/Prefab/LevelManager.prefab", "Assets/LevelBaked/episode_1/level_01.prefab")}
        code, output = self.fixture.main()
        self.assertEqual(code, 0, output)
        self.assertIn("Would rewrite 7 values in 3 files (0 already IDs, 0 problems).", output)
        # Overrides in the baked level (the size and count paths left out),
        # keys in a template (a prefab a baked level instantiates) and in other
        # prefabs; PartBox_0 is reached only through the wrapper.
        self.assertIn("| LevelManager+PartCount.PartType | 2 | 0 | 2 | 4 |", output)
        self.assertIn("| PartBox.partType | 1 | 1 | 0 | 2 |", output)
        self.assertIn("| Goal.m_extraTargetPart | 0 | 1 | 0 | 1 |", output)
        self.assertIn("- LevelManager+PartCount.PartType: 10 Pig: 1, 28 Spring: 1, 37 JetEngine: 2", output)
        self.assertIn("- Goal.m_extraTargetPart: 0 Unknown: 1", output)
        self.assertIn("- PartBox.partType: 1 Balloon: 1, 28 Spring: 1", output)
        for name, data in before.items():
            self.assertEqual(self.fixture.read(name), data)

    def test_write_rewrites_keys_and_overrides_in_unitys_form(self):
        code, output = self.fixture.main("--write")
        self.assertEqual(code, 0, output)
        manager = self.fixture.read("Assets/Prefab/LevelManager.prefab")
        self.assertTrue(manager.startswith(b"\xef\xbb\xbf"), "the byte order mark is kept")
        self.assertIn(
            b"  m_partTypeCounts:\n"
            b"  - PartId:\n"
            b"      m_value: rs:pig\n"
            b"    count: 5\n"
            b"  - PartId:\n"
            b"      m_value: rs:jet_engine\n"
            b"    count: 0\n", manager)
        box = self.fixture.read("Assets/Prefab/PartBox_0.prefab").decode()
        self.assertIn("  m_partId:\n    m_value: rs:balloon\n  m_wobble: 3\n", box)
        # 0 in a field that allows None: the empty ID, as Unity writes an empty string.
        self.assertIn("  m_extraTargetPartId:\n    m_value: \n", box)
        level = self.fixture.read("Assets/LevelBaked/episode_1/level_01.prefab").decode()
        self.assertIn("      propertyPath: m_partTypeCounts.Array.size\n      value: 2\n", level)
        self.assertIn("      propertyPath: m_partTypeCounts.Array.data[1].PartId.m_value\n      value: rs:spring\n", level)
        self.assertIn("      propertyPath: 'm_partsToUnlockOnCompletion.Array.data[0].PartId.m_value'\n      value: rs:jet_engine\n", level)
        self.assertIn("      propertyPath: m_partTypeCounts.Array.data[1].Count\n      value: 3\n", level)
        # Through the wrapper's stripped object to PartBox_0's part box.
        self.assertIn("      propertyPath: m_partId.m_value\n      value: rs:spring\n", level)

    def test_a_second_run_changes_nothing(self):
        self.assertEqual(self.fixture.main("--write")[0], 0)
        files = ("Assets/Prefab/LevelManager.prefab", "Assets/Prefab/PartBox_0.prefab", "Assets/LevelBaked/episode_1/level_01.prefab")
        first = {name: self.fixture.read(name) for name in files}
        code, output = self.fixture.main("--write")
        self.assertEqual(code, 0, output)
        self.assertIn("Rewrote 0 values in 0 files (7 already IDs, 0 problems).", output)
        for name in files:
            self.assertEqual(self.fixture.read(name), first[name])

    def refused(self, relative, old, new, expected):
        text = self.fixture.read(relative).decode("utf-8-sig")
        self.assertIn(old, text)
        self.fixture.write(relative, text.replace(old, new, 1))
        before = self.fixture.read("Assets/Prefab/LevelManager.prefab")
        code, output = self.fixture.main("--write")
        self.assertEqual(code, 1, output)
        self.assertIn(expected, output)
        self.assertIn("Would rewrite", output)
        self.assertEqual(self.fixture.read("Assets/Prefab/LevelManager.prefab"), before, "a refused run writes nothing")

    def test_an_integer_without_a_row_is_refused(self):
        self.refused("Assets/Prefab/LevelManager.prefab", "type: 37", "type: 49",
                     "LevelManager+PartCount.PartType is 49 (MAX), which has no row in")

    def test_an_override_without_a_row_is_refused(self):
        self.refused("Assets/LevelBaked/episode_1/level_01.prefab", "value: 28", "value: 2",
                     "LevelManager+PartCount.PartType is 2 (no member), which has no row in")

    def test_none_where_the_field_does_not_allow_it_is_refused(self):
        self.refused("Assets/Prefab/PartBox_0.prefab", "partType: 1", "partType: 0",
                     "PartBox.partType is 0 (Unknown), but the field does not allow None")

    def test_an_override_whose_target_cannot_be_resolved_is_refused(self):
        self.refused("Assets/LevelBaked/episode_1/level_01.prefab", f"fileID: 300, guid: {WRAPPER_PREFAB}",
                     f"fileID: 300, guid: {UNTRACKED_PREFAB}", "partType names a part field, but its target")

    def test_a_stripped_target_whose_source_cannot_be_found_is_refused(self):
        # The wrapper's stripped part box points at a prefab that is not in the
        # tree: it has no script, so the override must not pass unread.
        self.refused("Assets/Prefab/Wrapper.prefab", f"fileID: 200, guid: {PART_BOX_PREFAB}",
                     f"fileID: 200, guid: {UNTRACKED_PREFAB}", "partType names a part field, but its target")

    def test_a_part_path_override_that_matches_no_listed_path_is_refused(self):
        # In a scene, outside the baked levels: its target is a part box, but
        # no listed path of PartBox ends here.
        self.fixture.write("Assets/Scenes/Menu.unity", HEADER + f"""\
--- !u!1001 &500
PrefabInstance:
  m_ObjectHideFlags: 0
  m_Modification:
    m_TransformParent: {{fileID: 0}}
    m_Modifications:
    - target: {{fileID: 200, guid: {PART_BOX_PREFAB}, type: 3}}
      propertyPath: m_settings.partType
      value: 1
      objectReference: {{fileID: 0}}
  m_SourcePrefab: {{fileID: 100100000, guid: {PART_BOX_PREFAB}, type: 3}}
""")
        code, output = self.fixture.main("--write")
        self.assertEqual(code, 1, output)
        self.assertIn("Assets/Scenes/Menu.unity:10: m_settings.partType ends in a part field's name, "
                      "but no listed path of its target (Assets/Scripts/PartBox.cs) matches it", output)

    def no_final_newline(self, newline):
        text = PART_BOX_YAML.replace("\n", newline)
        self.assertTrue(text.endswith(f"m_extraTargetPart: 0{newline}"))
        self.fixture.write("Assets/Prefab/PartBox_0.prefab", text[:-len(newline)])
        code, output = self.fixture.main("--write")
        self.assertEqual(code, 0, output)
        box = self.fixture.read("Assets/Prefab/PartBox_0.prefab").decode()
        self.assertTrue(box.endswith(f"  m_extraTargetPartId:{newline}    m_value: "), repr(box[-60:]))
        self.assertIn(f"  m_partId:{newline}    m_value: rs:balloon{newline}", box)

    def test_a_key_on_a_last_line_without_a_line_break_gets_the_files_break(self):
        self.no_final_newline("\n")

    def test_a_key_on_a_last_line_without_a_line_break_gets_crlf_in_a_crlf_file(self):
        self.no_final_newline("\r\n")

    def test_a_row_with_the_wrong_number_of_columns_names_it(self):
        with open(self.fixture.path("fields.txt"), "a", encoding="utf-8") as handle:
            handle.write("Assets/Scripts/PartBox.cs\tpartType\n")
        with self.assertRaises(SystemExit) as raised:
            self.fixture.main()
        self.assertIn("the part field list line 5: expected 3 columns, found 2", str(raised.exception.code))

    def test_rows_split_on_any_whitespace(self):
        with open(self.fixture.path("fields.txt"), "w", encoding="utf-8") as handle:
            handle.write(FIELDS.replace(" ", "\t  "))
        code, output = self.fixture.main()
        self.assertEqual(code, 0, output)
        self.assertIn("Would rewrite 7 values in 3 files (0 already IDs, 0 problems).", output)

    def test_old_and_new_keys_in_one_mapping_are_refused(self):
        self.refused("Assets/Prefab/PartBox_0.prefab", "  m_wobble: 3\n", "  m_partId:\n    m_value: rs:balloon\n",
                     "both m_partId and an old name of PartBox.partType in one mapping")

    def test_a_new_form_value_outside_the_table_is_refused(self):
        self.refused("Assets/Prefab/PartBox_0.prefab", "  partType: 1\n", "  m_partId:\n    m_value: rs:nothing\n",
                     "PartBox.partType already holds 'rs:nothing', which is no ID of")

    def test_a_field_without_a_new_name_is_refused(self):
        with open(self.fixture.path("fields.txt"), "a", encoding="utf-8") as handle:
            handle.write("Assets/Scripts/PartBox.cs m_wobble PartBox.m_wobble\n")
        code, output = self.fixture.main("--write")
        self.assertEqual(code, 1, output)
        self.assertIn("PartBox.m_wobble has no new name in RENAMES", output)


if __name__ == "__main__":
    unittest.main()
