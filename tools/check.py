#!/usr/bin/env python3
"""Pre-commit checks that run without Unity.

Usage: python3 -I tools/check.py [--base <ref>]

Every agent and contributor runs this before each commit (see AGENTS.md).
It exits non-zero and prints one line per problem. Further checks (name
references in level data, prefabs and scenes) are added to CHECKS below.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys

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


NAME_CHECK_DIR = os.path.join(ROOT, "tools", "namecheck")
NAME_CHECK_PROJECT = os.path.join(NAME_CHECK_DIR, "NameCheck.csproj")
NAME_CHECK_DLL = os.path.join(NAME_CHECK_DIR, "bin", "Release", "net8.0", "NameCheck.dll")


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


def check_namecheck():
    """Every name stored in data/prefab YAML still exists in code.

    The tool is a .NET console app so C# is parsed with Roslyn instead of
    regexes. It is optional for contributors without a .NET SDK: the check
    says so and passes, because most Unity-only contributors cannot install
    one. CI installs .NET 8 and therefore always runs it.
    """
    dotnet = find_dotnet()
    if dotnet is None:
        print("Namecheck skipped: a .NET 8 SDK was not found (install one to run it).")
        return []

    sources = [NAME_CHECK_PROJECT]
    for directory, _, files in os.walk(NAME_CHECK_DIR):
        if os.sep + "bin" in directory or os.sep + "obj" in directory:
            continue
        sources += [os.path.join(directory, f) for f in files if f.endswith(".cs")]

    needs_build = not os.path.exists(NAME_CHECK_DLL)
    if not needs_build:
        built = os.path.getmtime(NAME_CHECK_DLL)
        needs_build = any(os.path.getmtime(source) > built for source in sources)

    env = os.environ.copy()
    env.update(
        DOTNET_NOLOGO="1",
        DOTNET_CLI_TELEMETRY_OPTOUT="1",
        DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
    )
    if needs_build:
        build = subprocess.run(
            [dotnet, "build", NAME_CHECK_PROJECT, "-c", "Release", "-v", "q", "--nologo"],
            cwd=ROOT, env=env, capture_output=True, text=True,
        )
        if build.returncode != 0:
            print(build.stdout, end="", file=sys.stderr)
            print(build.stderr, end="", file=sys.stderr)
            return ["tools/namecheck: the name checker does not build"]

    result = subprocess.run(
        [dotnet, NAME_CHECK_DLL, "--root", ROOT],
        cwd=ROOT, env=env, capture_output=True, text=True,
    )
    if result.returncode == 0:
        return []
    print(result.stderr, end="", file=sys.stderr)
    problems = [line for line in result.stdout.splitlines() if line.strip()]
    return problems or ["tools/namecheck: the name checker failed"]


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
        result = subprocess.run(
            [npx, "-y", "tsx", os.path.join(NOTES_SCRIPTS, script)],
            cwd=ROOT, capture_output=True, text=True,
        )
        if result.returncode != 0:
            output = (result.stdout + result.stderr).strip().splitlines()
            problems += [f".agents/notes: {line}" for line in output if line and not line.startswith("npm notice")]
            problems += [] if output else [f".agents/notes: {script} failed"]
    return problems


# The Universal Render Pipeline (see Assets/Editor/UrpMigration.cs).
URP_CAMERA_DATA_GUID = "a79441f348de89743a2939f4d699eac1"  # UniversalAdditionalCameraData
YAML_DOC_RE = re.compile(r"^--- !u!(\d+) &(-?\d+)[^\n]*\n", re.M)


def yaml_documents(text):
    """(class id, file id, body) for every object in a Unity YAML file."""
    matches = list(YAML_DOC_RE.finditer(text))
    for i, m in enumerate(matches):
        end = matches[i + 1].start() if i + 1 < len(matches) else len(text)
        yield m.group(1), m.group(2), text[m.end():end]


def check_urp_cameras(files):
    """Every scene and prefab camera is a URP camera whose type matches its
    Built-in clear flags (depth only or nothing: Overlay), and every Overlay
    camera is in a Base camera's stack when its file has a Base camera."""
    problems = []
    for f in sorted(files):
        if not (f.startswith("Assets/") and f.endswith((".unity", ".prefab"))):
            continue
        with open(os.path.join(ROOT, f), encoding="utf-8", errors="replace") as fh:
            text = fh.read()
        if "\nCamera:" not in text:
            continue
        cameras = {}
        data = {}
        for class_id, file_id, body in yaml_documents(text):
            go = re.search(r"m_GameObject: \{fileID: (-?\d+)\}", body)
            if class_id == "20" and go:
                clear = re.search(r"m_ClearFlags: (\d+)", body)
                cameras[go.group(1)] = (file_id, int(clear.group(1)) if clear else 1)
            elif class_id == "114" and go and URP_CAMERA_DATA_GUID in body:
                kind = re.search(r"m_CameraType: (\d+)", body)
                stack = re.findall(r"- \{fileID: (-?\d+)\}", body.split("m_Cameras:", 1)[1].split("\n  m_", 1)[0]) if "m_Cameras:" in body else []
                data[go.group(1)] = (int(kind.group(1)) if kind else 0, stack)
        stacked = {camera_id for _, stack in data.values() for camera_id in stack}
        has_base = any(kind == 0 for kind, _ in data.values())
        for go, (camera_id, clear) in sorted(cameras.items()):
            if go not in data:
                problems.append(f"{f}: camera {camera_id} has no UniversalAdditionalCameraData (run UrpMigration.Run())")
                continue
            kind = data[go][0]
            if (clear in (3, 4)) != (kind == 1):
                problems.append(f"{f}: camera {camera_id} clear flags {clear} do not match its URP camera type {kind}")
            if kind == 1 and has_base and camera_id not in stacked:
                problems.append(f"{f}: overlay camera {camera_id} is in no Base camera's stack")
    return problems


# Shader syntax and passes that only the Built-in Render Pipeline had. URP
# never draws a LightMode it does not know, and Unity 7 drops fixed-function
# syntax and surface shaders.
BIRP_SHADER_RE = re.compile(
    r"\bFog\s*\{|SetTexture\s*\[|#pragma\s+surface\b|\bGrabPass\b|"
    r"\"LightMode\"\s*=\s*\"(Vertex|VertexLM|VertexLMRGBM|ForwardBase|ForwardAdd|Deferred|PrepassBase|PrepassFinal|MotionVectors)\"",
    re.I,
)


def check_shaders(files):
    """Project shaders use no Built-in-only syntax or passes."""
    problems = []
    for f in sorted(files):
        if not (f.startswith("Assets/") and f.endswith((".shader", ".cginc", ".hlsl"))):
            continue
        with open(os.path.join(ROOT, f), encoding="utf-8", errors="replace") as fh:
            for number, line in enumerate(fh, 1):
                if BIRP_SHADER_RE.search(line):
                    problems.append(f"{f}:{number}: Built-in pipeline only: {line.strip()}")
    return problems


# Camera callbacks and command-buffer hooks that URP never calls.
BIRP_API_RE = re.compile(
    r"\bvoid\s+(OnPreCull|OnPreRender|OnPostRender|OnRenderImage)\s*\(|\bCameraEvent\.|\.AddCommandBuffer\s*\("
)


def check_birp_apis(files):
    """Game code uses no Built-in-only rendering callbacks."""
    problems = []
    for f in sorted(files):
        if not (f.startswith("Assets/Scripts/") and f.endswith(".cs")):
            continue
        with open(os.path.join(ROOT, f), encoding="utf-8", errors="replace") as fh:
            for number, line in enumerate(fh, 1):
                if BIRP_API_RE.search(line):
                    problems.append(f"{f}:{number}: Built-in pipeline only: {line.strip()}")
    return problems


CHECKS = [check_meta_files, check_duplicate_guids, check_offline_cake_race, check_urp_cameras, check_shaders, check_birp_apis]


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
    problems += check_namecheck()
    problems += check_decision_notes()

    for p in problems:
        print(p)
    if problems:
        print(f"\n{len(problems)} problem(s) found.", file=sys.stderr)
        return 1
    print("All checks passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
