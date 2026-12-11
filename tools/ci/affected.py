#!/usr/bin/env python3
"""Decide which slow checks a change can affect.

Usage:
    affected.py <check> [--files-from FILE]   (file list on stdin by default)
    affected.py unity-inputs-key [ROOT]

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

The rules are deliberately narrow. A wrong "no" lets a pull request skip a
check it needed; the full checks still run on every push to main, so such a
miss shows up there, after the merge, instead of being lost.
"""

import hashlib
import os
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
    "tools/ci/reload_flake.py",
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
    # AssemblySplit's self-test checks the split tool's scope rules, and
    # FindClassifier's its hazards (it compiles the name checker's YAML
    # reader and Unity stub into itself). GameApi compiles the name checker
    # and the rename tool's guards into itself.
    "format-selftests": ("tools/format/", "tools/namecheck/", "tools/analysis/unity_yaml.py", "tools/analysis/AssemblySplit/",
                         "tools/analysis/FindClassifier/", "tools/analysis/GameApi/"),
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

# The full level rebake (RiseAndSwine.Tests.LevelBakeTests.RebakingEveryLevelChangesNoFile) is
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
    "tools/ci/reload_flake.py",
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


def level_bake_inputs(path=None):
    """The paths in level-bake-inputs.txt, or None when it cannot be read."""
    try:
        with open(path or LEVEL_BAKE_INPUTS, encoding="utf-8") as f:
            return {line.strip() for line in f if line.strip() and not line.startswith("#")}
    except OSError:
        return None


def main_script(asset):
    """The file a part of a partial type belongs to: `Dir/Type.Part.cs` is
    `Dir/Type.cs`, which tools/format/SplitPartial names its parts after (H3g).
    The baker lists the script Unity binds a component by, the main file;
    the code it runs is in every part. Any other path is itself."""
    folder, _, name = asset.rpartition("/")
    parts = name.split(".")
    if len(parts) < 3 or parts[-1] != "cs":
        return asset
    return (folder + "/" if folder else "") + parts[0] + ".cs"


def level_bake_affected(path, inputs):
    asset = path[: -len(".meta")] if path.endswith(".meta") else path
    script = main_script(asset)
    if asset.startswith(LEVEL_BAKE_PREFIXES) or asset in LEVEL_BAKE_FILES or script in LEVEL_BAKE_FILES:
        return True
    if asset.startswith("Assets/Scripts/") and asset.endswith((".asmdef", ".asmref")):
        return True
    if inputs is None:
        # No list: any prefab, script or level data could be an input.
        return asset.startswith("Assets/") and asset.endswith((".prefab", ".cs", ".bytes"))
    return asset in inputs or script in inputs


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
            if check == "level-parity" and (asset in LEVEL_PARITY_FILES or main_script(asset) in LEVEL_PARITY_FILES):
                return True, f"{path} is part of the parity check"
        elif check == "unity":
            if unity_affected(path):
                return True, f"{path} is read by Unity"
        elif path.startswith(SELF):
            return True, f"{path} changes how checks are chosen"
        elif path.startswith(RULES[check]) and not path.startswith(RULE_UNREAD.get(check, ())):
            return True, f"{path} is part of what {check} covers"
    return False, f"none of the {len(paths)} changed file(s) can affect {check}"


def unity_inputs_key(root):
    """(key, file count) of the Unity inputs of the tree at HEAD in root; see the module docstring."""
    listing = subprocess.run(["git", "-C", root, "ls-tree", "-r", "-z", "--full-tree", "HEAD"],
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
    if len(argv) in (2, 3) and argv[1] == "unity-inputs-key":
        try:
            key, count = unity_inputs_key(argv[2] if len(argv) == 3 else ".")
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
