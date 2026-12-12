"""Tests for dump_differences.py; tools/check.py runs them."""

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import dump_differences  # noqa: E402

BASE = """type [this]A BeforeFieldInit
  field Private, Static [this]A s_a
  method Public, Static [this]A::Kept()
    body maxstack=8
      IL_0000 ret
  method Private, Static [this]A::Reset()
    body maxstack=8
      IL_0000 ldnull
      IL_0001 stsfld [this]A::s_a
      IL_0006 ret
type [this]B BeforeFieldInit
  method Public [this]B::Gone()
      IL_0000 ret""".split("\n")


class DifferenceTests(unittest.TestCase):
    def test_identical_dumps_have_no_differences(self):
        self.assertEqual(dump_differences.differences(BASE, list(BASE)), {})

    def test_each_changed_method_and_field_is_named_once(self):
        head = [line.replace("ldnull", "ldc.i4.0").replace("Private, Static [this]A s_a", "Assembly, Static [this]A s_a") for line in BASE]
        head = head[:-2]  # B.Gone is deleted
        found = dump_differences.differences(BASE, head)
        self.assertEqual(set(found), {
            "[this]A :: field Private, Static [this]A s_a",
            "[this]A :: field Assembly, Static [this]A s_a",
            "[this]A :: method Private, Static [this]A::Reset()",
            "[this]B :: method Public [this]B::Gone()",
        })
        self.assertNotIn("[this]A :: method Public, Static [this]A::Kept()", found)

    def test_a_method_inserted_in_the_middle_is_the_only_difference(self):
        head = list(BASE)
        at = head.index("  method Private, Static [this]A::Reset()")
        head[at:at] = ["  method Private, Static [this]A::New()", "    body maxstack=8", "      IL_0000 ret"]
        self.assertEqual(set(dump_differences.differences(BASE, head)), {"[this]A :: method Private, Static [this]A::New()"})

    def test_a_type_attribute_belongs_to_the_type(self):
        head = list(BASE)
        head.insert(1, "  attribute [this]Marker")
        self.assertEqual(set(dump_differences.differences(BASE, head)), {"[this]A"})


if __name__ == "__main__":
    unittest.main()
