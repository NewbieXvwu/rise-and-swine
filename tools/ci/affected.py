#!/usr/bin/env python3
"""Decide which slow checks a change can affect.

Usage:
    affected.py <check> [--files-from FILE]   (file list on stdin by default)

<check> is unity, namecheck-selftest, format-selftests, actionlint, or any.
"any" says "no" only when every check may be skipped: the GitHub run of such
a pull request repeats exactly what a local `python3 -I tools/check.py` ran,
so the PR can merge after the local run without waiting for it.

Prints "yes" when the check must run and "no" when it may be skipped, with
the reason on stderr. A check is skipped only when every changed path is on
that check's list of paths it cannot be affected by. An empty or unreadable
file list means "yes": when in doubt, run.

The rules are deliberately narrow. A wrong "no" lets a pull request skip a
check it needed; the full checks still run on every push to main, so such a
miss shows up there, after the merge, instead of being lost.
"""

import ast
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "tools", "analysis"))

import csharp_index  # noqa: E402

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
    "tools/ci/local-unity-check-result.sh",
    "tools/ci/unity-test-run.sh",
    "tools/ci/reload_flake.py",
    "tools/ci/unity_test_plan.py",
    "tools/ci/explicit-tests.eval",
    "tools/ci/editor_lock.py",
    "tools/ci/editor_reset.py",
    "tools/ci/unity_audio.py",
    "tools/ci/staged_bundles.py",
    "tools/analysis/unity_yaml.py",
)

# Changes that alter how the GitHub checks are chosen or run. Unity does not
# read them, so they do not force the Unity check.
SELF = ("tools/ci/affected.py", ".github/workflows/checks.yml")

# The self-tests of the C# tools prove that each tool rejects what it must.
# They only change when the tool changes. The name checker's self-test also
# builds its fixture from Assets/Scripts and edits the real game and fixture
# files by exact text, so a game change can break one of its cases; that is
# fixture drift, and `fixture_inputs` below makes it select the self-test.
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

CHECKS = ("unity",) + tuple(RULES)

SELF_TEST_SOURCE = "tools/namecheck/SelfTest.cs"
SCRIPT_ROOT = "Assets/Scripts"


class _FixtureInputs:
    """The repository files the name checker's self-test reads by name.

    `paths` are exact paths. `names` are script file names it looks up
    anywhere under Assets/Scripts (kept even when the file is gone, so a
    rename or deletion still selects the self-test). `partial_stems` are the
    types whose other partial files it edits too. `unknown` means the
    self-test source could not be read: every game script counts then.
    """

    __slots__ = ("paths", "names", "partial_stems", "unknown")

    def __init__(self, paths=(), names=(), partial_stems=(), unknown=False):
        self.paths = frozenset(paths)
        self.names = frozenset(names)
        self.partial_stems = frozenset(partial_stems)
        self.unknown = unknown


_FIXTURE_INPUTS = None


def _csharp_string(token):
    """The value of a plain or verbatim C# string literal, else None."""
    if token.kind != "string":
        return None
    text = token.text
    if text.startswith("$"):
        # Interpolated strings carry no fixture path we need, and resolving
        # their holes is a job for a compiler, not this reader.
        return None
    if text.startswith('@"'):
        return text[2:-1].replace('""', '"')
    if text.startswith('"'):
        try:
            return ast.literal_eval(text)
        except (SyntaxError, ValueError):
            return text[1:-1]
    return None


def _script_files(root):
    by_name = {}
    for directory, _, files in os.walk(os.path.join(root, SCRIPT_ROOT)):
        for name in files:
            if name.endswith(".cs"):
                path = os.path.relpath(os.path.join(directory, name), root).replace(os.sep, "/")
                by_name.setdefault(name, []).append(path)
    return by_name


def _mentions_partial(root, path):
    try:
        with open(os.path.join(root, path), encoding="utf-8", errors="replace") as handle:
            source = handle.read()
    except OSError:
        return True
    return any(token.text == "partial" for token in csharp_index.tokenize(source, path).tokens)


def _fixture_inputs():
    """The files `Script(fixture, ...)` resolves to, and what it edits there.

    SelfTest.cs names the game files it reads or edits as string literals:
    `Script(fixture, "Button.cs")`, the helper functions that pass such a
    name on, and the prefabs, scenes and other existing files it names as
    literal paths. The comment- and string-aware tokenizer in
    tools/analysis/csharp_index.py reads those literals without a .NET SDK,
    which the CI `plan` job that runs this script does not install. A name
    that is gone from the tree still matches by basename, so renaming a
    script selects the self-test too; so does any file of the same partial
    type, because text can move there (GameManager.LevelFlow.cs, #583).
    """
    global _FIXTURE_INPUTS
    if _FIXTURE_INPUTS is not None:
        return _FIXTURE_INPUTS
    root = ROOT
    try:
        with open(os.path.join(root, SELF_TEST_SOURCE), encoding="utf-8-sig") as handle:
            source = handle.read()
    except OSError:
        _FIXTURE_INPUTS = _FixtureInputs(unknown=True)
        return _FIXTURE_INPUTS

    scripts = _script_files(root)
    paths = set()
    names = set()
    for token in csharp_index.tokenize(source, SELF_TEST_SOURCE).tokens:
        value = _csharp_string(token)
        if not value:
            continue
        value = value.replace("\\", "/")
        if value.endswith(".cs"):
            if "/" not in value:
                names.add(value)
                paths.update(scripts.get(value, ()))
            else:
                if value.startswith(SCRIPT_ROOT + "/"):
                    # Script() takes a bare name, but a full path in the
                    # source still tells us the basename a rename removes.
                    names.add(os.path.basename(value))
                if os.path.isfile(os.path.join(root, value)):
                    paths.add(value)
        elif os.path.isfile(os.path.join(root, value)):
            paths.add(value)

    # A Replace on a Script() path can move text into any file of the same
    # partial type; include the whole group of every script it looks up.
    partial_stems = set()
    looked_up = [path for path in paths if path.startswith(SCRIPT_ROOT + "/") and path.endswith(".cs")]
    if any(_mentions_partial(root, path) for path in looked_up):
        all_scripts = sorted(path for group in scripts.values() for path in group)
        groups = csharp_index.CodeIndex(root, all_scripts, methods=False).partial_groups()
        for path in looked_up:
            for member in groups.get(path, ()):
                paths.add(member)
        partial_stems = {os.path.basename(path)[:-3] for path in looked_up if path in groups}

    # The self-test reads a script's .meta too (Component prefabs, Script();
    # WriteLevel). A meta-only change can break those cases.
    for path in list(paths):
        if path.endswith(".cs") and os.path.isfile(os.path.join(root, path + ".meta")):
            paths.add(path + ".meta")

    _FIXTURE_INPUTS = _FixtureInputs(paths, names, partial_stems)
    return _FIXTURE_INPUTS


def _may_be_fixture_path(path):
    return path.startswith("Assets/") or path == ".editorconfig"


def _is_fixture_path(path, inputs):
    if inputs.unknown:
        return path.startswith(SCRIPT_ROOT + "/")
    if path in inputs.paths:
        return True
    if not path.startswith(SCRIPT_ROOT + "/"):
        return False
    name = path.rsplit("/", 1)[-1]
    if name.endswith(".meta"):
        name = name[:-5]
    if name in inputs.names:
        return True
    return any(name.startswith(stem + ".") for stem in inputs.partial_stems)


def unity_affected(path):
    if path.startswith(UNITY_AFFECTED_PREFIXES):
        return True
    if path in UNITY_UNAFFECTED_FILES:
        return False
    if "/" not in path and path.endswith(".md"):
        return False
    return not path.startswith(UNITY_UNAFFECTED_PREFIXES)


def affected(check, paths):
    """Returns (needed, reason) for one check and a list of changed paths."""
    paths = [p.strip() for p in paths if p.strip()]
    if not paths:
        return True, "no list of changed files"
    if check == "any":
        for one in CHECKS:
            needed, reason = affected(one, paths)
            if needed:
                return True, f"{one}: {reason}"
        return False, f"none of the {len(paths)} changed file(s) can affect a check beyond tools/check.py"
    if check not in CHECKS:
        raise ValueError(f"unknown check {check!r}; known: {', '.join(CHECKS)}, any")
    for path in paths:
        if check == "unity":
            if unity_affected(path):
                return True, f"{path} is read by Unity"
        elif path.startswith(SELF):
            return True, f"{path} changes how checks are chosen"
        elif path.startswith(RULES[check]) and not path.startswith(RULE_UNREAD.get(check, ())):
            return True, f"{path} is part of what {check} covers"
        elif check == "namecheck-selftest" and _may_be_fixture_path(path) and _is_fixture_path(path, _fixture_inputs()):
            return True, f"{path} is read by the {check} fixture"
    return False, f"none of the {len(paths)} changed file(s) can affect {check}"


def main(argv):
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
