import json
import os
import subprocess
import sys
import tempfile
import textwrap
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import csharp_index  # noqa: E402
import methodcaller_inventory  # noqa: E402
import unity_yaml  # noqa: E402


SCRIPT_A = "11111111111111111111111111111111"
SCRIPT_B = "22222222222222222222222222222222"
SCRIPT_C = "33333333333333333333333333333333"
SCRIPT_D = "44444444444444444444444444444444"


def write(path, text, encoding="utf-8"):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding=encoding, newline="\n") as handle:
        handle.write(textwrap.dedent(text).lstrip("\n"))


def meta(path, guid):
    write(path + ".meta", f"fileFormatVersion: 2\nguid: {guid}\nMonoImporter:\n  externalObjects: {{}}\n")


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


PULL_PREFAB = """
%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!1 &20
GameObject:
  m_ObjectHideFlags: 0
  m_Component:
  - component: {fileID: 21}
  - component: {fileID: 22}
  m_Layer: 0
  m_Name: PullRoot
--- !u!4 &21
Transform:
  m_GameObject: {fileID: 20}
  m_Father: {fileID: 0}
--- !u!114 &22
MonoBehaviour:
  m_GameObject: {fileID: 20}
  m_Enabled: 1
  m_Script: {fileID: 11500000, guid: SCRIPT_C, type: 3}
  m_Name:
  m_EditorClassIdentifier:
  pullType: 0
  callObject: {fileID: 30}
  methodToCall: Close
--- !u!1 &30
GameObject:
  m_ObjectHideFlags: 0
  m_Component:
  - component: {fileID: 31}
  - component: {fileID: 32}
  m_Layer: 0
  m_Name: PullTarget
--- !u!4 &31
Transform:
  m_GameObject: {fileID: 30}
  m_Father: {fileID: 0}
--- !u!114 &32
MonoBehaviour:
  m_GameObject: {fileID: 30}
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


PULL = """
using UnityEngine;

public class PullButton : MonoBehaviour
{
    [SerializeField]
    private GameObject callObject;

    [SerializeField]
    private string methodToCall;

    private void Activate()
    {
        if (callObject != null && !string.IsNullOrEmpty(methodToCall))
        {
            callObject.SendMessage(methodToCall, SendMessageOptions.DontRequireReceiver);
        }
    }
}
"""


BUTTON = """
using UnityEngine;

public class Button : MonoBehaviour
{
    protected virtual void OnActivate()
    {
    }
}

public class TestButton : Button
{
    public MethodCaller MethodToCall { get; private set; }
}
"""


class Fixture:
    def __init__(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = self.temp.name
        scripts = os.path.join(self.root, "Assets", "Scripts")
        write(os.path.join(scripts, "TestButton.cs"), BUTTON)
        meta(os.path.join(scripts, "TestButton.cs"), SCRIPT_A)
        write(os.path.join(scripts, "TestTarget.cs"), TARGET)
        meta(os.path.join(scripts, "TestTarget.cs"), SCRIPT_B)
        write(os.path.join(scripts, "PullButton.cs"), PULL)
        meta(os.path.join(scripts, "PullButton.cs"), SCRIPT_C)
        write(os.path.join(scripts, "TestCaller.cs"), CALLER)
        write(
            os.path.join(self.root, "Assets", "Test.prefab"),
            PREFAB.replace("SCRIPT_A", SCRIPT_A).replace("SCRIPT_B", SCRIPT_B),
        )
        write(
            os.path.join(self.root, "Assets", "Pull.prefab"),
            PULL_PREFAB.replace("SCRIPT_C", SCRIPT_C).replace("SCRIPT_B", SCRIPT_B),
        )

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
        index = csharp_index.CodeIndex(".", ["TestTarget.cs"]) if False else None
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


class SameTypeTests(unittest.TestCase):
    def test_namespaced_full_name_matches_the_short_name_the_source_writes(self):
        # After the H3 namespace pass an asset stores Type.FullName with the
        # namespace, while the source names the type through a using.
        with tempfile.TemporaryDirectory() as root:
            scripts = os.path.join(root, "Assets", "Scripts")
            write(os.path.join(scripts, "URLManager.cs"),
                  "namespace RiseAndSwine.Online\n{\n\tpublic class URLManager\n\t{\n\t\tpublic enum LinkType { A }\n\t}\n}\n")
            write(os.path.join(scripts, "Overlay.cs"),
                  "using RiseAndSwine.Online;\n\nnamespace RiseAndSwine.Menus\n{\n\tpublic class Overlay\n\t{\n"
                  "\t\tpublic void OpenUrl(URLManager.LinkType link, int count)\n\t\t{\n\t\t}\n\t}\n}\n")
            code = csharp_index.CodeIndex(root, ["Assets/Scripts/URLManager.cs", "Assets/Scripts/Overlay.cs"])
            overlay = code.by_simple["Overlay"][0]
            link, count = code.find_methods(overlay, "OpenUrl")[0].parameters
            same = methodcaller_inventory.same_type
            self.assertTrue(same("RiseAndSwine.Online.URLManager+LinkType", link, code, overlay))
            self.assertFalse(same("System.Int32", link, code, overlay))
            self.assertTrue(same("System.Int32", count, code, overlay))
            self.assertFalse(same("RiseAndSwine.Online.URLManager+LinkType", link))


class InventoryTests(unittest.TestCase):
    def test_inventory_paths_arguments_and_calls(self):
        fixture = Fixture()
        try:
            result = methodcaller_inventory.inventory(fixture.root)
            summary = methodcaller_inventory.summarize(result)
            self.assertEqual(2, summary["sites"])
            self.assertEqual(1, summary["methodcaller_sites"])
            self.assertEqual(1, summary["pullbutton_sites"])
            self.assertEqual(2, summary["active"])
            self.assertEqual(2, summary["call_pairs"])
            site = next(item for item in result.sites if item.kind == "methodcaller")
            self.assertEqual("/Root", site.owner_path)
            self.assertEqual("/Root/Target", site.target_path)
            self.assertEqual("TestTarget", site.target_component)
            self.assertEqual("ChangePage", site.method)
            self.assertEqual("string,bool", site.argument_kinds)
            self.assertEqual("Shop|true", site.argument_values)
            self.assertEqual("Shop|true", site.effective_values)
            self.assertEqual("Button.OnActivate (press)", site.trigger)
            self.assertEqual("1", site.event_type)
            pull = next(item for item in result.sites if item.kind == "pullbutton")
            self.assertEqual("/PullRoot", pull.owner_path)
            self.assertEqual("/PullTarget", pull.target_path)
            self.assertEqual("TestTarget", pull.target_component)
            self.assertEqual("TestTarget.Close()", pull.receivers)
            self.assertEqual("ok", pull.resolution)
            self.assertEqual(2, len(result.setmethod_calls))
            first = result.setmethod_calls[0]
            self.assertTrue(first.uses_nameof)
            self.assertEqual("TestTarget.Close", first.names[0])
            self.assertEqual("TestTarget", first.target_type)
            second = result.setmethod_calls[1]
            self.assertEqual(["TestTarget.Close", "TestTarget.ChangePage"], second.names)
            self.assertEqual(3, len(result.pullbutton_reads))
            self.assertEqual(2, sum(1 for read in result.pullbutton_reads if read.kind == "read"))
        finally:
            fixture.close()

    def test_strict_passes_clean_fixture(self):
        fixture = Fixture()
        try:
            result = methodcaller_inventory.inventory(fixture.root)
            self.assertEqual([], methodcaller_inventory.strict_problems(result))
        finally:
            fixture.close()


def migrated(text):
    """PREFAB after MethodCallerMigration: the button's MethodCaller emptied,
    a TestTargetAction (fileID 4) on the button calling the target 12 with
    the kind ChangePage (2)."""
    before = """    m_targetObject: {fileID: 10}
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
"""
    after = """    m_targetObject: {fileID: 0}
    m_targetComponent:
    m_methodToInvoke:
    m_parameters: []
  m_action: {fileID: 4}
"""
    assert before in text
    return text.replace(before, after) + """--- !u!114 &4
MonoBehaviour:
  m_GameObject: {fileID: 1}
  m_Enabled: 1
  m_Script: {fileID: 11500000, guid: SCRIPT_D, type: 3}
  m_Name:
  m_EditorClassIdentifier:
  m_target: {fileID: 12}
  m_kind: 2
  m_page: Shop
  m_immediately: 1
""".replace("SCRIPT_D", SCRIPT_D)


PRESS_ACTION = """
using UnityEngine;

public abstract class PressAction : MonoBehaviour
{
    public abstract void Invoke();
}
"""


TARGET_ACTION = """
using UnityEngine;

namespace RiseAndSwine.Ui
{
    public sealed class TestTargetAction : PressAction
    {
        // m_target.Close() in a comment is not a call.
        public enum Kind
        {
            None = 0,
            Close = 1,
            ChangePage = 2,
        }

        [SerializeField]
        private TestTarget m_target;

        [SerializeField]
        private Kind m_kind;

        [SerializeField]
        private string m_page;

        [SerializeField]
        private bool m_immediately;

        public override void Invoke()
        {
            switch (m_kind)
            {
                case Kind.Close:
                    m_target.Close();
                    break;
                case Kind.ChangePage:
                    m_target.ChangePage(m_page, m_immediately);
                    break;
            }
        }
    }
}
"""


SCRIPT_E = "55555555555555555555555555555555"


# A GameObject with a button (SCRIPT_A), a TestSubTarget (SCRIPT_E) and a
# TestTarget (SCRIPT_B), in that order.
GET_COMPONENT_PREFAB = """
%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!1 &1
GameObject:
  m_Component:
  - component: {fileID: 2}
  - component: {fileID: 3}
  - component: {fileID: 4}
  m_Name: Root
--- !u!114 &2
MonoBehaviour:
  m_GameObject: {fileID: 1}
  m_Script: {fileID: 11500000, guid: SCRIPT_A, type: 3}
--- !u!114 &3
MonoBehaviour:
  m_GameObject: {fileID: 1}
  m_Script: {fileID: 11500000, guid: SCRIPT_E, type: 3}
--- !u!114 &4
MonoBehaviour:
  m_GameObject: {fileID: 1}
  m_Script: {fileID: 11500000, guid: SCRIPT_B, type: 3}
"""


DERIVED_ACTION = """
using UnityEngine;

public sealed class TestDerivedTargetAction : PressAction
{
    [SerializeField]
    private TestDerivedTarget m_target;

    public override void Invoke()
    {
        m_target.Close();
    }
}
"""


# Hides TestTarget.Close with new: a call through a TestTarget reference,
# as TestTargetAction makes, would not reach it.
HIDING_TARGET = """
public class TestHidingTarget : TestTarget
{
    public new void Close()
    {
    }
}
"""


class VerifyTests(unittest.TestCase):
    def setUp(self):
        self.fixture = Fixture()
        root = self.fixture.root
        scripts = os.path.join(root, "Assets", "Scripts")
        write(os.path.join(scripts, "PressAction.cs"), PRESS_ACTION)
        write(os.path.join(scripts, "TestTargetAction.cs"), TARGET_ACTION)
        meta(os.path.join(scripts, "TestTargetAction.cs"), SCRIPT_D)
        with open(os.path.join(root, "Assets", "Test.prefab"), encoding="utf-8") as handle:
            self.before = handle.read()
        self.second = os.path.join(root, "Assets", "Second.prefab")
        write(self.second, self.before)
        self.listed = os.path.join(root, "tools", "namecheck", "migrated-press-actions.txt")
        write(self.listed, "# migrated\n")
        for args in (["init", "-q"], ["add", "-A"], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "before"]):
            subprocess.run(["git", "-C", root] + args, check=True, capture_output=True)
        self.prefab = os.path.join(root, "Assets", "Test.prefab")
        with open(self.prefab, encoding="utf-8") as handle:
            self.after = migrated(handle.read())
        self.write(self.after)
        write(self.listed, "# migrated\nAssets/Test.prefab\n")
        self.manifest = os.path.join(root, "manifest.json")
        entry = {
            "Asset": "Assets/Test.prefab", "Owner": "Root", "OwnerFileId": 3, "Component": "TestTarget",
            "Method": "ChangePage", "StoredParameters": 2, "EffectiveParameters": 0, "State": "migrated",
            "ActionType": "RiseAndSwine.Ui.TestTargetAction", "ActionScriptGuid": SCRIPT_D, "ActionFileId": 4,
            "TargetFileId": 12, "Kind": 2, "Arguments": ["Shop", "true"], "ArgumentFields": ["m_page", "m_immediately"],
        }
        with open(self.manifest, "w", encoding="utf-8") as handle:
            json.dump({"Batch": 1, "Sites": [entry]}, handle)

    def tearDown(self):
        self.fixture.close()

    def write(self, text):
        with open(self.prefab, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text)

    def verify(self):
        return methodcaller_inventory.verify_manifest(self.fixture.root, self.manifest)

    def test_a_faithful_migration_passes(self):
        self.assertEqual([], self.verify())

    def test_a_target_on_another_component_fails(self):
        self.write(self.after.replace("  m_target: {fileID: 12}", "  m_target: {fileID: 3}"))
        self.assertTrue(any("m_target is 3" in problem for problem in self.verify()), self.verify())

    def test_a_method_name_left_fails(self):
        self.write(self.after.replace("    m_methodToInvoke:\n", "    m_methodToInvoke: ChangePage\n", 1))
        problems = self.verify()
        self.assertTrue(any("the MethodCaller is not empty" in problem for problem in problems), problems)
        self.assertTrue(any("a MethodCaller name is left" in problem for problem in problems), problems)

    def test_a_wrong_kind_fails_even_when_the_manifest_agrees(self):
        self.write(self.after.replace("  m_kind: 2", "  m_kind: 1"))
        with open(self.manifest, encoding="utf-8") as handle:
            manifest = json.load(handle)
        manifest["Sites"][0]["Kind"] = 1
        with open(self.manifest, "w", encoding="utf-8") as handle:
            json.dump(manifest, handle)
        problems = self.verify()
        self.assertTrue(any("m_kind is 1; TestTarget.ChangePage maps to 2" in problem for problem in problems), problems)
        self.assertTrue(any("the manifest says kind 1; TestTarget.ChangePage maps to 2" in problem for problem in problems), problems)

    def test_a_wrong_argument_fails(self):
        self.write(self.after.replace("  m_page: Shop", "  m_page: Other"))
        problems = self.verify()
        self.assertTrue(any("m_page is 'Other'; ChangePage's parameter 0 was 'Shop' at base" in problem for problem in problems), problems)

    def test_a_missing_argument_field_fails(self):
        self.write(self.after.replace("  m_immediately: 1\n", ""))
        problems = self.verify()
        self.assertTrue(any("the action has no m_immediately" in problem for problem in problems), problems)

    def test_manifest_arguments_that_disagree_fail(self):
        with open(self.manifest, encoding="utf-8") as handle:
            manifest = json.load(handle)
        manifest["Sites"][0]["Arguments"] = ["Shop", "false"]
        with open(self.manifest, "w", encoding="utf-8") as handle:
            json.dump(manifest, handle)
        problems = self.verify()
        self.assertTrue(any("the manifest says arguments ['Shop', 'false']" in problem for problem in problems), problems)

    def test_manifest_argument_fields_that_disagree_fail(self):
        with open(self.manifest, encoding="utf-8") as handle:
            manifest = json.load(handle)
        manifest["Sites"][0]["ArgumentFields"] = ["m_immediately", "m_page"]
        with open(self.manifest, "w", encoding="utf-8") as handle:
            json.dump(manifest, handle)
        problems = self.verify()
        self.assertTrue(any("TestTargetAction.Invoke passes ['m_page', 'm_immediately'] to ChangePage, but the migration wrote its arguments to "
                            "['m_immediately', 'm_page']" in problem for problem in problems), problems)

    def test_a_manifest_without_argument_fields_fails(self):
        with open(self.manifest, encoding="utf-8") as handle:
            manifest = json.load(handle)
        del manifest["Sites"][0]["ArgumentFields"]
        with open(self.manifest, "w", encoding="utf-8") as handle:
            json.dump(manifest, handle)
        problems = self.verify()
        self.assertTrue(any("the manifest has no ArgumentFields for ChangePage's 2 parameter(s)" in problem for problem in problems), problems)

    def test_the_action_of_the_nearest_target_type_is_expected(self):
        scripts = os.path.join(self.fixture.root, "Assets", "Scripts")
        write(os.path.join(scripts, "TestDerivedTargetAction.cs"), DERIVED_ACTION)
        code = csharp_index.CodeIndex(self.fixture.root, ["Assets/Scripts/" + name for name in
                                                          ("PressAction.cs", "TestTarget.cs", "TestTargetAction.cs", "TestDerivedTargetAction.cs")])
        actions = methodcaller_inventory.press_actions(code)
        action, kind, _ = methodcaller_inventory.expected_action(code, actions, "TestDerivedTarget", "Close")
        self.assertEqual(("TestDerivedTargetAction", -1), (action.declaration.simple, kind))
        action, kind, _ = methodcaller_inventory.expected_action(code, actions, "TestTarget", "Close")
        self.assertEqual(("TestTargetAction", 1), (action.declaration.simple, kind))

    def test_a_method_hidden_below_the_action_target_is_refused(self):
        scripts = os.path.join(self.fixture.root, "Assets", "Scripts")
        write(os.path.join(scripts, "TestHidingTarget.cs"), HIDING_TARGET)
        code = csharp_index.CodeIndex(self.fixture.root, ["Assets/Scripts/" + name for name in
                                                          ("PressAction.cs", "TestTarget.cs", "TestTargetAction.cs", "TestHidingTarget.cs")])
        action, _, reason = methodcaller_inventory.expected_action(code, methodcaller_inventory.press_actions(code), "TestHidingTarget", "Close")
        self.assertIsNone(action)
        self.assertIn("declared below TestTargetAction.m_target's type", reason)

    def test_get_component_by_name_finds_the_first_subclass(self):
        scripts = os.path.join(self.fixture.root, "Assets", "Scripts")
        write(os.path.join(scripts, "TestSubTarget.cs"), "public class TestSubTarget : TestTarget\n{\n}\n")
        meta(os.path.join(scripts, "TestSubTarget.cs"), SCRIPT_E)
        documents = unity_yaml.parse_text(GET_COMPONENT_PREFAB.replace("SCRIPT_A", SCRIPT_A).replace("SCRIPT_B", SCRIPT_B).replace("SCRIPT_E", SCRIPT_E))
        by_id = unity_yaml.document_by_id(documents)
        guid_to_path, _ = unity_yaml.build_guid_index(self.fixture.root)
        code = csharp_index.CodeIndex(self.fixture.root, ["Assets/Scripts/" + name for name in ("TestTarget.cs", "TestSubTarget.cs", "TestButton.cs")])
        found, declaration = methodcaller_inventory._component_by_name(by_id, 1, "TestTarget", guid_to_path, code)
        self.assertEqual((3, "TestSubTarget"), (found, declaration.simple))
        self.assertEqual((0, None), methodcaller_inventory._component_by_name(by_id, 1, "Missing", guid_to_path, code))

    def test_a_migrated_prefab_missing_from_the_manifest_fails(self):
        with open(self.second, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(migrated(self.before))
        problems = self.verify()
        self.assertTrue(any("Assets/Second.prefab: lost MethodCaller sites since HEAD but is not in the manifest" in problem for problem in problems), problems)

    def test_a_listed_prefab_missing_from_the_manifest_fails(self):
        write(self.listed, "# migrated\nAssets/Test.prefab\nAssets/Second.prefab\n")
        problems = self.verify()
        self.assertTrue(any("Assets/Second.prefab: tools/namecheck/migrated-press-actions.txt lists it as migrated" in problem for problem in problems), problems)

    def test_a_site_missing_from_the_manifest_fails(self):
        with open(self.manifest, "w", encoding="utf-8") as handle:
            json.dump({"Batch": 1, "Sites": [{"Asset": "Assets/Test.prefab", "Owner": "Target", "OwnerFileId": 12,
                                              "Component": "", "Method": "", "State": "cleared", "Kind": -1}]}, handle)
        problems = self.verify()
        self.assertTrue(any("the MethodCaller of 3 at HEAD is not in the manifest" in problem for problem in problems), problems)


# A method with two string parameters, and an action whose Invoke passes its
# fields swapped. With equal stored values, the values alone cannot show it.
PAIR_TARGET = """
using UnityEngine;

public class PairTarget : MonoBehaviour
{
    public void Pair(string first, string second)
    {
    }
}
"""


PAIR_ACTION = """
using UnityEngine;

public sealed class PairTargetAction : PressAction
{
    [SerializeField]
    private PairTarget m_target;

    [SerializeField]
    private string m_first;

    [SerializeField]
    private int m_second;

    public override void Invoke()
    {
        m_target.Pair(INVOKE_ARGUMENTS);
    }
}
"""


PAIR_YAML = """
%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &1
MonoBehaviour:
  methodToCall:
    m_parameters:
    - typeName: System.String
      name: FIRST_NAME
      stringValue: same
      intValue: 0
      boolValue: 0
    - typeName: System.String
      name: second
      stringValue: same
      intValue: 0
      boolValue: 0
--- !u!114 &2
MonoBehaviour:
  m_first: same
  m_second: same
"""


class ArgumentOrderTests(unittest.TestCase):
    """_argument_problems matches each position by identity, not only by value."""

    def problems(self, invoke_arguments="m_first, m_second", first_name="first", manifest_fields=None, second_type="string"):
        with tempfile.TemporaryDirectory() as root:
            scripts = os.path.join(root, "Assets", "Scripts")
            write(os.path.join(scripts, "PressAction.cs"), PRESS_ACTION)
            write(os.path.join(scripts, "PairTarget.cs"), PAIR_TARGET)
            write(os.path.join(scripts, "PairTargetAction.cs"),
                  PAIR_ACTION.replace("INVOKE_ARGUMENTS", invoke_arguments).replace("private int m_second", f"private {second_type} m_second"))
            code = csharp_index.CodeIndex(root, ["Assets/Scripts/" + name for name in ("PressAction.cs", "PairTarget.cs", "PairTargetAction.cs")])
            action_info = next(info for info in methodcaller_inventory.press_actions(code) if info.declaration.simple == "PairTargetAction")
            documents = unity_yaml.parse_text(PAIR_YAML.replace("FIRST_NAME", first_name))
            return methodcaller_inventory._argument_problems(
                code, action_info, "PairTarget", "Pair", documents[0].child("methodToCall"), documents[1], ["same", "same"],
                manifest_fields if manifest_fields is not None else ["m_first", "m_second"],
            )

    def test_the_order_the_migration_wrote_passes(self):
        self.assertEqual([], self.problems())

    def test_fields_swapped_in_invoke_fail_although_their_values_are_equal(self):
        problems = self.problems(invoke_arguments="m_second, m_first")
        self.assertTrue(any("PairTargetAction.Invoke passes ['m_second', 'm_first'] to Pair, but the migration wrote its arguments to "
                            "['m_first', 'm_second']" in problem for problem in problems), problems)

    def test_a_field_of_another_type_fails(self):
        problems = self.problems(second_type="int")
        self.assertTrue(any("m_second is a int; Pair's parameter 1 is a string" in problem for problem in problems), problems)

    def test_a_stored_entry_saved_for_another_parameter_fails(self):
        problems = self.problems(first_name="second")
        self.assertTrue(any("stored parameter 0 was saved for 'second'; Pair's parameter 0 is 'first'" in problem for problem in problems), problems)

    def test_a_lone_parameter_of_its_type_may_keep_a_stale_name(self):
        # GetParameters reads by position; with one string parameter no
        # other position can take its value (the workshop's CollectReward).
        target = PAIR_TARGET.replace("string first, string second", "string first, int second")
        yaml = PAIR_YAML.replace("FIRST_NAME", "stale").replace(
            "    - typeName: System.String\n      name: second\n      stringValue: same\n      intValue: 0",
            "    - typeName: System.Int32\n      name: second\n      stringValue:\n      intValue: 3",
        ).replace("  m_second: same", "  m_second: 3")
        with tempfile.TemporaryDirectory() as root:
            scripts = os.path.join(root, "Assets", "Scripts")
            write(os.path.join(scripts, "PressAction.cs"), PRESS_ACTION)
            write(os.path.join(scripts, "PairTarget.cs"), target)
            write(os.path.join(scripts, "PairTargetAction.cs"), PAIR_ACTION.replace("INVOKE_ARGUMENTS", "m_first, m_second"))
            code = csharp_index.CodeIndex(root, ["Assets/Scripts/" + name for name in ("PressAction.cs", "PairTarget.cs", "PairTargetAction.cs")])
            action_info = next(info for info in methodcaller_inventory.press_actions(code) if info.declaration.simple == "PairTargetAction")
            documents = unity_yaml.parse_text(yaml)
            problems = methodcaller_inventory._argument_problems(
                code, action_info, "PairTarget", "Pair", documents[0].child("methodToCall"), documents[1], ["same", "3"], ["m_first", "m_second"],
            )
        self.assertEqual([], problems)



def migrated_pull(text, target="32", kind="1", method=""):
    """Pull.prefab after the migration: an action on the pull button's GameObject."""
    text = text.replace("  callObject: {fileID: 30}\n  methodToCall: Close\n",
                        f"  callObject: {{fileID: 0}}\n  methodToCall: {method}\n  m_action: {{fileID: 40}}\n")
    text = text.replace("  - component: {fileID: 22}\n", "  - component: {fileID: 22}\n  - component: {fileID: 40}\n", 1)
    return text + f"""--- !u!114 &40
MonoBehaviour:
  m_GameObject: {{fileID: 20}}
  m_Enabled: 1
  m_Script: {{fileID: 11500000, guid: {SCRIPT_D}, type: 3}}
  m_Name:
  m_EditorClassIdentifier:
  m_target: {{fileID: {target}}}
  m_kind: {kind}
  m_page:
  m_immediately: 0
"""


class PullVerifyTests(unittest.TestCase):
    """--verify of a PullButton whose methodToCall became an action."""

    def setUp(self):
        self.fixture = Fixture()
        root = self.fixture.root
        scripts = os.path.join(root, "Assets", "Scripts")
        write(os.path.join(scripts, "PressAction.cs"), PRESS_ACTION)
        write(os.path.join(scripts, "TestTargetAction.cs"), TARGET_ACTION)
        meta(os.path.join(scripts, "TestTargetAction.cs"), SCRIPT_D)
        write(os.path.join(root, "tools", "namecheck", "migrated-press-actions.txt"), "# migrated\n")
        for args in (["init", "-q"], ["add", "-A"], ["-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "before"]):
            subprocess.run(["git", "-C", root] + args, check=True, capture_output=True)
        self.prefab = os.path.join(root, "Assets", "Pull.prefab")
        with open(self.prefab, encoding="utf-8") as handle:
            self.before = handle.read()
        write(os.path.join(root, "tools", "namecheck", "migrated-press-actions.txt"), "# migrated\nAssets/Pull.prefab\n")
        self.manifest = os.path.join(root, "manifest.json")
        self.entry = {
            "Asset": "Assets/Pull.prefab", "Owner": "PullRoot", "OwnerFileId": 22, "Caller": "PullButton", "Component": "TestTarget",
            "Method": "Close", "StoredParameters": 0, "EffectiveParameters": 0, "State": "migrated",
            "ActionType": "RiseAndSwine.Ui.TestTargetAction", "ActionScriptGuid": SCRIPT_D, "ActionFileId": 40,
            "TargetFileId": 32, "Kind": 1, "Arguments": [], "ArgumentFields": [],
        }

    def tearDown(self):
        self.fixture.close()

    def verify(self, **changes):
        with open(self.prefab, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(migrated_pull(self.before, **changes))
        with open(self.manifest, "w", encoding="utf-8") as handle:
            json.dump({"Batch": 9, "Sites": [self.entry]}, handle)
        return methodcaller_inventory.verify_manifest(self.fixture.root, self.manifest)

    def test_a_faithful_migration_passes(self):
        self.assertEqual([], self.verify())

    def test_a_method_name_left_fails(self):
        problems = self.verify(method="Close")
        self.assertTrue(any("still has a methodToCall or a callObject" in problem for problem in problems), problems)

    def test_a_wrong_kind_fails(self):
        problems = self.verify(kind="2")
        self.assertTrue(any("m_kind is 2; TestTarget.Close maps to 1" in problem for problem in problems), problems)

    def test_another_target_fails(self):
        self.entry["TargetFileId"] = 22
        problems = self.verify(target="22")
        self.assertTrue(any("m_target is 22; Close was received by 32" in problem for problem in problems), problems)

    def test_a_pull_site_missing_from_the_manifest_fails(self):
        self.entry["OwnerFileId"] = 99
        problems = self.verify()
        self.assertTrue(any("the MethodCaller of 22" in problem for problem in problems), problems)


# A method with an enum parameter, as CrossPromotionOverlay.OpenUrl takes a
# URLManager.LinkType, and an action that passes a field of a nested type.
LINK_TARGET = """
using UnityEngine;

namespace RiseAndSwine.Online
{
    public class Links
    {
        public enum LinkType
        {
            Youtube,
            Facebook,
            Skipped = 1 << 3,
            Twitter = 7,
            Weibo,
        }
    }

    public class LinkTarget : MonoBehaviour
    {
        public void OpenUrl(Links.LinkType linkType)
        {
        }
    }
}
"""


LINK_ACTION = """
using UnityEngine;

namespace RiseAndSwine.Online
{
    public sealed class LinkTargetAction : PressAction
    {
        [SerializeField]
        private LinkTarget m_target;

        [SerializeField]
        private Links.LinkType m_linkType;

        public override void Invoke()
        {
            m_target.OpenUrl(m_linkType);
        }
    }
}
"""


LINK_YAML = """
%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!114 &1
MonoBehaviour:
  methodToCall:
    m_parameters:
    - typeName: RiseAndSwine.Online.Links+LinkType
      name: linkType
      stringValue: STORED
      intValue: 0
      boolValue: 0
--- !u!114 &2
MonoBehaviour:
  m_linkType: WRITTEN
"""


class EnumArgumentTests(unittest.TestCase):
    """An enum argument is Enum.Parse of the stored text, written as a number."""

    def problems(self, stored, written, manifest):
        with tempfile.TemporaryDirectory() as root:
            scripts = os.path.join(root, "Assets", "Scripts")
            write(os.path.join(scripts, "PressAction.cs"), PRESS_ACTION)
            write(os.path.join(scripts, "LinkTarget.cs"), LINK_TARGET)
            write(os.path.join(scripts, "LinkTargetAction.cs"), LINK_ACTION)
            code = csharp_index.CodeIndex(root, ["Assets/Scripts/" + name for name in ("PressAction.cs", "LinkTarget.cs", "LinkTargetAction.cs")])
            action_info = next(info for info in methodcaller_inventory.press_actions(code) if info.declaration.simple == "LinkTargetAction")
            self.assertEqual("Links.LinkType", action_info.field_types.get("m_linkType"))
            documents = unity_yaml.parse_text(LINK_YAML.replace("STORED", stored).replace("WRITTEN", written))
            return methodcaller_inventory._argument_problems(
                code, action_info, "LinkTarget", "OpenUrl", documents[0].child("methodToCall"), documents[1], manifest, ["m_linkType"],
            )

    def test_a_stored_number_passes(self):
        self.assertEqual([], self.problems("18", "18", ["18"]))

    def test_a_stored_member_name_is_read_as_its_number(self):
        self.assertEqual([], self.problems("Facebook", "1", ["1"]))
        self.assertEqual([], self.problems("Weibo", "8", ["8"]))

    def test_a_member_after_a_computed_value_is_not_guessed(self):
        problems = self.problems("Skipped", "8", ["8"])
        self.assertTrue(any("which Enum.Parse cannot read" in problem for problem in problems), problems)

    def test_another_number_in_the_action_fails(self):
        problems = self.problems("18", "17", ["18"])
        self.assertTrue(any("m_linkType is '17'; OpenUrl's parameter 0 was '18' at base" in problem for problem in problems), problems)

    def test_text_that_enum_parse_rejects_fails(self):
        problems = self.problems("Nowhere", "0", ["0"])
        self.assertTrue(any("stored parameter 0 of OpenUrl is 'Nowhere', which Enum.Parse cannot read" in problem for problem in problems), problems)

    def test_numbers_dotnet_rejects_are_not_read(self):
        for stored in ("1_0", "\u0661\u0668", "2147483648", "+", "1 8"):
            problems = self.problems(stored, "18", ["18"])
            self.assertTrue(any("which Enum.Parse cannot read" in problem for problem in problems), (stored, problems))
        self.assertEqual([], self.problems(" +18 ", "18", ["18"]))

    def test_a_manifest_that_disagrees_fails(self):
        problems = self.problems("18", "18", ["CrossPromoStarWars2"])
        self.assertTrue(any("the manifest says arguments ['CrossPromoStarWars2']" in problem for problem in problems), problems)


if __name__ == "__main__":
    unittest.main()
