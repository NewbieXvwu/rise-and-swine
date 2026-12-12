#!/usr/bin/env python3
"""Compiles two revisions with Unity's own compiler inputs and compares the IL.

Usage:
  python3 -I tools/format/compare_il.py [--inputs SNAPSHOT | --unity-project DIR] [--dag 200b0aE] \
      [--player-dag 200000P [--no-player-define-sets]] [--local-names] [--generated-names] [--member-renames JSON] [--namespace-map JSON] \
      [--paths TYPE::METHOD ...] [--added PATH=ASSEMBLY ...] [--partial-split | --member-moves PLAN] \
      --base REV --head REV --work DIR

For each assembly a Bee DAG (`200b0aE` is the Editor) compiles from files
under Assets/, the vendored e2d and MentalTools ones included, the script runs the exact `csc` command Bee ran (from `Library/Bee/<dag>.dag.json`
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
player configurations use the Editor's references. The macOS IL2CPP player
is built once more for each set of scripting defines a build script adds
(tools/namecheck/expected/player-defines.txt at --base and --head, their union,
as tools/ci/compile-check.py), such as `macos-il2cpp+RS_PLAYER_REPLAY` for the
replay player, so code only those players compile is compared too
(--no-player-define-sets leaves them out). A source that tests one of those
defines when no job of its assembly defines it is refused: its code would go
unseen. `-define:` values may be `;`-separated, and a job argument that is an
unexpanded `@` response file is refused, since its defines are unknown.

With --namespace-map (the map NamespacePass apply --map writes), the head is
the namespace pass: its sources are the base's with each moved file at its new
path, sorted by path as Unity sorts them, and SourceProof compares the base
under the new type names (IlNamespaces). A map entry whose old name has a
'/' (`Ns.Outer/Inner`) moves that nested type to the top level under its new
name; the base is compared with the type moved (see tools/format/README.md, "A
nested type moved to the top level").

Each side compiles the C# files its revision has, not the DAG's list: a file
the DAG does not list (one the head adds, or one a stacked PR's base branch
adds before main has it) is compiled into the assembly Unity's rules give it
at that revision (tools/ci/unity_assemblies.py: the nearest .asmdef or
.asmref, else the predefined assemblies of the Plugins, Standard Assets and
Editor folders), in every configuration that has the assembly, in Unity's
source order; a file the DAG lists that the revision does not have is left
out. The script prints each such file. Every file the DAG lists must be in
the assembly the rules give it at that revision too. It stops when that
cannot be done: a layout the rules do not model (an .asmdef in Assets or in a
firstpass folder, an .asmref that names no assembly under Assets), a file's
assembly is one the DAG does not compile (a new asmdef), the DAG compiles a
file into another assembly than the rules (a stale DAG, or a live project's
whose asmdefs differ), or the revision deletes every file of an assembly. With
--split, each side's DAG must list exactly its revision's files, each in its
rules' assembly (the dry run's parts count as FROM). --added
PATH=ASSEMBLY (repeatable) is not needed, and stays as an assertion: the base
must not have PATH, the head must, and the head must compile it into
ASSEMBLY, so a mistake fails instead of compiling the file elsewhere.

With --partial-split (a class split into partial files, H3g) or
--member-moves (members moved to other types), SourceProof compares the builds
as a layout change (IlLayout, IlMoves). A layout change only adds files: a
head that deletes a C# file, changes or deletes a script's .meta, or gives a
new script .meta an execution order, is refused. Its base may be a slice
stacked on another split that has not merged yet: the base's part files the
DAG does not list are compiled on both sides, as above.

--member-moves PLAN proves a slice that moves static members (H3g-2) or moves
members into helpers the owner holds (H5 3c). SourceProof il --member-moves changes the base as
the plan says and compares the head with it (IlMoves; the plan format is in
tools/format/README.md, "Moving members into helpers"). A helper's file the
base does not have is compiled into the head build of the plan's assembly, and
--added asserts it as for any new file. A plan lookup is checked only in a
build that has its declaring type (an Editor-only type is in neither player
build); one whose type is in no compared build is refused once, at the end, so
a stale lookup cannot hide by never applying.

The compile plan is the snapshot's: its response files, and the asmdefs of
the base for which assemblies a player includes (with Unity's `||` define
constraints). A head that changes what Unity compiles or how relative to the
base (an .asmdef or .asmref, a response file or plugin .dll under Assets,
anything under Packages, the player settings) is refused in every mode but
--split (below), and so is a compared revision that changes them relative to
the revision the compile inputs are from: the snapshot's, or a live Unity
checkout's HEAD, which must have no local changes to them (its DAG's files
under Packages are in no source list side_sources checks).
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
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import snapshot_inputs  # noqa: E402
import unity_assemblies  # noqa: E402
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


def define_values(arg):
    """The symbols one -define: argument defines; csc separates them with `;`."""
    return [d for d in define_value(arg).split(";") if d]


def job_defines(args, where):
    """The defines of a job's arguments, sorted.

    csc accepts `-define:A;B` and, through an @file, another response file.
    The proof reads the job's own .rsp itself and does not expand an @file
    there (a --split .rsp2 is compared separately), so a job that reads one is
    refused rather than assumed to define nothing.
    """
    defines = set()
    for arg in args:
        if arg.startswith("@"):
            sys.exit(f"compare_il.py: {where} reads the response file {arg}, which this tool does not expand, so the "
                     "defines of that job are unknown; put its arguments in the assembly's own .rsp")
        if is_define(arg):
            defines.update(define_values(arg))
    return sorted(defines)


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
# checker keeps in step with Assets (tools/ci/compile-check.py reads the same
# file). It is read from the compared revisions, not the checkout: a head that
# adds a define must be covered even when the checkout is on another branch.
PLAYER_DEFINE_SETS = "tools/namecheck/expected/player-defines.txt"


def player_define_sets(revs):
    """The distinct non-empty define sets of PLAYER_DEFINE_SETS at each revision, each sorted.

    The sets of every revision are unioned: a symbol either compared revision's
    build scripts add must be defined by some compared configuration."""
    if isinstance(revs, str):
        revs = (revs,)
    sets = set()
    for rev in dict.fromkeys(revs):
        try:
            text = git_text(rev, PLAYER_DEFINE_SETS)
        except subprocess.CalledProcessError:
            sys.exit(f"compare_il.py: {rev} has no {PLAYER_DEFINE_SETS}, so the player define sets it adds cannot be read")
        sets.update(tuple(sorted(set(words[1:]))) for words in (line.split() for line in text.splitlines())
                    if len(words) > 1 and not words[0].startswith("#"))
    return sorted(sets, key=lambda defines: (len(defines), defines))


def uncovered_player_symbols(tested, jobs, define_sets):
    """(assembly, symbol) pairs of define_sets that an assembly's sources test
    but no job of that assembly defines.

    tested maps assembly -> the symbols its sources test; jobs are plan()'s.
    Coverage is per assembly: one assembly's replay job must not hide another
    assembly's branch that no configuration compiles (an asmdef with
    `defineConstraints: ["!RS_PLAYER_REPLAY"]`, say)."""
    player = {d for defines in define_sets for d in defines}
    uncovered = []
    for name in sorted(tested):
        defined = set()
        for configuration, job_name, _, args, _ in jobs:
            if job_name == name:
                defined.update(job_defines(args, f"{configuration}: {name}"))
        uncovered += [(name, symbol) for symbol in sorted(tested[name] & (player - defined))]
    return uncovered


def player_platform(configuration):
    """The asmdef platform of a player configuration (`macos-il2cpp+RS_PLAYER_REPLAY` is macOS's)."""
    return PLAYERS[configuration.split("+")[0]][0]


def player_defines(unity_project, player_dag, define_sets=()):
    """Each player configuration's defines, from the player DAG's response file of the game's assembly.

    define_sets are the sets a build script adds (player_define_sets of the
    compared revisions): the macOS IL2CPP player is built once more for each,
    as `macos-il2cpp+RS_PLAYER_REPLAY`."""
    dag = os.path.join(unity_project, "Library", "Bee", "artifacts", player_dag + ".dag")
    path = game_rsp(dag)
    if not path:
        sys.exit(
            f"compare_il.py: this compile-input snapshot has no player DAG ({dag} has no response file of the game's assembly). "
            "Run a player build in the worktree, then "
            "python3 -I tools/format/snapshot_inputs.py refresh --unity-project <worktree> --rev <rev>; "
            "or omit --player-dag for an Editor-only comparison.")
    defines = job_defines(read_rsp(path), path)
    if "UNITY_STANDALONE_OSX" not in defines or any(d.startswith("UNITY_EDITOR") for d in defines):
        sys.exit(f"compare_il.py: {path} is not a macOS player build")
    configurations = {}
    for name, (_, removed, added) in PLAYERS.items():
        kept = [d for d in defines if d not in removed and d != "ENABLE_IL2CPP"]
        configurations[name] = kept + [d for d in added if d not in kept]
    macos = configurations["macos-il2cpp"]
    for extra in define_sets:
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


def revision_files(rev):
    """(every file under Assets at rev, read(path) -> its text at rev or None)."""
    def read(path):
        result = subprocess.run(["git", "cat-file", "blob", f"{rev}:{path}"], cwd=ROOT, capture_output=True)
        return result.stdout.decode("utf-8-sig") if result.returncode == 0 else None

    return tree_files(rev), read


def dag_sources(unity_project, dag):
    """assembly -> the sources the DAG lists, for every assembly it compiles."""
    return {name: [a for a in read_rsp(rsp_path(unity_project, dag, name)) if is_source(a)]
            for name in csc_nodes(unity_project, dag)}


def side_sources(rev, listed, files, read, moves=None, strict=False, aliases=None):
    """assembly -> the sources Unity compiles at rev, from the DAG's lists (see the module docstring).

    listed is dag_sources(); files and read are revision_files(rev). With
    moves (the namespace pass's head), the DAG's files are at their new paths.
    With strict, rev must have exactly the files the DAG lists. aliases maps
    an assembly Unity's rules name at rev to the DAG's assembly that builds it
    (the split's dry run builds each part from FROM's list). Every file must
    be in the DAG's assembly of the rules' (unity_assemblies.assign). Exits
    with every reason when the DAG's command lines cannot compile rev.
    """
    moves = moves or {}
    aliases = aliases or {}
    expected = {moves.get(s, s): name for name, sources in listed.items() for s in sources if s.startswith("Assets/")}
    try:
        owner = {path: aliases.get(name, name) for path, name in unity_assemblies.assign(files, read)[0].items()}
    except ValueError as error:
        sys.exit(f"compare_il.py: {rev}: {error}")
    extra = sorted(p for p in owner if p not in expected)
    gone = sorted(p for p in expected if p not in owner)
    problems = []
    if strict:
        problems += [f"{p}: the DAG does not compile it" for p in extra]
        problems += [f"{p}: the DAG compiles it, {rev} does not have it" for p in gone]
    else:
        problems += [f"{p}: Unity compiles it into {owner[p]}, which the DAG does not compile (a new assembly definition?)"
                     for p in extra if owner[p] not in listed]
    # A stale DAG, or a live project's, that compiles a file elsewhere than
    # the revision's asmdefs say would build other code than Unity does.
    problems += [f"{p}: Unity compiles it into {owner[p]} at {rev}, the DAG into {expected[p]} (a moved or changed "
                 "assembly definition?)" for p in sorted(owner) if p in expected and owner[p] != expected[p]]
    result = {}
    for name, sources in listed.items():
        kept = [s for s in (moves.get(s, s) for s in sources) if not s.startswith("Assets/") or s in owner]
        own = kept + [p for p in extra if owner[p] == name]
        if sources and not own:
            problems.append(f"{name}: {rev} deletes every file the DAG compiles into it")
        # Bee lists an assembly's sources in ordinal order.
        result[name] = own if own == sources else sorted(own, key=lambda s: s.encode("utf-8"))
    if problems:
        sys.exit(f"compare_il.py: the compile inputs cannot compile {rev}:\n  " + "\n  ".join(problems)
                 + "\nIf the compile-input snapshot is stale, run:\n  python3 -I tools/format/snapshot_inputs.py refresh "
                 f"--unity-project <your worktree> --rev {rev}")
    if not strict:
        for path in extra:
            print(f"{rev}: {path} is compiled into {owner[path]} (the DAG does not list it)")
        for path in gone:
            print(f"{rev}: {path} is left out of {expected[path]} ({rev} does not have it)")
    return result


def load_added(values, base, head):
    """assembly -> [path] from --added PATH=ASSEMBLY, each checked against the two revisions (and by check_added)."""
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


def check_added(added, sources, head):
    """Each --added file is in the head's build of the assembly it names (load_added)."""
    for assembly, paths in added.items():
        for path in paths:
            actual = [name for name, files in sources.items() if path in files]
            if actual != [assembly]:
                sys.exit(f"compare_il.py: --added {path}={assembly}: Unity compiles it into "
                         f"{', '.join(actual) or 'no assembly'} at {head}")


def load_plan(path):
    """A --member-moves plan as JSON; MoveStatics plans allow // and /* */ comments."""
    with open(path, encoding="utf-8-sig") as f:
        text = f.read()
    out = []
    i = 0
    in_string = False
    escaped = False
    while i < len(text):
        c = text[i]
        if in_string:
            out.append(c)
            if escaped:
                escaped = False
            elif c == "\\":
                escaped = True
            elif c == '"':
                in_string = False
            i += 1
        elif c == '"':
            in_string = True
            out.append(c)
            i += 1
        elif text.startswith("//", i):
            newline = text.find("\n", i)
            if newline < 0:
                break
            i = newline
        elif text.startswith("/*", i):
            end = text.find("*/", i + 2)
            i = len(text) if end < 0 else end + 2
        else:
            out.append(c)
            i += 1
    return json.loads(_strip_trailing_commas("".join(out)))


def _strip_trailing_commas(text):
    """Drop a comma before a closing brace or bracket; json accepts neither."""
    out = []
    i = 0
    in_string = False
    escaped = False
    while i < len(text):
        c = text[i]
        if in_string:
            out.append(c)
            if escaped:
                escaped = False
            elif c == "\\":
                escaped = True
            elif c == '"':
                in_string = False
            i += 1
            continue
        if c == '"':
            in_string = True
        elif c == ",":
            j = i + 1
            while j < len(text) and text[j].isspace():
                j += 1
            if j < len(text) and text[j] in "}]":
                i += 1
                continue
        out.append(c)
        i += 1
    return "".join(out)


def member_move_files(plan, base, added):
    """--added values for the helper files of a --member-moves plan that the base does not have."""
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


def unapplied_lookups(plan, applied):
    """The plan's lookups that no compared build checked, each once.

    IlMoves checks a lookup only in a build whose base or head has its
    declaring type (an Editor-only type is in neither player build), and
    compare_il.py collects the ones each build reported. An entry whose type
    is in no compared build was checked nowhere: it is stale, and would
    otherwise pass by never applying."""
    missing, seen = [], set()
    for lookup in plan.get("lookups", []):
        entry = (lookup["method"], lookup["string"])
        if lookup["method"] not in applied and entry not in seen:
            seen.add(entry)
            missing.append(lookup)
    return missing


def layout_refusals(changes, read=None):
    """What a layout change may not do, from `git diff --name-status --no-renames` rows.

    It only adds C# files and their new .meta files: a deleted script, or a
    script .meta that changed or went away, is refused. A script's .meta holds
    the GUID prefabs and scenes bind the component by and its execution order
    (LevelManager.cs.meta sets -190), which no IL comparison sees. read(path)
    returns a new file's text: a new script .meta must keep the default
    execution order (0, as Unity reads a .meta without one), since a part
    file's MonoScript may carry the type too."""
    refused = []
    for status, path in changes:
        if status == "A" and path.endswith(".cs.meta") and read is not None:
            orders = [line.split(":", 1)[1].strip() for line in read(path).splitlines()
                      if line.strip().startswith("executionOrder:")]
            if any(order != "0" for order in orders):
                refused.append(f"a new script .meta keeps the default execution order 0, but {path} has {', '.join(orders)}")
    deleted = sorted(path for status, path in changes if status == "D" and path.endswith(".cs"))
    if deleted:
        refused.append("a layout change only adds C# files, but the head deletes " + ", ".join(deleted))
    metas = sorted(path for status, path in changes if status != "A" and path.endswith(".cs.meta"))
    if metas:
        refused.append("a layout change keeps every existing script .meta (its GUID binds the component, it sets the "
                       "execution order), but the head changes " + ", ".join(metas))
    return refused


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
    """Refuse compile-input changes between the compared revisions, and
    between the revision the compile inputs are from and each compared one."""
    changed = compile_input_diff(base, head)
    if changed:
        sys.exit(f"compare_il.py: {head} changes what Unity compiles or how, relative to {base} "
                 f"({', '.join(changed[:5])}{' ...' if len(changed) > 5 else ''}); one compile plan cannot build both. "
                 "Prove the code change and the compile-input change separately.")
    check_snapshot_inputs(snapshot, (base, head))


def inputs_revision(project):
    """(the revision a snapshot's or a live Unity checkout's compile inputs are
    from, what to call it). A live checkout's is its HEAD, which must have
    every compile input of its working tree: a file under Packages its DAG
    compiles, say, is not in the source lists side_sources() checks."""
    manifest = os.path.join(project, "manifest.json")
    if os.path.isfile(manifest):
        with open(manifest, encoding="utf-8") as f:
            return json.load(f)["rev"], "the compile-input snapshot's revision"
    where = f"the live Unity project {project}"
    head = subprocess.run(["git", "rev-parse", "--verify", "HEAD^{commit}"], cwd=project, capture_output=True, text=True)
    if head.returncode != 0:
        sys.exit(f"compare_il.py: {where} is not a Git checkout, so its compile inputs cannot be checked against "
                 "the compared revisions. Use a compile-input snapshot (--inputs).")
    fields = subprocess.run(["git", "status", "--porcelain", "-z", "--untracked-files=all", "--", "Assets", "Packages", "ProjectSettings"],
                            cwd=project, capture_output=True, check=True).stdout.decode("utf-8").split("\0")
    paths = []
    while fields and fields[0]:
        entry = fields.pop(0)
        paths.append(entry[3:])
        if entry[0] in "RC":
            # A rename's or copy's source path follows as its own field.
            paths.append(fields.pop(0))
    local = compile_input_changes(paths)
    if local:
        sys.exit(f"compare_il.py: {where} has local changes to what Unity compiles ({', '.join(local[:5])}"
                 f"{' ...' if len(local) > 5 else ''}), which no revision has. Commit or revert them, or use a snapshot.")
    rev = head.stdout.strip()
    if subprocess.run(["git", "cat-file", "-e", rev + "^{commit}"], cwd=ROOT, capture_output=True).returncode != 0:
        sys.exit(f"compare_il.py: {where} is at {rev[:12]}, which this repository does not have. Fetch it first.")
    return rev, f"{where}'s revision"


def check_snapshot_inputs(snapshot, revs):
    """Refuse a compared revision whose compile inputs differ from those of the
    revision of the snapshot or the live Unity checkout (inputs_revision)."""
    inputs_rev, what = inputs_revision(snapshot)
    for rev in revs:
        changed = compile_input_diff(inputs_rev, rev)
        if changed:
            sys.exit(f"compare_il.py: {rev} changes what Unity compiles or how, relative to {what} "
                     f"{inputs_rev[:12]} ({', '.join(changed[:5])}{' ...' if len(changed) > 5 else ''}); its "
                     "compile plan would not show it. Make a snapshot of that revision.")


def plan(unity_project, dag, players, rev):
    """(configuration, assembly name, csc node, rsp args, sources) for each assembly the DAG compiles from Assets.

    The vendored assemblies (e2d, MentalTools) are compared too: the game
    reads their constants (LevelLoader, e2dConstants), so a change there can
    change physics. The sources are the DAG's; side_sources() gives each
    revision's. Which assemblies a player includes comes from rev's asmdefs,
    which check_compile_inputs keeps the snapshot's, not the checkout's."""
    definitions = asmdefs(rev)
    nodes = csc_nodes(unity_project, dag)
    jobs = []
    for name, node in sorted(nodes.items()):
        args = read_rsp(rsp_path(unity_project, dag, name))
        sources = [a for a in args if is_source(a)]
        if not any(s.startswith("Assets/") for s in sources):
            continue
        # Refuse an @file the proof does not expand before anything is built.
        job_defines(args, f"editor: {name}")
        jobs.append(("editor", name, node, args, sources))
        for configuration, defines in players.items():
            if in_player(name, player_platform(configuration), defines, definitions):
                edited = [a for a in args if not is_define(a)] + ["-define:" + d for d in defines]
                jobs.append((configuration, name, node, edited, sources))
    return jobs


def symbols(dotnet, tree, sources):
    """assembly -> the symbols its sources (in an exported revision) test with #if."""
    found = {}
    for name, paths in sources.items():
        files = sorted(p for p in paths if p.startswith("Assets/"))
        if not files:
            continue
        found[name] = set(subprocess.run([dotnet, PROOF_DLL, "symbols", "--root", tree, *files],
                                         capture_output=True, text=True, check=True).stdout.split())
    return found


def print_symbols(jobs, game, listed):
    """The symbols the compiled sources test, and whether the game's assembly defines them in each configuration."""
    listed = sorted(listed)
    configurations = {}
    for configuration, name, _, args, _ in jobs:
        if name == game:
            configurations[configuration] = set(job_defines(args, f"{configuration}: {name}"))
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


def build(jobs, unity_project, tree, out_root, side=None):
    """Compiles the jobs in tree, each assembly from its sources in side (side_sources) or else the job's own."""
    built = {}
    for configuration, name, node, args, sources in build_order(jobs):
        if side is not None:
            sources = side[name]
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
    parser.add_argument("--player-define-sets", action=argparse.BooleanOptionalAction, default=True,
                        help="with --player-dag, also the macOS IL2CPP player with each define set a build script adds "
                             "(tools/namecheck/expected/player-defines.txt), such as the replay player's RS_PLAYER_REPLAY "
                             "(the default; --no-player-define-sets leaves them out)")
    parser.add_argument("--local-names", action="store_true",
                        help="ignore the names of compiler-generated fields made for hoisted and captured locals (H2)")
    parser.add_argument("--generated-names", action="store_true",
                        help="ignore the compiler's ordinal in compiler-generated type, method and lambda cache names and the order it "
                             "puts in generated types, for a deleted method or an added field that renumbers them")
    parser.add_argument("--member-renames",
                        help="member rename mapping (RenameMembers, H3/H4): the base is compared under the new names, the head may add the attributes it asks for; "
                             "entries with \"becomes\" turn methods into accessors and fields into trivial properties' backing fields (H5 step 4c, IlAccessors)")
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
    parser.add_argument("--added", action="append", default=[], metavar="PATH=ASSEMBLY",
                        help="an assertion: the base lacks the C# file PATH, the head has it and compiles it into "
                             "ASSEMBLY (repeatable; the file is compiled without it)")
    layout = parser.add_mutually_exclusive_group()
    layout.add_argument("--partial-split", action="store_true",
                        help="a class split into partial files (H3g): members are "
                             "compared as sets, fields in order, generated names paired, MonoScript tables decoded (IlLayout)")
    layout.add_argument("--member-moves", metavar="PLAN",
                        help="move static members (H3g-2) or members into owned helpers (H5 3c): SourceProof il "
                             "--member-moves with PLAN in every assembly; each helper file the base lacks is compiled into "
                             "the head build of the plan's assembly")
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
    if layout_change and (args.namespace_map or args.member_renames or args.generated_names or args.paths
                          or args.drop_attribute):
        sys.exit("compare_il.py: --partial-split and --member-moves are proofs of their own")
    split = load_split(args.split) if args.split else None
    if not split and (args.base_inputs or args.head_inputs or args.strings or args.synthesize_split):
        sys.exit("compare_il.py: --base-inputs, --head-inputs, --strings and --synthesize-split go with --split")
    if split and (args.namespace_map or args.member_renames or args.generated_names or args.local_names or args.paths
                  or args.added or args.drop_attribute or layout_change):
        sys.exit("compare_il.py: --split is a proof of its own")
    if args.member_moves and args.local_names:
        sys.exit("compare_il.py: --member-moves is a proof of its own (it pairs generated names itself)")
    moves_plan = None
    if args.member_moves:
        moves_plan = load_plan(args.member_moves)
        args.added = args.added + member_move_files(moves_plan, args.base, args.added)
    if args.synthesize_split and args.head_inputs:
        sys.exit("compare_il.py: --synthesize-split builds the head from the base's inputs; drop --head-inputs")
    moves = load_moves(args.namespace_map)
    if split:
        base_project = snapshot_inputs.resolve(args.base_inputs or args.inputs, args.unity_project, (args.base,))
        head_project = base_project if args.synthesize_split else snapshot_inputs.resolve(
            args.head_inputs or args.inputs, args.unity_project, (args.head,))
    else:
        base_project = head_project = snapshot_inputs.resolve(args.inputs, args.unity_project, (args.base, args.head))
    if layout_change:
        refused = layout_refusals(name_status(args.base, args.head, "Assets"), lambda path: git_text(args.head, path))
        if refused:
            sys.exit("compare_il.py: " + "; ".join(refused))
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
    # Each side's sources, checked before anything is built. The split's dry
    # run divides the base's lists itself (synthesize), so it builds the jobs'.
    base_side = side_sources(args.base, dag_sources(base_project, args.dag), *revision_files(args.base), strict=bool(split))
    # The dry run builds the head's parts from the base's list of FROM
    # (synthesize, which synthesized_asmdef_refusals holds to the plan's folders).
    aliases = {part: split[0] for part in split[1]} if args.synthesize_split else None
    head_side = side_sources(args.head, dag_sources(head_project, args.dag), *revision_files(args.head), moves, strict=bool(split),
                             aliases=aliases)
    added = load_added(args.added, args.base, args.head)
    check_added(added, head_side, args.head)
    if split:
        base_side = head_side = None

    define_sets = player_define_sets((args.base, args.head))
    extra_sets = define_sets if args.player_define_sets else ()
    players = player_defines(base_project, args.player_dag, extra_sets) if args.player_dag else {}
    jobs = plan(base_project, args.dag, players, args.base)
    planned = {job[1] for job in jobs}
    unknown = sorted(name for side in (base_side, head_side) if side for name, sources in side.items()
                     if name not in planned and any(s.startswith("Assets/") for s in sources))
    if unknown:
        sys.exit(f"compare_il.py: a compared revision has files under Assets in assemblies the DAG compiles from none: {', '.join(unknown)}")
    if args.member_renames:
        # SourceProof compares each assembly with the entries of that
        # assembly: an entry of an assembly no job builds would go unchecked.
        with open(args.member_renames, encoding="utf-8-sig") as f:
            mapped = {entry.get("assembly") for entry in json.load(f)}
        unknown = sorted(str(a) for a in mapped - {job[1] for job in jobs if job[0] == "editor"})
        if unknown:
            sys.exit(f"compare_il.py: --member-renames names assemblies the Editor DAG does not compile: {', '.join(unknown)}")
    if args.synthesize_split:
        refused = synthesized_asmdef_refusals(args.base, args.head, split, args.synthesize_split)
        if refused:
            sys.exit("compare_il.py: the head's asmdefs are not the split --synthesize-split builds:\n  " + "\n  ".join(refused))
        head_jobs = synthesize(jobs, split[0], split[1], args.synthesize_split)
    elif head_project != base_project:
        head_players = player_defines(head_project, args.player_dag, extra_sets) if args.player_dag else {}
        head_jobs = plan(head_project, args.dag, head_players, args.head)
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
    tree = os.path.join(work, "tree")
    listed = set()
    for side, rev, side_jobs, project, sources in (("base", args.base, jobs, base_project, base_side),
                                                   ("head", args.head, head_jobs, head_project, head_side)):
        print(f"Building {side} ({rev})", flush=True)
        export(rev, tree)
        tested = symbols(dotnet, tree, sources or {job[1]: job[4] for job in side_jobs})
        uncovered = uncovered_player_symbols(tested, side_jobs, define_sets)
        if uncovered:
            missing = ", ".join(f"{symbol} (in {name})" for name, symbol in uncovered)
            assemblies = {name for name, _ in uncovered}
            sys.exit(f"compare_il.py: {rev}'s sources test {missing}, which no compared configuration of "
                     f"{'those assemblies' if len(assemblies) > 1 else 'that assembly'} defines (only the player builds of "
                     "tools/namecheck/expected/player-defines.txt do), so the code under it would not be compared. Give "
                     "--player-dag 200000P, without --no-player-define-sets, or check the assembly's defineConstraints.")
        for assembly_symbols in tested.values():
            listed |= assembly_symbols
        build(side_jobs, project, tree, os.path.join(work, side), sources)
    shutil.rmtree(tree)
    print_symbols(jobs, game, listed)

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
    moves_owner = moves_plan["assembly"] if moves_plan is not None else None
    owner_proved = []
    lookups_dir = os.path.join(work, "lookups")
    applied = set()
    reports = 0
    if moves_plan is not None:
        shutil.rmtree(lookups_dir, ignore_errors=True)
        os.makedirs(lookups_dir)
    for configuration, name, _, rsp_args, _ in jobs:
        search = []
        for arg in rsp_args:
            key, sep, value = arg.partition(":")
            if sep and key.lstrip("-/").lower() in ("r", "reference"):
                folder = os.path.dirname(value if os.path.isabs(value) else os.path.join(base_project, value))
                if folder not in search:
                    search += [folder]
        # IlMoves checks a plan's lookups only in a build that has their
        # declaring type; each build reports the entries that applied, for the
        # check after the loop that every entry applied in some build.
        lookups_report = os.path.join(lookups_dir, f"{configuration}-{name}.txt") if moves_plan is not None else None
        result = subprocess.run(
            [dotnet, PROOF_DLL, "il", *[a for f in search for a in ("--search", f)],
             *(["--local-names"] if args.local_names else []),
             *(["--generated-names"] if args.generated_names else []),
             *(["--member-renames", os.path.abspath(args.member_renames)] if args.member_renames else []),
             # A mapped member compiled only for the Editor is absent from a
             # player; the Editor's build must have every one.
             *(["--player"] if args.member_renames and configuration != "editor" else []),
             *(["--namespace-map", os.path.abspath(args.namespace_map)] if args.namespace_map else []),
             *(["--partial-split"] if args.partial_split else []),
             *(["--member-moves", os.path.abspath(args.member_moves)] if args.member_moves else []),
             *(["--lookups-report", lookups_report] if lookups_report else []),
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
        if lookups_report is not None and os.path.isfile(lookups_report):
            with open(lookups_report, encoding="utf-8") as f:
                applied.update(line.strip() for line in f if line.strip())
            reports += 1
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
    if moves_plan is not None and reports == len(jobs):
        # Every build reported. A lookup whose declaring type is in none of
        # them was checked nowhere: refuse it once, so a stale entry cannot
        # hide by never applying.
        missing = unapplied_lookups(moves_plan, applied)
        for lookup in missing:
            print(f"compare_il.py: --member-moves: the lookup {lookup['method']} \"{lookup['string']}\" "
                  "applies in no compared build: none has its declaring type")
        if missing:
            return 1
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
