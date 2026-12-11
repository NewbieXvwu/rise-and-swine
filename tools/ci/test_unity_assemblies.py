"""Tests for unity_assemblies.py: which assembly Unity compiles each C# file into."""

import json
import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import unity_assemblies  # noqa: E402

GUID = "0123456789abcdef0123456789abcdef"


def assign(files):
    """owner of each .cs path in files (path -> text, None for a .cs file)."""
    return unity_assemblies.assign(list(files), lambda path: files.get(path))[0]


class PredefinedTests(unittest.TestCase):
    def test_predefined_assemblies(self):
        cases = {
            "Assets/Scripts/Game/A.cs": "Assembly-CSharp",
            "Assets/A.cs": "Assembly-CSharp",
            "Assets/Editor/A.cs": "Assembly-CSharp-Editor",
            "Assets/Scripts/Tools/Editor/Deep/A.cs": "Assembly-CSharp-Editor",
            "Assets/Plugins/A.cs": "Assembly-CSharp-firstpass",
            "Assets/Standard Assets/A.cs": "Assembly-CSharp-firstpass",
            "Assets/Pro Standard Assets/A.cs": "Assembly-CSharp-firstpass",
            "Assets/iPhone Standard Assets/A.cs": "Assembly-CSharp-firstpass",
            "Assets/Plugins/Lib/Editor/A.cs": "Assembly-CSharp-Editor-firstpass",
            # Unity compares the lowercased path.
            "Assets/plugins/EDITOR/A.cs": "Assembly-CSharp-Editor-firstpass",
            # Only a top-level Plugins folder is firstpass, and only a folder named Editor counts.
            "Assets/Scripts/Plugins/A.cs": "Assembly-CSharp",
            "Assets/Scripts/Editor.cs": "Assembly-CSharp",
            "Assets/Scripts/EditorTools/A.cs": "Assembly-CSharp",
        }
        self.assertEqual(assign(dict.fromkeys(cases)), cases)

    def test_hidden_and_tilde_folders_are_not_imported(self):
        owner = assign(dict.fromkeys(["Assets/.hidden/A.cs", "Assets/Samples~/A.cs", "Assets/CVS/A.cs", "Assets/B.cs~", "Assets/C.cs"]))
        self.assertEqual(owner, {"Assets/C.cs": "Assembly-CSharp"})

    def test_streaming_assets_and_web_templates_are_not_scripts(self):
        owner = assign(dict.fromkeys([
            "Assets/StreamingAssets/A.cs", "Assets/streamingassets/Deep/A.cs", "Assets/WebGLTemplates/Default/A.cs",
            "Assets/WebPlayerTemplates/A.cs",
            # Only at the top of Assets/.
            "Assets/Scripts/StreamingAssets/A.cs", "Assets/StreamingAssets.cs"]))
        self.assertEqual(owner, {"Assets/Scripts/StreamingAssets/A.cs": "Assembly-CSharp", "Assets/StreamingAssets.cs": "Assembly-CSharp"})

    def test_files_outside_assets_are_not_assigned(self):
        self.assertEqual(assign({"tools/A.cs": None, "Packages/p/A.cs": None}), {})


class AssemblyDefinitionTests(unittest.TestCase):
    def files(self):
        return {
            "Assets/Runtime/Runtime.asmdef": json.dumps({"name": "Runtime"}),
            "Assets/Runtime/Runtime.asmdef.meta": f"fileFormatVersion: 2\nguid: {GUID}\n",
            "Assets/Runtime/A.cs": None,
            # An Editor folder inside an asmdef's folder is the asmdef's.
            "Assets/Runtime/Editor/B.cs": None,
            "Assets/Runtime/Inner/Inner.asmdef": json.dumps({"name": "Inner"}),
            "Assets/Runtime/Inner/C.cs": None,
            "Assets/Runtime/Inner/Deep/D.cs": None,
            "Assets/Extra/Extra.asmref": json.dumps({"reference": f"GUID:{GUID}"}),
            "Assets/Extra/E.cs": None,
            "Assets/Named/Named.asmref": json.dumps({"reference": "Inner"}),
            "Assets/Named/F.cs": None,
            "Assets/Plugins/Lib/Lib.asmdef": json.dumps({"name": "Lib"}),
            "Assets/Plugins/Lib/G.cs": None,
        }

    def test_the_nearest_definition_decides(self):
        self.assertEqual(assign(self.files()), {
            "Assets/Runtime/A.cs": "Runtime",
            "Assets/Runtime/Editor/B.cs": "Runtime",
            "Assets/Runtime/Inner/C.cs": "Inner",
            "Assets/Runtime/Inner/Deep/D.cs": "Inner",
            "Assets/Extra/E.cs": "Runtime",
            "Assets/Named/F.cs": "Inner",
            "Assets/Plugins/Lib/G.cs": "Lib",
        })

    def test_a_definitions_folder_is_matched_without_case(self):
        files = {"Assets/Scripts/Game/Game.asmdef": json.dumps({"name": "Game"}), "Assets/scripts/game/A.cs": None,
                 "Assets/SCRIPTS/Game/Deep/B.cs": None}
        self.assertEqual(assign(files), {"Assets/scripts/game/A.cs": "Game", "Assets/SCRIPTS/Game/Deep/B.cs": "Game"})

    def test_definitions_and_guids(self):
        _, asmdefs, guids = unity_assemblies.assign(list(self.files()), self.files().get)
        self.assertEqual(sorted(asmdefs), ["Inner", "Lib", "Runtime"])
        self.assertEqual(guids, {GUID: "Runtime"})

    def test_a_broken_definition_is_an_error(self):
        for text in ("{", "[]", '{"references": []}', None):
            files = {"Assets/A/A.asmdef": text, "Assets/A/A.cs": None}
            with self.subTest(text=text), self.assertRaises(ValueError):
                assign(files)

    def test_an_assembly_reference_that_names_no_assembly_is_an_error(self):
        # Not a silent fall back to the predefined assemblies.
        for text in ("{}", '{"reference": ""}', '{"reference": "  "}', '{"reference": 3}', f'{{"reference": "GUID:{"f" * 32}"}}'):
            files = dict(self.files(), **{"Assets/Odd/Odd.asmref": text, "Assets/Odd/A.cs": None})
            with self.subTest(text=text), self.assertRaises(ValueError) as raised:
                assign(files)
            self.assertIn("Assets/Odd/Odd.asmref", str(raised.exception))


class FirstpassEditorTests(unittest.TestCase):
    """Unity 6.7 compiles Assets/Plugins/Editor into Assembly-CSharp-Editor-firstpass
    even beside an Assets/Plugins .asmdef (GPT's repro on #444)."""

    def test_an_editor_folder_below_a_firstpass_definition(self):
        files = {
            "Assets/Plugins/Custom.asmdef": json.dumps({"name": "Custom"}),
            "Assets/Plugins/A.cs": None,
            "Assets/Plugins/Other/B.cs": None,
            "Assets/Plugins/Editor/Tool.cs": None,
            "Assets/Plugins/Editor/New/Tool.cs": None,
            "Assets/Plugins/Lib/Editor/C.cs": None,
            "Assets/Standard Assets/Standard.asmdef": json.dumps({"name": "Standard"}),
            "Assets/Standard Assets/X/Editor/D.cs": None,
            "Assets/Standard Assets/X/E.cs": None,
            # Lowercased, as Unity compares paths.
            "Assets/plugins/editor/F.cs": None,
        }
        self.assertEqual(assign(files), {
            "Assets/Plugins/A.cs": "Custom",
            "Assets/Plugins/Other/B.cs": "Custom",
            "Assets/Plugins/Editor/Tool.cs": "Assembly-CSharp-Editor-firstpass",
            "Assets/Plugins/Editor/New/Tool.cs": "Assembly-CSharp-Editor-firstpass",
            "Assets/Plugins/Lib/Editor/C.cs": "Assembly-CSharp-Editor-firstpass",
            "Assets/Standard Assets/X/Editor/D.cs": "Assembly-CSharp-Editor-firstpass",
            "Assets/Standard Assets/X/E.cs": "Standard",
            "Assets/plugins/editor/F.cs": "Assembly-CSharp-Editor-firstpass",
        })

    def test_a_brand_new_plugins_editor_folder(self):
        self.assertEqual(assign({"Assets/Plugins/Editor/Tool.cs": None}), {"Assets/Plugins/Editor/Tool.cs": "Assembly-CSharp-Editor-firstpass"})

    def test_a_definition_above_the_firstpass_folder(self):
        files = {"Assets/All.asmdef": json.dumps({"name": "All"}), "Assets/Plugins/Editor/Tool.cs": None, "Assets/Plugins/P.cs": None,
                 "Assets/Scripts/Editor/E.cs": None}
        self.assertEqual(assign(files), {"Assets/Plugins/Editor/Tool.cs": "Assembly-CSharp-Editor-firstpass", "Assets/Plugins/P.cs": "All",
                                         "Assets/Scripts/Editor/E.cs": "All"})

    def test_a_definition_below_the_firstpass_folder_still_decides(self):
        files = {
            "Assets/Plugins/Custom.asmdef": json.dumps({"name": "Custom"}),
            # Inside the Editor folder, or below it.
            "Assets/Plugins/Editor/Tools.asmdef": json.dumps({"name": "Tools"}),
            "Assets/Plugins/Editor/Tool.cs": None,
            "Assets/Plugins/Other/Editor/Deep/Deep.asmref": json.dumps({"reference": "Tools"}),
            "Assets/Plugins/Other/Editor/Deep/A.cs": None,
            "Assets/Plugins/Other/Editor/B.cs": None,
            # Between the firstpass folder and the Editor folder.
            "Assets/Plugins/Lib/Lib.asmdef": json.dumps({"name": "Lib"}),
            "Assets/Plugins/Lib/Editor/C.cs": None,
        }
        self.assertEqual(assign(files), {
            "Assets/Plugins/Editor/Tool.cs": "Tools",
            "Assets/Plugins/Other/Editor/Deep/A.cs": "Tools",
            "Assets/Plugins/Other/Editor/B.cs": "Assembly-CSharp-Editor-firstpass",
            "Assets/Plugins/Lib/Editor/C.cs": "Lib",
        })

    def test_only_firstpass_folders_at_the_top_of_assets(self):
        files = {"Assets/Scripts/Scripts.asmdef": json.dumps({"name": "Scripts"}), "Assets/Scripts/Plugins/Editor/A.cs": None}
        self.assertEqual(assign(files), {"Assets/Scripts/Plugins/Editor/A.cs": "Scripts"})


if __name__ == "__main__":
    unittest.main()
