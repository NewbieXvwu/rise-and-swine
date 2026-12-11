"""Which assembly Unity compiles each C# file under Assets/ into, by Unity's rules.

compile-check.py applies them to the files of this checkout, compare_il.py
(tools/format/) to the files of a revision it compares: a file the
compile-input snapshot does not list, in a folder whose other files it does
not compile, goes to the assembly these rules name, as long as the snapshot
compiles that assembly.

The nearest folder with an .asmdef or .asmref decides, its path matched
without case as Unity matches it. Without one, the predefined assemblies, as
UnityEditor's EditorBuildRules decides them on the ASCII-lowercased path
(ScriptPathToLowerCase; Unity 6.7's UnityEditor.dll holds the prefixes below): a file
under one of FIRSTPASS_FOLDERS at the top of Assets/ goes to
Assembly-CSharp-firstpass, a file with a folder named Editor anywhere below
Assets/ to Assembly-CSharp-Editor, both to Assembly-CSharp-Editor-firstpass,
and every other file to Assembly-CSharp. Unity skips hidden files and folders,
names ending in ~, and cvs folders, and imports no script under the
NOT_SCRIPT_FOLDERS at the top of Assets/ (the lowercased prefixes the Unity
6.7 Editor binary keeps next to its MonoImporter).
"""

import json
import re

FIRSTPASS_FOLDERS = ("plugins", "standard assets", "pro standard assets", "iphone standard assets")
NOT_SCRIPT_FOLDERS = ("streamingassets", "webplayertemplates", "webgltemplates")


def unity_lower(path):
    """The path lowercased as Unity lowercases script paths: ASCII letters only."""
    return "".join(c.lower() if "A" <= c <= "Z" else c for c in path)


def ignored(name):
    return name.startswith(".") or name.endswith("~") or name.lower() == "cvs"


def visible(path):
    """Whether Unity imports the file at this repository-relative path."""
    return not any(ignored(part) for part in path.split("/"))


def predefined(path):
    """The predefined assembly of a .cs path outside every .asmdef and .asmref folder."""
    folders = unity_lower(path).split("/")[1:-1]
    firstpass = bool(folders) and folders[0] in FIRSTPASS_FOLDERS
    editor = "editor" in folders
    return "Assembly-CSharp" + ("-Editor" if editor else "") + ("-firstpass" if firstpass else "")


def assign(paths, read):
    """(owner, asmdefs, guids) of the files at paths.

    paths are repository-relative and '/'-separated: every file under Assets/,
    at least every .cs, .asmdef, .asmref and .asmdef.meta file. read(path)
    returns a file's text, or None when it cannot be read. owner maps each
    visible .cs path to its assembly, asmdefs each assembly definition's name
    to its JSON, guids an .asmdef's GUID (from its .meta) to its name. Raises
    ValueError for an .asmdef or .asmref that is not JSON.
    """
    paths = [p for p in paths if p.startswith("Assets/") and visible(p)
             and not (p.count("/") > 1 and p.split("/")[1].lower() in NOT_SCRIPT_FOLDERS)]
    folder_owner = {}
    asmdefs = {}
    guids = {}
    asmrefs = {}
    for path in paths:
        folder, _, name = path.rpartition("/")
        lower = name.lower()
        if lower.endswith(".asmdef"):
            data = parse(path, read(path))
            folder_owner[unity_lower(folder)] = data["name"]
            asmdefs[data["name"]] = data
            meta = read(path + ".meta")
            match = meta and re.search(r"^guid: *([0-9a-f]+)", meta, re.M)
            if match:
                guids[match.group(1)] = data["name"]
        elif lower.endswith(".asmref"):
            asmrefs[unity_lower(folder)] = parse(path, read(path)).get("reference", "")
    for folder, reference in asmrefs.items():
        folder_owner[folder] = guids.get(reference[len("GUID:"):], reference) if reference.startswith("GUID:") else reference

    owner = {}
    for path in paths:
        if not path.lower().endswith(".cs"):
            continue
        folder = unity_lower(path.rpartition("/")[0])
        while folder not in folder_owner and "/" in folder:
            folder = folder.rpartition("/")[0]
        owner[path] = folder_owner.get(folder) or predefined(path)
    return owner, asmdefs, guids


def parse(path, text):
    if text is None:
        raise ValueError(f"cannot read {path}")
    try:
        data = json.loads(text)
    except ValueError as error:
        raise ValueError(f"{path} is not JSON: {error}") from error
    if not isinstance(data, dict) or (path.lower().endswith(".asmdef") and not isinstance(data.get("name"), str)):
        raise ValueError(f"{path} is not an assembly definition")
    return data
