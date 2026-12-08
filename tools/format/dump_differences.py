#!/usr/bin/env python3
"""Lists every member whose IL dump differs between two builds.

Usage:
  python3 -I tools/format/dump_differences.py WORK

compare_il.py stops at the first difference of each assembly, but keeps both
dumps (`WORK/dump/<configuration>/<assembly>.{base,head}.il.txt`, the base
already changed by --member-moves or --namespace-map when given). A change
that is meant to leave a few differences (H3g-2: the reset method split, the
reflection that finds a moved field) is reviewed with this list: each
configuration and assembly, then each type or method that has a differing
line, with the number of lines. Nothing else may be listed.

The dumps are the proof's own line format (IlProof): a `type` line opens a
type, a `  method` line one of its methods; fields and properties belong to
their type.
"""

import difflib
import os
import sys


def owners(lines):
    """The member each dump line belongs to: `Type` or `Type :: method`."""
    owner, result = "", []
    type_name = ""
    for line in lines:
        if line.startswith("type "):
            type_name = line.split()[1]
            owner = type_name
        elif line.startswith("  method "):
            owner = f"{type_name} :: {line.strip()}"
        elif line.startswith("  ") and not line.startswith("   "):
            owner = type_name
        result.append(owner)
    return result


def differences(base_lines, head_lines):
    """{member: number of differing lines}, in dump order of first appearance."""
    base_owner, head_owner = owners(base_lines), owners(head_lines)
    found = {}
    matcher = difflib.SequenceMatcher(None, base_lines, head_lines, autojunk=False)
    for tag, i1, i2, j1, j2 in matcher.get_opcodes():
        if tag == "equal":
            continue
        for owner in base_owner[i1:i2] + head_owner[j1:j2]:
            found[owner] = found.get(owner, 0) + 1
    return found


def main(argv):
    if len(argv) != 1:
        print(__doc__.strip().splitlines()[2].strip(), file=sys.stderr)
        return 2
    dump = os.path.join(argv[0], "dump")
    if not os.path.isdir(dump):
        print(f"{dump}: no dumps; run compare_il.py with --work {argv[0]} first", file=sys.stderr)
        return 2
    total = 0
    for configuration in sorted(os.listdir(dump)):
        folder = os.path.join(dump, configuration)
        for name in sorted(n for n in os.listdir(folder) if n.endswith(".base.il.txt")):
            assembly = name[:-len(".base.il.txt")]
            head = os.path.join(folder, assembly + ".head.il.txt")
            with open(os.path.join(folder, name), encoding="utf-8") as a, open(head, encoding="utf-8") as b:
                found = differences(a.read().split("\n"), b.read().split("\n"))
            for owner, count in found.items():
                print(f"{configuration}: {assembly}: {owner} ({count} lines)")
            total += len(found)
    print(f"{total} differing members.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
