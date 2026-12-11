#!/usr/bin/env python3
"""Compiles two revisions with Unity's own compiler inputs and compares the IL.

Usage:
  python3 -I tools/format/compare_il.py [--inputs SNAPSHOT | --unity-project DIR] [--dag 200b0aE] \
      [--player-dag 200000P [--player-define-sets]] [--local-names] [--generated-names] [--member-renames JSON] [--namespace-map JSON] \
      [--member-moves PLAN] [--paths TYPE::METHOD ...] --base REV --head REV --work DIR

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
player configurations use the Editor's references. --player-define-sets adds
the macOS IL2CPP player once more for each set of scripting defines a build
script adds (tools/namecheck/expected/player-defines.txt, as
tools/ci/compile-check.py), such as `macos-il2cpp+RS_PLAYER_REPLAY` for the
replay player.

With --namespace-map (the map NamespacePass apply --map writes), the head is
the namespace pass: its sources are the base's with each moved file at its new
path, sorted by path as Unity sorts them, and SourceProof compares the base
under the new type names (IlNamespaces).

With --split FROM=TO,... the head is the H4d assembly split
(.agents/notes/proposed/architecture/2026-12-05-assembly-split.md): FROM's
files are compiled into the TO assemblies. The two sides then have different
assemblies and command lines, so each side is built from its own compile
inputs (--base-inputs, --head-inputs: the snapshots of an Editor that
compiled that tree), and SourceProof il --split-names compares FROM with the
union of the TO assemblies and every other assembly with the one of the same
name (see IlSplit); --strings lists the string changes the split makes on
purpose, each to be found exactly once (at most once in a player
configuration). --synthesize-split PLAN is a dry run before any Editor has
compiled the split: the head is built from the base's inputs, FROM's files
divided by the folders of PLAN's asmdefs (tools/analysis/AssemblySplit/
plan.json) and each part given the references its asmdef names, the way
Unity derives an asmdef's command line from Assembly-CSharp's. Without
--strings the head is the base's tree, whose strings still name FROM, so
the proof lets them pass; with --strings the head is the split's own
rewrite (tools/format/assembly_split.py), and they are checked as in the
real proof, before any Editor has compiled it.

With --member-moves PLAN, the head moves members of one type into new helper
types it holds (H5 3c, .agents/notes/proposed/architecture/2026-12-11-
contraption-composition.md), and SourceProof il --member-moves compares the
base changed as PLAN says (IlMoves; the plan format is in
tools/format/README.md, "Moving members into helpers"). Each helper's file is
added to the head build of PLAN's assembly as --added would. The proof of
PLAN's assembly is given the base build of every other assembly of the same
configuration (--also), whose code may write owner state a moved method now
receives as a parameter.

With --added PATH=ASSEMBLY (repeatable), the head adds the C# file PATH, which
the DAG cannot compile yet: the head build of ASSEMBLY compiles it too, in
every configuration that has ASSEMBLY, in Unity's source order. The base must
not have the file and the head must, and nothing else about the DAG's file
list may differ.

under the new type names (IlNamespaces). A map entry whose old name has a
'/' (`Ns.Outer/Inner`) moves that nested type to the top level under its new
name; the base is compared with the type moved (see tools/format/README.md, "A
nested type moved to the top level").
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


# The sets of scripting defines the player build scripts add, which the name
# checker keeps in step with Assets (tools/ci/compile-check.py reads the same file).
PLAYER_DEFINE_SETS = os.path.join(ROOT, "tools", "namecheck", "expected", "player-defines.txt")


def player_define_sets():
    """The distinct non-empty define sets of PLAYER_DEFINE_SETS, each sorted."""
    with open(PLAYER_DEFINE_SETS, encoding="utf-8-sig") as f:
        sets = {tuple(sorted(set(words[1:]))) for words in (line.split() for line in f)
                if len(words) > 1 and not words[0].startswith("#")}
    return sorted(sets, key=lambda defines: (len(defines), defines))


def player_platform(configuration):
    """The asmdef platform of a player configuration (`macos-il2cpp+RS_PLAYER_REPLAY` is macOS's)."""
    return PLAYERS[configuration.split("+")[0]][0]


def player_defines(unity_project, player_dag, define_sets=False):
    """Each player configuration's defines, from the player DAG's response file of the game's assembly.

    With define_sets, the macOS IL2CPP player once more for each define set a
    build script adds, as `macos-il2cpp+RS_PLAYER_REPLAY`."""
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
    if define_sets:
        macos = configurations["macos-il2cpp"]
        for extra in player_define_sets():
            configurations["+".join(("macos-il2cpp", *extra))] = macos + [d for d in extra if d not in macos]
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


def load_added(values, base, head):
    """assembly -> [path] from --added PATH=ASSEMBLY, each checked against the two revisions."""
    added = {}
    for value in values:
        path, sep, assembly = value.partition("=")
        if not sep or not path.endswith(".cs") or not assembly:
            sys.exit(f"compare_il.py: --added {value}: expected PATH.cs=ASSEMBLY")
        for rev, wanted in ((base, False), (head, True)):
            present = subprocess.run(["git", "cat-file", "-e", f"{rev}:{path}"], cwd=ROOT, capture_output=True).returncode == 0
            if present != wanted:
                sys.exit(f"compare_il.py: --added {path}: {rev} {'does not have' if wanted else 'already has'} it")
        added.setdefault(assembly, []).append(path)
    return added


def member_move_files(plan_path, base, added):
    """--added values for the helper files of a --member-moves plan that the base does not have."""
    with open(plan_path, encoding="utf-8") as f:
        plan = json.load(f)
    listed = {value.partition("=")[0] for value in added}
    values = []
    for helper in plan.get("helpers", []):
        path = helper.get("file", "")
        if not path or path in listed:
            continue
        present = subprocess.run(["git", "cat-file", "-e", f"{base}:{path}"], cwd=ROOT, capture_output=True).returncode == 0
        if present:
            sys.exit(f"compare_il.py: --member-moves: {base} already has {path}; a helper's file must be new")
        values.append(f"{path}={plan['assembly']}")
    return values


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
            if in_player(name, player_platform(configuration), defines, definitions):
                edited = [a for a in args if not is_define(a)] + ["-define:" + d for d in defines]
                jobs.append((configuration, name, node, edited, sources))
    return jobs


def print_symbols(jobs, dotnet, game, moves=None):
    """The symbols the compiled sources test, and whether the game's assembly defines them in each configuration."""
    moves = moves or {}
    sources = sorted({s if os.path.isfile(os.path.join(ROOT, s)) else moves.get(s, s) for job in jobs for s in job[4]})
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


def load_split(value):
    """(FROM, [TO, ...]) from --split FROM=TO,..."""
    source, sep, parts = (value or "").partition("=")
    parts = [p for p in parts.split(",") if p]
    if not sep or not source or not parts:
        sys.exit(f"compare_il.py: --split {value}: expected FROM=TO,...")
    return source, parts


def synthesize(jobs, source, parts, plan_path):
    """The head jobs of a dry run of the split (see the module docstring)."""
    with open(plan_path, encoding="utf-8") as f:
        planned = {a["name"]: a for a in json.load(f)["assemblies"]}
    unknown = [p for p in parts if p not in planned]
    if unknown:
        sys.exit(f"compare_il.py: {plan_path} plans no {', '.join(unknown)}")
    head = []
    for configuration, name, node, args, sources in jobs:
        if name != source:
            # An assembly that referenced FROM (Assembly-CSharp-Editor) gets
            # every part, as autoReferenced asmdefs.
            edited = []
            for arg in args:
                key, sep, value = arg.partition(":")
                if sep and key.lstrip("-/").lower() in ("r", "reference") and assembly_of(value) == source:
                    folder = os.path.dirname(value.strip('"'))
                    edited += [f'{key}:"{os.path.join(folder, part + ".ref.dll")}"' for part in parts]
                else:
                    edited.append(arg)
            head.append((configuration, name, node, edited, sources))
            continue
        placed = set()
        for part in parts:
            folder = planned[part]["folder"].rstrip("/") + "/"
            own = [s for s in sources if s.startswith(folder) and not any(
                s.startswith(planned[other]["folder"].rstrip("/") + "/") and len(planned[other]["folder"]) > len(folder)
                for other in parts if other != part)]
            placed.update(own)
            allowed = set(planned[part]["references"])
            edited = []
            for arg in args:
                if is_source(arg):
                    continue
                key, sep, value = arg.partition(":")
                option = key.lstrip("-/").lower()
                if sep and option in ("out", "refout"):
                    value = value.strip('"')
                    edited.append(f'{key}:"{os.path.join(os.path.dirname(value), os.path.basename(value).replace(source, part, 1))}"')
                elif sep and option in ("r", "reference") and value.strip('"').endswith(".ref.dll") and assembly_of(value) not in allowed:
                    continue
                else:
                    edited.append(arg)
            folder_of_refs = next((os.path.dirname(a.partition(":")[2].strip('"')) for a in args
                                   if a.lstrip("-/").lower().startswith(("r:", "reference:")) and a.strip('"').endswith(".ref.dll")), "")
            edited += [f'-r:"{os.path.join(folder_of_refs, dep + ".ref.dll")}"' for dep in planned[part]["references"] if dep in parts]
            head.append((configuration, part, node, edited, own))
        unplaced = sorted(set(sources) - placed)
        if unplaced:
            sys.exit(f"compare_il.py: no part of the split compiles {unplaced[0]} ({len(unplaced)} files)")
    return head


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
            # The errors, not the analyzers' warnings around them.
            errors = [line for line in result.stdout.splitlines() if ": error " in line]
            print("\n".join(errors[:50]) if errors else result.stdout[-4000:], file=sys.stderr)
            sys.exit(f"compare_il.py: {configuration}/{name} does not compile")
        refout = [a.partition(":")[2].strip('"') for a in args if a.lstrip("-/").lower().startswith("refout:")]
        output = os.path.join(out_dir, os.path.basename(refout[0]) if refout else name + ".dll")
        if not os.path.isfile(output):
            sys.exit(f"compare_il.py: {configuration}/{name} wrote no {output}")
        built[configuration][name] = output


def compare_split(args, dotnet, work, split, jobs, head_jobs, base_project, head_project, search_of):
    """SourceProof il --split-names for every assembly of the base: FROM with the parts, the others one to one."""
    source, parts = split
    names = ",".join([source] + parts)
    head_names = {(c, n) for c, n, *_ in head_jobs}
    base_names = {(c, n) for c, n, *_ in jobs}
    failed = 0
    for configuration, name in sorted(head_names - base_names):
        if name not in parts:
            print(f"{configuration}: {name}.dll: only the head compiles it")
            failed += 1
    compared = 0
    for configuration, name, *_ in jobs:
        if name == source:
            heads = [p for p in parts if (configuration, p) in head_names]
            if (configuration, source) in head_names:
                # The head still compiles FROM: some of its files stayed out of
                # the parts, which a comparison with the parts alone misses.
                print(f"{configuration}: {name}.dll: the head still compiles it")
                failed += 1
                continue
            if not heads:
                print(f"{configuration}: {name}.dll: the head compiles none of {', '.join(parts)}")
                failed += 1
                continue
        elif (configuration, name) not in head_names:
            print(f"{configuration}: {name}.dll: only the base compiles it")
            failed += 1
            continue
        else:
            heads = [name]
        search = search_of(jobs, base_project, configuration)
        search += [f for f in search_of(head_jobs, head_project, configuration) if f not in search]
        result = subprocess.run(
            [dotnet, PROOF_DLL, "il", "--split-names", names, *[a for f in search for a in ("--search", f)],
             *(["--strings", os.path.abspath(args.strings)] if args.strings else []),
             *(["--strings-at-most"] if args.strings and configuration != "editor" else []),
             # The dry run of the base's tree leaves the strings that name FROM
             # as they are; one of the rewrite (--strings) has changed them.
             *(["--keep-old-names"] if args.synthesize_split and not args.strings else []),
             "--base", os.path.join(work, "base", configuration, name + ".dll"),
             *[a for head in heads for a in ("--head", os.path.join(work, "head", configuration, head + ".dll"))],
             "--dump", os.path.join(work, "dump", configuration)],
            capture_output=True, text=True)
        print(f"{configuration}: {result.stdout.strip()}{result.stderr.strip()}", flush=True)
        failed += result.returncode != 0
        compared += 1
    print(f"{compared} assemblies compared as a split, {failed} different.")
    return 1 if failed else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--inputs", help="compile-input snapshot (snapshot_inputs.py); default: the one for --base")
    parser.add_argument("--unity-project", help="a live Unity checkout instead of a snapshot")
    parser.add_argument("--dag", default="200b0aE", help="Bee DAG to rebuild (default: 200b0aE, the Editor)")
    parser.add_argument("--player-dag", help="macOS player DAG whose defines the IL2CPP player configurations edit")
    parser.add_argument("--player-define-sets", action="store_true",
                        help="with --player-dag, also the macOS IL2CPP player with each define set a build script adds "
                             "(tools/namecheck/expected/player-defines.txt), such as the replay player's RS_PLAYER_REPLAY")
    parser.add_argument("--local-names", action="store_true",
                        help="ignore the names of compiler-generated fields made for hoisted and captured locals (H2)")
    parser.add_argument("--generated-names", action="store_true",
                        help="ignore the compiler's ordinal in compiler-generated type, method and lambda cache names and the order it "
                             "puts in generated types, for a deleted method or an added field that renumbers them")
    parser.add_argument("--member-renames",
                        help="member rename mapping (RenameMembers, H3/H4): the base is compared under the new names, the head may add the attributes it asks for")
    parser.add_argument("--namespace-map",
                        help="NamespacePass map (H3 folders and namespaces): the head compiles the moved files at their new "
                             "paths, and the base is compared under the new type names")
    parser.add_argument("--paths", action="append", default=[], metavar="TYPE::METHOD",
                        help="a method of the game's assembly rewritten for control flow (H4): its body is left out of "
                             "that assembly's IL comparison and SourceProof paths compares its paths instead, "
                             "in every configuration (repeatable)")
    parser.add_argument("--drop-attribute", action="append", default=[], metavar="TYPE",
                        help="leave the custom attributes of this type (full name) out of both builds, for a change that "
                             "deletes them (H3c: UnityEngine.Serialization.FormerlySerializedAsAttribute; repeatable)")
    parser.add_argument("--split", metavar="FROM=TO,...",
                        help="the H4d assembly split: FROM's files are compiled into the TO assemblies in the head")
    parser.add_argument("--base-inputs", help="with --split, the compile-input snapshot of the base (default: --inputs)")
    parser.add_argument("--head-inputs", help="with --split, the compile-input snapshot of the head (default: --inputs)")
    parser.add_argument("--strings", help="with --split, the string changes the split makes on purpose (SourceProof il --strings)")
    parser.add_argument("--synthesize-split", metavar="PLAN",
                        help="with --split, a dry run: the head is built from the base's inputs, divided as PLAN's asmdefs say")
    parser.add_argument("--member-moves", metavar="PLAN",
                        help="a slice that moves members of one type into helper types it holds (H5 3c): SourceProof il --member-moves "
                             "with PLAN in every assembly; each helper file the base lacks is added as --added")
    parser.add_argument("--added", action="append", default=[], metavar="PATH=ASSEMBLY",
                        help="a C# file the head adds, compiled into the head build of ASSEMBLY (repeatable)")
    parser.add_argument("--base", required=True)
    parser.add_argument("--head", required=True)
    parser.add_argument("--work", required=True, help="scratch folder outside the repository")
    args = parser.parse_args()
    if args.player_define_sets and not args.player_dag:
        parser.error("--player-define-sets needs --player-dag")
    work = os.path.abspath(args.work)
    if work == ROOT or work.startswith(ROOT + os.sep):
        sys.exit("compare_il.py: --work must be outside the repository")
    if args.namespace_map and (args.member_renames or args.generated_names or args.paths):
        sys.exit("compare_il.py: --namespace-map is a proof of its own")
    split = load_split(args.split) if args.split else None
    if not split and (args.base_inputs or args.head_inputs or args.strings or args.synthesize_split):
        sys.exit("compare_il.py: --base-inputs, --head-inputs, --strings and --synthesize-split go with --split")
    if split and (args.namespace_map or args.member_renames or args.generated_names or args.local_names or args.paths
                  or args.added):
        sys.exit("compare_il.py: --split is a proof of its own")
    if args.member_moves and (args.namespace_map or args.member_renames or args.generated_names or args.local_names
                              or args.paths or args.drop_attribute or split):
        sys.exit("compare_il.py: --member-moves is a proof of its own (it pairs generated names itself)")
    if args.member_moves:
        args.added = args.added + member_move_files(args.member_moves, args.base, args.added)
    if args.synthesize_split and args.head_inputs:
        sys.exit("compare_il.py: --synthesize-split builds the head from the base's inputs; drop --head-inputs")
    moves = load_moves(args.namespace_map)
    added = load_added(args.added, args.base, args.head)
    added_paths = {path for paths in added.values() for path in paths}
    if split:
        base_project = snapshot_inputs.resolve(args.base_inputs or args.inputs, args.unity_project, (args.base,))
        head_project = base_project if args.synthesize_split else snapshot_inputs.resolve(
            args.head_inputs or args.inputs, args.unity_project, (args.head,))
    else:
        base_project = head_project = snapshot_inputs.resolve(args.inputs, args.unity_project, (args.base, args.head))
    if not args.unity_project:
        if base_project == head_project:
            check_snapshot(base_project, (args.base, args.head), moves, added_paths)
        else:
            check_snapshot(base_project, (args.base,))
            check_snapshot(head_project, (args.head,))

    players = player_defines(base_project, args.player_dag, args.player_define_sets) if args.player_dag else {}
    jobs = plan(base_project, args.dag, players, moves, added_paths)
    unknown = sorted(set(added) - {job[1] for job in jobs})
    if unknown:
        sys.exit(f"compare_il.py: --added names assemblies the DAG does not compile: {', '.join(unknown)}")
    if args.synthesize_split:
        head_jobs = synthesize(jobs, split[0], split[1], args.synthesize_split)
    elif head_project != base_project:
        head_players = player_defines(head_project, args.player_dag, args.player_define_sets) if args.player_dag else {}
        head_jobs = plan(head_project, args.dag, head_players)
    else:
        head_jobs = jobs
    dotnet = find_dotnet()
    subprocess.run([dotnet, "build", PROOF_PROJECT, "-c", "Release", "-v", "q", "--nologo"],
                   check=True, capture_output=True)
    # The --paths methods are the game's, whatever its assembly is called.
    game = game_name({job[1] for job in jobs})
    print_symbols(jobs, dotnet, game, moves)
    tree = os.path.join(work, "tree")
    for side, rev, side_jobs, project in (("base", args.base, jobs, base_project), ("head", args.head, head_jobs, head_project)):
        print(f"Building {side} ({rev})", flush=True)
        export(rev, tree)
        build(side_jobs, project, tree, os.path.join(work, side), moves if side == "head" else None,
              added if side == "head" else None)
    shutil.rmtree(tree)

    def search_of(side_jobs, project, configuration):
        """The folders of every reference of a configuration's assemblies on one side, and the side's outputs."""
        search = [os.path.join(work, "base", configuration), os.path.join(work, "head", configuration)]
        for job in side_jobs:
            if job[0] != configuration:
                continue
            for arg in job[3]:
                key, sep, value = arg.partition(":")
                if sep and key.lstrip("-/").lower() in ("r", "reference"):
                    value = value.strip('"')
                    folder = os.path.dirname(value if os.path.isabs(value) else os.path.join(project, value))
                    if folder not in search:
                        search.append(folder)
        return search

    if split:
        return compare_split(args, dotnet, work, split, jobs, head_jobs, base_project, head_project, search_of)

    failed = 0
    moves_owner = None
    if args.member_moves:
        with open(args.member_moves, encoding="utf-8") as f:
            moves_owner = json.load(f)["assembly"]
    owner_proved = []
    for configuration, name, _, rsp_args, _ in jobs:
        search = []
        for arg in rsp_args:
            key, sep, value = arg.partition(":")
            if sep and key.lstrip("-/").lower() in ("r", "reference"):
                folder = os.path.dirname(value if os.path.isabs(value) else os.path.join(base_project, value))
                if folder not in search:
                    search += [folder]
        result = subprocess.run(
            [dotnet, PROOF_DLL, "il", *[a for f in search for a in ("--search", f)],
             *(["--local-names"] if args.local_names else []),
             *(["--generated-names"] if args.generated_names else []),
             *(["--member-renames", os.path.abspath(args.member_renames)] if args.member_renames else []),
             *(["--namespace-map", os.path.abspath(args.namespace_map)] if args.namespace_map else []),
             *(["--member-moves", os.path.abspath(args.member_moves)] if args.member_moves else []),
             # The owner's proof follows what may write appended state into
             # every other assembly of the same build.
             *[a for other in (sorted(job[1] for job in jobs if job[0] == configuration and job[1] != name) if name == moves_owner else [])
               for a in ("--also", os.path.join(work, "base", configuration, other + ".dll"))],
             *[a for attribute in args.drop_attribute for a in ("--drop-attribute", attribute)],
             # Only the game's assembly, where the paths are compared below;
             # every other assembly must stay identical.
             *[a for method in (args.paths if name == game else []) for a in ("--skip-body", method)],
             "--base", os.path.join(work, "base", configuration, name + ".dll"),
             "--head", os.path.join(work, "head", configuration, name + ".dll"),
             "--dump", os.path.join(work, "dump", configuration)],
            capture_output=True, text=True)
        print(f"{configuration}: {result.stdout.strip()}{result.stderr.strip()}", flush=True)
        failed += result.returncode != 0
        # The owner's assembly reports what moved; any other one only its uses.
        if name == moves_owner and result.returncode == 0 and " moved into " in result.stdout:
            owner_proved.append(configuration)
        for method in args.paths if name == game else []:
            result = subprocess.run(
                [dotnet, PROOF_DLL, "paths", *[a for f in search for a in ("--search", f)], "--method", method,
                 "--base", os.path.join(work, "base", configuration, name + ".dll"),
                 "--head", os.path.join(work, "head", configuration, name + ".dll")],
                capture_output=True, text=True)
            print(f"{configuration}: {result.stdout.strip()}{result.stderr.strip()}", flush=True)
            failed += result.returncode != 0
    print(f"{len(jobs)} assemblies compared, {failed} different.")
    if moves_owner is not None:
        # A plan whose assembly no build has would compare every assembly
        # plainly, and prove nothing about the move.
        missing = sorted({job[0] for job in jobs if job[1] == moves_owner} - set(owner_proved))
        if not owner_proved or missing:
            print(f"compare_il.py: --member-moves: no proof of the move in {moves_owner}"
                  + (f" ({', '.join(missing)})" if missing else ": no configuration builds it"))
            return 1
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
