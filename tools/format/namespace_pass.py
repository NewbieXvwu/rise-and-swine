#!/usr/bin/env python3
"""H3 step 3, the folder and namespace pass, as one command.

Usage:
  python3 -I tools/format/namespace_pass.py [--work DIR] [--skip-il] [--no-verify]

Run it alone, on a branch made from a fresh origin/main with nothing else
in flight (the runbook is in
.agents/notes/proposed/architecture/2026-12-04-folders-and-namespaces.md).
It needs a clean checkout and a compile-input snapshot: HEAD's own, or one
from HEAD's first-parent history when HEAD has the same packages, settings,
assembly definitions and C# file list (only C# contents differ). When there
is none it makes one from the integration worktree, which it only reads, if
that worktree is at HEAD's trees (snapshot_inputs.py create). It never opens
Unity.

It makes three commits:
  1. the moves alone (`git mv` of each script with its .meta, the new folder
     .meta files, the removed empty folders), so Git records every file as a
     rename without changes and `git log --follow` and `git blame` follow it;
  2. the rewrite: NamespacePass's namespaces, usings, aliases, qualifications
     and "Type, Assembly-CSharp" literals; the style baseline regenerated
     with NameCheck --write-style-baseline against the base; the moved paths
     in the repository's tool inputs (TEXT_EXCLUDED lists what keeps old
     paths as history); and the C# that shell scripts send to the Editor
     (EVAL_SITES) with the moved types' new names;
  3. the rewrite's hash added to .git-blame-ignore-revs.

Then it verifies (unless --no-verify): the style baseline per file and
category against the base's (nothing grows, every placed file loses its
global-type rows, nothing else changes), no old path or "OldName,
Assembly-CSharp" left outside the history files, compile-check.py, check.py,
the C# tools' self-tests, and (unless --skip-il) compare_il.py
--namespace-map from the base to the rewrite. The per-category baseline
totals it prints go into the pull request description.

A rerun is not supported: on a failure, reset the branch to the base
(`git reset --hard <base>`; the base is printed first) and start again.
"""
import argparse
import json
import os
import re
import subprocess
import sys
from collections import Counter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import snapshot_inputs  # noqa: E402
from run_format import find_dotnet  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
LAYOUT = "tools/format/namespaces/layout.json"
BASELINE = "tools/namecheck/known-style-debt.txt"
BLAME_IGNORE = ".git-blame-ignore-revs"
PLAYER_DAG = "200000P"
MOVES_MESSAGE = "Move the first-party scripts to their namespace folders"
REWRITE_MESSAGE = "Put the first-party scripts in their namespaces"
BLAME_MESSAGE = "Ignore the namespace pass in git blame"

# Text files that keep the old paths: documentation and decision notes link
# to the code as it was; the format tools' layout and rename maps are the
# inputs of landed passes, and their self-tests and comments use real paths
# as examples of a layout; the baseline is regenerated. The C# that Unity compiles is
# NamespacePass's (its audit lists the path literals there).
TEXT_EXCLUDED_PREFIXES = ("docs/", ".agents/", "tools/format/")
TEXT_EXCLUDED_SUFFIXES = (".md", ".meta")
TEXT_EXCLUDED_FILES = {BASELINE}
# Written sorted by LevelBaker.WriteInputs (ordinal, after a two-line header);
# a moved path is put where BakeAll would write it.
SORTED_LISTS = {"tools/ci/level-bake-inputs.txt"}

# C# that a script sends to the Editor (`unity command script eval`) names
# game types the pass moves; the compiler never sees it. {Name} is a moved
# type's full name: the old one before the pass, the new one after. Each
# site must be found exactly once.
EVAL_SITES = (
    ("tools/ci/local-unity-check.sh", 'System.Type.GetType("{AudioOutput}, Assembly-CSharp")'),
    ("tools/ci/local-unity-check.sh", "'{AudioOutput}.SilentMode = true;"),
    ("tools/ci/local-unity-check.sh", "'{Singleton}<{GameManager}>.Instance.LoadLevelSelectionAndLevel("),
    ("tools/ci/local-unity-check.sh", "FindAnyObjectByType<{LevelManager}>()"),
)

TOOLS = {
    "NamespacePass": "tools/format/NamespacePass/NamespacePass.csproj",
    "NameCheck": "tools/namecheck/NameCheck.csproj",
}
SELF_TESTS = (
    ("tools/namecheck/NameCheck.csproj", ["--root", ".", "--self-test"]),
    ("tools/format/SourceProof/SourceProof.csproj", ["self-test"]),
    ("tools/format/DelegateRewrite/DelegateRewrite.csproj", ["--self-test"]),
    ("tools/format/RenameLocals/RenameLocals.csproj", ["--self-test"]),
    ("tools/format/RenameMembers/RenameMembers.csproj", ["--self-test"]),
    ("tools/format/NamespacePass/NamespacePass.csproj", ["--self-test"]),
)


def fail(message):
    sys.exit(f"namespace_pass: {message}")


def git(*args):
    return subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True, check=True).stdout


def run(command, log=None):
    print("$ " + " ".join(command), flush=True)
    if log is None:
        result = subprocess.run(command, cwd=ROOT)
    else:
        with open(log, "w", encoding="utf-8") as out:
            result = subprocess.run(command, cwd=ROOT, stdout=out, stderr=subprocess.STDOUT)
    return result.returncode


def preflight():
    if git("status", "--porcelain").strip():
        fail("the checkout has local changes or untracked files; start from a clean branch")
    branch = git("rev-parse", "--abbrev-ref", "HEAD").strip()
    if branch in ("main", "HEAD"):
        fail("check out a branch for the pass first (never main, never a detached HEAD)")
    return git("rev-parse", "HEAD").strip()


def same_compile_inputs(manifest):
    """Whether HEAD compiles with a snapshot's inputs: same packages and
    settings, and under Assets the same C# files and assembly definitions
    (only C# contents may differ, and sources are never in a snapshot)."""
    head = snapshot_inputs.trees("HEAD")
    if any(head[t] != manifest["trees"][t] for t in ("Packages", "ProjectSettings")):
        return False
    changed = git("diff", "--name-status", "--no-renames", manifest["trees"]["Assets"], head["Assets"]).splitlines()
    for line in changed:
        status, path = line.split("\t", 1)
        if not (status == "M" and path.endswith(".cs")):
            if path.endswith((".cs", ".asmdef", ".asmref", ".rsp")) or "/Plugins/" in "/" + path:
                return False
    return True


def snapshot():
    """A compile-input snapshot HEAD compiles with: its own trees', or the
    newest on its first-parent history whose inputs HEAD has unchanged."""
    path = os.path.join(snapshot_inputs.store(), snapshot_inputs.key_of(snapshot_inputs.trees("HEAD")))
    if os.path.isfile(os.path.join(path, "manifest.json")):
        return path
    found = snapshot_inputs.find()
    if found:
        with open(os.path.join(found, "manifest.json"), encoding="utf-8") as f:
            manifest = json.load(f)
        if manifest.get("player_dag") and same_compile_inputs(manifest):
            print(f"Using {found} (rev {manifest['rev'][:8]}): HEAD changes no compile input but C# contents.", flush=True)
            return found
    print("No compile-input snapshot for HEAD; making one from the integration worktree (read only).", flush=True)
    command = [sys.executable, "-I", "-B", "tools/format/snapshot_inputs.py", "create",
               "--unity-project", snapshot_inputs.DEFAULT_PROJECT, "--rev", "HEAD"]
    if run(command) != 0 or not os.path.isfile(os.path.join(path, "manifest.json")):
        fail("no snapshot for HEAD's trees. The integration worktree must be at the same Assets, Packages and "
             "ProjectSettings with its Editor compiled there (run the local Unity check of the last merged PR, "
             "or ask the maintainer for `snapshot_inputs.py refresh --rev HEAD`)")
    with open(os.path.join(path, "manifest.json"), encoding="utf-8") as f:
        if not json.load(f).get("player_dag"):
            fail(f"{path} has no player DAG; the pass checks the IL2CPP configurations from it")
    return path


def build(dotnet, project):
    if run([dotnet, "build", project, "-c", "Release", "-v", "q", "--nologo"]) != 0:
        fail(f"{project} does not build")
    name = os.path.splitext(os.path.basename(project))[0]
    return os.path.join(ROOT, os.path.dirname(project), "bin", "Release", "net8.0", name + ".dll")


def read_baseline(text):
    rows = {}
    for line in text.splitlines():
        if line and not line.startswith("#"):
            path, category, count = line.split("|")
            rows[(path, category)] = int(count)
    return rows


def tracked_text_files():
    for path in git("ls-files", "-z").split("\0"):
        if (not path or path.startswith(TEXT_EXCLUDED_PREFIXES) or path.endswith(TEXT_EXCLUDED_SUFFIXES)
                or path in TEXT_EXCLUDED_FILES or path.startswith("Assets/") and path.endswith(".cs")):
            continue
        full = os.path.join(ROOT, path)
        if not os.path.isfile(full) or os.path.islink(full):
            continue
        with open(full, "rb") as f:
            data = f.read()
        if b"\0" in data:
            continue
        try:
            yield path, data.decode("utf-8")
        except UnicodeDecodeError:
            continue


def path_pattern(paths):
    # A moved path, not a prefix of a longer name (a `.meta` after it is kept).
    alternatives = "|".join(re.escape(p) for p in sorted(paths, key=len, reverse=True))
    return re.compile(f"(?:{alternatives})(?![A-Za-z0-9_])")


def rewrite_paths(moves):
    pattern = path_pattern(moves)
    changed = []
    for path, text in tracked_text_files():
        new = pattern.sub(lambda m: moves[m.group(0)], text)
        if path in SORTED_LISTS and new != text:
            lines = new.split("\n")
            header = [line for line in lines if line.startswith("#")]
            body = sorted((line for line in lines if line and not line.startswith("#")), key=lambda s: s.encode())
            new = "\n".join(header + body) + "\n"
        if new != text:
            with open(os.path.join(ROOT, path), "w", encoding="utf-8", newline="") as f:
                f.write(new)
            changed.append(path)
    return changed


def rewrite_evals(types):
    names = {}
    for entry in types:
        if entry["assembly"] == "Assembly-CSharp":
            names[entry["old"].split("`")[0]] = entry["new"].split("`")[0]
    for path, template in EVAL_SITES:
        wanted = set(re.findall(r"\{(\w+)\}", template))
        missing = wanted - names.keys()
        if missing:
            fail(f"{path}: EVAL_SITES names {', '.join(sorted(missing))}, which the pass does not move")
        old = template.format(**{n: n for n in wanted})
        new = template.format(**{n: names[n] for n in wanted})
        full = os.path.join(ROOT, path)
        with open(full, encoding="utf-8", newline="") as f:
            text = f.read()
        if text.count(old) != 1:
            fail(f"{path}: expected `{old}` once, found it {text.count(old)} times; update EVAL_SITES")
        with open(full, "w", encoding="utf-8", newline="") as f:
            f.write(text.replace(old, new))


def check_leftovers(moves, types):
    problems = []
    pattern = path_pattern(moves)
    moved_names = {t["old"] for t in types if t["assembly"] == "Assembly-CSharp"}
    qualified = re.compile(r'"(' + "|".join(re.escape(n) for n in sorted(moved_names, key=len, reverse=True)) + r'), *Assembly-CSharp"')
    for path, text in tracked_text_files():
        for match in pattern.finditer(text):
            problems.append(f"{path}: still names the old path {match.group(0)}")
        for match in qualified.finditer(text):
            problems.append(f"{path}: still names the moved type as {match.group(0)}")
    return problems


def check_baseline(base_rows, rows, moves, placed):
    problems = []
    expected = Counter()
    for (path, category), count in base_rows.items():
        path = moves.get(path, path)
        if category == "global-type" and path in placed:
            continue
        expected[(path, category)] = count
    for key in sorted(set(expected) | set(rows)):
        if rows.get(key, 0) != expected.get(key, 0):
            problems.append(f"{BASELINE}: {key[0]}|{key[1]} is {rows.get(key, 0)}, expected {expected.get(key, 0)}")
    return problems


def totals(rows):
    result = Counter()
    for (_, category), count in rows.items():
        result[category] += count
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--work", default="/private/tmp/rs-namespace-pass", help="scratch folder outside the repository")
    parser.add_argument("--skip-il", action="store_true", help="leave out the IL proof (compare_il.py)")
    parser.add_argument("--no-verify", action="store_true", help="make the commits and stop")
    args = parser.parse_args()
    os.makedirs(args.work, exist_ok=True)

    base = preflight()
    print(f"Base: {base}", flush=True)
    inputs = snapshot()
    dotnet = find_dotnet()
    dlls = {name: build(dotnet, project) for name, project in TOOLS.items()}
    base_rows = read_baseline(git("show", f"{base}:{BASELINE}"))

    map_path = os.path.join(args.work, "namespace-map.json")
    log = os.path.join(args.work, "apply.txt")
    code = run([dotnet, dlls["NamespacePass"], "apply", "--root", ROOT, "--layout", os.path.join(ROOT, LAYOUT),
                "--inputs", inputs, "--player-dag", PLAYER_DAG, "--map", map_path,
                "--write", "--commit-moves", MOVES_MESSAGE], log)
    with open(log, encoding="utf-8") as f:
        print("".join(line for line in f if not line.startswith(("alias:", "qualified:"))), end="")
    if code != 0:
        fail(f"NamespacePass refused or failed (full output: {log})")
    with open(map_path, encoding="utf-8") as f:
        mapping = json.load(f)
    moves = {m["old"]: m["new"] for m in mapping["files"]}
    with open(os.path.join(ROOT, LAYOUT), encoding="utf-8") as f:
        layout = json.load(f)
    placed = {entry["folder"] + "/" + os.path.basename(file) for entry in layout["namespaces"] for file in entry["files"]}

    changed = rewrite_paths(moves)
    print(f"Moved paths rewritten in: {', '.join(changed) or 'nothing'}", flush=True)
    rewrite_evals(mapping["types"])
    if run([dotnet, dlls["NameCheck"], "--root", ROOT, "--write-style-baseline", "--style-base", base]) != 0:
        fail("NameCheck --write-style-baseline failed: a style count grew")
    with open(os.path.join(ROOT, BASELINE), encoding="utf-8") as f:
        rows = read_baseline(f.read())

    before, after = totals(base_rows), totals(rows)
    summary = ["Style baseline totals (category: before -> after):"]
    summary += [f"  {c}: {before[c]} -> {after[c]}" for c in sorted(set(before) | set(after))]
    print("\n".join(summary), flush=True)

    git("add", "-A")
    git("commit", "-q", "-m", REWRITE_MESSAGE + "\n\nMade by tools/format/namespace_pass.py from tools/format/namespaces/layout.json.\n\n"
        + "\n".join(summary))
    rewrite = git("rev-parse", "HEAD").strip()
    with open(os.path.join(ROOT, BLAME_IGNORE), "a", encoding="utf-8") as f:
        f.write(f"# {REWRITE_MESSAGE}\n{rewrite}\n")
    git("add", BLAME_IGNORE)
    git("commit", "-q", "-m", BLAME_MESSAGE)
    print(f"Committed the moves, the rewrite {rewrite} and the blame entry.", flush=True)
    if args.no_verify:
        return 0

    problems = check_baseline(base_rows, rows, moves, placed) + check_leftovers(moves, mapping["types"])
    steps = [
        ("compile-check", [sys.executable, "-I", "tools/ci/compile-check.py"]),
        ("check.py", [sys.executable, "-I", "tools/check.py"]),
    ]
    steps += [(f"{os.path.basename(p)} self-test", [dotnet, "run", "--project", p, "-c", "Release", "--", *a]) for p, a in SELF_TESTS]
    if not args.skip_il:
        steps.append(("IL proof", [sys.executable, "-I", "tools/format/compare_il.py", "--inputs", inputs,
                                   "--player-dag", PLAYER_DAG, "--namespace-map", map_path,
                                   "--base", base, "--head", rewrite, "--work", os.path.join(args.work, "il")]))
    for name, command in steps:
        if run(command) != 0:
            problems.append(f"{name} failed")
    for problem in problems:
        print("problem: " + problem)
    print(f"{len(problems)} problems." if problems else "The pass is committed and verified.")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
