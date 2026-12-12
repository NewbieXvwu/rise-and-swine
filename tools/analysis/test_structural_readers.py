"""Tests of the structural readers unity_yaml and csharp_index (written for the
MethodCaller inventory, which was removed with MethodCaller; the fixture text
keeps its old shape because it is only parsed)."""
import os
import sys
import tempfile
import textwrap
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import csharp_index  # noqa: E402
import unity_yaml  # noqa: E402


SCRIPT_A = "11111111111111111111111111111111"
SCRIPT_B = "22222222222222222222222222222222"


def write(path, text, encoding="utf-8"):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding=encoding, newline="\n") as handle:
        handle.write(textwrap.dedent(text).lstrip("\n"))


PREFAB = """
%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!1 &1
GameObject:
  m_ObjectHideFlags: 0
  m_Component:
  - component: {fileID: 2}
  - component: {fileID: 3}
  m_Layer: 0
  m_Name: Root
--- !u!4 &2
Transform:
  m_GameObject: {fileID: 1}
  m_Children:
  - {fileID: 11}
  m_Father: {fileID: 0}
--- !u!114 &3
MonoBehaviour:
  m_GameObject: {fileID: 1}
  m_Enabled: 1
  m_Script: {fileID: 11500000, guid: SCRIPT_A, type: 3}
  m_Name:
  m_EditorClassIdentifier:
  methodToCall:
    m_targetObject: {fileID: 10}
    m_targetComponent: TestTarget
    m_methodToInvoke: ChangePage
    m_parameters:
    - typeName: System.String
      name: page
      stringValue: Shop
      intValue: 0
      boolValue: 0
    - typeName: System.Boolean
      name: immediately
      stringValue:
      intValue: 0
      boolValue: 1
  activateOnPress: 1
  eventToSend:
    m_event:
      m_eventType: 1
    m_parameters: []
--- !u!1 &10
GameObject:
  m_ObjectHideFlags: 0
  m_Component:
  - component: {fileID: 11}
  - component: {fileID: 12}
  m_Layer: 0
  m_Name: Target
--- !u!4 &11
Transform:
  m_GameObject: {fileID: 10}
  m_Children: []
  m_Father: {fileID: 2}
--- !u!114 &12
MonoBehaviour:
  m_GameObject: {fileID: 10}
  m_Enabled: 1
  m_Script: {fileID: 11500000, guid: SCRIPT_B, type: 3}
  m_Name:
  m_EditorClassIdentifier:
"""


CALLER = """
// A comment: class Fake { public void Close() { } }
public class TestCaller
{
    private string text = "button.MethodToCall.SetMethod(target, \\"Ignored\\")";

    public void Wire(TestButton button, TestTarget target)
    {
        button.MethodToCall.SetMethod(target, nameof(TestTarget.Close));
        button.MethodToCall.SetMethod(target, condition ? nameof(TestTarget.Close) : nameof(TestTarget.ChangePage), "Shop");
    }
}
"""


TARGET = """
using UnityEngine;

public class TestTarget : MonoBehaviour
{
    public void Close()
    {
    }

    public void ChangePage(string page, bool immediately)
    {
    }
}

public class TestDerivedTarget : TestTarget
{
}
"""


PARTIAL = """
namespace Fixture
{
    public partial class Widget
    {
        public void First()
        {
        }
    }
}
"""

PARTIAL_MORE = """
namespace Fixture
{
    internal sealed partial class Widget
    {
        public void Second()
        {
        }
    }
}
"""

PARTIAL_OTHER = """
namespace Elsewhere
{
    public partial class Widget
    {
    }
}
"""


class Fixture:
    def __init__(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = self.temp.name
        scripts = os.path.join(self.root, "Assets", "Scripts")
        write(os.path.join(scripts, "TestTarget.cs"), TARGET)
        write(os.path.join(scripts, "TestCaller.cs"), CALLER)
        write(os.path.join(scripts, "Widget.cs"), PARTIAL)
        write(os.path.join(scripts, "Widget.More.cs"), PARTIAL_MORE)
        write(os.path.join(scripts, "Widget.Other.cs"), PARTIAL_OTHER)

    def close(self):
        self.temp.cleanup()


class YamlTests(unittest.TestCase):
    def test_documents_flow_and_sequence(self):
        documents = unity_yaml.parse_text(PREFAB.replace("SCRIPT_A", SCRIPT_A).replace("SCRIPT_B", SCRIPT_B))
        self.assertEqual(6, len(documents))
        button = next(document for document in documents if document.class_id == 114)
        self.assertEqual(114, button.class_id)
        mapping = button.child("methodToCall")
        self.assertIsNotNone(mapping)
        self.assertEqual("TestTarget", mapping.child_value("m_targetComponent"))
        self.assertEqual("10", mapping.child("m_targetObject").flow["fileID"])
        self.assertEqual(2, len(mapping.child("m_parameters").items))
        self.assertEqual("Shop", mapping.child("m_parameters").items[0].child_value("stringValue"))

    def test_multiline_quote_and_block_scalar(self):
        text = """
        Root:
          m_text: 'First
            second'
          m_other: |
            ignored: body
          m_after: 1
        """
        documents = unity_yaml.parse_text(textwrap.dedent(text).lstrip("\n"), "fixture.yaml")
        root = documents[0].child("Root")
        self.assertIn("First", root.child_value("m_text"))
        self.assertEqual("1", root.child_value("m_after"))

    def test_headerless_meta(self):
        documents = unity_yaml.parse_text("fileFormatVersion: 2\nguid: " + SCRIPT_A + "\n")
        self.assertEqual(1, len(documents))
        self.assertEqual(SCRIPT_A, documents[0].child_value("guid"))

    def test_file_id_and_reference(self):
        self.assertEqual(17, unity_yaml.file_id("{fileID: 17, guid: abc, type: 3}"))
        self.assertEqual(0, unity_yaml.file_id("{fileID: 0}"))
        self.assertEqual("abc", unity_yaml.reference("{fileID: 17, guid: abc}")["guid"])


class CSharpTests(unittest.TestCase):
    def test_methods_bases_and_strings(self):
        fixture = Fixture()
        try:
            code = csharp_index.CodeIndex(fixture.root, ["Assets/Scripts/TestTarget.cs", "Assets/Scripts/TestCaller.cs"])
            target = code.primary_type("Assets/Scripts/TestTarget.cs")
            self.assertEqual("TestTarget", target.simple)
            close = code.find_methods(target, "Close")
            self.assertEqual(1, len(close))
            self.assertEqual([], close[0].parameters)
            change = code.find_methods(target, "ChangePage")
            self.assertEqual(1, len(change))
            self.assertEqual(["string", "bool"], [parameter.display for parameter in change[0].parameters])
            derived = code.by_simple["TestDerivedTarget"][0]
            self.assertTrue(code.is_a(derived, "TestTarget"))
            caller = code.by_simple["TestCaller"][0]
            self.assertEqual(0, sum(1 for method in caller.methods if method.name == "SetMethod"))
        finally:
            fixture.close()

    def test_partial_groups(self):
        fixture = Fixture()
        try:
            code = csharp_index.CodeIndex(
                fixture.root,
                ["Assets/Scripts/TestTarget.cs", "Assets/Scripts/TestCaller.cs",
                 "Assets/Scripts/Widget.cs", "Assets/Scripts/Widget.More.cs", "Assets/Scripts/Widget.Other.cs"],
                methods=False)
            widget = code.by_file["Assets/Scripts/Widget.cs"][0]
            self.assertTrue(widget.partial)
            self.assertEqual("Fixture.Widget", widget.full)
            self.assertFalse(code.primary_type("Assets/Scripts/TestTarget.cs").partial)
            groups = code.partial_groups()
            members = ["Assets/Scripts/Widget.More.cs", "Assets/Scripts/Widget.cs"]
            self.assertEqual(members, groups["Assets/Scripts/Widget.cs"])
            self.assertEqual(members, groups["Assets/Scripts/Widget.More.cs"])
            # The same simple name in another namespace is a different type
            # and only one file, so it has no group.
            self.assertNotIn("Assets/Scripts/Widget.Other.cs", groups)
            self.assertFalse(code.by_file["Assets/Scripts/TestTarget.cs"][0].methods)
        finally:
            fixture.close()


if __name__ == "__main__":
    unittest.main()
