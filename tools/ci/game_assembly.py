"""The game's own assembly, by name, before and after the H4d assembly split.

Until the split, Unity compiles the game into its predefined Assembly-CSharp;
after it, into RiseAndSwine.Game (.agents/notes/proposed/architecture/
2026-12-05-assembly-split.md). The tools that read Unity's compiler inputs
(compile-check.py, snapshot_inputs.py, compare_il.py) take the game's
response file as their anchor, and must keep working on either side of the
split: the integration worktree checks trees from both sides in turn.

A Bee DAG folder keeps the response file of an assembly Unity no longer
compiles, so where both names have one, the DAG's input data
(Library/Bee/<dag>-inputdata.json, which Unity writes each time it plans
that DAG) says which one Unity compiles now. Modification times cannot:
Bee rewrites a response file only when its text changes, so after the
worktree goes back to a tree it had compiled before, the current file can
be the older one. A compile-input snapshot has no input data, but it keeps
only the current assemblies' response files, so there the newer file is
taken. A DAG's dag.json lists only the assemblies it compiles now too
(game_name).
"""

import json
import os

# The new name first: game_name prefers it when a list somehow has both.
GAME_ASSEMBLIES = ("RiseAndSwine.Game", "Assembly-CSharp")


def compiled_assemblies(dag_dir):
    """The assemblies a Bee DAG folder's input data says Unity compiles, or None without one."""
    dag_dir = os.path.normpath(dag_dir)
    name, extension = os.path.splitext(os.path.basename(dag_dir))
    path = os.path.join(os.path.dirname(os.path.dirname(dag_dir)), f"{name}-inputdata.json")
    if extension != ".dag" or not os.path.isfile(path):
        return None
    try:
        with open(path, encoding="utf-8-sig") as f:
            data = json.load(f)
        return {assembly["Name"] for assembly in data["ScriptCompilationBuildProgram.Data.ScriptCompilationData"]["Assemblies"]}
    except (OSError, ValueError, KeyError, TypeError) as error:
        # A new Unity version may change the format; fail rather than guess.
        raise ValueError(f"{path}: cannot read the assemblies Unity compiles ({error!r})") from error


def game_rsp(dag_dir):
    """The game's response file in a DAG folder, or None."""
    found = {name: path for name, path in ((name, os.path.join(dag_dir, f"{name}.rsp")) for name in GAME_ASSEMBLIES) if os.path.isfile(path)}
    if len(found) > 1:
        compiled = compiled_assemblies(dag_dir)
        if compiled is not None:
            return found.get(game_name(compiled))
    return max(found.values(), key=os.path.getmtime, default=None)


def game_name(assemblies):
    """The game's assembly among the names a DAG compiles, or None."""
    return next((name for name in GAME_ASSEMBLIES if name in assemblies), None)
