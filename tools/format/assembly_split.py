#!/usr/bin/env python3
"""H4d step S, the assembly split, as one command.

Usage:
  python3 -I tools/format/assembly_split.py [--work DIR] [--skip-il] [--no-verify]
  python3 -I tools/format/assembly_split.py --self-test

Run it alone, on a branch made from a fresh origin/main with the merge queue
drained or paused (the runbook is in
.agents/notes/proposed/architecture/2026-12-05-assembly-split.md, "S 的
runbook"). It needs a clean checkout and a compile-input snapshot for HEAD
(as namespace_pass.py finds or makes one). It never opens Unity.

It makes three commits:
  1. the split: the RiseAndSwine.Game and RiseAndSwine.Desktop asmdefs of
     tools/analysis/AssemblySplit/plan.json (new random GUIDs in their
     .meta files), Assets/link.xml's Assembly-CSharp line replaced by one
     line per part, every C# literal that names Assembly-CSharp rewritten to
     the part that defines the type it names (AssemblySplit sites, with the
     compiler), the same for the C# that shell scripts send to the Editor
     (EVAL_FILES), and every asset's m_EditorClassIdentifier
     "Assembly-CSharp::T" rewritten to "<part>::T" where m_Script is T's own
     script, and the name checker's list of those C# strings
     (STRING_LIST) deleted, after checking that it counts exactly the
     literals rewritten here. No file moves and no method body changes
     beyond those strings;
  2. the follow-ups decided by hand (FOLLOW_UPS): the Desktop assembly in
     the static-state test's list, the game assembly's name in test
     messages, and the local check's option to keep the compile inputs of
     the tree it compiled (RS_CAPTURE_INPUTS=1), which step 3 of the
     runbook uses for the head's snapshot;
  3. commit 1's hash added to .git-blame-ignore-revs.

It writes the string changes of commit 1 to <work>/strings.json, the
allowlist of the IL proof (compare_il.py --strings). Then it verifies
(unless --no-verify): nothing names Assembly-CSharp any more but what is
kept on purpose (listed), check.py, AssemblySplit compile with the real
asmdefs (also with DEVELOPMENT_BUILD and RS_PLAYER_REPLAY), the C# tools'
self-tests and (unless --skip-il) the proof's dry run on commit 1:
compare_il.py --synthesize-split with the allowlist, which compiles every
assembly of the split tree (Assembly-CSharp-Editor and the tests against the
two parts) and checks the rewritten strings as the real proof will.
compile-check.py is not run: until Unity has compiled the new assemblies it
compiles Assembly-CSharp-Editor without them and reports every game type it
uses as missing.

A rerun is not supported: on a failure, reset the branch to the base
(`git reset --hard <base>`; the base is printed first) and start again.
"""
import argparse
import json
import os
import re
import subprocess
import sys
import uuid
from collections import Counter

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.dont_write_bytecode = True
import namespace_pass  # noqa: E402
from namespace_pass import unity_yaml  # noqa: E402
from run_format import find_dotnet  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
FROM = "Assembly-CSharp"
GAME = "RiseAndSwine.Game"
DESKTOP = "RiseAndSwine.Desktop"
PARTS = (GAME, DESKTOP)
PLAN = "tools/analysis/AssemblySplit/plan.json"
SPLIT_TOOL = "tools/analysis/AssemblySplit/AssemblySplit.csproj"
LINK_XML = "Assets/link.xml"
BLAME_IGNORE = ".git-blame-ignore-revs"
# The strings that name Assembly-CSharp, per file, which the name checker
# lets no pull request add (tools/namecheck README, check 32). The split
# rewrites them all and deletes the list; after it, the check wants none.
STRING_LIST = "tools/namecheck/known-assembly-csharp-strings.txt"
PLAYER_DAG = "200000P"
SPLIT_MESSAGE = "Split Assembly-CSharp into RiseAndSwine.Game and RiseAndSwine.Desktop"
FOLLOW_UP_MESSAGE = "Follow the split in the static-state test, test messages and the local check"
BLAME_MESSAGE = "Ignore the assembly split in git blame"

# The asmdef layout of the ones already in the repository (H4f).
ASMDEF_KEYS = ("name", "references", "includePlatforms", "excludePlatforms", "allowUnsafeCode", "overrideReferences",
               "precompiledReferences", "autoReferenced", "defineConstraints", "versionDefines", "noEngineReferences")

LINK_LINE = '    <assembly fullname="Assembly-CSharp" preserve="all"/>\n'
LINK_LINES = "".join(f'    <assembly fullname="{part}" preserve="all"/>\n' for part in PARTS)

# Files outside Assets whose text names game types as "T, Assembly-CSharp"
# for the Editor to find (C# sent with `unity command script eval`); the
# compiler never sees it.
EVAL_FILES = ("tools/ci/local-unity-check.sh",)
# The CLR reads "T,Assembly-CSharp" and "T , Assembly-CSharp" as well.
QUALIFIED = re.compile(r'"([A-Za-z_][\w.+`]*)(\s*,\s*)Assembly-CSharp(\s*)"')

# The local check keeps the compile inputs of the tree it compiled when asked:
# S's own check (runbook step 3) makes the head's snapshot this way.
CAPTURE_ANCHOR = '''    fail "Compile errors: $(jq -r '.errors[0] | if type == "object" then .message else . end // "see log"' <<<"$compile" | cut -c1-100)"
fi
'''
CAPTURE_BLOCK = '''
# RS_CAPTURE_INPUTS=1 keeps the compiler inputs of the tree just compiled as a
# compile-input snapshot, before any test changes Assets: the H4d split's IL
# proof compares the split tree with its own inputs (compare_il.py
# --head-inputs). The tree's own snapshot_inputs.py reads it.
if [[ "${RS_CAPTURE_INPUTS:-}" == 1 ]]; then
    python3 -I "$project/tools/format/snapshot_inputs.py" create --unity-project "$project" \\
        --rev "$(git -C "$project" rev-parse HEAD)" >&2 || fail "Could not keep the compile inputs"
fi
'''

# The edits decided by hand, made after the split (commit 2) so the proof of
# commit 1 sees only the rewrite: (path, old, new), each old text found
# exactly once.
FOLLOW_UPS = (
    # Desktop's static fields (ScreenshotCapture's) stay in the test.
    ("Assets/Tests/PlayModeSmoke/Editor/StaticStateResetTests.cs",
     '{ "RiseAndSwine.Game", "RiseAndSwine.Messages",',
     '{ "RiseAndSwine.Game", "RiseAndSwine.Desktop", "RiseAndSwine.Messages",'),
    ("Assets/Tests/AnimationEditor/GameTypeByName.cs",
     '"Assembly-CSharp is not loaded; cannot find "',
     '"RiseAndSwine.Game is not loaded; cannot find "'),
    ("Assets/Tests/AnimationEditor/GameTypeByName.cs",
     '"Assembly-CSharp has no type named "',
     '"RiseAndSwine.Game has no type named "'),
    # The split rewrote the bare name to Game, which the prefix test that
    # follows it covers already.
    ("Assets/Scripts/Game/TestSupport/PartFieldSampleTestSupport.cs",
     "\t\t// The game's own assemblies: the predefined Assembly-CSharp and the\n"
     "\t\t// RiseAndSwine asmdefs, not Unity's, packages' or third-party code.\n"
     "\t\tprivate static bool FirstParty(Type type)\n"
     "\t\t{\n"
     "\t\t\tstring assembly = type.Assembly.GetName().Name;\n"
     "\t\t\treturn assembly == \"RiseAndSwine.Game\" || assembly.StartsWith(",
     "\t\t// The game's own assemblies, the RiseAndSwine asmdefs: not Unity's,\n"
     "\t\t// packages' or third-party code.\n"
     "\t\tprivate static bool FirstParty(Type type)\n"
     "\t\t{\n"
     "\t\t\tstring assembly = type.Assembly.GetName().Name;\n"
     "\t\t\treturn assembly.StartsWith("),
    ("tools/ci/local-unity-check.sh", CAPTURE_ANCHOR, CAPTURE_ANCHOR + CAPTURE_BLOCK),
)

SELF_TESTS = (
    ("tools/format/SourceProof/SourceProof.csproj", ["self-test"]),
    ("tools/format/NamespacePass/NamespacePass.csproj", ["--self-test"]),
)


def fail(message):
    sys.exit(f"assembly_split: {message}")


def git(*args):
    return namespace_pass.git(*args)


def run(command, log=None):
    return namespace_pass.run(command, log)


def preflight():
    if git("status", "--porcelain").strip():
        fail("the checkout has local changes or untracked files; start from a clean branch")
    branch = git("rev-parse", "--abbrev-ref", "HEAD").strip()
    if branch in ("main", "HEAD"):
        fail("check out a branch for the split first (never main, never a detached HEAD)")
    asmdefs = git("ls-files", "--", "*.asmdef").split()
    for path in asmdefs:
        with open(os.path.join(ROOT, path), encoding="utf-8") as f:
            if json.load(f)["name"] in PARTS:
                fail(f"{path} exists already: the split is done")
    return git("rev-parse", "HEAD").strip()


def read_text(path):
    """(text, BOM) of a file, line endings kept."""
    with open(os.path.join(ROOT, path), "rb") as f:
        data = f.read()
    bom = data.startswith(b"\xef\xbb\xbf")
    return data[3 if bom else 0:].decode("utf-8"), bom


def write_text(path, text, bom):
    with open(os.path.join(ROOT, path), "wb") as f:
        f.write((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))


def asmdef_text(entry):
    data = {key: [] for key in ASMDEF_KEYS}
    data.update(name=entry["name"], references=list(entry["references"]), allowUnsafeCode=False,
                overrideReferences=False, autoReferenced=True, noEngineReferences=False)
    return json.dumps({key: data[key] for key in ASMDEF_KEYS}, indent=4) + "\n"


def write_asmdefs():
    with open(os.path.join(ROOT, PLAN), encoding="utf-8") as f:
        plan = {a["name"]: a for a in json.load(f)["assemblies"]}
    written = []
    for part in PARTS:
        entry = plan.get(part) or fail(f"{PLAN} plans no {part}")
        path = f"{entry['folder']}/{part}.asmdef"
        if os.path.exists(os.path.join(ROOT, path)):
            fail(f"{path} exists already")
        write_text(path, asmdef_text(entry), bom=False)
        write_text(path + ".meta", f"fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n", bom=False)
        written.append(path)
    return written


def rewrite_link_xml():
    text, bom = read_text(LINK_XML)
    if text.count(LINK_LINE) != 1:
        fail(f"{LINK_XML}: expected `{LINK_LINE.strip()}` once, found it {text.count(LINK_LINE)} times")
    write_text(LINK_XML, text.replace(LINK_LINE, LINK_LINES), bom)


def apply_edits(edits):
    """The literal rewrites AssemblySplit sites found: each must be at its
    line and column, or once on its line (a column counts UTF-16 units)."""
    by_path = {}
    for edit in edits:
        by_path.setdefault(edit["path"], []).append(edit)
    for path, items in sorted(by_path.items()):
        text, bom = read_text(path)
        lines = text.splitlines(keepends=True)
        for edit in sorted(items, key=lambda e: (e["line"], e["column"]), reverse=True):
            line = lines[edit["line"] - 1]
            column = edit["column"]
            if line[column:column + len(edit["old"])] != edit["old"]:
                if line.count(edit["old"]) != 1:
                    fail(f"{path}:{edit['line']}: {edit['old']} is not at column {column} and not once on the line")
                column = line.index(edit["old"])
            lines[edit["line"] - 1] = line[:column] + edit["new"] + line[column + len(edit["old"]):]
        write_text(path, "".join(lines), bom)
    return sorted(by_path)


def part_of(types, name):
    """The part of a type of Assembly-CSharp ("Ns.T" or "Ns.T+Nested")."""
    entry = types.get(name.split("+", 1)[0])
    return entry["group"] if entry and entry["group"] in PARTS else None


# The split assembly's name where it is not part of a word such as
# Assembly-CSharp-Editor.
MENTION = re.compile(r"Assembly-CSharp(?![\w-])")


def rewrite_qualified(text, types, where, problems):
    """Rewrites each "T, Assembly-CSharp" to the part that defines T. Any
    other mention of the assembly (a full identity with Version=, a bare
    name, a comment) is a problem: the split only rewrites what it can
    classify with certainty, the rest is rewritten by hand first."""
    def replace(match):
        part = part_of(types, match.group(1))
        if part is None:
            problems.append(f"{where}: {match.group(0)} names no type of the split")
            return match.group(0)
        return f'"{match.group(1)}{match.group(2)}{part}{match.group(3)}"'
    new = QUALIFIED.sub(replace, text)
    # A qualified name left as it was is reported above already.
    reported = [m.span() for m in QUALIFIED.finditer(new)]
    for match in MENTION.finditer(new):
        if any(start <= match.start() < end for start, end in reported):
            continue
        line = new.count("\n", 0, match.start()) + 1
        problems.append(f"{where}:{line}: names {FROM} in a form the split does not rewrite; rewrite it by hand first")
    return new


def rewrite_evals(types):
    problems, count = [], 0
    for path in EVAL_FILES:
        text, bom = read_text(path)
        new = rewrite_qualified(text, types, path, problems)
        count += len(QUALIFIED.findall(text))
        write_text(path, new, bom)
    if problems:
        fail("\n".join(problems))
    return count


def asset_identifiers(types, write):
    """Rewrites (or with write=False, finds) every asset's
    m_EditorClassIdentifier "Assembly-CSharp::T": to "<part>::T" when
    m_Script is the script that declares T. Returns the count per new
    identifier and the problems."""
    guids = {}

    def guid_of(script):
        if script not in guids:
            documents = unity_yaml.parse_file(os.path.join(ROOT, script + ".meta"))
            guids[script] = documents[0].child_value("guid").strip()
        return guids[script]

    prefix = FROM + "::"
    counts, problems = Counter(), []
    for path, data in namespace_pass.asset_files():
        bom = data.startswith(b"\xef\xbb\xbf")
        text = data[3 if bom else 0:].decode("utf-8")
        lines = text.splitlines(keepends=True)
        edits = {}
        for document in unity_yaml.parse_text(text, path):
            for node in document.walk():
                if node.flow and node.flow.get("asm") == FROM:
                    problems.append(f"{path}:{node.line}: a managed reference names {FROM}; it needs [MovedFrom]")
            if document.class_id != 114 or document.stripped:
                continue
            identifier = document.child("m_EditorClassIdentifier")
            if identifier is None or not identifier.value.startswith(prefix):
                continue
            name = identifier.value[len(prefix):]
            entry = types.get(name)
            script = unity_yaml.reference(document.child_value("m_Script")).get("guid", "")
            if entry is None or entry["group"] not in PARTS:
                problems.append(f"{path}:{identifier.line}: {identifier.value} is no type of the split")
                continue
            if script not in {guid_of(p) for p in entry["paths"]}:
                problems.append(f"{path}:{identifier.line}: {identifier.value} is on a script (GUID {script}) that does not declare {name}")
                continue
            line = lines[identifier.line - 1]
            content = line.rstrip("\r\n")
            if content.strip() != f"m_EditorClassIdentifier: {identifier.value}":
                problems.append(f"{path}:{identifier.line}: expected `m_EditorClassIdentifier: {identifier.value}` on the line the parser read")
                continue
            new = f"{entry['group']}::{name}"
            edits[identifier.line - 1] = content[:len(content) - len(identifier.value)] + new + line[len(content):]
            counts[new] += 1
        if edits and write:
            for index, line in edits.items():
                lines[index] = line
            write_text(path, "".join(lines), bom)
    return counts, problems


def read_string_list():
    """path -> count of STRING_LIST."""
    counts = {}
    with open(os.path.join(ROOT, STRING_LIST), encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if line and not line.startswith("#"):
                path, count = line.rsplit("|", 1)
                counts[path] = int(count)
    return counts


def string_list_problems(edits, listed):
    """Where the name checker's list and the literals the split rewrites
    disagree: both read strings with the same rules (AssemblyNameText), so
    a difference is a bug in one of them, or a list not regenerated."""
    rewritten = Counter(edit["path"] for edit in edits)
    return [f"{path}: the split rewrites {rewritten.get(path, 0)} literals, {STRING_LIST} lists {listed.get(path, 0)}"
            for path in sorted(set(rewritten) | set(listed)) if rewritten.get(path, 0) != listed.get(path, 0)]


def follow_ups():
    for path, old, new in FOLLOW_UPS:
        text, bom = read_text(path)
        if text.count(old) != 1:
            fail(f"{path}: expected the follow-up's text once, found it {text.count(old)} times:\n{old}")
        write_text(path, text.replace(old, new), bom)


def sites(dotnet, inputs, out, after_split=False):
    code = run([dotnet, "run", "--project", SPLIT_TOOL, "-c", "Release", "--", "sites", "--root", ROOT,
                "--inputs", inputs, "--out", out, *(["--after-split"] if after_split else [])])
    if code != 0:
        fail(f"AssemblySplit sites found problems (see above); {out}")
    with open(out, encoding="utf-8") as f:
        return json.load(f)


def leftovers(dotnet, inputs, work, kept):
    """What still names Assembly-CSharp after the split, beyond the kept
    literals: an asset identifier, a C# literal, a qualified name in a tracked
    text file outside the notes."""
    problems = []
    found = git("grep", "-l", "-z", FROM + "::", "--", "Assets").split("\0") if subprocess.run(
        ["git", "grep", "-q", FROM + "::", "--", "Assets"], cwd=ROOT).returncode == 0 else []
    problems += [f"{p}: still has an {FROM}:: identifier" for p in found if p]
    after = sites(dotnet, inputs, os.path.join(work, "sites-after.json"), after_split=True)
    problems += [f"{e['path']}:{e['line']}: {e['old']} still names {FROM}" for e in after["edits"]]
    problems += [f"kept after the split but not before: {k}" for k in after["kept"] if k not in kept]
    types = {t["name"]: t for t in after["types"]}
    for path, text in namespace_pass.tracked_text_files():
        if path.startswith(("tools/format/", "tools/analysis/AssemblySplit/")):
            continue
        for match in QUALIFIED.finditer(text):
            if part_of(types, match.group(1)):
                problems.append(f"{path}: still names {match.group(0)}")
    return problems


def self_test():
    failures = []
    entry = {"name": GAME, "folder": "Assets/Scripts/Game", "references": ["RiseAndSwine.Messages"]}
    data = json.loads(asmdef_text(entry))
    if list(data) != list(ASMDEF_KEYS) or data["references"] != ["RiseAndSwine.Messages"] or data["autoReferenced"] is not True:
        failures.append(f"the asmdef's keys or values: {data}")
    types = {"Ns.A": {"group": GAME, "paths": []}, "Ns.B": {"group": DESKTOP, "paths": []}, "Ns.C": {"group": "RiseAndSwine.Modding", "paths": []}}
    problems = []
    text = 'GetType("Ns.A, Assembly-CSharp") GetType("Ns.A+In, Assembly-CSharp") GetType("Ns.B,Assembly-CSharp") GetType("X, Assembly-CSharp-Editor")'
    want = 'GetType("Ns.A, RiseAndSwine.Game") GetType("Ns.A+In, RiseAndSwine.Game") GetType("Ns.B,RiseAndSwine.Desktop") GetType("X, Assembly-CSharp-Editor")'
    if rewrite_qualified(text, types, "t", problems) != want or problems:
        failures.append(f"qualified names: {rewrite_qualified(text, types, 't', [])} {problems}")
    problems = []
    rewrite_qualified('"Ns.C, Assembly-CSharp" "Ns.D, Assembly-CSharp"', types, "t", problems)
    if len(problems) != 2:
        failures.append(f"a name outside the split is not refused: {problems}")
    for refused in ('GetType("Ns.A, Assembly-CSharp, Version=0.0.0.0")', 'Load("Assembly-CSharp")', '# reads Assembly-CSharp'):
        problems = []
        rewrite_qualified(refused, types, "t", problems)
        if len(problems) != 1:
            failures.append(f"{refused} is not refused: {problems}")
    edits = [{"path": "A.cs"}, {"path": "A.cs"}, {"path": "B.cs"}]
    if string_list_problems(edits, {"A.cs": 2, "B.cs": 1}):
        failures.append("the string list that matches the rewrites is refused")
    if len(string_list_problems(edits, {"A.cs": 1, "C.cs": 1})) != 3:
        failures.append(f"a string list that differs is not refused: {string_list_problems(edits, {'A.cs': 1, 'C.cs': 1})}")
    for path, old, new in FOLLOW_UPS:
        if old == new or old not in new and path.endswith(".sh"):
            failures.append(f"{path}: a follow-up that keeps nothing of its anchor")
    for failure in failures:
        print("FAIL " + failure)
    print("assembly_split self-test " + ("failed." if failures else "passed (9 cases)."))
    return 1 if failures else 0


def main():
    if sys.argv[1:] == ["--self-test"]:
        return self_test()
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--work", default="/private/tmp/rs-assembly-split", help="scratch folder outside the repository")
    parser.add_argument("--skip-il", action="store_true", help="leave out the proof's dry run (compare_il.py)")
    parser.add_argument("--no-verify", action="store_true", help="make the commits and stop")
    args = parser.parse_args()
    os.makedirs(args.work, exist_ok=True)
    work = os.path.abspath(args.work)

    base = preflight()
    print(f"Base: {base}", flush=True)
    inputs = namespace_pass.snapshot()
    dotnet = find_dotnet()

    found = sites(dotnet, inputs, os.path.join(work, "sites.json"))
    if not os.path.exists(os.path.join(ROOT, STRING_LIST)):
        fail(f"{STRING_LIST} is missing: the name checker's guard must list what the split rewrites")
    problems = string_list_problems(found["edits"], read_string_list())
    if problems:
        fail("the split and the name checker's list disagree:\n" + "\n".join(problems))
    types = {t["name"]: t for t in found["types"]}
    asmdefs = write_asmdefs()
    rewrite_link_xml()
    edited = apply_edits(found["edits"])
    evals = rewrite_evals(types)
    counts, problems = asset_identifiers(types, write=True)
    if problems:
        fail("asset identifiers:\n" + "\n".join(problems))
    os.remove(os.path.join(ROOT, STRING_LIST))
    strings = os.path.join(work, "strings.json")
    with open(strings, "w", encoding="utf-8") as f:
        json.dump({"strings": [{k: s[k] for k in ("assembly", "member", "old", "new")} for s in found["strings"]]}, f, indent=1)

    summary = [f"asmdefs: {', '.join(asmdefs)}",
               f"{LINK_XML}: {FROM} replaced by {', '.join(PARTS)}",
               f"C# literals: {len(found['edits'])} in {len(edited)} files; IL string changes (the proof's allowlist): {len(found['strings'])}",
               f"Editor eval names in {', '.join(EVAL_FILES)}: {evals}",
               f"{STRING_LIST}: deleted (it listed exactly the C# literals above)",
               "Asset identifiers (new identifier: count):"]
    summary += [f"  {name}: {count}" for name, count in sorted(counts.items())]
    summary += ["Kept as they are:"] + [f"  {k}" for k in found["kept"]]
    print("\n".join(summary), flush=True)

    git("add", "-A")
    git("commit", "-q", "-m", SPLIT_MESSAGE + "\n\nMade by tools/format/assembly_split.py from " + PLAN + ".\n\n" + "\n".join(summary))
    split = git("rev-parse", "HEAD").strip()
    follow_ups()
    git("add", "-A")
    git("commit", "-q", "-m", FOLLOW_UP_MESSAGE + "\n\nThe hand-decided edits of tools/format/assembly_split.py (FOLLOW_UPS).")
    with open(os.path.join(ROOT, BLAME_IGNORE), "a", encoding="utf-8") as f:
        f.write(f"# {SPLIT_MESSAGE}\n{split}\n")
    git("add", BLAME_IGNORE)
    git("commit", "-q", "-m", BLAME_MESSAGE)
    print(f"Committed the split {split}, the follow-ups and the blame entry. Allowlist: {strings}", flush=True)
    if args.no_verify:
        return 0

    kept_after = [k for k in found["kept"] if not any(old.strip('"') in k for _, old, _ in FOLLOW_UPS)]
    problems = leftovers(dotnet, inputs, work, kept_after)
    compile_split = [dotnet, "run", "--project", SPLIT_TOOL, "-c", "Release", "--", "compile", "--root", ROOT,
                     "--inputs", inputs, "--player-dag", PLAYER_DAG]
    steps = [
        ("check.py", [sys.executable, "-I", "tools/check.py"]),
        ("AssemblySplit compile", compile_split),
        ("AssemblySplit compile DEVELOPMENT_BUILD", compile_split + ["--define", "DEVELOPMENT_BUILD"]),
        ("AssemblySplit compile RS_PLAYER_REPLAY", compile_split + ["--define", "RS_PLAYER_REPLAY"]),
        ("assembly_split self-test", [sys.executable, "-I", "tools/format/assembly_split.py", "--self-test"]),
    ]
    steps += [(f"{os.path.basename(p)} self-test", [dotnet, "run", "--project", p, "-c", "Release", "--", *a]) for p, a in SELF_TESTS]
    if not args.skip_il:
        steps.append(("the proof's dry run", [sys.executable, "-I", "tools/format/compare_il.py", "--inputs", inputs,
                                              "--player-dag", PLAYER_DAG, "--player-define-sets",
                                              "--split", f"{FROM}={','.join(PARTS)}",
                                              "--synthesize-split", PLAN, "--strings", strings,
                                              "--base", base, "--head", split, "--work", os.path.join(work, "il")]))
    for name, command in steps:
        if run(command) != 0:
            problems.append(f"{name} failed")
    for problem in problems:
        print("problem: " + problem)
    print(f"{len(problems)} problems." if problems else
          f"The split is committed and verified. Next: the runbook's step 3 (S's own local check with RS_CAPTURE_INPUTS=1) "
          f"and step 4 (the proof with --base-inputs {inputs} --strings {strings}).")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
