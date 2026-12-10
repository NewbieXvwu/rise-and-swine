#!/usr/bin/env python3
"""Pre-commit checks that run without Unity.

Usage: python3 -I tools/check.py [--base <ref>] [--write-events-doc]

Every agent and contributor runs this before each commit (see AGENTS.md).
It exits non-zero and prints one line per problem. Further checks (name
references in level data, prefabs and scenes) are added to CHECKS below.

The checks see Git's tracked files plus untracked files it does not ignore,
because agents run this before `git add` as well as before the commit: a
new file must be checked exactly like a committed one.
"""
import argparse
import fnmatch
import importlib.util
import json
import os
import re
import shutil
import signal
import subprocess
import sys
import threading
import unittest.loader
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

# Folders whose contents are generated and never committed, but whose own
# .meta files are.
GENERATED_FOLDERS = {
    "Assets/StreamingAssets/AssetBundles",
}


def git(*args):
    return subprocess.run(
        ["git", *args], cwd=ROOT, check=True, capture_output=True, text=True
    ).stdout


def project_files():
    """Tracked files plus untracked files that are not ignored.

    A tracked file deleted from the working tree is left out: there is no
    file left to check. A file staged in the index and also present as an
    untracked path is listed by Git only once.
    """
    out = git("ls-files", "--cached", "--others", "--exclude-standard", "-z")
    return {f for f in out.split("\0") if f and os.path.exists(os.path.join(ROOT, f))}


def untracked_files():
    """Untracked files Git does not ignore, sorted by Git."""
    out = git("ls-files", "--others", "--exclude-standard", "-z")
    return [f for f in out.split("\0") if f]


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
WHITESPACE_EXTENSIONS = (
    "cs", "py", "sh", "yml", "yaml", "md", "shader", "cginc", "hlsl", "uss", "uxml", "mm", "m", "h", "json"
)
WHITESPACE_PATHSPECS = [f"*.{ext}" for ext in WHITESPACE_EXTENSIONS]


def check_untracked_whitespace():
    """Whitespace errors in new files that are not staged yet.

    `git diff --check` cannot see an untracked file, so each one is compared
    with an empty file under the same rules. The exit code is 0 or 1 when
    there is no error (1 just means the files differ); 3 means errors were
    found. Any other code is reported as a failure of the check itself.
    """
    suffixes = tuple(f".{ext}" for ext in WHITESPACE_EXTENSIONS)
    problems = []
    for path in untracked_files():
        if not path.endswith(suffixes):
            continue
        result = subprocess.run(
            ["git", "diff", "--no-index", "--check", "--", os.devnull, path],
            cwd=ROOT, capture_output=True, text=True,
        )
        lines = [line for line in result.stdout.splitlines() if line and not line.startswith("+")]
        if lines:
            problems += lines
        elif result.returncode not in (0, 1):
            problems.append(f"{path}: git diff --check failed: {result.stderr.strip()}")
    return problems


def check_whitespace(base):
    """No whitespace errors (trailing spaces, conflict markers) in changed lines of hand-written files."""
    problems = check_untracked_whitespace()
    if base is None:
        return problems
    result = subprocess.run(
        ["git", "diff", "--check", f"{base}...HEAD", "--", *WHITESPACE_PATHSPECS],
        cwd=ROOT, capture_output=True, text=True,
    )
    staged = subprocess.run(
        ["git", "diff", "--check", "--cached", "--", *WHITESPACE_PATHSPECS],
        cwd=ROOT, capture_output=True, text=True,
    )
    out = (result.stdout + staged.stdout).strip()
    problems += [line for line in out.splitlines() if line and not line.startswith("+")]
    return problems


NAME_CHECK_DIR = os.path.join(ROOT, "tools", "namecheck")
NAME_CHECK_PROJECT = os.path.join(NAME_CHECK_DIR, "NameCheck.csproj")
NAME_CHECK_DLL = os.path.join(NAME_CHECK_DIR, "bin", "Release", "net8.0", "NameCheck.dll")
FIND_CLASSIFIER_DIR = os.path.join(ROOT, "tools", "analysis", "FindClassifier")
FIND_CLASSIFIER_PROJECT = os.path.join(FIND_CLASSIFIER_DIR, "FindClassifier.csproj")
FIND_CLASSIFIER_DLL = os.path.join(FIND_CLASSIFIER_DIR, "bin", "Release", "net8.0", "FindClassifier.dll")


def has_dotnet_sdk(dotnet):
    result = subprocess.run(
        [dotnet, "--list-sdks"], capture_output=True, text=True,
    )
    return result.returncode == 0 and bool(result.stdout.strip())


def find_dotnet():
    """A dotnet host that has an SDK, not just a runtime.

    PATH wins, then the per-user install used by this project's contributors.
    A runtime-only host cannot build the checker, so it is not accepted.
    """
    candidates = []
    found = shutil.which("dotnet")
    if found:
        candidates.append(found)
    candidates.append(os.path.expanduser("~/.dotnet/dotnet"))
    for candidate in candidates:
        if os.path.isfile(candidate) and os.access(candidate, os.X_OK) and has_dotnet_sdk(candidate):
            return candidate
    return None


def build_namecheck(dotnet):
    """Builds the name checker when a source is newer than its DLL.

    Returns the environment to run it with, or None when it does not build.
    """
    return build_tool(dotnet, NAME_CHECK_PROJECT, NAME_CHECK_DLL, [NAME_CHECK_DIR])


def build_tool(dotnet, project, dll, directories):
    """Builds a .NET tool when a C# file under one of directories, or its
    project, is newer than its DLL; the environment to run it with, or None.
    """
    sources = [project]
    for root in directories:
        for directory, _, files in os.walk(root):
            if os.sep + "bin" in directory or os.sep + "obj" in directory:
                continue
            sources += [os.path.join(directory, f) for f in files if f.endswith(".cs")]

    needs_build = not os.path.exists(dll)
    if not needs_build:
        built = os.path.getmtime(dll)
        needs_build = any(os.path.getmtime(source) > built for source in sources)

    env = os.environ.copy()
    env.update(
        DOTNET_NOLOGO="1",
        DOTNET_CLI_TELEMETRY_OPTOUT="1",
        DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
    )
    if needs_build:
        build = run_child(
            [dotnet, "build", project, "-c", "Release", "-v", "q", "--nologo"],
            cwd=ROOT, env=env, capture_output=True, text=True,
        )
        if build.returncode != 0:
            print(build.stdout, end="", file=sys.stderr)
            print(build.stderr, end="", file=sys.stderr)
            return None
    return env


def check_namecheck(base):
    """Check names stored in data and enforce the first-party style baselines.

    The tool is a .NET console app so C# is parsed with Roslyn instead of
    regexes. It is optional for contributors without a .NET SDK: the check
    says so and passes, because most Unity-only contributors cannot install
    one. CI installs .NET 8 and therefore always runs it.
    """
    dotnet = find_dotnet()
    if dotnet is None:
        print("Namecheck skipped: a .NET 8 SDK was not found (install one to run it).")
        return []
    env = build_namecheck(dotnet)
    if env is None:
        return ["tools/namecheck: the name checker does not build"]

    command = [dotnet, NAME_CHECK_DLL, "--root", ROOT]
    if base is not None:
        command += ["--style-base", git("merge-base", base, "HEAD").strip()]
    result = run_child(
        command,
        cwd=ROOT, env=env, capture_output=True, text=True,
    )
    print(result.stderr, end="", file=sys.stderr)
    if result.returncode == 0:
        return []
    problems = [line for line in result.stdout.splitlines() if line.strip()]
    return problems or ["tools/namecheck: the name checker failed"]


def check_find_migrations():
    """The H5 3a Find migrations that Unity's name guard cannot see.

    FindClassifier's `check-migrations` compares the fields marked
    [FormerFindPath] with Assets/Tests/NameGuards/FindMigrations.txt and
    reads every scene's and prefab's instances of a migrated script for an
    override of the field or a renamed, removed or shadowed object on its
    path. It builds the classifier with the name checker's YAML reader, so
    both directories are its sources. Skipped without a .NET SDK, as the
    name checker is.
    """
    dotnet = find_dotnet()
    if dotnet is None:
        print("Find migration check skipped: a .NET 8 SDK was not found (install one to run it).")
        return []
    env = build_tool(dotnet, FIND_CLASSIFIER_PROJECT, FIND_CLASSIFIER_DLL, [FIND_CLASSIFIER_DIR, NAME_CHECK_DIR])
    if env is None:
        return ["tools/analysis/FindClassifier: the Find classifier does not build"]
    result = run_child(
        [dotnet, FIND_CLASSIFIER_DLL, "check-migrations", "--root", ROOT],
        cwd=ROOT, env=env, capture_output=True, text=True,
    )
    if result.returncode == 0:
        return []
    problems = [line for line in result.stdout.splitlines() if line.strip()]
    return problems or ["tools/analysis/FindClassifier: check-migrations failed: " + result.stderr.strip()]


def check_offline_cake_race(files):
    """Every weekly cake race track has a valid entry in the offline baseline.

    OfflineCakeRace.LoadBaselines looks these keys up by the level's
    uniqueIdentifier, so a missing or malformed entry silently weakens the
    offline opponent. Keep the data checked like the other name-is-data lists.
    """
    baseline_path = "Assets/Resources/cakerace/offline_baseline.json"
    config_path = "Assets/Resources/rawAppConfig.bytes"
    if baseline_path not in files:
        return []
    problems = []
    try:
        with open(os.path.join(ROOT, baseline_path), encoding="utf-8") as handle:
            baseline = json.load(handle)
        with open(os.path.join(ROOT, config_path), encoding="utf-8") as handle:
            config = json.load(handle)
        levels = baseline["levels"]
        seasons = config["gameconfiguration"]["weekly_cake_race_tracks"]
        if not isinstance(levels, dict):
            raise TypeError("levels is not a table")
        if not isinstance(seasons, dict):
            raise TypeError("weekly_cake_race_tracks is not a table")
    except (KeyError, TypeError, ValueError) as error:
        return [f"{baseline_path}: cannot read offline baseline: {error}"]

    tracks = set()
    for value in seasons.values():
        tracks.update(value.split(","))
    for unique in sorted(tracks):
        entry = levels.get(unique)
        if not isinstance(entry, dict):
            problems.append(f"{baseline_path}: missing level {unique}")
            continue
        time_limit = entry.get("timeLimit")
        if not isinstance(time_limit, int) or time_limit <= 0:
            problems.append(f"{baseline_path}: {unique} has an invalid timeLimit")
        cakes = entry.get("cakes")
        if not isinstance(cakes, dict) or not cakes:
            problems.append(f"{baseline_path}: {unique} has no cakes")
        else:
            for key, value in cakes.items():
                if not str(key).isdigit() or not 0 <= int(key) < 5:
                    problems.append(f"{baseline_path}: {unique} has invalid cake index {key}")
                if not isinstance(value, (int, float)) or not 0 <= value <= 1:
                    problems.append(f"{baseline_path}: {unique} has invalid cake fraction {key}")
        finish = entry.get("finish")
        if not isinstance(finish, (int, float)) or not 0 <= finish <= 1:
            problems.append(f"{baseline_path}: {unique} has an invalid finish fraction")
    return problems


BLAME_IGNORE_TOOL = os.path.join(ROOT, "tools", "blame_ignore.py")


def check_blame_ignore(files):
    """Every .git-blame-ignore-revs entry is a full commit hash.

    `git blame --ignore-revs-file` fails on an abbreviated entry, so the
    file is parsed line by line here instead of being left to the first
    blame that reads it. The tool asks git for the object's type when this
    clone has the commit.
    """
    if ".git-blame-ignore-revs" not in files:
        return []
    spec = importlib.util.spec_from_file_location("rs_blame_ignore", BLAME_IGNORE_TOOL)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module.check(ROOT)


NOTES_DIR = os.path.join(ROOT, ".agents", "notes")
NOTES_SCRIPTS = os.path.join(".claude", "skills", "write-notes-like-deepseek", "scripts")


def check_decision_notes():
    """Decision notes in .agents/notes/ pass the notes skill's own verifiers."""
    if not os.path.isdir(NOTES_DIR):
        return []
    npx = shutil.which("npx")
    if npx is None:
        print("Skipping the decision note checks: npx (Node.js) is not installed.", file=sys.stderr)
        return []
    problems = []
    for script in ("verify-agent-note-tree.ts", "verify-agent-note-format.ts", "verify-archived-agent-notes.ts"):
        result = run_child(
            [npx, "-y", "tsx", os.path.join(NOTES_SCRIPTS, script)],
            cwd=ROOT, capture_output=True, text=True,
        )
        if result.returncode != 0:
            output = (result.stdout + result.stderr).strip().splitlines()
            problems += [f".agents/notes: {line}" for line in output if line and not line.startswith("npm notice")]
            problems += [] if output else [f".agents/notes: {script} failed"]
    return problems


# unittest discovery does not enter folders without __init__.py, so the
# controller's and the sandbox's folders are listed on their own. The root
# holds the tests of the blame ignore check.
TOOL_TEST_DIRS = ["tools", os.path.join("tools", "analysis"), os.path.join("tools", "screenshots"), os.path.join("tools", "physics-replay"),
                  os.path.join("tools", "physics-replay", "sim"), os.path.join("tools", "physics-replay", "sandbox"), os.path.join("tools", "ci"),
                  os.path.join(".github", "scripts")]


def check_replay_guides(files):
    """Every guide's header is valid, checked with Python's AST (not regex).

    The same check the acceptance run makes before it runs a guide, so a
    malformed guide fails the commit that adds it. guide_header imports its
    level_index sibling, and only the guide's own folder is on sys.path when
    the tools run as scripts.
    """
    path = os.path.join(ROOT, "tools", "physics-replay", "sim", "guide_header.py")
    if not os.path.exists(path):
        return []
    sim = os.path.dirname(path)
    if sim not in sys.path:
        sys.path.insert(0, sim)
    spec = importlib.util.spec_from_file_location("rs_guide_header", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module.check_all(ROOT)


def tool_test_runs():
    """(folder, pattern) per unittest process: one per test file.

    Most of the tool tests' time is waiting on the subprocesses and clocks
    they test (tools/ci alone took about 290 of check.py's 370 s run one
    after another), so the files run side by side. One process per file runs
    exactly the tests discovery in the folder would, as long as discovery
    finds nothing but the folder's own test_*.py files that are module names:
    it also enters subfolders that are packages, and a folder that is itself
    a package can load its tests its own way. Such a folder, one without test
    files, and a missing one keep their single discovery run, as before.
    """
    runs = []
    for directory in TOOL_TEST_DIRS:
        folder = os.path.join(ROOT, directory)
        try:
            entries = sorted(os.listdir(folder))
        except OSError:
            entries = []
        packages = os.path.exists(os.path.join(folder, "__init__.py")) or any(
            os.path.exists(os.path.join(folder, entry, "__init__.py")) for entry in entries)
        names = [] if packages else [
            entry for entry in entries
            if fnmatch.fnmatchcase(entry, "test_*.py") and unittest.loader.VALID_MODULE_NAME.match(entry)
            and os.path.isfile(os.path.join(folder, entry))]
        runs += [(directory, name) for name in names] or [(directory, "test_*.py")]
    return runs


# unittest's summary: "Ran <n> test(s) in <t>s", then "OK" or "OK (...)", or
# "NO TESTS RAN" (exit 5) when it found none.
RAN_RE = re.compile(r"^Ran (\d+) tests? in ", re.M)


def run_tool_tests(directory, pattern):
    """(problems, tests run) of one unittest process.

    A process that exits 0 must also have printed unittest's summary: one
    that a test ends with sys.exit(0) or os._exit(0) before the summary has
    not run its tests. One file without tests is not a failure, as it was
    not when its folder ran as one process; a folder where none ran is
    (check_tool_tests).
    """
    result = run_child(
        [sys.executable, "-I", "-B", "-m", "unittest", "discover", "-s", directory, "-p", pattern],
        cwd=ROOT, capture_output=True, text=True,
    )
    output = result.stderr or ""
    lines = output.strip().splitlines()
    ran = RAN_RE.findall(output)
    count = int(ran[-1]) if ran else None
    if result.returncode == 0 and count is not None and lines and lines[-1].startswith("OK"):
        return [], count
    if result.returncode == 5 and count == 0 and pattern != "test_*.py":
        return [], 0
    failed = [line for line in lines if line.startswith(("FAIL:", "ERROR:"))]
    problems = [f"{directory}: {line}" for line in failed]
    problems.append(f"{directory}: {pattern}: " + (lines[-1] if lines and result.returncode in (1, 5) else
                    f"exited with {result.returncode} without unittest's summary of a passing run"))
    return problems, count or 0


def check_tool_tests(files, pool=None):
    """The standard-library unit tests of the Python tools (test_*.py), in parallel; problems in file order."""
    if pool is None:
        with ThreadPoolExecutor(max_workers=TOOL_TEST_WORKERS) as own:
            return check_tool_tests(files, own)
    runs = tool_test_runs()
    futures = [pool.submit(run_tool_tests, directory, pattern) for directory, pattern in runs]
    problems = []
    ran = {}
    for (directory, _), future in zip(runs, futures):
        found, count = future.result()
        problems += found
        ran[directory] = ran.get(directory, 0) + count
    # As when the folder ran as one process: discovery that finds no test
    # in the whole folder fails.
    problems += [f"{directory}: NO TESTS RAN" for directory, count in ran.items()
                 if count == 0 and not any(p.startswith(f"{directory}: ") for p in problems)]
    return problems


# The test processes mostly wait, so more of them than cores is fine; the
# limit keeps a small CI runner from starting every file at once.
TOOL_TEST_WORKERS = max(8, os.cpu_count() or 1)

# The child processes the parallel checks run, so that an interrupt can stop
# them instead of waiting for each one to finish.
_children = set()
_children_lock = threading.Lock()
_stopping = threading.Event()


def run_child(command, **kwargs):
    """subprocess.run, with the process registered for stop_children."""
    capture = kwargs.pop("capture_output", False)
    if capture:
        kwargs.update(stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    with _children_lock:
        if _stopping.is_set():
            raise KeyboardInterrupt
        # A group of its own, so that stop_children also reaches what the
        # child started: the tool tests start processes that keep its output
        # pipes open, and killing only the child would leave communicate()
        # waiting for them.
        process = subprocess.Popen(command, start_new_session=True, **kwargs)
        _children.add(process)
    stdout = stderr = None
    try:
        while True:
            try:
                stdout, stderr = process.communicate(timeout=0.5)
                break
            except subprocess.TimeoutExpired:
                if _stopping.is_set():
                    # Killed by stop_children; something outside its group
                    # may still hold the pipes, so wait only briefly.
                    try:
                        stdout, stderr = process.communicate(timeout=2)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.wait()
                    break
    finally:
        with _children_lock:
            _children.discard(process)
    return subprocess.CompletedProcess(command, process.returncode, stdout, stderr)


def _interrupted(signum, frame):
    raise KeyboardInterrupt


def stop_children():
    """Starts no more child processes and kills the running ones."""
    with _children_lock:
        _stopping.set()
        for process in _children:
            try:
                os.killpg(process.pid, signal.SIGKILL)
            except (OSError, AttributeError):
                pass
            process.kill()


CHECKS = [check_meta_files, check_duplicate_guids, check_offline_cake_race, check_blame_ignore, check_replay_guides, check_tool_tests]


def write_events_doc():
    """Regenerates docs/events.md, the event topology the name checker compares."""
    dotnet = find_dotnet()
    if dotnet is None:
        print("A .NET 8 SDK was not found; it is needed to generate docs/events.md.", file=sys.stderr)
        return 1
    env = build_namecheck(dotnet)
    if env is None:
        print("tools/namecheck: the name checker does not build", file=sys.stderr)
        return 1
    return subprocess.run([dotnet, NAME_CHECK_DLL, "--root", ROOT, "--write-events-doc"], cwd=ROOT, env=env).returncode


def default_base():
    event = os.environ.get("GITHUB_EVENT_NAME")
    if event == "pull_request" or (event == "push" and os.environ.get("GITHUB_REF") == "refs/heads/main"):
        return "HEAD^1"
    for ref in ("origin/main", "main"):
        if subprocess.run(
            ["git", "rev-parse", "--verify", "--quiet", ref], cwd=ROOT, capture_output=True
        ).returncode == 0:
            return ref
    return None


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--base", default=default_base(), help="ref to diff against (default: origin/main)")
    parser.add_argument("--write-events-doc", action="store_true",
                        help="regenerate docs/events.md from the code and run no checks")
    args = parser.parse_args()
    if args.write_events_doc:
        return write_events_doc()

    # SIGTERM (timeout, a cancelled CI job) stops the child processes too:
    # they run in process groups of their own, which a signal to this
    # process alone no longer reaches.
    signal.signal(signal.SIGTERM, _interrupted)
    files = project_files()
    problems = []
    # The tool tests, the name checker and the note verifiers are separate
    # processes that share nothing; they run while the quick checks do, and
    # the problems are listed in the same order as when they ran in turn.
    tests = ThreadPoolExecutor(max_workers=TOOL_TEST_WORKERS)
    others = ThreadPoolExecutor(max_workers=4)
    try:
        tool_tests = others.submit(check_tool_tests, files, tests)
        namecheck = others.submit(check_namecheck, args.base)
        notes = others.submit(check_decision_notes)
        find_migrations = others.submit(check_find_migrations)
        for check in CHECKS:
            problems += tool_tests.result() if check is check_tool_tests else check(files)
        problems += check_whitespace(args.base)
        problems += namecheck.result()
        problems += find_migrations.result()
        problems += notes.result()
    except KeyboardInterrupt:
        # Stop at once, as the serial runs did: subprocess.run killed its
        # child when interrupted, but the workers' children would run on.
        stop_children()
        for pool in (others, tests):
            pool.shutdown(wait=False, cancel_futures=True)
        raise
    finally:
        for pool in (others, tests):
            pool.shutdown(wait=True)

    for p in problems:
        print(p)
    if problems:
        print(f"\n{len(problems)} problem(s) found.", file=sys.stderr)
        return 1
    print("All checks passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
