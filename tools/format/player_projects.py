#!/usr/bin/env python3
"""Prints the player configurations compare_il.py builds, for RenameMembers.

Usage:
  python3 -I tools/format/player_projects.py --project SNAPSHOT [--player-dag 200000P] [--player-define-sets]

The same configurations as `compare_il.py --player-dag DAG [--player-define-sets]`
(macOS IL2CPP, iOS IL2CPP and the macOS IL2CPP player once more for each
define set a build script adds), as JSON: for each, its name, its defines and
the Editor response files (by assembly name) that a player of it compiles.
RenameMembers compiles those assemblies again with those defines, so that its
guards see the code a player compiles and the Editor does not (`#if
!UNITY_EDITOR`). The logic is compare_il.py's own, imported, not copied.
"""
import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import compare_il  # noqa: E402


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--project", required=True, help="compile-input snapshot or Unity checkout")
    parser.add_argument("--player-dag", default="200000P")
    parser.add_argument("--player-define-sets", action="store_true")
    args = parser.parse_args()
    project = os.path.abspath(args.project)
    # compare_il.py reads the define sets from the compared revisions (a head
    # may add one), and this tool checks the checkout: read them from HEAD, as
    # it does for the asmdefs.
    define_sets = compare_il.player_define_sets("HEAD") if args.player_define_sets else ()
    players = compare_il.player_defines(project, args.player_dag, define_sets)
    definitions = compare_il.asmdefs("HEAD")
    dag = os.path.join(project, "Library", "Bee", "artifacts", "200b0aE.dag")
    names = sorted(f[:-len(".rsp")] for f in os.listdir(dag) if f.endswith(".rsp") and not f.endswith(".mvfrm.rsp"))
    configurations = []
    for name, defines in players.items():
        platform = compare_il.player_platform(name)
        configurations.append({
            "name": name,
            "defines": defines,
            "assemblies": [a for a in names if compare_il.in_player(a, platform, defines, definitions)],
        })
    json.dump({"configurations": configurations}, sys.stdout, indent=1)
    print()


if __name__ == "__main__":
    main()
