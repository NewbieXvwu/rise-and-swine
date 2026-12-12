#!/usr/bin/env python3
"""The asset half of I2-7b: part integers in Unity YAML become resource IDs.

Usage:
    python3 -I tools/analysis/part_id_assets.py [--root DIR] [--code-root DIR]
        [--fields FILE] [--ids FILE] [--write]

I2-7b of the resource IDs note
(.agents/notes/proposed/architecture/2026-12-05-resource-ids.md) turns the
serialized fields that still hold a `LegacyPartType` integer into
`ResourceId` fields under new names. Unity cannot read an integer into the
struct, and since I3 step (d) deleted the binary level data nothing can
rebake the levels, so every place that stores such an integer is rewritten
here, in the form Unity writes for a `ResourceId` (I2-7a's `m_partId`):

    partType: 28                         m_partId:
                                  ->       m_value: rs:spring

    propertyPath: m_partTypeCounts.Array.data[3].PartType
    value: 28
                                  ->
    propertyPath: m_partTypeCounts.Array.data[3].PartId.m_value
    value: rs:spring

Where the integers are comes from the code, not from names: the name
checker lists every serialized path from a script to a `LegacyPartType`
field (`NameCheck --serialized-part-fields`, Roslyn), or `--fields` gives
that list. Documents are matched to it by their script's GUID; a prefab
override by the script of the object it targets, found through the source
prefab, its stripped objects and nested prefab instances as Unity resolves
them. Integers become IDs through the frozen table
(`tools/namecheck/expected/legacy-part-ids.txt`); 0 (`Unknown`) becomes the
empty ID, `ResourceId.None`, only in a field that allows it (RENAMES).

The YAML is parsed (unity_yaml); only the lines of the values found are
replaced, after checking that each holds exactly the key and value the
parser read. A value already in the new form is counted and left alone, so
a second run changes nothing. Anything the tool cannot place is refused,
with every problem listed and no file written: an integer without a row
(`MAX`, or a number with no member), 0 where None is not allowed, a field
that has no entry in RENAMES, the old and new key in one mapping, an
override of an old field name whose target cannot be resolved (a stripped
object whose source cannot be found included), and an override in any
prefab, scene or asset whose path ends in a part field's name, old or new,
but matches no listed path of its target's script: after the C# change
Unity would drop it without a word.

Without `--write` it is a dry run: the inventory (per field and kind of
place, and every integer seen) and what it would change. `--root` is the
tree whose assets are read (and written); `--code-root` is the tree whose
C# the name checker reads, by default the same.
"""
import argparse
import importlib.util
import os
import subprocess
import sys
from collections import Counter, defaultdict
from dataclasses import dataclass, field
from typing import Dict, List, Optional

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import unity_yaml  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
IDS = "tools/namecheck/expected/legacy-part-ids.txt"
NAMES = "tools/namecheck/expected/part-types.txt"
BAKED = "Assets/LevelBaked/"

# The new serialized name of each field that holds a part integer (keyed by
# its declaring type and name as the name checker writes them), and whether
# the field may hold None (the integer 0, `Unknown`). A field the name
# checker lists that is not here is refused: its new name must be decided
# with its C# change.
RENAMES = {
    "LevelManager+PartCount.PartType": ("PartId", False),
    "CustomPartInfo.partType": ("m_partId", False),
    "Goal.m_extraTargetPart": ("m_extraTargetPartId", True),
    "PartBox.partType": ("m_partId", False),
    "TransportChallenge.partToTransport": ("m_partToTransportId", False),
    "DontUsePartChallenge.m_partType": ("m_partId", True),
    "GadgetButton.m_partType": ("m_partId", False),
    "PartCounter.m_partType": ("m_partId", True),
}
VALUE = "m_value"
PREFAB_INSTANCE = 1001
MONO_BEHAVIOUR = 114


@dataclass
class Segment:
    names: List[str]
    many: bool


@dataclass
class FieldPath:
    script: str
    segments: List[Segment]
    leaf: str


@dataclass
class Found:
    """One stored part value: where, of which field, in what form."""
    path: str
    line: int
    leaf: str
    kind: str
    integer: Optional[int]  # None when already an ID
    new_id: Optional[str] = None


@dataclass
class Result:
    found: List[Found] = field(default_factory=list)
    problems: List[str] = field(default_factory=list)
    edits: Dict[str, Dict[int, List[str]]] = field(default_factory=lambda: defaultdict(dict))


def columns(line, number, source, count):
    """A row split on whitespace into its count columns, or exit naming the row."""
    parts = line.split()
    if len(parts) != count:
        sys.exit(f"part_id_assets: {source} line {number}: expected {count} columns, found {len(parts)}: `{line}`")
    return parts


def parse_fields(lines):
    """The name checker's rows: `script path` `segment.segment...` `Owner.field`."""
    paths = []
    for number, line in enumerate(lines, 1):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        script, path, leaf = columns(line, number, "the part field list", 3)
        segments = []
        for text in path.split("."):
            many = text.endswith("[]")
            segments.append(Segment((text[:-2] if many else text).split("|"), many))
        paths.append(FieldPath(script, segments, leaf))
    return paths


def parse_ids(lines):
    """integer -> resource ID from legacy-part-ids.txt (`integer name id`)."""
    ids = {}
    for number, line in enumerate(lines, 1):
        line = line.strip()
        if line and not line.startswith("#"):
            integer, _, resource = columns(line, number, IDS, 3)
            ids[int(integer)] = resource
    return ids


def parse_names(lines):
    """integer -> member name from part-types.txt (`Name = integer`), for the report."""
    names = {}
    for line in lines:
        if " = " in line and not line.startswith("#"):
            name, integer = line.split(" = ")
            names[int(integer)] = name.strip()
    return names


def name_checker_fields(code_root):
    """Runs `NameCheck --serialized-part-fields` on code_root (built as tools/check.py builds it)."""
    spec = importlib.util.spec_from_file_location("rs_check", os.path.join(ROOT, "tools", "check.py"))
    check = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(check)
    dotnet = check.find_dotnet()
    if dotnet is None:
        sys.exit("part_id_assets: a .NET 8 SDK was not found; pass --fields")
    env = check.build_namecheck(dotnet)
    if env is None:
        sys.exit("part_id_assets: the name checker does not build")
    result = subprocess.run([dotnet, check.NAME_CHECK_DLL, "--root", code_root, "--serialized-part-fields"],
                            env=env, capture_output=True, text=True)
    if result.returncode != 0:
        sys.exit(f"part_id_assets: the name checker failed:\n{result.stderr}")
    return result.stdout.splitlines()


def read_text(path):
    with open(path, "rb") as handle:
        data = handle.read()
    bom = data.startswith(b"\xef\xbb\xbf")
    return data[3 if bom else 0:].decode("utf-8"), bom


class Tree:
    """The assets of one root: GUIDs, parsed documents (cached) and the edits."""

    def __init__(self, root, fields, ids, names=None):
        self.root = root
        self.ids = ids
        self.names = names or {}
        self.by_script = defaultdict(list)
        for path in fields:
            self.by_script[path.script].append(path)
        self.guid_to_path, self.path_to_guid = unity_yaml.build_guid_index(root)
        self.script_paths = {self.path_to_guid[script]: script for script in self.by_script if script in self.path_to_guid}
        self.missing_scripts = [script for script in self.by_script if script not in self.path_to_guid]
        self.templates = set()
        self.cache = {}
        # Old and new leaf names, to find the files and overrides worth reading.
        self.leaf_names = set()
        self.old_leaf_names = set()
        self.new_leaf_names = set()
        for path in fields:
            self.old_leaf_names.update(path.segments[-1].names)
            if path.leaf in RENAMES:
                self.new_leaf_names.add(RENAMES[path.leaf][0])
        self.leaf_names = self.old_leaf_names | self.new_leaf_names

    def part_path(self, tokens):
        """Whether a propertyPath ends in a part field's name, old (`partType`) or new (`m_partId.m_value`)."""
        return tokens[-1] in self.old_leaf_names or (len(tokens) >= 2 and tokens[-1] == VALUE and tokens[-2] in self.new_leaf_names)

    def documents(self, relative):
        if relative not in self.cache:
            try:
                text, _ = read_text(os.path.join(self.root, relative))
                self.cache[relative] = unity_yaml.parse_text(text, relative)
            except (OSError, UnicodeDecodeError, unity_yaml.YamlError):
                self.cache[relative] = None
        return self.cache[relative]

    def resolve(self, guid, file_id, depth=0):
        """The document a reference into another asset names, as FormerNames.Resolve finds it,
        except that a stripped object whose source cannot be found is None, not itself: it has
        no script, so nothing could tell which field its override names."""
        relative = self.guid_to_path.get(guid)
        if depth > 16 or relative is None:
            return None
        documents = self.documents(relative)
        if documents is None:
            return None
        for document in documents:
            if document.file_id == file_id:
                source = unity_yaml.reference(document.child_value("m_CorrespondingSourceObject"))
                if document.child("m_Script") is None and "guid" in source and int(source.get("fileID", "0")) != 0:
                    return self.resolve(source["guid"], int(source["fileID"]), depth + 1)
                return document
        for instance in documents:
            if instance.class_id != PREFAB_INSTANCE:
                continue
            source = unity_yaml.reference(instance.child_value("m_SourcePrefab"))
            if "guid" not in source:
                continue
            # Unity's IDs are signed 64-bit; the XOR is tried as it is and
            # with the sign bit cleared.
            raw = file_id ^ instance.file_id
            for nested in dict.fromkeys((raw, raw & (2 ** 63 - 1))):
                found = self.resolve(source["guid"], nested, depth + 1)
                if found is not None:
                    return found
        return None

    def script_of(self, document):
        guid = unity_yaml.reference(document.child_value("m_Script")).get("guid")
        return self.script_paths.get(guid)


def kind_of(tree, relative):
    if relative.startswith(BAKED):
        return "baked level"
    if tree.path_to_guid.get(relative) in tree.templates:
        return "template"
    return {".prefab": "prefab", ".unity": "scene", ".asset": "asset"}.get(os.path.splitext(relative)[1], "other")


def to_id(tree, leaf, integer, where, result):
    """The ID an integer becomes, or None after a problem."""
    allows_none = RENAMES[leaf][1]
    if integer == 0:
        if allows_none:
            return ""
        result.problems.append(f"{where}: {leaf} is 0 (Unknown), but the field does not allow None")
        return None
    if integer not in tree.ids:
        name = tree.names.get(integer, "no member")
        result.problems.append(f"{where}: {leaf} is {integer} ({name}), which has no row in {IDS}")
        return None
    return tree.ids[integer]


def check_id(tree, leaf, value, where, result):
    """A value already in the new form must be an ID of the table (or None where allowed)."""
    if value == "" and RENAMES[leaf][1]:
        return
    if value not in tree.ids.values():
        result.problems.append(f"{where}: {leaf} already holds '{value}', which is no ID of {IDS}")


def scalar(value):
    """A plain integer scalar, or None."""
    text = value.strip()
    try:
        return int(text)
    except ValueError:
        return None


def key_column(line, key):
    """The column where a mapping entry's key starts (after `- ` for a sequence item's first key)."""
    content = line.rstrip("\r\n")
    column = len(content) - len(content.lstrip(" "))
    if content[column:].startswith("- "):
        column += 2
    return column if content[column:].startswith(key + ":") else None


def newline_of(lines):
    """The file's line break, from its first line that has one."""
    for line in lines:
        if line.endswith("\r\n"):
            return "\r\n"
        if line.endswith("\n"):
            return "\n"
    return "\n"


def visit_keys(tree, relative, lines, node_lists, segments, leaf, kind, result):
    """Finds the part values a document stores under one field path."""
    head, rest = segments[0], segments[1:]
    new_name = RENAMES[leaf][0] if leaf in RENAMES else None
    for nodes in node_lists:
        names = [node.key for node in nodes]
        if not rest and new_name is not None and new_name in names and any(name in head.names for name in names):
            result.problems.append(f"{relative}: both {new_name} and an old name of {leaf} in one mapping")
            continue
        for node in nodes:
            if rest:
                if node.key not in head.names:
                    continue
                children = [item.children for item in node.items] if head.many else [node.children]
                visit_keys(tree, relative, lines, children, rest, leaf, kind, result)
                continue
            where = f"{relative}:{node.line}"
            if node.key == new_name and leaf in RENAMES:
                value = node.child(VALUE)
                if value is None:
                    result.problems.append(f"{where}: {new_name} has no {VALUE}")
                    continue
                check_id(tree, leaf, value.value, where, result)
                result.found.append(Found(relative, node.line, leaf, kind, None, value.value))
                continue
            if node.key not in head.names:
                continue
            if head.many or node.children or node.items:
                result.problems.append(f"{where}: {node.key} of {leaf} is not a single value")
                continue
            integer = scalar(node.value)
            if integer is None:
                result.problems.append(f"{where}: {node.key} of {leaf} is '{node.value}', not an integer")
                continue
            found = Found(relative, node.line, leaf, kind, integer)
            result.found.append(found)
            if leaf not in RENAMES:
                result.problems.append(f"{where}: {leaf} has no new name in RENAMES")
                continue
            new_id = to_id(tree, leaf, integer, where, result)
            if new_id is None:
                continue
            found.new_id = new_id
            line = lines[node.line - 1]
            column = key_column(line, node.key)
            content = line.rstrip("\r\n")
            if column is None or content[column:] != f"{node.key}: {node.value}":
                result.problems.append(f"{where}: expected `{node.key}: {node.value}` on the line the parser read, found `{content}`")
                continue
            ending = line[len(content):]
            # The key gains a line under it: on a last line without a line
            # break, the file's own break goes between the two.
            result.edits[relative][node.line - 1] = [
                content[:column] + new_name + ":" + (ending or newline_of(lines)),
                " " * (column + 2) + f"{VALUE}: {new_id}" + ending,
            ]


def match_override(path_tokens, field_path):
    """Whether a propertyPath reaches the field's leaf: 'old' (an integer path), 'new' (`<new>.m_value`) or None."""
    tokens = list(path_tokens)
    index = 0
    for number, segment in enumerate(field_path.segments):
        last = number == len(field_path.segments) - 1
        names = list(segment.names)
        new_name = RENAMES.get(field_path.leaf, (None,))[0] if last else None
        if index >= len(tokens):
            return None
        token = tokens[index]
        if last and token == new_name and tokens[index + 1:] == [VALUE]:
            return "new"
        if token not in names:
            return None
        index += 1
        if segment.many:
            if tokens[index:index + 1] != ["Array"] or not tokens[index + 1:index + 2] or not tokens[index + 1].startswith("data["):
                return None
            index += 2
    return "old" if index == len(tokens) else None


def unquote(value):
    value = value.strip()
    if len(value) >= 2 and value[0] == value[-1] == "'":
        return value[1:-1].replace("''", "'"), "'"
    if len(value) >= 2 and value[0] == value[-1] == '"':
        return value[1:-1], '"'
    return value, ""


def visit_overrides(tree, relative, lines, document, kind, result):
    modifications = document.child("m_Modification")
    modifications = modifications.child("m_Modifications") if modifications is not None else None
    for item in modifications.items if modifications is not None else []:
        path_node, value_node, target_node = item.child("propertyPath"), item.child("value"), item.child("target")
        if path_node is None or value_node is None or target_node is None:
            continue
        property_path, quote = unquote(path_node.value)
        tokens = property_path.split(".")
        if not any(token in tree.leaf_names for token in tokens):
            continue
        target = target_node.flow or unity_yaml.reference(target_node.value)
        where = f"{relative}:{path_node.line}"
        resolved = None
        if "guid" in target:
            resolved = tree.resolve(target["guid"], int(target.get("fileID", "0")))
        script = tree.script_of(resolved) if resolved is not None and resolved.class_id == MONO_BEHAVIOUR else None
        if resolved is None:
            result.problems.append(f"{where}: {property_path} names a part field, but its target {target_node.value.strip()} cannot be resolved")
            continue
        matched = False
        for field_path in tree.by_script[script] if script is not None else []:
            form = match_override(tokens, field_path)
            if form is None:
                continue
            matched = True
            leaf = field_path.leaf
            value_where = f"{relative}:{value_node.line}"
            if form == "new":
                check_id(tree, leaf, value_node.value.strip(), value_where, result)
                result.found.append(Found(relative, path_node.line, leaf, kind + " override", None, value_node.value.strip()))
                break
            integer = scalar(value_node.value)
            found = Found(relative, path_node.line, leaf, kind + " override", integer)
            result.found.append(found)
            if integer is None:
                result.problems.append(f"{value_where}: {property_path} is '{value_node.value}', not an integer")
                break
            if leaf not in RENAMES:
                result.problems.append(f"{where}: {leaf} has no new name in RENAMES")
                break
            new_id = to_id(tree, leaf, integer, value_where, result)
            if new_id is None:
                break
            found.new_id = new_id
            new_path = ".".join(tokens[:-1] + [RENAMES[leaf][0], VALUE])
            for node, old, new in ((path_node, path_node.value, f"{quote}{new_path}{quote}"), (value_node, value_node.value, new_id)):
                line = lines[node.line - 1]
                content = line.rstrip("\r\n")
                column = key_column(line, node.key)
                if column is None or content[column:] != f"{node.key}: {old}":
                    result.problems.append(f"{relative}:{node.line}: expected `{node.key}: {old}` on the line the parser read, found `{content}`")
                    break
                result.edits[relative][node.line - 1] = [content[:column] + f"{node.key}: {new}" + line[len(content):]]
            break
        if not matched and tree.part_path(tokens):
            # Whatever else it is, the rename would leave it behind: after
            # the C# change nothing checks an override outside the baked
            # levels, and Unity drops one it cannot apply without a word.
            owner = script or (f"a {resolved.type_name or resolved.class_id} without a listed script")
            result.problems.append(f"{where}: {property_path} ends in a part field's name, but no listed path of its target ({owner}) matches it")


def yaml_files(root):
    assets = os.path.join(root, "Assets")
    for directory, folders, files in os.walk(assets):
        folders.sort()
        for name in sorted(files):
            if name.endswith((".prefab", ".unity", ".asset")):
                yield os.path.relpath(os.path.join(directory, name), root).replace(os.sep, "/")


def run(root, fields, ids, names=None, files=None):
    tree = Tree(root, fields, ids, names)
    result = Result()
    for script in tree.missing_scripts:
        result.problems.append(f"{script}: the name checker lists it, but it has no .meta under {root}")
    files = list(files if files is not None else yaml_files(root))
    guids = set(tree.script_paths)
    wanted = []
    for relative in files:
        text, _ = read_text(os.path.join(root, relative))
        if any(guid in text for guid in guids) or any(name in text for name in tree.leaf_names):
            wanted.append((relative, text))
    # Templates: the prefabs a baked level instantiates.
    for relative in files:
        if relative.startswith(BAKED) and relative.endswith(".prefab"):
            for document in tree.documents(relative) or []:
                if document.class_id == PREFAB_INSTANCE:
                    source = unity_yaml.reference(document.child_value("m_SourcePrefab")).get("guid")
                    if source:
                        tree.templates.add(source)
    for relative, text in wanted:
        documents = tree.documents(relative)
        if documents is None:
            result.problems.append(f"{relative}: cannot parse it")
            continue
        lines = text.splitlines(keepends=True)
        kind = kind_of(tree, relative)
        for document in documents:
            if document.stripped:
                continue
            if document.class_id == MONO_BEHAVIOUR:
                script = tree.script_of(document)
                for field_path in tree.by_script.get(script, []):
                    visit_keys(tree, relative, lines, [document.children], field_path.segments, field_path.leaf, kind, result)
            elif document.class_id == PREFAB_INSTANCE:
                visit_overrides(tree, relative, lines, document, kind, result)
    return tree, result


def write(root, result):
    for relative, edits in sorted(result.edits.items()):
        path = os.path.join(root, relative)
        text, bom = read_text(path)
        lines = text.splitlines(keepends=True)
        out = []
        for index, line in enumerate(lines):
            out.extend(edits.get(index, [line]))
        with open(path, "wb") as handle:
            handle.write((b"\xef\xbb\xbf" if bom else b"") + "".join(out).encode("utf-8"))


def report(tree, result, wrote):
    out = []
    by_field_kind = Counter((f.leaf, f.kind) for f in result.found)
    kinds = sorted({f.kind for f in result.found})
    leaves = sorted({f.leaf for f in result.found})
    out.append("| Field | " + " | ".join(kinds) + " | Total |")
    out.append("|---|" + "---|" * (len(kinds) + 1))
    for leaf in leaves:
        counts = [by_field_kind[(leaf, kind)] for kind in kinds]
        out.append(f"| {leaf} | " + " | ".join(str(c) for c in counts) + f" | {sum(counts)} |")
    totals = [sum(by_field_kind[(leaf, kind)] for leaf in leaves) for kind in kinds]
    out.append("| **Total** | " + " | ".join(str(t) for t in totals) + f" | {sum(totals)} |")
    out.append("")
    out.append("Integers seen, per field (value name: count):")
    for leaf in leaves:
        values = Counter(f.integer for f in result.found if f.leaf == leaf and f.integer is not None)
        already = sum(1 for f in result.found if f.leaf == leaf and f.integer is None)
        text = ", ".join(f"{v} {tree.names.get(v, tree.ids.get(v, '?'))}: {c}" for v, c in sorted(values.items()))
        out.append(f"- {leaf}: {text or 'none'}" + (f"; {already} already IDs" if already else ""))
    changed = sum(1 for f in result.found if f.new_id is not None and f.integer is not None)
    verb = "Rewrote" if wrote else "Would rewrite"
    out.append("")
    out.append(f"{verb} {changed} values in {len(result.edits)} files "
               f"({sum(1 for f in result.found if f.integer is None)} already IDs, {len(result.problems)} problems).")
    for problem in result.problems:
        out.append(f"problem: {problem}")
    return "\n".join(out)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--root", default=ROOT, help="the tree whose assets are read and written")
    parser.add_argument("--code-root", help="the tree whose C# the name checker reads (default: --root)")
    parser.add_argument("--fields", help="the name checker's --serialized-part-fields output, instead of running it")
    parser.add_argument("--ids", help=f"the table (default: <code root>/{IDS})")
    parser.add_argument("--write", action="store_true", help="write the rewritten files (default: a dry run)")
    args = parser.parse_args(argv)
    root = os.path.abspath(args.root)
    code_root = os.path.abspath(args.code_root or root)
    if args.fields:
        with open(args.fields, encoding="utf-8") as handle:
            field_lines = handle.read().splitlines()
    else:
        field_lines = name_checker_fields(code_root)
    with open(args.ids or os.path.join(code_root, IDS), encoding="utf-8") as handle:
        ids = parse_ids(handle)
    names = {}
    if os.path.exists(os.path.join(code_root, NAMES)):
        with open(os.path.join(code_root, NAMES), encoding="utf-8") as handle:
            names = parse_names(handle)
    tree, result = run(root, parse_fields(field_lines), ids, names)
    wrote = args.write and not result.problems
    if wrote:
        write(root, result)
    print(report(tree, result, wrote))
    return 1 if result.problems else 0


if __name__ == "__main__":
    sys.exit(main())
