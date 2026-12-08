"""The game's own assembly, by name, before and after the H4d assembly split.

Until the split, Unity compiles the game into its predefined Assembly-CSharp;
after it, into RiseAndSwine.Game (.agents/notes/proposed/architecture/
2026-12-05-assembly-split.md). The tools that read Unity's compiler inputs
(compile-check.py, snapshot_inputs.py, compare_il.py) take the game's
response file as their anchor, and must keep working on either side of the
split: the integration worktree checks trees from both sides in turn.

A Bee DAG folder keeps the response file of an assembly Unity no longer
compiles, so where both names have one, the one Unity wrote last is the
game's. A DAG's dag.json lists only the assemblies it compiles now
(game_name).
"""

import os

# The new name first: game_name prefers it when a list somehow has both.
GAME_ASSEMBLIES = ("RiseAndSwine.Game", "Assembly-CSharp")


def game_rsp(dag_dir):
    """The game's response file in a DAG folder (the newest of the names), or None."""
    found = [path for path in (os.path.join(dag_dir, f"{name}.rsp") for name in GAME_ASSEMBLIES) if os.path.isfile(path)]
    return max(found, key=os.path.getmtime, default=None)


def game_name(assemblies):
    """The game's assembly among the names a DAG compiles, or None."""
    return next((name for name in GAME_ASSEMBLIES if name in assemblies), None)
