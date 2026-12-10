#!/usr/bin/env python3
"""Decide which slow checks a change can affect.

Usage:
    affected.py <check> [--files-from FILE]   (file list on stdin by default)
    affected.py unity-inputs-key [ROOT [REV]]
    affected.py same-compile-config PROJECT BASE
    affected.py compile-config-key PROJECT
    affected.py runtime-tests PROJECT BASE HEAD WORK [--log FILE]
    affected.py il-candidate [--files-from FILE]   (`git diff --no-renames --name-status` lines)

<check> is unity, level-bake, level-parity, namecheck-selftest,
format-selftests, actionlint, or any.
"any" says "no" only when every check may be skipped: the GitHub run of such
a pull request repeats exactly what a local `python3 -I tools/check.py` ran,
so the PR can merge after the local run without waiting for it.

unity-inputs-key prints a hash of the paths and contents of every file of the
tree checked out in ROOT (HEAD; default: the current directory) that Unity
reads (the unity rule), and of this file, whose rule picks them. Two trees with the same key give every Unity check
the same inputs, so local-unity-check.sh reuses a full level rebake or parity
check that passed on one for the other. It is deliberately the whole Unity
side, not the narrower level-bake and level-parity selections: those choose
when a PR needs the phases, but the phases also read the replay test
assemblies, project settings (physics, tags), packages and whatever a level
loads, which those lists do not name.

Prints "yes" when the check must run and "no" when it may be skipped, with
the reason on stderr. A check is skipped only when every changed path is on
that check's list of paths it cannot be affected by. An empty or unreadable
file list means "yes": when in doubt, run.

runtime-tests decides whether the local Unity check must run the tests of
what runs in the Editor (the Play Mode tests, the PhysicsReplay and
PhysicsReplayCoveredByParity Edit Mode categories, the full level rebake and
the full parity check) for the tree at HEAD, checked out in PROJECT, merged
onto BASE (main). It prints "no" only on proof that nothing they run or read
changed: every file Unity reads that differs between BASE and HEAD is a C#
file under Assets/ edited in place, the IL proof's own tools are BASE's, and
PROJECT's tools/format/compare_il.py, given the compile-input snapshot of
BASE's own trees, finds every first-party assembly identical (see
runtime_tests). Anything else, a failure or a timeout included, prints
"yes". WORK is a scratch folder outside the repository, deleted before and
after; --log keeps the proof's output. A "no" also needs every edited file
to compile into an assembly the proof compared. il-candidate prints "yes"
for a change the IL proof may decide (same_runtime_candidate) and "no"
otherwise, without running the proof: the merge queue can put such changes
in a batch of their own, which is the only batch whose runtime tests the
proof can leave out; the proof still decides.

same-compile-config prints "yes" when the Editor that last compiled PROJECT
ran, for every assembly, exactly the compiler action and arguments (every
response file the action passes, in order) of the snapshot the proof of
BASE used: the check asks after its recompile, since the proof only holds
for that configuration. compile-config-key prints a hash of that
configuration, which the record of a full pass carries.

The rules are deliberately narrow. A wrong "no" lets a pull request skip a
check it needed; the full checks still run on every push to main, so such a
miss shows up there, after the merge, instead of being lost.
"""

import hashlib
import json
import os
import re
import shlex
import shutil
import signal
import subprocess
import sys

# Paths Unity never reads: the Unity compile, tests and Play mode smoke test
# (tools/ci/local-unity-check.sh) cannot be affected by them. Everything else
# (Assets/, Packages/, ProjectSettings/, .gitattributes, unknown paths) runs.
# tools/physics-replay/ holds the baselines PhysicsReplay.cs reads, and the
# check script itself (with the worktree helper it sources, and the tool and
# YAML reader that turn Unity's audio off in the checkout) is what it would
# skip, so both stay relevant; so does the tool that keeps its staged asset
# bundles.
UNITY_UNAFFECTED_PREFIXES = (".agents/", ".claude/", ".github/", "docs/", "tools/")
UNITY_UNAFFECTED_FILES = {".git-blame-ignore-revs", "LICENSE"}
UNITY_AFFECTED_PREFIXES = (
    "tools/physics-replay/",
    "tools/ci/local-unity-check.sh",
    "tools/ci/local-unity-check-worktree.sh",
    "tools/ci/unity-test-run.sh",
    "tools/ci/unity_test_plan.py",
    "tools/ci/explicit-tests.eval",
    "tools/ci/editor_lock.py",
    "tools/ci/editor_reset.py",
    "tools/ci/unity_audio.py",
    "tools/ci/staged_bundles.py",
    "tools/analysis/unity_yaml.py",
    "tools/ci/level-bake-inputs.txt",
)

# Changes that alter how the GitHub checks are chosen or run. Unity does not
# read them, so they do not force the Unity check.
SELF = ("tools/ci/affected.py", ".github/workflows/checks.yml")

# The self-tests of the C# tools prove that each tool rejects what it must.
# They only change when the tool changes. The name checker's self-test also
# copies Assets/Scripts as its fixture, so a game change can break one of its
# cases; that is fixture drift, caught by the full run on main.
RULES = {
    # GameCodeParity runs tools/format/first_party_files.py against the
    # checker's port of it.
    "namecheck-selftest": ("tools/namecheck/", "tools/format/first_party_files.py"),
    # RenameMembers and NamespacePass compile tools/namecheck/*.cs into
    # themselves; namespace_pass.py reads assets with unity_yaml.py.
    "format-selftests": ("tools/format/", "tools/namecheck/", "tools/analysis/unity_yaml.py"),
    "actionlint": (".github/",),
}

# Files under a rule's paths that its self-test never reads. The name
# checker's self-test builds its fixture from Assets/Scripts, a fixed list of
# assets and the tool's other lists (SelfTest.BuildFixture), and its style
# cases write baselines of their own; the H2/H3 PRs that only update the
# style baselines (12 of the 38 merged PRs of 12-07 to 12-09 that ran this
# 13-23 minute self-test) cannot change its result. A wrong entry here shows
# up on main, where the self-test always runs.
RULE_UNREAD = {
    "namecheck-selftest": ("tools/namecheck/style-debt/", "tools/namecheck/README.md"),
}

# The full level rebake (LevelBakeTests.RebakingEveryLevelChangesNoFile) is
# [Explicit] and takes minutes, so the Unity check runs it only when a change
# can alter what LevelBaker.BakeAll() writes: a level's data, loader or
# template prefabs and the scripts they are made of (the baker lists them in
# level-bake-inputs.txt), the baked levels, the code that bakes and loads
# them, or the Unity version and packages, whose serialization and prefab
# code write the files. The other project settings (EditorSettings among
# them) are not listed: the pilot's double bake (RebakingThePilotChangesNoFile)
# runs in every Unity check and sees a setting that changes what a bake writes.
# An assembly definition under Assets/Scripts decides which assembly the
# scripts the bakes are made of compile into, and Unity writes that assembly
# into each component's m_EditorClassIdentifier.
LEVEL_BAKE_PREFIXES = ("Assets/Editor/LevelBake/", "Assets/LevelBaked/", "Assets/Resources/levels/", "Assets/Tests/LevelBake/")
LEVEL_BAKE_FILES = {
    "Assets/Scripts/Game/Levels/BakedLevel.cs",
    "Assets/Scripts/Game/Levels/BakedLevelLoader.cs",
    "Assets/Scripts/Game/Core/BundleDataObject.cs",
    "Assets/Scripts/Game/Core/LevelDataNameAttribute.cs",
    "Assets/Scripts/Game/Levels/LevelLoader.cs",
    "Assets/Scripts/Game/Levels/ObjectDeserializer.cs",
    "Packages/manifest.json",
    "Packages/packages-lock.json",
    "ProjectSettings/ProjectVersion.txt",
    "tools/ci/level-bake-inputs.txt",
}
LEVEL_BAKE_INPUTS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "level-bake-inputs.txt")

# The full baked level parity check (PhysicsReplayTests.BakedLevelsMatchBytes)
# is [Explicit] and takes about 20 minutes. It runs when the bakes can change
# (everything level-bake selects) and when the check itself changes: the
# replay harness, the snapshot it compares, the game code the snapshot asks
# (the light pool's objects, the silent audio clock's play-on-awake), the
# scripts that request it and judge its result, and the plan that leaves the
# replays it covers out of the Edit Mode tests when it runs.
LEVEL_PARITY_FILES = {
    "tools/ci/local-unity-check.sh",
    "tools/ci/unity-test-run.sh",
    "tools/ci/unity_test_plan.py",
    "tools/ci/explicit-tests.eval",
    "tools/ci/editor_lock.py",
    "tools/ci/editor_reset.py",
    "Assets/Scripts/Game/Replay/LevelSceneSnapshot.cs",
    "Assets/Scripts/Game/Core/PhysicsReplay.cs",
    "Assets/Scripts/Game/Core/PhysicsTrace.cs",
    "Assets/Scripts/Game/Presentation/PointLightContainer.cs",
    "Assets/Scripts/Game/Audio/AudioOutput.cs",
    "Assets/Tests/PhysicsReplay/PhysicsReplayTests.cs",
}

CHECKS = ("unity", "level-bake", "level-parity") + tuple(RULES)

# The tools the IL proof runs (compare_il.py, SourceProof and what they
# import) are the tree under test's own, which runtime_tests only trusts when
# they are main's: a change to them is no proof of anything.
PROOF_TOOLS = ("tools/format/", "tools/ci/game_assembly.py", "tools/ci/unity_audio.py", "tools/analysis/unity_yaml.py")
# Files that change how dotnet builds SourceProof, wherever they are.
PROOF_BUILD_FILES = ("Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "global.json",
                     "nuget.config", "NuGet.Config")
# How long the proof may take; about 85 s on 12-10 (28 assemblies).
PROOF_SECONDS = 1200
PROOF_SUMMARY = re.compile(r"^(\d+) assemblies compared, (\d+) different\.$")
PROOF_IDENTICAL = re.compile(r"^editor: ([^ ]+)\.dll: identical \(")
# The Editor's Bee DAG, whose response files say what Unity compiles.
EDITOR_DAG = "200b0aE"


def level_bake_inputs(path=None):
    """The paths in level-bake-inputs.txt, or None when it cannot be read."""
    try:
        with open(path or LEVEL_BAKE_INPUTS, encoding="utf-8") as f:
            return {line.strip() for line in f if line.strip() and not line.startswith("#")}
    except OSError:
        return None


def level_bake_affected(path, inputs):
    asset = path[: -len(".meta")] if path.endswith(".meta") else path
    if asset.startswith(LEVEL_BAKE_PREFIXES) or asset in LEVEL_BAKE_FILES:
        return True
    if asset.startswith("Assets/Scripts/") and asset.endswith((".asmdef", ".asmref")):
        return True
    if inputs is None:
        # No list: any prefab, script or level data could be an input.
        return asset.startswith("Assets/") and asset.endswith((".prefab", ".cs", ".bytes"))
    return asset in inputs


def unity_affected(path):
    if path.startswith(UNITY_AFFECTED_PREFIXES):
        return True
    if path in UNITY_UNAFFECTED_FILES:
        return False
    if "/" not in path and path.endswith(".md"):
        return False
    return not path.startswith(UNITY_UNAFFECTED_PREFIXES)


def affected(check, paths, inputs_path=None):
    """Returns (needed, reason) for one check and a list of changed paths."""
    paths = [p.strip() for p in paths if p.strip()]
    if not paths:
        return True, "no list of changed files"
    if check == "any":
        for one in CHECKS:
            needed, reason = affected(one, paths, inputs_path)
            if needed:
                return True, f"{one}: {reason}"
        return False, f"none of the {len(paths)} changed file(s) can affect a check beyond tools/check.py"
    if check not in CHECKS:
        raise ValueError(f"unknown check {check!r}; known: {', '.join(CHECKS)}, any")
    inputs = level_bake_inputs(inputs_path) if check in ("level-bake", "level-parity") else None
    for path in paths:
        if check in ("level-bake", "level-parity"):
            if level_bake_affected(path, inputs):
                return True, f"{path} can change the baked levels"
            asset = path[: -len(".meta")] if path.endswith(".meta") else path
            if check == "level-parity" and asset in LEVEL_PARITY_FILES:
                return True, f"{path} is part of the parity check"
        elif check == "unity":
            if unity_affected(path):
                return True, f"{path} is read by Unity"
        elif path.startswith(SELF):
            return True, f"{path} changes how checks are chosen"
        elif path.startswith(RULES[check]) and not path.startswith(RULE_UNREAD.get(check, ())):
            return True, f"{path} is part of what {check} covers"
    return False, f"none of the {len(paths)} changed file(s) can affect {check}"


def same_runtime_candidate(lines):
    """(candidate, reason, edited files) for the lines of `git diff --no-renames
    --name-status BASE HEAD`: a candidate is a change the IL proof can
    decide, one whose every changed file that Unity reads (the unity rule) is
    a C# file under Assets/ that both trees have ("M"), and that leaves the
    proof's tools alone. A C# file added, deleted or renamed changes Unity's
    compiler inputs (its file list) and the script GUIDs assets bind, and
    every other file Unity reads (an asset, a .meta, an .asmdef, a project
    setting, a package, .gitignore, the replay baselines, the check's
    scripts) is not covered by an IL comparison at all. This is only the
    first filter: runtime_tests also requires that every edited file
    compiles into an assembly the proof compared."""
    changes = []
    for line in lines:
        if not line.strip():
            continue
        status, _, path = line.rstrip("\n").partition("\t")
        if not path or "\t" in path:
            return False, f"cannot read the change {line!r}", []
        changes.append((status, path))
    if not changes:
        return False, "no list of changed files", []
    edited = []
    for status, path in changes:
        if path.startswith(PROOF_TOOLS) or os.path.basename(path) in PROOF_BUILD_FILES:
            return False, f"{path} is part of the IL proof", []
        if not unity_affected(path):
            continue
        if not (path.startswith("Assets/") and path.endswith(".cs")):
            return False, f"{path} is read by Unity and is not C#", []
        if status != "M":
            return False, f"{path} is {'added' if status == 'A' else 'deleted' if status == 'D' else 'changed as ' + status}", []
        edited.append(path)
    return True, f"{len(edited)} C# file(s) edited in place and nothing else Unity reads", edited


def run_proof(command, cwd, log, seconds):
    """(exit status, output) of the proof, which is ended with everything it
    started when it runs past seconds (status None)."""
    env = dict(os.environ, MSBUILDDISABLENODEREUSE="1", DOTNET_CLI_USE_MSBUILD_SERVER="0",
               UseSharedCompilation="false")
    # The proof has its own process group, so a signal to this one (the
    # check's exit handler, editor_lock.py) does not reach the compilers it
    # runs: pass it on to the whole group before exiting. The handlers are
    # in place before the proof starts; a signal that comes before the
    # process is known is kept and acted on as soon as it is (GPT-6.2-Astra's
    # re-check of #502).
    state = {"process": None, "signal": None}

    def stop_group():
        try:
            os.killpg(state["process"].pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
        sys.exit(128 + state["signal"])

    def stop(number, _frame):
        state["signal"] = number
        if state["process"] is not None:
            stop_group()

    previous = {number: signal.signal(number, stop) for number in (signal.SIGTERM, signal.SIGINT, signal.SIGHUP)}
    try:
        state["process"] = process = subprocess.Popen(command, cwd=cwd, env=env, stdout=subprocess.PIPE,
                                                      stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                                                      start_new_session=True)
        if state["signal"] is not None:
            stop_group()
        output, _ = process.communicate(timeout=seconds)
        status = process.returncode
    except subprocess.TimeoutExpired:
        os.killpg(process.pid, signal.SIGKILL)
        output, _ = process.communicate()
        status = None
    finally:
        for number, handler in previous.items():
            signal.signal(number, handler)
    text = output.decode("utf-8", "replace")
    if log:
        with open(log, "w", encoding="utf-8") as f:
            f.write(text)
    return status, text


def exact_snapshot(project, base):
    """(path, None) of the compile-input snapshot named after BASE's own
    Assets, Packages and ProjectSettings trees, by PROJECT's
    snapshot_inputs.py (main's, as runtime_tests requires), or (None, why)."""
    tools = os.path.join(project, "tools", "format")
    find = ("import os, sys\nsys.path.insert(0, sys.argv[1])\nimport snapshot_inputs as s\n"
            "print(os.path.join(s.store(), s.key_of(s.trees(sys.argv[2]))))")
    try:
        snapshot = subprocess.run([sys.executable, "-I", "-c", find, tools, base], cwd=project,
                                  capture_output=True, text=True, check=True).stdout.strip()
    except (OSError, subprocess.CalledProcessError) as error:
        return None, f"cannot name the compile-input snapshot of {base[:9]}: {error}"
    if not os.path.isfile(os.path.join(snapshot, "manifest.json")):
        return None, f"no compile-input snapshot of {base[:9]}'s trees ({snapshot})"
    return snapshot, None


def response_files(unity_project):
    """assembly name -> arguments of each response file of the Editor DAG in a
    Unity project or snapshot."""
    folder = os.path.join(unity_project, "Library", "Bee", "artifacts", EDITOR_DAG + ".dag")
    found = {}
    for name in sorted(os.listdir(folder)):
        if name.endswith(".rsp"):
            with open(os.path.join(folder, name), encoding="utf-8-sig") as f:
                found[name[:-len(".rsp")]] = [arg for line in f if line.strip() for arg in shlex.split(line)]
    return found


def is_source(arg):
    return not arg.startswith(("-", "/")) and arg.endswith(".cs")


def csc_nodes(unity_project):
    """assembly name -> the Bee node that compiles it in the Editor DAG of a
    Unity project or snapshot."""
    with open(os.path.join(unity_project, "Library", "Bee", EDITOR_DAG + ".dag.json"), encoding="utf-8") as f:
        nodes = json.load(f)["Nodes"]
    prefix = f"Csc Library/Bee/artifacts/{EDITOR_DAG}.dag/"
    return {node["Annotation"][len(prefix):].split(".dll")[0]: node for node in nodes
            if node.get("Annotation", "").startswith(prefix)}


def read_arguments(path):
    with open(path, encoding="utf-8-sig") as f:
        return [arg for line in f if line.strip() for arg in shlex.split(line)]


def node_arguments(unity_project, node, snapshot=False):
    """The arguments of every response file the node's action passes, in
    order, each file's list after its name. A snapshot keeps the .rsp files
    rewritten to point at its copies (snapshot_inputs.py create) and the
    others as they were; its copies are named back to the paths Unity used,
    which is the only change made."""
    arguments = []
    for action in shlex.split(node["Action"]):
        if not action.startswith("@"):
            continue
        name = action[1:]
        if snapshot:
            path = os.path.join(unity_project, "Library", "Bee", "artifacts", EDITOR_DAG + ".dag", os.path.basename(name))
        else:
            path = name if os.path.isabs(name) else os.path.join(unity_project, name)
        args = read_arguments(path)
        if snapshot and name.endswith(".rsp"):
            copies = os.path.join(unity_project, "files")
            args = [arg.replace(copies + "/abs/", "/").replace(copies + "/project/", "") for arg in args]
        arguments.append(name)
        arguments += args
    return arguments


def same_compile_config(snapshot, project):
    """(same, reason): whether the Editor that last compiled PROJECT ran, for
    every assembly the snapshot compiles, the same compiler (the action, with
    its executable and the response files it passes, and its environment)
    with exactly the same arguments in the same order. The proof compiles
    with the snapshot's; code under #if compiles otherwise in an Editor on
    another target or with other defines, whichever response file adds them
    (GPT-6.2-Astra's review and re-check of #502)."""
    try:
        wanted = csc_nodes(snapshot)
        live = csc_nodes(project)
    except (OSError, ValueError, KeyError) as error:
        return False, f"cannot read the compiler actions: {error}"
    for name, node in sorted(wanted.items()):
        if name not in live:
            return False, f"the Editor compiles no {name}"
        if node["Action"] != live[name]["Action"] or node.get("Env") != live[name].get("Env"):
            return False, f"the Editor runs another compiler action for {name}"
        try:
            ours, theirs = node_arguments(snapshot, node, snapshot=True), node_arguments(project, live[name])
        except OSError as error:
            return False, f"cannot read the response files of {name}: {error}"
        if ours != theirs:
            at = next((i for i, (a, b) in enumerate(zip(ours, theirs)) if a != b), min(len(ours), len(theirs)))
            seen = theirs[at] if at < len(theirs) else "(nothing)"
            return False, f"the Editor compiles {name} with other arguments than the proof ({seen} at {at})"
    return True, f"the Editor compiles all {len(wanted)} assemblies with the proof's exact compiler arguments"


def compile_config_key(project):
    """A hash of what the Editor that last compiled PROJECT asks of the
    compiler for each assembly (action, environment, every response file's
    arguments but the source files), or None when it cannot be read. A full
    pass is recorded under it, so a pass made with other defines does not
    stand in for this configuration."""
    try:
        nodes = csc_nodes(project)
        text = "".join(f"{name}\n{node['Action']}\n{json.dumps(node.get('Env'), sort_keys=True)}\n"
                       + "".join(arg + "\n" for arg in node_arguments(project, node) if not is_source(arg))
                       for name, node in sorted(nodes.items()))
    except (OSError, ValueError, KeyError):
        return None
    return hashlib.sha256(text.encode("utf-8")).hexdigest()[:16] if nodes else None


def runtime_tests(project, base, head, work, log=None, seconds=PROOF_SECONDS):
    """(needed, reason): whether the tests of what runs must run for HEAD on
    BASE; see the module docstring. The proof compiles both revisions with
    Unity's own compiler command lines, those of the snapshot of BASE's
    Assets, Packages and ProjectSettings trees: a candidate changes none of
    them but C# text, so they are HEAD's command lines too. An older
    snapshot is not used even when its file list fits: other references
    could bind the same source differently. The Editor configuration is the
    one the check runs; player-only code is not what it tests."""
    try:
        diff = subprocess.run(["git", "diff", "--no-renames", "--name-status", base, head], cwd=project,
                              capture_output=True, text=True, check=True).stdout
    except (OSError, subprocess.CalledProcessError) as error:
        return True, f"cannot list what changed: {error}"
    candidate, reason, edited = same_runtime_candidate(diff.splitlines())
    if not candidate:
        return True, reason
    tools = os.path.join(project, "tools", "format")
    snapshot, why = exact_snapshot(project, base)
    if not snapshot:
        return True, why
    # Every edited file must compile into an assembly the proof compares:
    # compare_il.py leaves out assemblies with no first-party source, such as
    # the third-party e2d and MentalTools ones (GPT-6.2-Astra's review of
    # #502), and a file no assembly compiles is no proof either.
    try:
        compiled = response_files(snapshot)
        owners = {path: [name for name, args in compiled.items() if path in args] for path in edited}
    except OSError as error:
        return True, f"cannot read the snapshot's response files: {error}"
    shutil.rmtree(work, ignore_errors=True)
    try:
        status, output = run_proof([sys.executable, "-I", os.path.join(tools, "compare_il.py"), "--inputs", snapshot,
                                    "--base", base, "--head", head, "--work", work], project, log, seconds)
    except OSError as error:
        return True, f"the IL proof did not start: {error}"
    finally:
        shutil.rmtree(work, ignore_errors=True)
    if status is None:
        return True, f"the IL proof did not finish within {seconds} s"
    lines = [line for line in output.splitlines() if line.strip()]
    summary = PROOF_SUMMARY.match(lines[-1]) if lines else None
    if status != 0 or not summary:
        first = next((line for line in lines if line.startswith("editor: ") and not PROOF_IDENTICAL.match(line)), None)
        last = first or (lines[-1] if lines else "no output")
        return True, f"the IL proof found a difference or failed (exit {status}): {last[:200]}"
    compared, different = int(summary.group(1)), int(summary.group(2))
    identical = {match.group(1) for match in map(PROOF_IDENTICAL.match, lines) if match}
    if different or compared == 0 or len(identical) != compared:
        return True, f"the IL proof compared {compared} assemblies, {len(identical)} identical, {different} different"
    for path in edited:
        if not owners[path]:
            return True, f"{path} compiles into no assembly of the snapshot"
        uncompared = [name for name in owners[path] if name not in identical]
        if uncompared:
            return True, f"{path} compiles into {uncompared[0]}, which the IL proof does not compare"
    return False, (f"every one of the {compared} assemblies compiles to the same IL as {base[:9]}, "
                   f"each edited file is in one of them, and the change is {reason}")


def unity_inputs_key(root, rev="HEAD"):
    """(key, file count) of the Unity inputs of the tree at rev in root; see the module docstring."""
    listing = subprocess.run(["git", "-C", root, "ls-tree", "-r", "-z", "--full-tree", rev],
                             capture_output=True, check=True).stdout.decode("utf-8")
    blobs = {}
    for item in listing.split("\0"):
        if item:
            meta, path = item.split("\t", 1)
            blobs[path] = meta.split()[2]
    # The rule itself too: main may move it after a PR branched, and a pass
    # recorded under one selection must not be reused under another.
    selected = sorted(path for path in blobs if unity_affected(path) or path == "tools/ci/affected.py")
    digest = hashlib.sha256("".join(f"{path} {blobs[path]}\n" for path in selected).encode("utf-8")).hexdigest()
    return digest[:16], len(selected)


def main(argv):
    if len(argv) >= 2 and argv[1] == "runtime-tests":
        args = argv[2:]
        log = None
        if len(args) == 6 and args[4] == "--log":
            log = args[5]
            args = args[:4]
        if len(args) != 4:
            print(__doc__.strip(), file=sys.stderr)
            return 2
        needed, reason = runtime_tests(*args, log=log)
        print("yes" if needed else "no")
        print(f"runtime-tests: {'run' if needed else 'skip'} ({reason})", file=sys.stderr)
        return 0
    if argv[1:2] == ["il-candidate"] and len(argv) in (2, 4) and (len(argv) == 2 or argv[2] == "--files-from"):
        if len(argv) == 4:
            with open(argv[3], encoding="utf-8") as f:
                lines = f.read().splitlines()
        else:
            lines = sys.stdin.read().splitlines()
        candidate, reason, _ = same_runtime_candidate(lines)
        print("yes" if candidate else "no")
        print(f"il-candidate: {'yes' if candidate else 'no'} ({reason})", file=sys.stderr)
        return 0
    if argv[1:2] == ["same-compile-config"] and len(argv) == 4:
        snapshot, why = exact_snapshot(argv[2], argv[3])
        same, reason = same_compile_config(snapshot, argv[2]) if snapshot else (False, why)
        print("yes" if same else "no")
        print(f"same-compile-config: {'yes' if same else 'no'} ({reason})", file=sys.stderr)
        return 0
    if argv[1:2] == ["compile-config-key"] and len(argv) == 3:
        key = compile_config_key(argv[2])
        if not key:
            print("compile-config-key: cannot read the Editor's compiler actions", file=sys.stderr)
            return 1
        print(key)
        return 0
    if len(argv) in (2, 3, 4) and argv[1] == "unity-inputs-key":
        try:
            key, count = unity_inputs_key(argv[2] if len(argv) >= 3 else ".", argv[3] if len(argv) == 4 else "HEAD")
        except (OSError, subprocess.CalledProcessError) as error:
            print(f"unity-inputs-key: {error}", file=sys.stderr)
            return 2
        print(key)
        print(f"unity-inputs-key: {count} files", file=sys.stderr)
        return 0
    if len(argv) not in (2, 4) or (len(argv) == 4 and argv[2] != "--files-from"):
        print(__doc__.strip(), file=sys.stderr)
        return 2
    if len(argv) == 4:
        with open(argv[3], encoding="utf-8") as f:
            paths = f.read().splitlines()
    else:
        paths = sys.stdin.read().splitlines()
    try:
        needed, reason = affected(argv[1], paths)
    except ValueError as error:
        print(error, file=sys.stderr)
        return 2
    print("yes" if needed else "no")
    print(f"{argv[1]}: {'run' if needed else 'skip'} ({reason})", file=sys.stderr)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
