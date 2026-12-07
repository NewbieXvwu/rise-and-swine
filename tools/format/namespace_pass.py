#!/usr/bin/env python3
"""H3 step 3, the folder and namespace pass, as one command.

Usage:
  python3 -I tools/format/namespace_pass.py [--work DIR] [--skip-il] [--no-verify]
  python3 -I tools/format/namespace_pass.py --self-test

Run it alone, on a branch made from a fresh origin/main with nothing else
in flight (the runbook is in
.agents/notes/implemented/architecture/2026-12-04-folders-and-namespaces.md).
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
Assembly-CSharp" left outside the history files, the same MethodCaller
inventory summary and --strict findings as at the base (moved paths aside), compile-check.py, check.py,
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
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "analysis"))
import unity_yaml  # noqa: E402
from run_format import find_dotnet  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
LAYOUT = "tools/format/namespaces/layout.json"
BASELINE = "tools/namecheck/style-debt"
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
TEXT_EXCLUDED_PREFIXES = ("docs/", ".agents/", "tools/format/", BASELINE + "/")
TEXT_EXCLUDED_SUFFIXES = (".md", ".meta")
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


def read_baseline(files):
    """The style baseline's rows by (source path, category), from its files
    by repository path: tools/namecheck/style-debt/<source path>.txt holds
    one source file's `category|count` rows (StyleChecks.cs)."""
    rows = {}
    prefix = BASELINE + "/Assets/"
    for name, text in files.items():
        if not name.startswith(prefix):
            continue
        path = name[len(BASELINE) + 1:-len(".txt")]
        for line in text.splitlines():
            category, count = line.split("|")
            rows[(path, category)] = int(count)
    return rows


def baseline_files(ref=None):
    """The baseline's files at a commit, or in the working tree without one."""
    if ref is None:
        files = {}
        for directory, _, names in os.walk(os.path.join(ROOT, BASELINE)):
            for name in names:
                path = os.path.join(directory, name)
                with open(path, encoding="utf-8") as f:
                    files[os.path.relpath(path, ROOT).replace(os.sep, "/")] = f.read()
        return files
    names = [n for n in git("ls-tree", "-r", "-z", "--name-only", ref, "--", BASELINE).split("\0") if n]
    batch = subprocess.run(["git", "cat-file", "--batch"], cwd=ROOT, capture_output=True, check=True,
                           input="".join(f"{ref}:{n}\n" for n in names).encode()).stdout
    files, offset = {}, 0
    for name in names:
        end = batch.index(b"\n", offset)
        size = int(batch[offset:end].split()[2])
        files[name] = batch[end + 1:end + 1 + size].decode("utf-8")
        offset = end + 1 + size + 1
    return files


def tracked_text_files():
    for path in git("ls-files", "-z").split("\0"):
        if (not path or path.startswith(TEXT_EXCLUDED_PREFIXES) or path.endswith(TEXT_EXCLUDED_SUFFIXES)
                or path.startswith("Assets/") and path.endswith(".cs")):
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
    """A whole moved path (group 1), or its .meta (group 2): not part of a
    longer path or name such as `X.cs.bak`, `X.cs..bak`, `X.cs-backup`,
    `X.cs.meta/backup` or `Sub/Assets/X.cs`.
    A full stop that ends a sentence is not part of the path, and an escaped
    line break in a source string (`"a\\nAssets/..."`) is not before it."""
    alternatives = "|".join(re.escape(p) for p in sorted(paths, key=len, reverse=True))
    before = r"(?:(?<=\\[nrt])|(?<![\w./\-]))"
    after = r"(\.meta)?(?![\w\-+~/]|\.(?![\s\"'`)\]]|$))"
    return re.compile(before + "(" + alternatives + ")" + after)


def moved_path(moves, match):
    return moves[match.group(1)] + (match.group(2) or "")


def rewrite_paths(moves):
    pattern = path_pattern(moves)
    changed = []
    for path, text in tracked_text_files():
        new = pattern.sub(lambda m: moved_path(moves, m), text)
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


# Unity stores a type's name, not only its script GUID, in two places in the
# project's YAML. m_EditorClassIdentifier ("Assembly::Namespace.Class") is
# written on every MonoBehaviour and ScriptableObject Unity 6 saves; the
# script still binds by GUID, but a re-save (a level rebake) writes the new
# name, so the pass writes it first and the bytes stay what Unity writes.
# The parameters of a MethodCaller or an EventSender (serializable classes
# inside a Button and other components, the only first-party types with a
# `typeName` field) keep a Type.FullName in `typeName` under `m_parameters`,
# which the game writes and never reads. An identifier is only rewritten on a
# MonoBehaviour whose m_Script GUID is the moved script that declares that
# class, and every edit first checks that the line holds exactly the key and
# value the parser read there.
# A [SerializeReference] value names its type as `type: {class: C, ns: N,
# asm: A}` and is bound by that name alone; the project has none of a
# first-party type, so the pass refuses to start if one appears (it would
# need [MovedFrom] on the type, not a text edit).
IDENTIFIER_ASSEMBLY = "Assembly-CSharp::"
FIRST_PARTY_ASSEMBLIES = ("Assembly-CSharp", "RiseAndSwine.Messages", "RiseAndSwine.Modding")


def asset_files():
    for path in git("ls-files", "-z", "--", "Assets").split("\0"):
        if not path or path.endswith((".cs", ".meta")):
            continue
        full = os.path.join(ROOT, path)
        if not os.path.isfile(full) or os.path.islink(full):
            continue
        with open(full, "rb") as f:
            data = f.read()
        body = data[3:] if data.startswith(b"\xef\xbb\xbf") else data
        if body.startswith(b"%YAML") and (IDENTIFIER_ASSEMBLY.encode() in data or b"typeName:" in data or b"asm: " in data):
            yield path, data


def asset_type_names(types, moves, write):
    """Rewrites (or with write=False, finds) the old type names in assets.
    Returns the count per (kind, old name) and the problems."""
    names = {t["old"]: t["new"] for t in types if t["assembly"] == "Assembly-CSharp"}
    script_of_guid = {}
    for new_path in moves.values():
        documents = unity_yaml.parse_file(os.path.join(ROOT, new_path + ".meta"))
        script_of_guid[documents[0].child_value("guid").strip()] = new_path
    counts, problems = Counter(), []

    def renamed(full_name):
        top = full_name.split("+", 1)[0]
        return names[top] + full_name[len(top):] if top in names else None

    for path, data in asset_files():
        bom = data.startswith(b"\xef\xbb\xbf")
        text = data[3 if bom else 0:].decode("utf-8")
        lines = text.splitlines(keepends=True)
        edits = {}

        def edit(node, kind, old, new):
            line = lines[node.line - 1]
            content = line.rstrip("\r\n")
            body = content.lstrip(" ")
            body = body[2:] if body.startswith("- ") else body
            if body != f"{node.key}: {old}":
                problems.append(f"{path}:{node.line}: expected `{node.key}: {old}` on the line the parser read, found `{content}`")
                return
            edits[node.line - 1] = content[:len(content) - len(old)] + new + line[len(content):]
            counts[(kind, old)] += 1

        for document in unity_yaml.parse_text(text, path):
            if document.class_id != 114 or document.stripped:
                continue
            script = unity_yaml.reference(document.child_value("m_Script")).get("guid", "")
            script_path = script_of_guid.get(script)
            script_class = os.path.splitext(os.path.basename(script_path))[0] if script_path else None
            identifier = document.child("m_EditorClassIdentifier")
            if identifier is not None and identifier.value.startswith(IDENTIFIER_ASSEMBLY):
                old = identifier.value[len(IDENTIFIER_ASSEMBLY):]
                if old in names:
                    if script_class != old.rsplit(".", 1)[-1]:
                        problems.append(f"{path}:{identifier.line}: {identifier.value} is on a script that is not the moved {old}.cs (GUID {script})")
                    else:
                        edit(identifier, "m_EditorClassIdentifier", identifier.value, IDENTIFIER_ASSEMBLY + names[old])
            for node in document.walk():
                if node.flow and "class" in node.flow and node.flow.get("asm") in FIRST_PARTY_ASSEMBLIES:
                    problems.append(f"{path}:{node.line}: a managed reference names the first-party type "
                                    f"{node.flow.get('ns', '')}.{node.flow['class']}; add [MovedFrom] to it before the pass")
                if node.key != "m_parameters":
                    continue
                for item in node.items:
                    type_name = item.child("typeName")
                    if type_name is not None and renamed(type_name.value.strip()):
                        old = type_name.value.strip()
                        edit(type_name, "typeName", old, renamed(old))
        if edits and write:
            for index, line in edits.items():
                lines[index] = line
            with open(os.path.join(ROOT, path), "wb") as f:
                f.write((b"\xef\xbb\xbf" if bom else b"") + "".join(lines).encode("utf-8"))
    return counts, problems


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
    counts, asset_problems = asset_type_names(types, moves, write=False)
    problems += asset_problems
    problems += [f"an asset still names the moved type {old} in {kind} ({count} times)" for (kind, old), count in sorted(counts.items())]
    return problems


def inventory_report():
    """The MethodCaller/PullButton inventory's summary and its --strict
    findings: the pass must change neither (beyond moved paths), so its
    namespaced type names in assets must still match the code."""
    result = subprocess.run([sys.executable, "-s", "-E", "tools/analysis/methodcaller_inventory.py", "--strict", "--summary"],
                            cwd=ROOT, capture_output=True, text=True)
    if result.returncode not in (0, 1):
        fail(f"methodcaller_inventory.py failed:\n{result.stderr}")
    return result.stdout + "--- strict ---\n" + result.stderr


def check_inventory(before, after, moves):
    pattern = path_pattern(moves)
    expected = pattern.sub(lambda m: moved_path(moves, m), before)
    if expected == after:
        return []
    old, new = set(expected.splitlines()), set(after.splitlines())
    return ([f"methodcaller_inventory.py --strict: new `{line}`" for line in sorted(new - old)]
            + [f"methodcaller_inventory.py --strict: lost `{line}`" for line in sorted(old - new)])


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


def self_test():
    """The rewrite rules that need no repository: whole paths only, and an
    asset line edited only where it holds the parsed key and value."""
    moves = {"Assets/Scripts/Assembly-CSharp/LevelLoader.cs": "Assets/Scripts/Game/Levels/LevelLoader.cs"}
    old, new = "Assets/Scripts/Assembly-CSharp/LevelLoader.cs", "Assets/Scripts/Game/Levels/LevelLoader.cs"
    cases = {
        f"x {old} y": f"x {new} y",
        f"{old}.meta": f"{new}.meta",
        f'"{old}",': f'"{new}",',
        f"{old}:12": f"{new}:12",
        f"see {old}.": f"see {new}.",
        f"{old}.bak": f"{old}.bak",
        f"{old}-backup": f"{old}-backup",
        f"{old}.meta.bak": f"{old}.meta.bak",
        f"{old}..bak": f"{old}..bak",
        f"{old}.meta/backup": f"{old}.meta/backup",
        f"{old}/x": f"{old}/x",
        f"({old}.) next": f"({new}.) next",
        f"end {old}.meta.": f"end {new}.meta.",
        f"{old}x": f"{old}x",
        f"Sub/{old}": f"Sub/{old}",
        f'"a.prefab\\n{old}\\n"': f'"a.prefab\\n{new}\\n"',
        f"plain{old}": f"plain{old}",
    }
    pattern = path_pattern(moves)
    failures = [f"{text!r} -> {pattern.sub(lambda m: moved_path(moves, m), text)!r}, expected {want!r}"
                for text, want in cases.items() if pattern.sub(lambda m: moved_path(moves, m), text) != want]
    text = "--- !u!114 &1\nMonoBehaviour:\n  m_EditorClassIdentifier: Assembly-CSharp::A\n  m_parameters:\n  - typeName: A+B\n"
    nodes = {n.key: n for d in unity_yaml.parse_text(text) for n in d.walk()}
    lines = text.splitlines()
    for key, value in (("m_EditorClassIdentifier", "Assembly-CSharp::A"), ("typeName", "A+B")):
        body = lines[nodes[key].line - 1].lstrip(" ")
        if (body[2:] if body.startswith("- ") else body) != f"{key}: {value}":
            failures.append(f"the parser's line for {key} is not `{key}: {value}`")
    baseline = {f"{BASELINE}/categories.txt": "# header\nfield-name\n",
                f"{BASELINE}/Assets/Scripts/A.cs.txt": "field-name|2\nmagic-number|1\n"}
    if read_baseline(baseline) != {("Assets/Scripts/A.cs", "field-name"): 2, ("Assets/Scripts/A.cs", "magic-number"): 1}:
        failures.append(f"the baseline's rows are not read from its per-file layout: {read_baseline(baseline)}")
    for failure in failures:
        print("FAIL " + failure)
    print("namespace_pass self-test " + ("failed." if failures else f"passed ({len(cases) + 3} cases)."))
    return 1 if failures else 0


def main():
    if sys.argv[1:] == ["--self-test"]:
        return self_test()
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
    base_rows = read_baseline(baseline_files(base))
    inventory_before = inventory_report()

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
    counts, asset_problems = asset_type_names(mapping["types"], moves, write=True)
    if asset_problems:
        fail("type names in assets:\n" + "\n".join(asset_problems))
    assets = ["Type names rewritten in assets (kind, old name: count):"]
    assets += [f"  {kind} {old}: {count}" for (kind, old), count in sorted(counts.items())]
    print("\n".join(assets), flush=True)
    if run([dotnet, dlls["NameCheck"], "--root", ROOT, "--write-style-baseline", "--style-base", base]) != 0:
        fail("NameCheck --write-style-baseline failed: a style count grew")
    rows = read_baseline(baseline_files())

    before, after = totals(base_rows), totals(rows)
    summary = ["Style baseline totals (category: before -> after):"]
    summary += [f"  {c}: {before[c]} -> {after[c]}" for c in sorted(set(before) | set(after))]
    print("\n".join(summary), flush=True)

    git("add", "-A")
    git("commit", "-q", "-m", REWRITE_MESSAGE + "\n\nMade by tools/format/namespace_pass.py from tools/format/namespaces/layout.json.\n\n"
        + "\n".join(summary) + "\n\n" + "\n".join(assets))
    rewrite = git("rev-parse", "HEAD").strip()
    with open(os.path.join(ROOT, BLAME_IGNORE), "a", encoding="utf-8") as f:
        f.write(f"# {REWRITE_MESSAGE}\n{rewrite}\n")
    git("add", BLAME_IGNORE)
    git("commit", "-q", "-m", BLAME_MESSAGE)
    print(f"Committed the moves, the rewrite {rewrite} and the blame entry.", flush=True)
    if args.no_verify:
        return 0

    problems = check_baseline(base_rows, rows, moves, placed) + check_leftovers(moves, mapping["types"])
    problems += check_inventory(inventory_before, inventory_report(), moves)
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
