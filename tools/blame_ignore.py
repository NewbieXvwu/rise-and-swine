"""Check .git-blame-ignore-revs, the commits `git blame` skips.

`git blame --ignore-revs-file` reads every line that is not blank and does
not start with '#' as an object name. An abbreviated hash makes the whole
command fail with "fatal: invalid object name", so each entry must be a full
40-character lowercase commit hash. An entry this clone does not have is
accepted: a shallow clone cannot ask for its type, and the format is still
what git parses.
"""
import os
import re
import subprocess

PATH = ".git-blame-ignore-revs"
HASH = re.compile(r"[0-9a-f]{40}\Z")


def object_type(root, name):
    """The type git reports for name, or None when this clone does not have it."""
    result = subprocess.run(
        ["git", "cat-file", "-t", name],
        cwd=root, capture_output=True, text=True,
    )
    if result.returncode != 0:
        return None
    return result.stdout.strip()


def check(root):
    """Problems in root's .git-blame-ignore-revs, one line per problem."""
    path = os.path.join(root, PATH)
    if not os.path.exists(path):
        return []
    problems = []
    with open(path, encoding="utf-8") as handle:
        for number, line in enumerate(handle, 1):
            entry = line.rstrip("\r\n")
            if not entry.strip() or entry.startswith("#"):
                continue
            if not HASH.fullmatch(entry):
                problems.append(
                    f"{PATH}:{number}: {entry!r} is not a full 40-character lowercase commit hash"
                )
                continue
            kind = object_type(root, entry)
            if kind is not None and kind != "commit":
                problems.append(f"{PATH}:{number}: {entry} is a {kind}, not a commit")
    return problems
