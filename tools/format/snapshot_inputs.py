#!/usr/bin/env python3
"""Snapshots of Unity's compiler inputs, so the format tools need no live Unity checkout.

Usage:
  python3 -I tools/format/snapshot_inputs.py refresh [--unity-project DIR] [--rev REV] [--unity PATH]
  python3 -I tools/format/snapshot_inputs.py create [--unity-project DIR] [--rev REV]
  python3 -I tools/format/snapshot_inputs.py find [--rev REV]
  python3 -I tools/format/snapshot_inputs.py list
  python3 -I tools/format/snapshot_inputs.py prune [--keep N]

`refresh` is the one command to run when a tool says the snapshot is stale: it
checks that DIR is a clean checkout at REV, runs DIR's Unity Editor in
batchmode (`-quit`, no window) to rebuild the Bee DAG, and then makes the
snapshot. Check the revision out in your own worktree first; refresh never
checks out and never opens a window.

`create` copies what run_format.py, compare_il.py, SourceProof and
RenameLocals read from a Unity checkout (normally the integration worktree,
which is only read) into the store, `~/rs-logs/compile-inputs` or
$RS_COMPILE_INPUTS: the Bee response files of the Editor DAG for every
assembly that compiles files under Assets/, the matching `csc` command lines
from its dag.json, the define set of the player DAG's game assembly
(Assembly-CSharp, or RiseAndSwine.Game after the H4d split), and
every file those response files name (references, analyzers, source
generators, additional files), with the paths in the copied response files
pointing at the copies. Source files are not copied: they come from the
checkout being worked on. The snapshot keeps the layout of a Unity project
(`Library/Bee/...`), so a tool given `--inputs SNAPSHOT` reads it like one.

A snapshot is named after the Git trees of Assets, Packages and
ProjectSettings at REV (default HEAD). `create` refuses unless the Unity
checkout has those same trees with no local changes in them (Disable Unity
Audio, which local-unity-check.sh turns on there, aside), and its Editor
DAG compiles exactly the tracked C# files under Assets at REV; the Editor
must have recompiled after the checkout moved there, which this cannot see.

The tools find a snapshot by itself when none is given: the one for the
first commit on HEAD's first-parent history (or the revision they compare)
whose trees have one. `find` prints it. `prune` keeps the newest N (default
5). A snapshot is about 80 MB, most of it Unity's own assemblies.

The C# compiler itself is not copied: compare_il.py runs the `csc` of the
Unity install recorded in the snapshot (`manifest.json`, `unity`).
"""
import argparse
import hashlib
import json
import os
import shlex
import shutil
import subprocess
import sys
import time

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "tools", "ci"))

import unity_audio  # noqa: E402
from game_assembly import game_rsp  # noqa: E402

EDITOR_DAG = "200b0aE"
PLAYER_DAG = "200000P"
TREES = ("Assets", "Packages", "ProjectSettings")
PATH_OPTIONS = ("r", "reference", "analyzer", "additionalfile", "ruleset", "analyzerconfig")
DEFAULT_PROJECT = os.path.expanduser("~/rise-and-swine-int")
HISTORY = 200


def store():
    return os.path.expanduser(os.environ.get("RS_COMPILE_INPUTS", "~/rs-logs/compile-inputs"))


def git(*args, cwd=ROOT):
    return subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True, check=True).stdout


def trees(rev, cwd=ROOT):
    shas = git("rev-parse", *[f"{rev}:{t}" for t in TREES], cwd=cwd).split()
    return dict(zip(TREES, shas))


def local_changes(unity_project):
    """git status lines under TREES, except Disable Unity Audio.

    local-unity-check.sh leaves the integration worktree with that one key
    turned on (unity_audio.py), and it must stay on while the Editor runs.
    It changes nothing the compiler reads, so the change is let through when
    the file is exactly HEAD's with that key set to 1, and nothing else."""
    lines = git("status", "--porcelain", "--", *TREES, cwd=unity_project).splitlines()
    audio = f" M {unity_audio.SETTINGS}"
    if audio in lines:
        committed = subprocess.run(["git", "show", f"HEAD:{unity_audio.SETTINGS}"], cwd=unity_project,
                                   capture_output=True, check=True).stdout.decode("utf-8")
        with open(os.path.join(unity_project, unity_audio.SETTINGS), "rb") as f:
            current = f.read().decode("utf-8")
        try:
            if current == unity_audio.disabled_text(committed) != committed:
                lines.remove(audio)
        except unity_audio.AudioSettingsError:
            pass
    return "\n".join(lines).strip()


def key_of(tree_shas):
    text = "".join(f"{t} {tree_shas[t]}\n" for t in TREES)
    return hashlib.sha1(text.encode()).hexdigest()


def find(revs=(), history_of="HEAD"):
    """The snapshot for the first of revs, then of history_of's first-parent history, that has one."""
    base = store()
    if not os.path.isdir(base):
        return None
    candidates = list(revs)
    if history_of:
        candidates += git("rev-list", "--first-parent", "-n", str(HISTORY), history_of).split()
    for rev in candidates:
        try:
            path = os.path.join(base, key_of(trees(rev)))
        except subprocess.CalledProcessError:
            continue
        if os.path.isfile(os.path.join(path, "manifest.json")):
            return path
    return None


def resolve(inputs, unity_project, revs=()):
    """The Unity project directory a tool reads: --inputs, else --unity-project, else a snapshot, else the live worktree."""
    if inputs:
        if not os.path.isfile(os.path.join(inputs, "manifest.json")):
            sys.exit(f"{inputs} is not a compile-input snapshot (no manifest.json)")
        return os.path.abspath(inputs)
    if unity_project:
        return os.path.abspath(unity_project)
    found = find(revs)
    if found:
        print(f"Using the compile-input snapshot {found}", file=sys.stderr, flush=True)
        return found
    print(f"No compile-input snapshot for this checkout; reading the live Unity checkout {DEFAULT_PROJECT}",
          file=sys.stderr, flush=True)
    return DEFAULT_PROJECT


def read_rsp(path):
    with open(path, encoding="utf-8-sig") as f:
        return [arg for line in f if line.strip() for arg in shlex.split(line)]


def is_source(arg):
    return not arg.startswith(("-", "/")) and arg.endswith(".cs")


def create(unity_project, rev):
    unity_project = os.path.abspath(unity_project)
    wanted = trees(rev)
    have = trees("HEAD", cwd=unity_project)
    if have != wanted:
        sys.exit(f"{unity_project} is not at {rev}'s Assets, Packages and ProjectSettings")
    dirty = local_changes(unity_project)
    if dirty:
        sys.exit(f"{unity_project} has local changes under {', '.join(TREES)}:\n{dirty}")

    dag_dir = os.path.join(unity_project, "Library", "Bee", "artifacts", EDITOR_DAG + ".dag")
    with open(os.path.join(unity_project, "Library", "Bee", EDITOR_DAG + ".dag.json"), encoding="utf-8") as f:
        nodes = json.load(f)["Nodes"]
    prefix = f"Csc Library/Bee/artifacts/{EDITOR_DAG}.dag/"
    csc = {n["Annotation"][len(prefix):].split(".dll")[0]: n for n in nodes if n.get("Annotation", "").startswith(prefix)}

    tracked = {p for p in git("ls-tree", "-r", "--name-only", rev, "--", "Assets").splitlines() if p.endswith(".cs")}
    assemblies = {}
    for name in sorted(csc):
        args = read_rsp(os.path.join(dag_dir, name + ".rsp"))
        sources = [a for a in args if is_source(a)]
        if any(s.startswith("Assets/") for s in sources):
            assemblies[name] = args
    compiled = {a for args in assemblies.values() for a in args if is_source(a)}
    if compiled != tracked:
        extra, missing = sorted(compiled - tracked), sorted(tracked - compiled)
        sys.exit(f"the Editor DAG of {unity_project} does not compile {rev}'s files; let Unity recompile there.\n"
                 f"  compiled but not tracked: {extra[:5]}\n  tracked but not compiled: {missing[:5]}")

    key = key_of(wanted)
    target = os.path.join(store(), key)
    if os.path.isdir(target):
        print(f"{target} exists already.")
        return target
    temporary = target + ".partial"
    shutil.rmtree(temporary, ignore_errors=True)
    copied = {}

    def copy(path):
        absolute = path if os.path.isabs(path) else os.path.join(unity_project, path)
        if absolute not in copied:
            relative = os.path.relpath(absolute, unity_project)
            inside = not relative.startswith("..")
            destination = os.path.join(temporary, "files", "project" if inside else "abs",
                                       relative if inside else absolute.lstrip(os.sep))
            os.makedirs(os.path.dirname(destination), exist_ok=True)
            shutil.copy2(absolute, destination)
            copied[absolute] = os.path.join(target, os.path.relpath(destination, temporary))
        return copied[absolute]

    out_dag = os.path.join(temporary, "Library", "Bee", "artifacts", EDITOR_DAG + ".dag")
    os.makedirs(out_dag)
    for name, args in assemblies.items():
        lines = []
        for arg in args:
            option, sep, value = arg.partition(":")
            if sep and option.lstrip("-/").lower() in PATH_OPTIONS:
                lines.append(f'{option}:"{copy(value)}"')
            elif is_source(arg):
                lines.append(f'"{arg}"')
            elif sep and option.lstrip("-/").lower() in ("out", "refout"):
                lines.append(f'{option}:"{value}"')
            else:
                lines.append(arg)
        with open(os.path.join(out_dag, name + ".rsp"), "w", encoding="utf-8") as f:
            f.write("\n".join(lines) + "\n")
        for arg in shlex.split(csc[name]["Action"]):
            if arg.startswith("@") and not arg.endswith(".rsp"):
                source = arg[1:] if os.path.isabs(arg[1:]) else os.path.join(unity_project, arg[1:])
                shutil.copy2(source, os.path.join(out_dag, os.path.basename(source)))
    with open(os.path.join(temporary, "Library", "Bee", EDITOR_DAG + ".dag.json"), "w", encoding="utf-8") as f:
        json.dump({"Nodes": [csc[name] for name in assemblies]}, f, indent=1)

    player = game_rsp(os.path.join(unity_project, "Library", "Bee", "artifacts", PLAYER_DAG + ".dag"))
    if player:
        out_player = os.path.join(temporary, "Library", "Bee", "artifacts", PLAYER_DAG + ".dag")
        os.makedirs(out_player)
        with open(os.path.join(out_player, os.path.basename(player)), "w", encoding="utf-8") as f:
            f.write("".join(a + "\n" for a in read_rsp(player) if a.lstrip("-/").lower().startswith(("define:", "d:"))))

    # The compiler is not copied; record which one the command lines run.
    unity = sorted({shlex.split(csc[name]["Action"])[0] for name in assemblies})
    size = sum(os.path.getsize(os.path.join(d, f)) for d, _, fs in os.walk(temporary) for f in fs)
    manifest = {
        "key": key, "rev": git("rev-parse", rev).strip(), "trees": wanted,
        "created": time.strftime("%Y-%m-%dT%H:%M:%S%z"), "source": unity_project,
        "editor_dag": EDITOR_DAG, "player_dag": PLAYER_DAG if player else None,
        "assemblies": sorted(assemblies), "files": len(copied), "bytes": size, "unity": unity,
    }
    with open(os.path.join(temporary, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=1)
    os.replace(temporary, target)
    print(f"{target}: {len(assemblies)} assemblies, {len(copied)} files, {size / 1e6:.0f} MB")
    return target


def snapshots():
    base = store()
    if not os.path.isdir(base):
        return []
    found = []
    for name in os.listdir(base):
        manifest = os.path.join(base, name, "manifest.json")
        if os.path.isfile(manifest):
            with open(manifest, encoding="utf-8") as f:
                found.append((os.path.getmtime(manifest), os.path.join(base, name), json.load(f)))
    return sorted(found, reverse=True)


def unity_editor(project, override):
    if override:
        return override
    if os.environ.get("UNITY_EDITOR"):
        return os.environ["UNITY_EDITOR"]
    version_file = os.path.join(project, "ProjectSettings", "ProjectVersion.txt")
    if not os.path.isfile(version_file):
        sys.exit(f"{project} has no ProjectSettings/ProjectVersion.txt; pass --unity PATH")
    version = None
    with open(version_file, encoding="utf-8") as f:
        for line in f:
            if line.startswith("m_EditorVersion:"):
                version = line.split(":", 1)[1].strip()
    if not version:
        sys.exit(f"{version_file} has no m_EditorVersion; pass --unity PATH")
    for root in ("/Applications/Unity/Hub/Editor", os.path.expanduser("~/Applications/Unity/Hub/Editor")):
        editor = os.path.join(root, version, "Unity.app", "Contents", "MacOS", "Unity")
        if os.path.isfile(editor):
            return editor
    sys.exit(f"No Unity {version} at the Hub editor folders; pass --unity PATH")


def refresh(unity_project, rev, unity):
    unity_project = os.path.abspath(unity_project)
    wanted = trees(rev)
    have = trees("HEAD", cwd=unity_project)
    if have != wanted:
        sys.exit(f"{unity_project} is not at {rev}: check it out there first (refresh never checks out)")
    dirty = local_changes(unity_project)
    if dirty:
        sys.exit(f"{unity_project} has local changes under {', '.join(TREES)}:\n{dirty}")
    key = key_of(wanted)
    target = os.path.join(store(), key)
    if os.path.isfile(os.path.join(target, "manifest.json")):
        print(f"{target} exists already.")
        return target
    editor = unity_editor(unity_project, unity)
    print(f"Compiling {unity_project} with {editor} (batchmode, no window)", flush=True)
    log = os.path.join(unity_project, "Editor.log")
    subprocess.run([editor, "-batchmode", "-quit", "-projectPath", unity_project, "-logFile", log], check=True)
    target = create(unity_project, rev)
    with open(os.path.join(target, "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)
    if not manifest.get("player_dag"):
        print("Note: this worktree has not built a player, so the snapshot has Editor inputs only; "
              "compare_il.py --player-dag needs a snapshot made after a player build.", file=sys.stderr)
    return target


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    commands = parser.add_subparsers(dest="command", required=True)
    refresh_parser = commands.add_parser("refresh")
    refresh_parser.add_argument("--unity-project", default=DEFAULT_PROJECT)
    refresh_parser.add_argument("--rev", default="origin/main")
    refresh_parser.add_argument("--unity", help="Unity Editor binary (default: UNITY_EDITOR or the Hub install for ProjectVersion.txt)")
    create_parser = commands.add_parser("create")
    create_parser.add_argument("--unity-project", default=DEFAULT_PROJECT)
    create_parser.add_argument("--rev", default="HEAD")
    find_parser = commands.add_parser("find")
    find_parser.add_argument("--rev", default="HEAD")
    commands.add_parser("list")
    prune_parser = commands.add_parser("prune")
    prune_parser.add_argument("--keep", type=int, default=5)
    args = parser.parse_args()
    if args.command == "refresh":
        refresh(args.unity_project, args.rev, args.unity)
    elif args.command == "create":
        create(args.unity_project, args.rev)
    elif args.command == "find":
        found = find((), args.rev)
        if not found:
            print(f"No compile-input snapshot for {args.rev} or its first-parent history in {store()}", file=sys.stderr)
            return 1
        print(found)
    elif args.command == "list":
        for _, path, manifest in snapshots():
            print(f"{path}  rev {manifest['rev'][:8]}  {manifest['created']}  {manifest['bytes'] / 1e6:.0f} MB")
    else:
        for _, path, _ in snapshots()[args.keep:]:
            shutil.rmtree(path)
            print(f"removed {path}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
