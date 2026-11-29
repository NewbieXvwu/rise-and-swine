#!/usr/bin/env python3
"""Pre-commit checks that run without Unity.

Usage: python3 -I tools/check.py [--base <ref>]

Every agent and contributor runs this before each commit (see AGENTS.md).
It exits non-zero and prints one line per problem. Further checks (name
references in level data, prefabs and scenes) are added to CHECKS below.
"""
import argparse
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# Folders whose contents are generated and never committed, but whose own
# .meta files are.
GENERATED_FOLDERS = {
    "Assets/AssetBundles",
    "Assets/StreamingAssets/AssetBundles",
}


def git(*args):
    return subprocess.run(
        ["git", *args], cwd=ROOT, check=True, capture_output=True, text=True
    ).stdout


def project_files():
    """Tracked files plus untracked files that are not ignored."""
    out = git("ls-files", "--cached", "--others", "--exclude-standard", "-z")
    return {f for f in out.split("\0") if f and os.path.exists(os.path.join(ROOT, f))}


def check_meta_files(files):
    """Every asset under Assets/ has a .meta file, and every .meta has its asset."""
    problems = []
    folders = set()
    for f in files:
        parts = f.split("/")
        for i in range(2, len(parts)):
            folders.add("/".join(parts[:i]))
    for f in sorted(files):
        if not f.startswith("Assets/"):
            continue
        if f.endswith(".meta"):
            target = f[:-5]
            if target not in files and target not in folders and target not in GENERATED_FOLDERS:
                problems.append(f"{f}: .meta file without its asset")
        elif f + ".meta" not in files:
            problems.append(f"{f}: missing .meta file")
    for d in sorted(folders):
        if d.startswith("Assets/") and d + ".meta" not in files:
            problems.append(f"{d}: folder without a .meta file")
    return problems


GUID_RE = re.compile(r"^guid: ([0-9a-f]{32})\s*$", re.M)


def check_duplicate_guids(files):
    """No two .meta files share a GUID (happens when a .meta is copied by hand)."""
    seen = {}
    problems = []
    for f in sorted(files):
        if not (f.startswith("Assets/") and f.endswith(".meta")):
            continue
        with open(os.path.join(ROOT, f), encoding="utf-8", errors="replace") as fh:
            m = GUID_RE.search(fh.read())
        if not m:
            problems.append(f"{f}: no guid")
            continue
        guid = m.group(1)
        if guid in seen:
            problems.append(f"{f}: guid {guid} is also used by {seen[guid]}")
        else:
            seen[guid] = f
    return problems


# Hand-written text files. Unity writes trailing spaces in its own YAML
# (`m_Name: `), so .meta, .asset, .prefab, .unity and the like are left out.
WHITESPACE_PATHSPECS = [
    f"*.{ext}"
    for ext in ("cs", "py", "sh", "yml", "yaml", "md", "shader", "cginc", "hlsl", "uss", "uxml", "mm", "m", "h", "json")
]


def check_whitespace(base):
    """No whitespace errors (trailing spaces, conflict markers) in changed lines of hand-written files."""
    if base is None:
        return []
    result = subprocess.run(
        ["git", "diff", "--check", f"{base}...HEAD", "--", *WHITESPACE_PATHSPECS],
        cwd=ROOT, capture_output=True, text=True,
    )
    staged = subprocess.run(
        ["git", "diff", "--check", "--cached", "--", *WHITESPACE_PATHSPECS],
        cwd=ROOT, capture_output=True, text=True,
    )
    out = (result.stdout + staged.stdout).strip()
    return [line for line in out.splitlines() if line and not line.startswith("+")]


CHECKS = [check_meta_files, check_duplicate_guids]


def default_base():
    for ref in ("origin/main", "main"):
        if subprocess.run(
            ["git", "rev-parse", "--verify", "--quiet", ref], cwd=ROOT, capture_output=True
        ).returncode == 0:
            return ref
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--base", default=default_base(), help="ref to diff against (default: origin/main)")
    args = parser.parse_args()

    files = project_files()
    problems = []
    for check in CHECKS:
        problems += check(files)
    problems += check_whitespace(args.base)

    for p in problems:
        print(p)
    if problems:
        print(f"\n{len(problems)} problem(s) found.", file=sys.stderr)
        return 1
    print("All checks passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
