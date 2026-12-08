#!/usr/bin/env python3
"""Compiles two revisions with Unity's own compiler inputs and compares the IL.

Usage:
  python3 -I tools/format/compare_il.py [--inputs SNAPSHOT | --unity-project DIR] [--dag 200b0aE] \
      [--player-dag 200000P] [--local-names] [--generated-names] [--member-renames JSON] [--namespace-map JSON] \
      [--paths TYPE::METHOD ...] [--added PATH=ASSEMBLY ...] [--partial-split | --member-moves JSON] \
      --base REV --head REV --work DIR

For each first-party assembly in a Bee DAG (`200b0aE` is the Editor), the
script runs the exact `csc` command Bee ran (from `Library/Bee/<dag>.dag.json`
in a compile-input snapshot, by default the one for --base or --head
(snapshot_inputs.py), or in the live Unity checkout DIR, which is only read) on a copy of the response file
whose outputs go to WORK. Both revisions are exported in turn to the same
folder and compiled there, so source paths are equal too: Unity's MonoScript
source generator compiles absolute source paths into every assembly. `/shared`
is dropped so no compiler server is left running. Analyzers, source
generators and engine and package references stay those of the Unity
checkout, the same for both builds; a reference to another assembly this
script builds is replaced by the one it just built from the same revision and
configuration (assemblies are built in reference order), so a change in one
assembly that makes a call in another bind differently is compiled as it
would be. Then `SourceProof il` compares each pair of assemblies.

The release players use IL2CPP on macOS and iOS (MacReleaseBuild,
IosReleaseBuild), and Unity has no compiler inputs for them until a player is
built; the player DAG in the Unity checkout, if any, is only as current as the
last player build and may be a Mono build. With --player-dag, the player
assemblies (the game's and every asmdef a macOS or iOS player includes) are
built two more times from the Editor's inputs with the define set of that
DAG's response file of the game's assembly (Assembly-CSharp, or
RiseAndSwine.Game after the H4d split), which must be a macOS player's, edited
into the release configurations: `macos-il2cpp` (ENABLE_IL2CPP instead of
ENABLE_MONO) and `ios-il2cpp` (also iOS instead of standalone macOS platform
symbols). The script prints every symbol the sources test with `#if` and its
value in each configuration: only those symbols can change what compiles, and
the table is how to check the edited define sets are right for them. The
player configurations use the Editor's references.

With --namespace-map (the map NamespacePass apply --map writes), the head is
the namespace pass: its sources are the base's with each moved file at its new
path, sorted by path as Unity sorts them, and SourceProof compares the base
under the new type names (IlNamespaces).

The head may add C# files the DAG cannot compile yet. Each belongs to the
assembly Unity would compile it into: the nearest folder above it with an
.asmdef names it, and a file under no .asmdef goes to Assembly-CSharp, with
-Editor for a file under an Editor folder and -firstpass for one under
Assets/Plugins, Assets/Standard Assets or Assets/Pro Standard Assets (Unity's
folder rules). The head build of that assembly compiles the file too, in
every configuration that has the assembly, in Unity's source order. With
--added PATH=ASSEMBLY (repeatable), the head adds exactly the files named,
and ASSEMBLY must be the one inferred: it is an assertion, so a mistake fails
instead of compiling the file elsewhere. The base must not have the file and
the head must, and nothing else about the DAG's file list may differ.

With --partial-split (a class split into partial files, H3g) or
--member-moves (members moved to other types), every C# file the head adds is
added that way without --added, and SourceProof compares the builds as a
layout change (IlLayout, IlMoves). A layout change only adds files: a head
that deletes a C# file, changes or deletes a script's .meta, or gives a new
script .meta an execution order, is refused.
"""
import argparse
import json
import os
import shlex
import shutil
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import first_party_files  # noqa: E402
import snapshot_inputs  # noqa: E402
from game_assembly import game_name, game_rsp  # noqa: E402
from run_format import PROOF_DLL, PROOF_PROJECT, find_dotnet  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
PATH_OPTIONS = ("r", "reference", "analyzer", "additionalfile", "ruleset", "analyzerconfig", "keyfile", "win32res", "resource", "link")


def read_rsp(path):
    with open(path, encoding="utf-8-sig") as f:
        return [arg for line in f if line.strip() for arg in shlex.split(line)]


def is_source(arg):
    return not arg.startswith(("-", "/")) and arg.endswith(".cs")


def csc_nodes(unity_project, dag):
    with open(os.path.join(unity_project, "Library", "Bee", dag + ".dag.json"), encoding="utf-8") as f:
        nodes = json.load(f)["Nodes"]
    found = {}
    prefix = f"Csc Library/Bee/artifacts/{dag}.dag/"
    for node in nodes:
        annotation = node.get("Annotation", "")
        if annotation.startswith(prefix):
            name = annotation[len(prefix):].split(".dll")[0]
            found[name] = node
    return found


def assembly_of(path):
    """The assembly name of a reference path: X for X.dll or X.ref.dll."""
    name = os.path.basename(path.strip('"'))
    return name[:-len(".ref.dll")] if name.endswith(".ref.dll") else os.path.splitext(name)[0]


def rewrite_rsp(args, unity_project, out_dir, sources, built=None):
    """The response file with outputs in out_dir and references to the assemblies in built
    (name -> path) replaced by those builds."""
    lines = []
    for arg in args:
        if is_source(arg):
            continue
        key, sep, value = arg.partition(":")
        option = key.lstrip("-/").lower()
        if sep and option in ("out", "refout"):
            value = os.path.join(out_dir, os.path.basename(value))
        elif sep and option in ("r", "reference") and built and assembly_of(value) in built:
            value = built[assembly_of(value)]
        elif sep and option in PATH_OPTIONS and not os.path.isabs(value):
            value = os.path.join(unity_project, value)
        lines.append(f'{key}:"{value}"' if sep and option in PATH_OPTIONS + ("out", "refout") else arg)
    lines += [f'"{s}"' for s in sources]
    return "\n".join(lines) + "\n"


def is_define(arg):
    return arg.lstrip("-/").lower().startswith(("define:", "d:"))


def define_value(arg):
    return arg.partition(":")[2].strip('"')


def rsp_path(unity_project, dag, name):
    return os.path.join(unity_project, "Library", "Bee", "artifacts", dag + ".dag", name + ".rsp")


# The release players (Assets/Editor/MacReleaseBuild.cs, IosReleaseBuild.cs)
# use IL2CPP. Each configuration edits the macOS player's define set:
# (asmdef platform name, defines removed, defines added).
STANDALONE = {"UNITY_STANDALONE", "UNITY_STANDALONE_OSX", "PLATFORM_STANDALONE", "PLATFORM_STANDALONE_OSX",
              "PLATFORM_SUPPORTS_MONO", "ENABLE_CLUSTER_SYNC", "ENABLE_CLUSTERINPUT"}
PLAYERS = {
    "macos-il2cpp": ("macOSStandalone", {"ENABLE_MONO"}, ["ENABLE_IL2CPP"]),
    "ios-il2cpp": ("iOS", {"ENABLE_MONO"} | STANDALONE, ["ENABLE_IL2CPP", "UNITY_IOS", "UNITY_IPHONE", "PLATFORM_IOS"]),
}


def player_defines(unity_project, player_dag):
    """Each player configuration's defines, from the player DAG's response file of the game's assembly."""
    dag = os.path.join(unity_project, "Library", "Bee", "artifacts", player_dag + ".dag")
    path = game_rsp(dag)
    if not path:
        sys.exit(
            f"compare_il.py: this compile-input snapshot has no player DAG ({dag} has no response file of the game's assembly). "
            "Run a player build in the worktree, then "
            "python3 -I tools/format/snapshot_inputs.py refresh --unity-project <worktree> --rev <rev>; "
            "or omit --player-dag for an Editor-only comparison.")
    defines = [define_value(a) for a in read_rsp(path) if is_define(a)]
    if "UNITY_STANDALONE_OSX" not in defines or any(d.startswith("UNITY_EDITOR") for d in defines):
        sys.exit(f"compare_il.py: {path} is not a macOS player build")
    configurations = {}
    for name, (_, removed, added) in PLAYERS.items():
        kept = [d for d in defines if d not in removed and d != "ENABLE_IL2CPP"]
        configurations[name] = kept + [d for d in added if d not in kept]
    return configurations


def asmdefs():
    """name -> asmdef JSON for every tracked asmdef."""
    listed = subprocess.run(["git", "ls-files", "-z", "--", "*.asmdef"], cwd=ROOT,
                            capture_output=True, check=True).stdout.decode("utf-8")
    found = {}
    for path in (p for p in listed.split("\0") if p):
        with open(os.path.join(ROOT, path), encoding="utf-8-sig") as f:
            data = json.load(f)
        found[data["name"]] = data
    return found


def in_player(name, platform, defines, definitions):
    """Whether Unity compiles the assembly into a player for this platform."""
    if name == "Assembly-CSharp":
        return True
    data = definitions.get(name)
    if data is None:
        return False
    if "TestAssemblies" in (data.get("optionalUnityReferences") or []):
        return False
    include = data.get("includePlatforms") or []
    if include and platform not in include or platform in (data.get("excludePlatforms") or []):
        return False
    for constraint in data.get("defineConstraints") or []:
        wanted = not constraint.startswith("!")
        if (constraint.lstrip("!") in defines) != wanted:
            return False
    return True


def load_moves(path):
    """old path -> new path from a NamespacePass map, or {}."""
    if not path:
        return {}
    with open(path, encoding="utf-8") as f:
        return {m["old"]: m["new"] for m in json.load(f)["files"]}


def moved(sources, moves):
    """The sources after the moves, sorted by path as Bee sorts them."""
    return sorted((moves.get(s, s) for s in sources), key=lambda s: s.encode("utf-8"))


def git_lines(*args):
    return subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True, check=True).stdout.splitlines()


def git_text(rev, path):
    return subprocess.run(["git", "show", f"{rev}:{path}"], cwd=ROOT, capture_output=True, check=True).stdout.decode("utf-8-sig")


FIRSTPASS_FOLDERS = ("Plugins", "Standard Assets", "Pro Standard Assets")


def unity_assembly(path, asmdef_folders):
    """The assembly Unity compiles a C# file into.

    asmdef_folders: folder -> the name of the .asmdef in it. The nearest
    folder above the file with one names the assembly; otherwise Unity's
    folder rules: Assembly-CSharp, -Editor under an Editor folder, -firstpass
    under Assets/Plugins, Assets/Standard Assets or Assets/Pro Standard Assets."""
    folder = os.path.dirname(path)
    while folder:
        if folder in asmdef_folders:
            return asmdef_folders[folder]
        folder = os.path.dirname(folder)
    parts = path.split("/")[:-1]
    editor = "Editor" in parts
    firstpass = len(parts) > 1 and parts[0] == "Assets" and parts[1] in FIRSTPASS_FOLDERS
    return "Assembly-CSharp" + ("-Editor" if editor else "") + ("-firstpass" if firstpass else "")


def asmdef_folders(rev):
    """folder -> asmdef name at a revision. An .asmref would put its folder in
    another asmdef's assembly; the game has none, so one is refused rather
    than guessed."""
    folders = {}
    for path in git_lines("ls-tree", "-r", "--name-only", rev, "--", "Assets"):
        if path.endswith(".asmref"):
            sys.exit(f"compare_il.py: {path}: .asmref folders are not supported when inferring the assembly of a new file")
        if path.endswith(".asmdef"):
            folders[os.path.dirname(path)] = json.loads(git_text(rev, path))["name"]
    return folders


def layout_refusals(changes, read=None):
    """What a layout change may not do, from `git diff --name-status --no-renames` rows.

    It only adds C# files and their new .meta files: a deleted script, or a
    script .meta that changed or went away, is refused. A script's .meta holds
    the GUID prefabs and scenes bind the component by and its execution order
    (LevelManager.cs.meta sets -190), which no IL comparison sees. read(path)
    returns a new file's text: a new script .meta must keep the default
    execution order, since a part file's MonoScript may carry the type too."""
    refused = []
    for status, path in changes:
        if status == "A" and path.endswith(".cs.meta") and read is not None:
            orders = [line.split(":", 1)[1].strip() for line in read(path).splitlines()
                      if line.strip().startswith("executionOrder:")]
            if orders != ["0"]:
                refused.append(f"a new script .meta keeps the default execution order 0, but {path} has {orders or 'none'}")
    deleted = sorted(path for status, path in changes if status == "D" and path.endswith(".cs"))
    if deleted:
        refused.append("a layout change only adds C# files, but the head deletes " + ", ".join(deleted))
    metas = sorted(path for status, path in changes if status != "A" and path.endswith(".cs.meta"))
    if metas:
        refused.append("a layout change keeps every existing script .meta (its GUID binds the component, it sets the "
                       "execution order), but the head changes " + ", ".join(metas))
    return refused


def resolve_added(values, new_files, folders, layout):
    """(assembly -> [path], problems) for the C# files the head adds.

    values: the --added PATH=ASSEMBLY arguments; new_files: the C# files the
    head adds; folders: asmdef_folders of the head. Every file is compiled
    into the assembly Unity would compile it into (unity_assembly); an
    --added assembly is an assertion that must agree. A layout change adds
    every new file, any other comparison only the ones --added names."""
    problems = []
    named = []
    for value in values:
        path, sep, assembly = value.partition("=")
        if not sep or not path.endswith(".cs") or not assembly:
            problems.append(f"--added {value}: expected PATH.cs=ASSEMBLY")
            continue
        if path not in new_files:
            problems.append(f"--added {path}: the head does not add it (the base has it, or the head does not)")
            continue
        inferred = unity_assembly(path, folders)
        if inferred != assembly:
            problems.append(f"--added {path}={assembly}: Unity compiles it into {inferred} (the nearest .asmdef, or the folder rules)")
            continue
        named.append(path)
    added = {}
    for path in sorted(set(new_files) if layout else set(named)):
        added.setdefault(unity_assembly(path, folders), []).append(path)
    return added, problems


def new_files(base, head, values, layout):
    """assembly -> [path] of the C# files the head adds that the head build compiles (resolve_added)."""
    changes = [line.split("\t") for line in git_lines("diff", "--name-status", "--no-renames", base, head, "--", "Assets")]
    if layout:
        refused = layout_refusals(changes, lambda path: git_text(head, path))
        if refused:
            sys.exit("compare_il.py: " + "; ".join(refused))
    added, problems = resolve_added(values, [path for status, path in changes if status == "A" and path.endswith(".cs")],
                                    asmdef_folders(head), layout)
    if problems:
        sys.exit("compare_il.py: " + "; ".join(problems))
    return added


def check_snapshot(snapshot, revs, moves=None, added=()):
    """Explain a stale snapshot before csc fails with a wall of missing types."""
    if not os.path.isfile(os.path.join(snapshot, "manifest.json")):
        return
    dag = os.path.join(snapshot, "Library", "Bee", "artifacts", "200b0aE.dag")
    sources = set()
    for name in os.listdir(dag):
        if name.endswith(".rsp"):
            for arg in read_rsp(os.path.join(dag, name)):
                if not arg.startswith(("-", "/")) and arg.endswith(".cs"):
                    sources.add(arg)
                    if moves and arg in moves:
                        sources.add(moves[arg])
    for rev in revs:
        tracked = {p for p in subprocess.run(
            ["git", "ls-tree", "-r", "--name-only", rev, "--", "Assets"],
            cwd=ROOT, capture_output=True, text=True, check=True).stdout.splitlines() if p.endswith(".cs")}
        missing = sorted(tracked - sources - set(added))
        if missing:
            sys.exit(
                f"compare_il.py: the compile-input snapshot {snapshot} is stale for {rev}: it does not "
                f"compile {len(missing)} tracked C# file(s) (first: {missing[0]}).\n"
                f"Run:\n  python3 -I tools/format/snapshot_inputs.py refresh --unity-project <your worktree> --rev {rev}")


def plan(unity_project, dag, players, moves=None, added=()):
    """(configuration, assembly name, csc node, rsp args, sources) for each first-party assembly."""
    moves = moves or {}
    back = {new: old for old, new in moves.items()}
    first_party = {back.get(f, f) for f in first_party_files.classify(ROOT)[0]}
    definitions = asmdefs()
    nodes = csc_nodes(unity_project, dag)
    # A DAG from a revision with fewer files still compiles, without them.
    compiled = {a for name in nodes for a in read_rsp(rsp_path(unity_project, dag, name)) if is_source(a)}
    compiled |= {moves[a] for a in compiled if a in moves}
    tracked = subprocess.run(["git", "ls-files", "-z", "--", "Assets/*.cs"], cwd=ROOT,
                             capture_output=True, check=True).stdout.decode("utf-8").split("\0")
    missing = sorted(p for p in tracked if p and p not in compiled and p not in added)
    if missing:
        sys.exit(f"compare_il.py: the {dag} DAG compiles none of these files, so it is from another revision; "
                 "let Unity compile this revision there first:\n  " + "\n  ".join(missing))
    jobs = []
    for name, node in sorted(nodes.items()):
        args = read_rsp(rsp_path(unity_project, dag, name))
        sources = [a for a in args if is_source(a)]
        if not first_party.intersection(sources):
            continue
        if any(not os.path.isfile(os.path.join(ROOT, s)) and not os.path.isfile(os.path.join(ROOT, moves.get(s, s)))
               for s in sources):
            sys.exit(f"compare_il.py: {dag}/{name}.rsp lists files this checkout does not have; "
                     "let Unity compile this revision there first")
        jobs.append(("editor", name, node, args, sources))
        for configuration, defines in players.items():
            if in_player(name, PLAYERS[configuration][0], defines, definitions):
                edited = [a for a in args if not is_define(a)] + ["-define:" + d for d in defines]
                jobs.append((configuration, name, node, edited, sources))
    return jobs


def print_symbols(jobs, dotnet, game, moves=None, added=()):
    """The symbols the compiled sources test, and whether the game's assembly defines them in each configuration."""
    moves = moves or {}
    sources = sorted({s if os.path.isfile(os.path.join(ROOT, s)) else moves.get(s, s) for job in jobs for s in job[4]}
                     | {a for a in added if os.path.isfile(os.path.join(ROOT, a))})
    listed = subprocess.run([dotnet, PROOF_DLL, "symbols", "--root", ROOT, *sources],
                            capture_output=True, text=True, check=True).stdout.split()
    configurations = {}
    for configuration, name, _, args, _ in jobs:
        if name == game:
            configurations[configuration] = {define_value(a) for a in args if is_define(a)}
    width = max(len(s) for s in listed + ["symbol"])
    print("symbol".ljust(width), *configurations)
    for symbol in listed:
        print(symbol.ljust(width), *("yes".ljust(len(c)) if symbol in d else "-".ljust(len(c))
                                     for c, d in configurations.items()))


def export(rev, tree):
    shutil.rmtree(tree, ignore_errors=True)
    os.makedirs(tree)
    archive = subprocess.run(["git", "archive", rev], cwd=ROOT, capture_output=True, check=True).stdout
    subprocess.run(["tar", "-x", "-C", tree], input=archive, check=True)


def references(args):
    return {assembly_of(a.partition(":")[2]) for a in args if a.lstrip("-/").lower().startswith(("r:", "reference:"))}


def build_order(jobs):
    """The jobs with every assembly after the assemblies of its configuration that it references."""
    ordered, done = [], set()
    pending = list(jobs)
    while pending:
        names = {(c, n) for c, n, *_ in pending}
        ready = [j for j in pending if not any((j[0], r) in names for r in references(j[3]) if r != j[1])]
        if not ready:
            sys.exit("compare_il.py: the assemblies reference each other in a cycle: "
                     + ", ".join(sorted(f"{c}/{n}" for c, n in names)))
        ordered += ready
        done.update((c, n) for c, n, *_ in ready)
        pending = [j for j in pending if (j[0], j[1]) not in done]
    return ordered


def build(jobs, unity_project, tree, out_root, moves=None, added=None):
    built = {}
    for configuration, name, node, args, sources in build_order(jobs):
        if moves:
            sources = moved(sources, moves)
        if added and name in added:
            sources = sorted(sources + added[name], key=lambda s: s.encode("utf-8"))
        out_dir = os.path.join(out_root, configuration)
        os.makedirs(out_dir, exist_ok=True)
        rsp = os.path.join(out_dir, name + ".rsp")
        with open(rsp, "w", encoding="utf-8") as f:
            f.write(rewrite_rsp(args, unity_project, out_dir, sources, built.setdefault(configuration, {})))
        command = []
        for arg in shlex.split(node["Action"]):
            if arg == "/shared":
                continue
            if arg.startswith("@") and arg.endswith(".rsp"):
                arg = "@" + rsp
            elif arg.startswith("@") and not os.path.isabs(arg[1:]):
                arg = "@" + os.path.join(unity_project, arg[1:])
            command.append(arg)
        env = dict(os.environ, **{e["Key"]: e["Value"] for e in node.get("Env", [])})
        result = subprocess.run(command, cwd=tree, env=env, capture_output=True, text=True)
        if result.returncode != 0:
            print(result.stdout[-4000:], file=sys.stderr)
            sys.exit(f"compare_il.py: {configuration}/{name} does not compile")
        refout = [a.partition(":")[2].strip('"') for a in args if a.lstrip("-/").lower().startswith("refout:")]
        output = os.path.join(out_dir, os.path.basename(refout[0]) if refout else name + ".dll")
        if not os.path.isfile(output):
            sys.exit(f"compare_il.py: {configuration}/{name} wrote no {output}")
        built[configuration][name] = output


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--inputs", help="compile-input snapshot (snapshot_inputs.py); default: the one for --base")
    parser.add_argument("--unity-project", help="a live Unity checkout instead of a snapshot")
    parser.add_argument("--dag", default="200b0aE", help="Bee DAG to rebuild (default: 200b0aE, the Editor)")
    parser.add_argument("--player-dag", help="macOS player DAG whose defines the IL2CPP player configurations edit")
    parser.add_argument("--local-names", action="store_true",
                        help="ignore the names of compiler-generated fields made for hoisted and captured locals (H2)")
    parser.add_argument("--generated-names", action="store_true",
                        help="ignore the compiler's ordinal in compiler-generated type names, for a deleted method that renumbers them")
    parser.add_argument("--member-renames",
                        help="member rename mapping (RenameMembers, H3/H4): the base is compared under the new names, the head may add the attributes it asks for")
    parser.add_argument("--namespace-map",
                        help="NamespacePass map (H3 folders and namespaces): the head compiles the moved files at their new "
                             "paths, and the base is compared under the new type names")
    parser.add_argument("--paths", action="append", default=[], metavar="TYPE::METHOD",
                        help="a method of the game's assembly rewritten for control flow (H4): its body is left out of "
                             "that assembly's IL comparison and SourceProof paths compares its paths instead, "
                             "in every configuration (repeatable)")
    parser.add_argument("--added", action="append", default=[], metavar="PATH=ASSEMBLY",
                        help="a C# file the head adds, compiled into the head build of ASSEMBLY, which must be the "
                             "assembly Unity compiles it into (repeatable)")
    layout = parser.add_mutually_exclusive_group()
    layout.add_argument("--partial-split", action="store_true",
                        help="a class split into partial files (H3g): every C# file the head adds is compiled, members are "
                             "compared as sets, fields in order, generated names paired, MonoScript tables decoded (IlLayout)")
    layout.add_argument("--member-moves",
                        help="member move mapping (H3g): the base's members are moved to their new types and names, then "
                             "compared as --partial-split does (IlMoves)")
    parser.add_argument("--base", required=True)
    parser.add_argument("--head", required=True)
    parser.add_argument("--work", required=True, help="scratch folder outside the repository")
    args = parser.parse_args()
    work = os.path.abspath(args.work)
    if work == ROOT or work.startswith(ROOT + os.sep):
        sys.exit("compare_il.py: --work must be outside the repository")
    if args.namespace_map and (args.member_renames or args.generated_names or args.paths):
        sys.exit("compare_il.py: --namespace-map is a proof of its own")
    layout_change = bool(args.partial_split or args.member_moves)
    if layout_change and (args.namespace_map or args.member_renames or args.generated_names or args.paths):
        sys.exit("compare_il.py: --partial-split and --member-moves are proofs of their own")
    moves = load_moves(args.namespace_map)
    added = new_files(args.base, args.head, args.added, layout_change)
    added_paths = {path for paths in added.values() for path in paths}
    unity_project = snapshot_inputs.resolve(args.inputs, args.unity_project, (args.base, args.head))
    if not args.unity_project:
        check_snapshot(unity_project, (args.base, args.head), moves, added_paths)

    players = player_defines(unity_project, args.player_dag) if args.player_dag else {}
    jobs = plan(unity_project, args.dag, players, moves, added_paths)
    unknown = sorted(set(added) - {job[1] for job in jobs})
    if unknown:
        sys.exit(f"compare_il.py: the head adds files to assemblies the DAG does not compile: {', '.join(unknown)}")
    dotnet = find_dotnet()
    subprocess.run([dotnet, "build", PROOF_PROJECT, "-c", "Release", "-v", "q", "--nologo"],
                   check=True, capture_output=True)
    # The --paths methods are the game's, whatever its assembly is called.
    game = game_name({job[1] for job in jobs})
    print_symbols(jobs, dotnet, game, moves, added_paths)
    for name, files in sorted(added.items()):
        print(f"New in the head, compiled into {name}: {', '.join(files)}")
    tree = os.path.join(work, "tree")
    for side, rev in (("base", args.base), ("head", args.head)):
        print(f"Building {side} ({rev})", flush=True)
        export(rev, tree)
        build(jobs, unity_project, tree, os.path.join(work, side), moves if side == "head" else None,
              added if side == "head" else None)
    shutil.rmtree(tree)

    failed = 0
    for configuration, name, _, rsp_args, _ in jobs:
        search = []
        for arg in rsp_args:
            key, sep, value = arg.partition(":")
            if sep and key.lstrip("-/").lower() in ("r", "reference"):
                folder = os.path.dirname(value if os.path.isabs(value) else os.path.join(unity_project, value))
                if folder not in search:
                    search += [folder]
        result = subprocess.run(
            [dotnet, PROOF_DLL, "il", *[a for f in search for a in ("--search", f)],
             *(["--local-names"] if args.local_names else []),
             *(["--generated-names"] if args.generated_names else []),
             *(["--member-renames", os.path.abspath(args.member_renames)] if args.member_renames else []),
             *(["--namespace-map", os.path.abspath(args.namespace_map)] if args.namespace_map else []),
             *(["--partial-split"] if args.partial_split else []),
             *(["--member-moves", os.path.abspath(args.member_moves)] if args.member_moves else []),
             # Only the game's assembly, where the paths are compared below;
             # every other assembly must stay identical.
             *[a for method in (args.paths if name == game else []) for a in ("--skip-body", method)],
             "--base", os.path.join(work, "base", configuration, name + ".dll"),
             "--head", os.path.join(work, "head", configuration, name + ".dll"),
             "--dump", os.path.join(work, "dump", configuration)],
            capture_output=True, text=True)
        print(f"{configuration}: {result.stdout.strip()}{result.stderr.strip()}", flush=True)
        failed += result.returncode != 0
        for method in args.paths if name == game else []:
            result = subprocess.run(
                [dotnet, PROOF_DLL, "paths", *[a for f in search for a in ("--search", f)], "--method", method,
                 "--base", os.path.join(work, "base", configuration, name + ".dll"),
                 "--head", os.path.join(work, "head", configuration, name + ".dll")],
                capture_output=True, text=True)
            print(f"{configuration}: {result.stdout.strip()}{result.stderr.strip()}", flush=True)
            failed += result.returncode != 0
    print(f"{len(jobs)} assemblies compared, {failed} different.")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
