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

import sys

# Paths Unity never reads: the Unity compile, tests and Play mode smoke test
# (tools/ci/local-unity-check.sh) cannot be affected by them. Everything else
# (Assets/, Packages/, ProjectSettings/, .gitattributes, unknown paths) runs.
# tools/physics-replay/ holds the baselines PhysicsReplay.cs reads, and the
# check script itself is what it would skip, so both stay relevant.
UNITY_UNAFFECTED_PREFIXES = (".agents/", ".claude/", ".github/", "docs/", "tools/")
UNITY_UNAFFECTED_FILES = {".git-blame-ignore-revs", "LICENSE"}
UNITY_AFFECTED_PREFIXES = ("tools/physics-replay/", "tools/ci/local-unity-check.sh")

# Changes that alter how the GitHub checks are chosen or run. Unity does not
# read them, so they do not force the Unity check.
SELF = ("tools/ci/affected.py", ".github/workflows/checks.yml")

# The self-tests of the C# tools prove that each tool rejects what it must.
# They only change when the tool changes. The name checker's self-test also
# copies Assets/Scripts as its fixture, so a game change can break one of its
# cases; that is fixture drift, caught by the full run on main.
RULES = {
    "namecheck-selftest": ("tools/namecheck/",),
    # RenameMembers and NamespacePass compile tools/namecheck/*.cs into themselves.
    "format-selftests": ("tools/format/", "tools/namecheck/"),
    "actionlint": (".github/",),
}

CHECKS = ("unity",) + tuple(RULES)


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
        elif path.startswith(RULES[check]):
            return True, f"{path} is part of what {check} covers"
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
