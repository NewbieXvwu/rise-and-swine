#!/usr/bin/env python3
"""Checks that a hand commit only put trivial accessors in front of fields.

Usage:
  python3 -I tools/format/il_accessor_proof.py --work DIR [--renames JSON ...] [--show N]

H3 hand commits make public fields private and give them a property, so their
callers go through a getter or setter instead of `ldfld`/`stfld`.
compare_il.py reports every such assembly as different. Run it first without
--member-renames, then run this on its --work folder: for each target and
assembly whose two dumps differ, it compares every method present on both
sides after three normalizations:

- IL offsets and branch labels are dropped (a call and a field load have the
  same size, but an event accessor does not);
- on each side, a call to a trivial accessor of a first-party type (a getter
  that is `ldarg.0; ldfld F; ret`, a setter that is `ldarg.0; ldarg.1;
  stfld F; ret`, found in that side's dump) becomes the `ldfld`/`stfld` of
  its field F;
- in the base, each member a --renames mapping names (the RenameMembers
  format: `F:`, `P:` and `E:` IDs with "new") is renamed, so a field renamed
  by hand reads as its new name.

It prints how many changed method bodies are equal after that and, for each
one that is not, the type, the method and a diff of the normalized bodies, for
the reviewer to read. Declarations (fields that changed visibility, the new
accessors, attributes) are not compared here; compare_il.py's own report shows
them. The script reads the dumps only and changes nothing.
"""
import argparse
import difflib
import json
import os
import re
import sys

LABEL = re.compile(r"IL_[0-9a-f]{4,}")
FIELD_OPERAND = re.compile(r"^(ld|st)(s?)fld(a?) (.+?) (\[this\][^\s:]+)::([^\s:(]+)$")
CALL = re.compile(r"^call(?:virt)? Default instance (.+?) (\[this\][^\s:]+)::((?:get|set)_[^\s(]+)\((.*)\)$")


def read_dump(path):
    """Method bodies by (type, method line), with the type of every line."""
    bodies = {}
    current = None
    type_name = None
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            if line.startswith("type "):
                type_name = line.split()[1]
                current = None
            elif line.startswith("  method "):
                current = (type_name, line.strip())
                bodies[current] = []
            elif line.startswith("  ") and not line.startswith("    "):
                current = None
            elif current and line.lstrip().startswith("IL_"):
                bodies[current].append(LABEL.sub("L", line.strip().split(" ", 1)[1]))
    return bodies


def accessor_fields(bodies):
    """Maps `[this]Type::get_X`/`set_X` to the field a trivial accessor reads or writes."""
    fields = {}
    for (type_name, header), body in bodies.items():
        name = re.search(r"::((?:get|set)_[^\s(]+)\(", header)
        if not name:
            continue
        key = f"{type_name}::{name.group(1)}"
        if len(body) == 3 and body[0] == "ldarg.0" and body[2] == "ret":
            match = FIELD_OPERAND.match(body[1])
            if match and match.group(1) == "ld" and not match.group(3):
                fields[key] = (match.group(4), match.group(5), match.group(6))
        elif len(body) == 4 and body[:2] == ["ldarg.0", "ldarg.1"] and body[3] == "ret":
            match = FIELD_OPERAND.match(body[2])
            if match and match.group(1) == "st":
                fields[key] = (match.group(4), match.group(5), match.group(6))
    return fields


def load_renames(paths):
    """Maps (type with '.' for nesting, old member name) to the new name, accessors included."""
    renames = {}
    for path in paths:
        with open(path, encoding="utf-8") as handle:
            for entry in json.load(handle):
                kind, member = entry["member"].split(":", 1)
                type_name, old = member.rsplit(".", 1)
                new = entry["new"]
                if kind == "F":
                    renames[(type_name, old)] = new
                elif kind == "P":
                    renames[(type_name, "get_" + old)] = "get_" + new
                    renames[(type_name, "set_" + old)] = "set_" + new
                elif kind == "E":
                    renames[(type_name, "add_" + old)] = "add_" + new
                    renames[(type_name, "remove_" + old)] = "remove_" + new
    return renames


def rename_base(line, renames):
    if not renames:
        return line

    def replace(match):
        owner = match.group(1)[len("[this]"):].replace("/", ".")
        return match.group(1) + "::" + renames.get((owner, match.group(2)), match.group(2)) + match.group(3)

    return re.sub(r"(\[this\][^\s:]+)::([^\s:(]+)(\(|$)", replace, line)


def inline_accessor(line, fields):
    match = CALL.match(line)
    if match:
        field = fields.get(f"{match.group(2)}::{match.group(3)}")
        if field:
            field_type, owner, name = field
            return f"{'ldfld' if match.group(3).startswith('get_') else 'stfld'} {field_type} {owner}::{name}"
    return line


def compare(base_path, head_path, renames, show):
    base = read_dump(base_path)
    head = read_dump(head_path)
    base_fields = accessor_fields(base)
    fields = accessor_fields(head)
    equal = 0
    different = []
    for key in sorted(set(base) & set(head), key=str):
        if base[key] == head[key]:
            continue
        left = [rename_base(inline_accessor(line, base_fields), renames) for line in base[key]]
        right = [inline_accessor(line, fields) for line in head[key]]
        if left == right:
            equal += 1
        else:
            different.append((key, left, right))
    print(f"  {equal} changed method bodies equal after normalization, {len(different)} still different")
    for (type_name, header), left, right in different[:show]:
        name = re.search(r"::([^\s]+\(.*\))$", header)
        print(f"  {type_name}::{name.group(1) if name else header}")
        for line in difflib.unified_diff(left, right, lineterm="", n=0):
            if not line.startswith(("---", "+++")):
                print("    " + line)
    return len(different)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--work", required=True, help="the --work folder of a compare_il.py run")
    parser.add_argument("--renames", action="append", default=[], help="a RenameMembers mapping of hand renames")
    parser.add_argument("--show", type=int, default=50, help="methods to print per assembly")
    args = parser.parse_args()
    renames = load_renames(args.renames)
    dump = os.path.join(args.work, "dump")
    if not os.path.isdir(dump):
        sys.exit(f"{dump} does not exist: run compare_il.py with --work {args.work} first")
    remaining = 0
    for target in sorted(os.listdir(dump)):
        folder = os.path.join(dump, target)
        for name in sorted(os.listdir(folder)):
            if not name.endswith(".base.il.txt"):
                continue
            base_path = os.path.join(folder, name)
            head_path = base_path[: -len(".base.il.txt")] + ".head.il.txt"
            if not os.path.exists(head_path):
                continue
            with open(base_path, "rb") as left, open(head_path, "rb") as right:
                if left.read() == right.read():
                    continue
            print(f"{target}: {name[: -len('.base.il.txt')]}.dll")
            remaining += compare(base_path, head_path, renames, args.show)
    print(f"{remaining} method bodies differ after normalization.")


if __name__ == "__main__":
    main()
