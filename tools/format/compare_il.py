#!/usr/bin/env python3
"""Compiles two revisions with Unity's own compiler inputs and compares the IL.

Usage:
  python3 -I tools/format/compare_il.py [--inputs SNAPSHOT | --unity-project DIR] [--dag 200b0aE] \
      [--player-dag 200000P [--player-define-sets]] [--local-names] [--generated-names] [--member-renames JSON] [--namespace-map JSON] \
      [--paths TYPE::METHOD ...] [--added PATH=ASSEMBLY ...] [--partial-split] [--member-moves PLAN] \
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
player configurations use the Editor's references. --player-define-sets adds
the macOS IL2CPP player once more for each set of scripting defines a build
script adds (tools/namecheck/expected/player-defines.txt, as
tools/ci/compile-check.py), such as `macos-il2cpp+RS_PLAYER_REPLAY` for the
replay player, so code only those players compile is compared too.

With --namespace-map (the map NamespacePass apply --map writes), the head is
the namespace pass: its sources are the base's with each moved file at its new
path, sorted by path as Unity sorts them, and SourceProof compares the base
under the new type names (IlNamespaces). A map entry whose old name has a
'/' (`Ns.Outer/Inner`) moves that nested type to the top level under its new
name; the base is compared with the type moved (see tools/format/README.md, "A
nested type moved to the top level").

The head may add C# files the DAG cannot compile yet. Each belongs to the
assembly Unity would compile it into: the nearest folder above it with an
.asmdef names it (matched without case), and a file under no .asmdef goes to
the predefined assembly Unity's EditorBuildRules choose on the lowercased
path (Assembly-CSharp; -Editor under a folder named editor in any case;
-firstpass under Assets/Plugins, Standard Assets, Pro Standard Assets or
iPhone Standard Assets; -Editor-firstpass for both). A file in a folder Unity
skips (a name starting with '.' or ending with '~') is refused. The head build of that assembly compiles the file too, in
every configuration that has the assembly, in Unity's source order. With
--added PATH=ASSEMBLY (repeatable), the head adds exactly the files named,
and ASSEMBLY must be the one inferred: it is an assertion, so a mistake fails
instead of compiling the file elsewhere. The base must not have the file and
the head must, and nothing else about the DAG's file list may differ.

With --partial-split (a class split into partial files, H3g), every C# file
the head adds is added that way without --added, and SourceProof compares the
builds as a layout change (IlLayout). A layout change only adds files: a head
that deletes a C# file, changes or deletes a script's .meta, or gives a new
script .meta an execution order, is refused. The base of a layout change may
be a slice stacked on another split that has not merged yet: C# files the
base has and the snapshot's DAG does not list are compiled on both sides, each
into the assembly Unity compiles it into (the same inference), as long as
each is a part file of a type the DAG compiles; any other file the DAG lacks,
or a file the DAG lists that the base lacks, means the snapshot is from
another revision, and is refused.

--member-moves PLAN proves a slice that moves members of one type into helper
types it holds (H5 3c, .agents/notes/proposed/architecture/2026-12-11-
contraption-composition.md): SourceProof il --member-moves changes the base as
the plan says and compares the head with it (IlMoves; the plan format is in
tools/format/README.md, "Moving members into helpers"). Each helper's file the
base does not have is added to the head build of the plan's assembly as
--added would.

The compile plan is the snapshot's: its response files, and the asmdefs of
the base for which assemblies a player includes (with Unity's `||` define
constraints). A head that changes what Unity compiles or how relative to the
base (an .asmdef or .asmref, a response file or plugin .dll under Assets,
anything under Packages, the player settings) is refused in every mode but
--split (below), and with a snapshot so is a compared revision that changes them relative to the
snapshot's revision.
Paths are read from git NUL-separated, so non-ASCII folders are not quoted.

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
real proof, before any Editor has compiled it. A split may
change what Unity compiles only by adding .asmdef files: any other compile
input that differs between base and head (a changed asmdef, an .asmref, a
plugin, a response file, Packages, the player settings) is refused, so is a
side whose compile inputs differ from those of its own snapshot's revision,
and so is a head assembly whose compiler arguments differ from its base
assembly's (FROM's for a part) beyond its sources, outputs and references
among the split assemblies: other options or defines, or a file option
(plugin, engine or package assembly, analyzer) the base does not read with
the same contents. Unity's per-assembly <Assembly>.UnityAdditionalFile.txt is
matched by that role and its contents; the Csc node's own command line (the
Action, with its .rsp and .rsp2 by role) must match too, and an @file other
than the assembly's own response files is refused. --synthesize-split builds
each part from FROM's arguments, so it also refuses a head whose new asmdefs
are not exactly the plan's (a head that adds none is the dry run before the
split exists): one per part in its folder, with the plan's
references by name and no key but name, rootNamespace and references, or one
of Unity's other asmdef keys at its default value (the split tool writes them
all). A file option is keyed by its path, and one in the .rsp2 (which reaches
the compiler as it is, in the exported tree) is read from the revision;
SourceProof compares embedded resources by contents. Each side's source list
is checked against its own revision's tree.
"""
import argparse
import hashlib
import json
import os
import shlex
import shutil
import subprocess
import tempfile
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


def asmdefs(rev):
    """name -> asmdef JSON for every asmdef of a revision."""
    found = {}
    for path in tree_files(rev):
        if path.endswith(".asmdef"):
            data = json.loads(git_text(rev, path))
            found[data["name"]] = data
    return found


def constraint_holds(constraint, defines):
    """Whether one entry of an asmdef's defineConstraints holds, as Unity reads
    it: alternatives joined by `||`, each a symbol or `!symbol`."""
    alternatives = [a.strip() for a in constraint.split("||")]
    return any((a[1:].strip() not in defines) if a.startswith("!") else (a in defines) for a in alternatives if a)


def in_player(name, platform, defines, definitions):
    """Whether Unity compiles the assembly into a player for this platform."""
    # The predefined runtime assemblies; their -Editor siblings never are.
    if name in ("Assembly-CSharp", "Assembly-CSharp-firstpass"):
        return True
    data = definitions.get(name)
    if data is None:
        return False
    if "TestAssemblies" in (data.get("optionalUnityReferences") or []):
        return False
    include = data.get("includePlatforms") or []
    if include and platform not in include or platform in (data.get("excludePlatforms") or []):
        return False
    return all(constraint_holds(c, defines) for c in data.get("defineConstraints") or [])


def load_moves(path):
    """old path -> new path from a NamespacePass map, or {}."""
    if not path:
        return {}
    with open(path, encoding="utf-8") as f:
        return {m["old"]: m["new"] for m in json.load(f)["files"]}


def moved(sources, moves):
    """The sources after the moves, sorted by path as Bee sorts them."""
    return sorted((moves.get(s, s) for s in sources), key=lambda s: s.encode("utf-8"))


def git_z(*args):
    """The NUL-separated fields of a git command run with -z: paths as they
    are, never quoted (git quotes a non-ASCII path in line output)."""
    output = subprocess.run(["git", *args], cwd=ROOT, capture_output=True, check=True).stdout.decode("utf-8")
    return [field for field in output.split("\0") if field]


def tree_files(rev, *pathspec):
    """Every file of a revision (under the pathspec)."""
    return git_z("ls-tree", "-r", "-z", "--name-only", rev, "--", *(pathspec or ("Assets",)))


def name_status(base, head, *pathspec):
    """[status, path] rows of `git diff --name-status --no-renames` between two revisions."""
    fields = git_z("diff", "--name-status", "--no-renames", "-z", base, head, "--", *pathspec)
    return [[fields[i], fields[i + 1]] for i in range(0, len(fields), 2)]


def git_text(rev, path):
    return subprocess.run(["git", "show", f"{rev}:{path}"], cwd=ROOT, capture_output=True, check=True).stdout.decode("utf-8-sig")


# Unity's predefined script assemblies, as EditorBuildRules in Unity 6.7
# chooses one for a file that no .asmdef claims: the path, with '/' and
# ASCII-lowercased (ScriptPathToLowerCase), gets a score from each assembly's
# path filter, in this order, and the first highest score wins. firstpass
# scores the length of the first of its folders the path starts with;
# Assembly-CSharp scores 0; Editor scores the end of the first "/editor/"
# (case-sensitive on the lowered path, so any case of Editor); Editor-firstpass
# scores Editor's score when firstpass matches.
FIRSTPASS_PREFIXES = ("/assets/plugins/", "/assets/standard assets/", "/assets/pro standard assets/", "/assets/iphone standard assets/")


def unity_lower(path):
    return "/" + "".join(c.lower() if "A" <= c <= "Z" else c for c in path.replace("\\", "/"))


def predefined_assembly(path):
    """The predefined assembly Unity compiles a file outside every .asmdef into."""
    lower = unity_lower(path)
    firstpass = next((len(p) for p in FIRSTPASS_PREFIXES if lower.startswith(p)), -1)
    editor_at = lower.find("/editor/")
    editor = -1 if editor_at < 0 else editor_at + len("/editor/")
    candidates = [("Assembly-CSharp-firstpass", firstpass), ("Assembly-CSharp", 0),
                  ("Assembly-CSharp-Editor-firstpass", -1 if firstpass < 0 else editor), ("Assembly-CSharp-Editor", editor)]
    best, score = None, -1
    for name, value in candidates:
        if value > score:
            best, score = name, value
    return best


def unity_ignores(path):
    """Whether Unity's asset database skips the file, so it compiles in no assembly:
    a folder or file whose name starts with '.' or ends with '~', or a folder named cvs."""
    parts = path.split("/")
    return any(p.startswith(".") or p.endswith("~") or p.lower() == "cvs" for p in parts) or path.lower().endswith(".tmp")


def unity_assembly(path, asmdef_folders):
    """The assembly Unity compiles a C# file into.

    asmdef_folders: folder -> the name of the .asmdef in it. The nearest
    folder above the file with one names the assembly, matched without case
    as Unity matches it; otherwise predefined_assembly."""
    lowered = {unity_lower(folder): name for folder, name in asmdef_folders.items()}
    folder = os.path.dirname(path)
    while folder:
        if unity_lower(folder) in lowered:
            return lowered[unity_lower(folder)]
        folder = os.path.dirname(folder)
    return predefined_assembly(path)


def asmdef_folders(rev):
    """folder -> asmdef name at a revision. An .asmref would put its folder in
    another asmdef's assembly; the game has none, so one is refused rather
    than guessed."""
    folders = {}
    for path in tree_files(rev):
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


def new_file_assembly(path, folders, owners):
    """(assembly, problem) for a new C# file: the assembly the snapshot's DAG
    compiles the other files of its folder into, which Unity chose (it
    assigns whole folders), else the inference (unity_assembly). owners:
    source path -> assembly, from the DAG."""
    folder = os.path.dirname(path)
    beside = sorted({assembly for source, assembly in (owners or {}).items() if os.path.dirname(source) == folder})
    if len(beside) > 1:
        return None, f"{path}: the snapshot compiles the files of its folder into several assemblies ({', '.join(beside)})"
    return (beside[0] if beside else unity_assembly(path, folders)), None


def resolve_added(values, new_files, folders, layout, owners=None):
    """(assembly -> [path], problems) for the C# files the head adds.

    values: the --added PATH=ASSEMBLY arguments; new_files: the C# files the
    head adds; folders: asmdef_folders of the head; owners: source path ->
    assembly from the snapshot's DAG. Every file is compiled into the
    assembly Unity compiles it into (new_file_assembly); an --added assembly
    is an assertion that must agree. A layout change adds every new file,
    any other comparison only the ones --added names."""
    problems = [f"{path}: Unity does not compile it (a hidden or '~' folder or file)" for path in sorted(new_files) if unity_ignores(path)]
    new_files = [path for path in new_files if not unity_ignores(path)]
    assemblies = {}
    for path in new_files:
        assembly, problem = new_file_assembly(path, folders, owners)
        if problem:
            problems.append(problem)
        else:
            assemblies[path] = assembly
    new_files = [path for path in new_files if path in assemblies]
    named = []
    for value in values:
        path, sep, assembly = value.partition("=")
        if not sep or not path.endswith(".cs") or not assembly:
            problems.append(f"--added {value}: expected PATH.cs=ASSEMBLY")
            continue
        if path not in new_files:
            problems.append(f"--added {path}: the head does not add it (the base has it, or the head does not)")
            continue
        if assemblies[path] != assembly:
            problems.append(f"--added {path}={assembly}: Unity compiles it into {assemblies[path]} "
                            "(the assembly of the files beside it, or the nearest .asmdef and the folder rules)")
            continue
        named.append(path)
    added = {}
    for path in sorted(set(new_files) if layout else set(named)):
        added.setdefault(assemblies[path], []).append(path)
    return added, problems


def dag_owners(unity_project, dag):
    """source path -> the assembly whose response file in the DAG lists it."""
    return {source: name for name in csc_nodes(unity_project, dag)
            for source in read_rsp(rsp_path(unity_project, dag, name)) if is_source(source)}


def new_files(base, head, values, layout, owners=None):
    """assembly -> [path] of the C# files the head adds that the head build compiles (resolve_added)."""
    changes = name_status(base, head, "Assets")
    if layout:
        refused = layout_refusals(changes, lambda path: git_text(head, path))
        if refused:
            sys.exit("compare_il.py: " + "; ".join(refused))
    added, problems = resolve_added(values, [path for status, path in changes if status == "A" and path.endswith(".cs")],
                                    asmdef_folders(head), layout, owners)
    if problems:
        sys.exit("compare_il.py: " + "; ".join(problems))
    return added


def compile_input_changes(paths):
    """The changed paths that change what Unity compiles or how, which the
    snapshot's compile plan would not see: an .asmdef or .asmref (a new
    nested one, other references, platforms or define constraints), a
    response file under Assets (csc.rsp), a plugin assembly under Assets
    (a .dll, or its .meta: a reference, or a RoslynAnalyzer-labelled source
    generator or analyzer), anything under Packages (the manifest, the lock
    file, embedded packages), the player settings (scripting define
    symbols) and the Unity version (its compiler, references and defines)."""
    return sorted(p for p in paths if p.endswith((".asmdef", ".asmref"))
                  or p.startswith("Assets/") and p.endswith((".rsp", ".dll", ".dll.meta"))
                  or p.startswith("Packages/") or p in ("ProjectSettings/ProjectSettings.asset", "ProjectSettings/ProjectVersion.txt"))


def compile_input_diff(old, new):
    """compile_input_changes between two revisions."""
    return compile_input_changes(git_z("diff", "--name-only", "-z", old, new, "--", "Assets", "Packages", "ProjectSettings"))


def split_input_refusals(base, head):
    """The compile-input changes (compile_input_changes) between the base and
    the head of an assembly split that the split does not imply. The split
    only adds .asmdef files (the new assemblies and their references to each
    other); a changed or deleted asmdef, an .asmref, a plugin, a response
    file, Packages or the player settings would change what compiles beyond
    the split, which a comparison with each side's own compile inputs would
    take as part of it."""
    rows = name_status(base, head, "Assets", "Packages", "ProjectSettings")
    changed = set(compile_input_changes([path for _, path in rows]))
    return sorted(f"{path} ({status})" for status, path in rows
                  if path in changed and not (status == "A" and path.endswith(".asmdef")))


SYNTHESIZED_ASMDEF_KEYS = {"name", "rootNamespace", "references"}
# Keys an asmdef may also spell out with Unity's default value (the H4d split
# tool writes them all); any other value changes the compiler's arguments.
ASMDEF_DEFAULTS = {"includePlatforms": [], "excludePlatforms": [], "allowUnsafeCode": False, "overrideReferences": False,
                   "precompiledReferences": [], "autoReferenced": True, "defineConstraints": [], "versionDefines": [],
                   "noEngineReferences": False}


def synthesized_asmdef_refusals(base, head, split, plan_path):
    """Why the head's new asmdefs are not the ones --synthesize-split builds:
    one per part, in the plan's folder, with the plan's references (by name)
    and nothing else that changes the compiler's arguments. The dry run
    builds each part from FROM's arguments, so an asmdef with defines,
    version defines, constraints, platforms, unsafe code or precompiled
    references would compile differently from what it compares."""
    source, parts = split
    with open(plan_path, encoding="utf-8") as f:
        planned = {a["name"]: a for a in json.load(f)["assemblies"]}
    problems, found = [], {}
    for status, path in name_status(base, head, "Assets"):
        if status != "A" or not path.endswith(".asmdef"):
            continue
        try:
            data = json.loads(git_text(head, path).lstrip("\ufeff"))
        except ValueError as e:
            problems.append(f"{path}: not JSON ({e})")
            continue
        name = data.get("name")
        if name not in parts:
            problems.append(f"{path}: adds {name}, which the split does not make")
            continue
        if name in found:
            problems.append(f"{path}: a second asmdef for {name} ({found[name]})")
            continue
        found[name] = path
        folder = planned.get(name, {}).get("folder", "").rstrip("/")
        if os.path.dirname(path) != folder:
            problems.append(f"{path}: {name} is planned in {folder}")
        other = sorted(k for k in set(data) - SYNTHESIZED_ASMDEF_KEYS if k not in ASMDEF_DEFAULTS or data[k] != ASMDEF_DEFAULTS[k])
        if other:
            problems.append(f"{path}: {', '.join(f'{k} = {json.dumps(data[k])}' for k in other)} would change {name}'s "
                            "arguments; the dry run cannot build that")
        references = data.get("references", [])
        if any(not isinstance(r, str) or r.startswith("GUID:") for r in references):
            problems.append(f"{path}: references by GUID; the dry run compares them by name")
        elif sorted(references) != sorted(planned.get(name, {}).get("references", [])):
            problems.append(f"{path}: references {sorted(references)}, the plan {sorted(planned.get(name, {}).get('references', []))}")
    # A head that adds no asmdef is the dry run before the split's asmdefs
    # exist (the runbook's first step, base and head the same tree); once it
    # adds them, it must add every part's.
    if found:
        problems += [f"the head has no asmdef for {part}" for part in parts if part not in found]
    return problems


def blob_digest(rev, path):
    """The SHA-256 of a file in a revision, or None when it has none."""
    result = subprocess.run(["git", "show", f"{rev}:{path}"], cwd=ROOT, capture_output=True)
    return hashlib.sha256(result.stdout).hexdigest() if result.returncode == 0 else None


def file_digest(path):
    """The SHA-256 of a file, or None when the snapshot does not have it."""
    try:
        with open(path, "rb") as f:
            return hashlib.sha256(f.read()).hexdigest()
    except OSError:
        return None


def split_arg_view(args, project, split_names, built, own=None, rev=None, extra=()):
    """A csc command line without what an assembly split changes on purpose:
    (the other options, sorted; the define symbols; {(option, file name):
    content digest} for every file option). Sources, outputs and the
    references among the split assemblies differ by design. A reference to
    an assembly the proof builds itself (built) is compared by name: it is
    rebuilt from the compared sources, with a new MVID each time. Any other
    file, a plugin, an engine or package assembly or an analyzer, is compared
    by content, since each side reads it from its own snapshot."""
    options, defines, files = [], set(), {}
    for arg, from_rsp2 in [(a, False) for a in args] + [(a, True) for a in extra]:
        if is_source(arg):
            continue
        if is_define(arg):
            defines.update(d for d in define_value(arg).split(";") if d)
            continue
        key, sep, value = arg.partition(":")
        option = key.lstrip("-/").lower()
        if sep and option in ("out", "refout", "doc", "pdb", "errorlog", "generatedfilesout"):
            continue
        if sep and option in PATH_OPTIONS:
            value = value.strip('"')
            option = "reference" if option == "r" else option
            if option == "reference" and assembly_of(value) in split_names:
                continue
            if option == "reference" and assembly_of(value) in built:
                files[(option, assembly_of(value))] = "built"
            elif option == "additionalfile" and own and os.path.basename(value) in {
                    n + UNITY_ADDITIONAL_FILE for n in {own} | (split_names if own in split_names else set())}:
                # Unity writes one per assembly, named after it (a synthesized
                # part still reads FROM's): matched by that role, and by content.
                files[(option, "<assembly>" + UNITY_ADDITIONAL_FILE)] = file_digest(
                    value if os.path.isabs(value) else os.path.join(project, value))
            elif from_rsp2 and not os.path.isabs(value):
                # The .rsp2 is passed as it is; the compiler runs in the
                # exported tree, so a relative path is the revision's file.
                files[(option, value)] = blob_digest(rev, value)
            else:
                # Keyed by where the file is (two files may share a name):
                # inside the snapshot by its path there, else absolute.
                full = value if os.path.isabs(value) else os.path.join(project, value)
                inside = os.path.relpath(full, project)
                files[(option, full if inside.startswith("..") else inside)] = file_digest(full)
            continue
        options.append(arg)
    return sorted(options), defines, files


UNITY_ADDITIONAL_FILE = ".UnityAdditionalFile.txt"


def action_view(job, project, problems, where):
    """The Csc node's command line with its response files by role: the
    job's own .rsp and .rsp2 (whose arguments are returned, for comparison
    like the .rsp's), any other @file refused; every other token as it is,
    since it reaches the compiler too."""
    tokens, extra = [], []
    # The node's own assembly (a synthesized part runs FROM's node).
    name = os.path.basename(job[2].get("Annotation", "")).split(".dll")[0]
    for token in shlex.split(job[2]["Action"]):
        if not token.startswith("@"):
            tokens.append(token)
            continue
        path = token[1:]
        base = os.path.basename(path)
        if base == name + ".rsp":
            tokens.append("@<rsp>")
        elif base == name + ".rsp2":
            tokens.append("@<rsp2>")
            full = path if os.path.isabs(path) else os.path.join(project, path)
            if os.path.isfile(full):
                extra += read_rsp(full)
            else:
                problems.append(f"{where}: its compiler command reads {token}, which the snapshot does not have")
        else:
            problems.append(f"{where}: its compiler command reads {token}, which the proof does not compare")
    return tokens, extra


def split_arg_refusals(jobs, head_jobs, split, base_project, head_project, base_rev=None, head_rev=None):
    """Where the head's compiler inputs differ from the base's beyond the split:
    each head assembly against its base assembly (FROM for a part, the same
    name otherwise) in each configuration must have the same options and
    defines, and read no file the base does not read with the same content
    (a part may read fewer: an asmdef names its references)."""
    source, parts = split
    split_names = {source, *parts}
    built = {job[1] for job in jobs} | {job[1] for job in head_jobs}
    heads = {(job[0], job[1]): job for job in head_jobs}
    problems = []
    for job in jobs:
        configuration, name = job[0], job[1]
        others = [p for p in parts if (configuration, p) in heads] if name == source else [name]
        base_action, base_extra = action_view(job, base_project, problems, f"{configuration}: {name} (base)")
        options, defines, files = split_arg_view(job[3], base_project, split_names, built, name, base_rev, base_extra)
        for other in others:
            if (configuration, other) not in heads:
                continue
            where = f"{configuration}: {other}" + (f" (from {name})" if other != name else "")
            head_job = heads[(configuration, other)]
            action, extra = action_view(head_job, head_project, problems, where)
            if action != base_action:
                problems.append(f"{where}: another compiler command: {' '.join(action)} (base: {' '.join(base_action)})")
            o, d, f = split_arg_view(head_job[3], head_project, split_names, built, other, head_rev, extra)
            if o != options:
                problems.append(f"{where}: other options: {sorted(set(o) ^ set(options)) or 'their order or count'}")
            if d != defines:
                problems.append(f"{where}: other defines: {', '.join(sorted(d ^ defines))}")
            for key, digest in sorted(f.items()):
                if key not in files:
                    problems.append(f"{where}: reads {key[0]}:{key[1]}, which the base does not")
                elif files[key] != digest:
                    problems.append(f"{where}: {key[0]}:{key[1]} has other contents than the base's")
    return problems


def check_compile_inputs(snapshot, base, head):
    """Refuse compile-input changes between the compared revisions, in every
    mode (a live Unity project has no revision to compare with), and, for a
    snapshot, between its revision and each compared one."""
    changed = compile_input_diff(base, head)
    if changed:
        sys.exit(f"compare_il.py: {head} changes what Unity compiles or how, relative to {base} "
                 f"({', '.join(changed[:5])}{' ...' if len(changed) > 5 else ''}); one compile plan cannot build both. "
                 "Prove the code change and the compile-input change separately.")
    check_snapshot_inputs(snapshot, (base, head))


def check_snapshot_inputs(snapshot, revs):
    """Refuse a compared revision whose compile inputs differ from those of the
    snapshot's revision (a live Unity project has no revision)."""
    manifest = os.path.join(snapshot, "manifest.json")
    if not os.path.isfile(manifest):
        return
    with open(manifest, encoding="utf-8") as f:
        snapshot_rev = json.load(f)["rev"]
    for rev in revs:
        changed = compile_input_diff(snapshot_rev, rev)
        if changed:
            sys.exit(f"compare_il.py: {rev} changes what Unity compiles or how, relative to the compile-input snapshot's "
                     f"revision {snapshot_rev[:12]} ({', '.join(changed[:5])}{' ...' if len(changed) > 5 else ''}); the snapshot's "
                     "compile plan would not show it. Make a snapshot of that revision.")


def resolve_stacked(owners, base_files, declarations=None):
    """(assembly -> [path], problems) for a layout change's base that the snapshot does not compile as it is.

    A slice stacked on another split that has not merged yet has a base with
    part files the snapshot's DAG does not list (owners: source path ->
    assembly for every file the DAG's response files list; base_files: the
    base's C# files under Assets). Only a part file is accepted:
    `<Type>.<Part>.cs` beside a `<Type>.cs` the DAG compiles, whose top-level
    types are all partial types the primary file declares partial
    (declarations: path -> [(full name, partial, nested)] of the part and
    primary files, from `SourceProof partials`), so an unrelated class with
    a part's name is refused. A part is compiled on both sides into its
    primary file's assembly as the DAG records it: a partial type is in one
    assembly. Any other file the DAG lacks, or a file the DAG lists that the
    base lacks, means the snapshot is from another revision, which is
    refused."""
    problems = [f"the compile-input snapshot compiles {path}, which the base does not have: it is from another revision"
                for path in sorted(set(owners) - set(base_files))]
    extras = {}
    for path in sorted(set(base_files) - set(owners)):
        name = os.path.basename(path)
        primary = f"{os.path.dirname(path)}/{name.split('.')[0]}.cs"
        if name.count(".") < 2 or primary not in owners:
            problems.append(f"the compile-input snapshot does not compile {path}, which is not a part file of a type it compiles "
                            f"(no {primary}): it is from another revision")
            continue
        if declarations is not None:
            top = [(type_name, partial) for type_name, partial, nested in declarations.get(path, []) if not nested]
            primary_partials = {type_name for type_name, partial, nested in declarations.get(primary, []) if partial and not nested}
            strays = sorted(type_name for type_name, partial in top if not partial or type_name not in primary_partials)
            if not top or strays:
                problems.append(f"{path} is named like a part of {primary}, but declares {', '.join(strays) or 'no type'}, which is not a partial "
                                "type that file declares: the snapshot is from another revision")
                continue
        extras.setdefault(owners[primary], []).append(path)
    return extras, problems


def declarations_at(rev, paths):
    """path -> [(full name, partial, nested)] of the type declarations of files at a revision (SourceProof partials)."""
    if not paths:
        return {}
    dotnet = find_dotnet()
    subprocess.run([dotnet, "build", PROOF_PROJECT, "-c", "Release", "-v", "q", "--nologo"], check=True, capture_output=True)
    with tempfile.TemporaryDirectory(prefix="rs-compare-il-partials-") as folder:
        for path, text in git_blobs(rev, sorted(paths)).items():
            os.makedirs(os.path.dirname(os.path.join(folder, path)), exist_ok=True)
            with open(os.path.join(folder, path), "wb") as f:
                f.write(text)
        output = subprocess.run([dotnet, PROOF_DLL, "partials", "--root", folder, *sorted(paths)],
                                capture_output=True, text=True, check=True).stdout
    found = {}
    for line in output.splitlines():
        path, name, partial, nested = line.split("\t")
        found.setdefault(path, []).append((name, partial == "partial", nested == "nested"))
    return found


def stacked_base(base, owners):
    """resolve_stacked for the base revision, exiting on its problems."""
    files = [p for p in tree_files(base) if p.endswith(".cs") and not unity_ignores(p)]
    candidates = sorted(set(files) - set(owners))
    primaries = {f"{os.path.dirname(p)}/{os.path.basename(p).split('.')[0]}.cs" for p in candidates}
    extras, problems = resolve_stacked(owners, files, declarations_at(base, set(candidates) | (primaries & set(files))))
    if problems:
        sys.exit("compare_il.py: " + "; ".join(problems))
    return extras


def joined(*mappings):
    """The union of assembly -> [path] mappings, each list sorted."""
    result = {}
    for mapping in mappings:
        for name, paths in mapping.items():
            result[name] = sorted(set(result.get(name, [])) | set(paths))
    return result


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
        tracked = {p for p in tree_files(rev) if p.endswith(".cs") and not unity_ignores(p)}
        missing = sorted(tracked - sources - set(added))
        if missing:
            sys.exit(
                f"compare_il.py: the compile-input snapshot {snapshot} is stale for {rev}: it does not "
                f"compile {len(missing)} tracked C# file(s) (first: {missing[0]}).\n"
                f"Run:\n  python3 -I tools/format/snapshot_inputs.py refresh --unity-project <your worktree> --rev {rev}")


def first_party_at(revs):
    """The first-party C# files of the compared revisions (first_party_files'
    rules with each revision's .editorconfig and blobs), not the checkout's,
    which may lack files and so drop an assembly from the plan."""
    found = set()
    for rev in revs:
        paths = [p for p in tree_files(rev, "Assets") if p.endswith(".cs")]
        blobs = git_blobs(rev, paths)
        included, _ = first_party_files.classify_files(
            paths, first_party_files.parse_vendored_globs(git_text(rev, ".editorconfig")), header=lambda path: blobs[path])
        found.update(included)
    return found


def git_blobs(rev, paths):
    """path -> the bytes of each file at a revision, read in one `git cat-file --batch`."""
    request = "".join(f"{rev}:{path}\n" for path in paths).encode("utf-8")
    output = subprocess.run(["git", "cat-file", "--batch"], cwd=ROOT, input=request, capture_output=True, check=True).stdout
    blobs, offset = {}, 0
    for path in paths:
        newline = output.index(b"\n", offset)
        header = output[offset:newline].split()
        if len(header) != 3 or header[1] != b"blob":
            sys.exit(f"compare_il.py: git cat-file cannot read {rev}:{path}")
        size = int(header[2])
        blobs[path] = output[newline + 1:newline + 1 + size]
        offset = newline + 1 + size + 1
    return blobs


def plan(unity_project, dag, players, moves=None, added=(), revs=()):
    """(configuration, assembly name, csc node, rsp args, sources) for each first-party assembly.

    The first-party set, the asmdefs and the DAG's file list come from the
    compared revisions (revs), not the checkout, which may be on another
    branch or lack files."""
    moves = moves or {}
    back = {new: old for old, new in moves.items()}
    first_party = {back.get(f, f) for f in (first_party_at(revs) if revs else first_party_files.classify(ROOT)[0])}
    # The asmdefs of a compared revision, which check_compile_inputs keeps the
    # snapshot's, not of the checkout.
    definitions = asmdefs(revs[0] if revs else "HEAD")
    nodes = csc_nodes(unity_project, dag)
    # A DAG from a revision with fewer files still compiles, without them.
    compiled = {a for name in nodes for a in read_rsp(rsp_path(unity_project, dag, name)) if is_source(a)}
    compiled |= {moves[a] for a in compiled if a in moves}
    files = {rev: {p for p in tree_files(rev) if p.endswith(".cs") and not unity_ignores(p)} for rev in revs}
    tracked = set().union(*files.values()) if files else set(subprocess.run(
        ["git", "ls-files", "-z", "--", "Assets/*.cs"], cwd=ROOT, capture_output=True, check=True).stdout.decode("utf-8").split("\0"))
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
        absent = [s for s in sources for rev, have in files.items() if s not in have and moves.get(s, s) not in have] if files else \
            [s for s in sources if not os.path.isfile(os.path.join(ROOT, s)) and not os.path.isfile(os.path.join(ROOT, moves.get(s, s)))]
        if absent:
            sys.exit(f"compare_il.py: {dag}/{name}.rsp lists files a compared revision does not have (first: {absent[0]}); "
                     "let Unity compile this revision there first")
        jobs.append(("editor", name, node, args, sources))
        for configuration, defines in players.items():
            if in_player(name, player_platform(configuration), defines, definitions):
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
                        help="a C# file the head adds, compiled into the head build of ASSEMBLY, which must be the "
                             "assembly Unity compiles it into (repeatable)")
    parser.add_argument("--partial-split", action="store_true",
                        help="a class split into partial files (H3g): every C# file the head adds is compiled, members are "
                             "compared as sets, fields in order, generated names paired, MonoScript tables decoded (IlLayout)")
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
    layout_change = bool(args.partial_split or args.member_moves)
    if layout_change and (args.namespace_map or args.member_renames or args.generated_names or args.paths
                          or args.drop_attribute):
        sys.exit("compare_il.py: --partial-split and --member-moves are proofs of their own")
    split = load_split(args.split) if args.split else None
    if not split and (args.base_inputs or args.head_inputs or args.strings or args.synthesize_split):
        sys.exit("compare_il.py: --base-inputs, --head-inputs, --strings and --synthesize-split go with --split")
    if split and (args.namespace_map or args.member_renames or args.generated_names or args.local_names or args.paths
                  or args.added or args.drop_attribute or layout_change):
        sys.exit("compare_il.py: --split is a proof of its own")
    if args.member_moves and (args.namespace_map or args.member_renames or args.generated_names or args.local_names
                              or args.paths or args.drop_attribute or args.partial_split or split):
        sys.exit("compare_il.py: --member-moves is a proof of its own (it pairs generated names itself)")
    if args.member_moves:
        args.added = args.added + member_move_files(args.member_moves, args.base, args.added)
    if args.synthesize_split and args.head_inputs:
        sys.exit("compare_il.py: --synthesize-split builds the head from the base's inputs; drop --head-inputs")
    moves = load_moves(args.namespace_map)
    if split:
        base_project = snapshot_inputs.resolve(args.base_inputs or args.inputs, args.unity_project, (args.base,))
        head_project = base_project if args.synthesize_split else snapshot_inputs.resolve(
            args.head_inputs or args.inputs, args.unity_project, (args.head,))
    else:
        base_project = head_project = snapshot_inputs.resolve(args.inputs, args.unity_project, (args.base, args.head))
    owners = dag_owners(base_project, args.dag)
    added = new_files(args.base, args.head, args.added, layout_change, owners)
    # A layout change stacked on another split that has not merged: the base's
    # part files the snapshot lacks are compiled on both sides.
    stacked = stacked_base(args.base, owners) if layout_change else {}
    head_extra = joined(stacked, added)
    added_paths = {path for paths in head_extra.values() for path in paths}
    if split:
        # The split changes what Unity compiles on purpose, but only by its new
        # asmdefs: anything else is refused, and each side is held to the
        # snapshot it is built from.
        refused = split_input_refusals(args.base, args.head)
        if refused:
            sys.exit(f"compare_il.py: {args.head} changes what Unity compiles beyond the split, relative to {args.base} "
                     f"({', '.join(refused[:5])}{' ...' if len(refused) > 5 else ''}). Prove that change separately.")
        check_snapshot_inputs(base_project, (args.base,))
        if not args.synthesize_split:
            check_snapshot_inputs(head_project, (args.head,))
    else:
        check_compile_inputs(base_project, args.base, args.head)
    if not args.unity_project:
        if base_project == head_project:
            check_snapshot(base_project, (args.base, args.head), moves, added_paths)
        else:
            check_snapshot(base_project, (args.base,))
            check_snapshot(head_project, (args.head,))

    players = player_defines(base_project, args.player_dag, args.player_define_sets) if args.player_dag else {}
    jobs = plan(base_project, args.dag, players, moves, added_paths, (args.base,) if split else (args.base, args.head))
    unknown = sorted(set(head_extra) - {job[1] for job in jobs})
    if unknown:
        sys.exit(f"compare_il.py: the head adds files to assemblies the DAG does not compile: {', '.join(unknown)}")
    if args.synthesize_split:
        refused = synthesized_asmdef_refusals(args.base, args.head, split, args.synthesize_split)
        if refused:
            sys.exit("compare_il.py: the head's asmdefs are not the split --synthesize-split builds:\n  " + "\n  ".join(refused))
        head_jobs = synthesize(jobs, split[0], split[1], args.synthesize_split)
    elif head_project != base_project:
        head_players = player_defines(head_project, args.player_dag, args.player_define_sets) if args.player_dag else {}
        head_jobs = plan(head_project, args.dag, head_players, revs=(args.head,))
    else:
        head_jobs = jobs
    if split:
        problems = split_arg_refusals(jobs, head_jobs, split, base_project, head_project, args.base, args.head)
        if problems:
            sys.exit("compare_il.py: the head's compiler inputs differ from the base's beyond the split:\n  "
                     + "\n  ".join(problems[:20]) + ("\n  ..." if len(problems) > 20 else ""))
    dotnet = find_dotnet()
    subprocess.run([dotnet, "build", PROOF_PROJECT, "-c", "Release", "-v", "q", "--nologo"],
                   check=True, capture_output=True)
    # The --paths methods are the game's, whatever its assembly is called.
    game = game_name({job[1] for job in jobs})
    print_symbols(jobs, dotnet, game, moves, added_paths)
    for name, files in sorted(stacked.items()):
        print(f"In the base but not in the snapshot (a stacked split), compiled into {name} on both sides: {', '.join(files)}")
    for name, files in sorted(added.items()):
        print(f"New in the head, compiled into {name}: {', '.join(files)}")
    tree = os.path.join(work, "tree")
    for side, rev, side_jobs, project in (("base", args.base, jobs, base_project), ("head", args.head, head_jobs, head_project)):
        print(f"Building {side} ({rev})", flush=True)
        export(rev, tree)
        build(side_jobs, project, tree, os.path.join(work, side), moves if side == "head" else None,
              head_extra if side == "head" else stacked)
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
             *(["--partial-split"] if args.partial_split else []),
             *(["--member-moves", os.path.abspath(args.member_moves)] if args.member_moves else []),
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
