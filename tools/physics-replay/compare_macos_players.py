"""Record the same strict replay in the Editor and two macOS player builds."""

import csv
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import subprocess


PILOT = (
    r"^(episode_1/level_(05|15|22|30)|episode_2/scenario_69|episode_3/level_09)_loader\.prefab$"
)
BACKENDS = {"il2cpp": "IL2CPP", "mono": "Mono2x"}
PLATFORM = "osxeditor-arm64"
REPORT = Path(f"Library/PhysicsReplay/{PLATFORM}.strict.json")
OUTPUT = Path(os.environ["RS_REPLAY_OUTPUT"])
EVIDENCE = OUTPUT / "evidence"


def load_json(path):
    return json.loads(path.read_text())


def rows(report):
    return {row["key"]: row for row in report["results"]}


def outcome(row):
    if row is None:
        return ("", "", "absent")
    if row["missing"]:
        return ("", "", "missing")
    return (row["hash"], row["simulatedSteps"], "pass" if row["passes"] else "fail")


def record(editor, scope, selection):
    evidence = EVIDENCE / scope
    evidence.mkdir()
    plan_path = evidence / "plan.json"
    REPORT.unlink(missing_ok=True)
    subprocess.run(
        [editor, "-batchmode", "-projectPath", str(Path.cwd()),
         "-buildTarget", "StandaloneOSX", "-logFile", evidence / "editor.log",
         "-runTests", "-testPlatform", "EditMode", "-testFilter", r"^PhysicsReplayTests\.Strict$",
         "-testResults", evidence / "editor-tests.xml"],
        env=dict(os.environ, PHYSICS_REPLAY_RECORD="1", PHYSICS_REPLAY_STEPS="120",
                 PHYSICS_REPLAY_FILTER=selection, PHYSICS_REPLAY_EXPORT_PLAN=str(plan_path)),
        check=True, timeout=900,
    )
    shutil.copyfile(REPORT, evidence / "editor.json")
    plan = load_json(plan_path)
    for backend, folder in BACKENDS.items():
        app = OUTPUT / folder / "StrictReplay.app"
        with (app / "Contents/Info.plist").open("rb") as info:
            executable = app / "Contents/MacOS" / plistlib.load(info)["CFBundleExecutable"]
        session_path = OUTPUT / f"{scope}-{backend}-session.json"
        session = dict(plan, platform="osxplayer-arm64", outputPath=str(evidence / f"{backend}.json"),
                       profileRoot=str(OUTPUT / f"{scope}-{backend}-profiles"))
        session_path.write_text(json.dumps(session))
        for index in range(len(session["batches"])):
            print(f"{scope} {backend} batch {index + 1}/{len(session['batches'])}", flush=True)
            # NullGfxDevice could not initialize the shop's material atlas.
            subprocess.run([executable, "-batchmode", "-rsReplaySession", session_path,
                            str(index), "-logFile", evidence / f"{backend}-{index:02}.log"],
                           check=True, timeout=180)


def compare(scope):
    evidence = EVIDENCE / scope
    reports = {label: load_json(evidence / f"{label}.json") for label in ("editor", *BACKENDS)}
    editor = reports["editor"]
    for name, report in reports.items():
        if any(report[field] != editor[field] for field in ("unity", "selection", "steps", "timestep")):
            raise ValueError(f"{scope} {name} used a different engine, selection or timestep")
    reference = load_json(Path(f"tools/physics-replay/baselines/{PLATFORM}.strict.json"))
    data = {label: rows(report) for label, report in reports.items()}
    selection = re.compile(editor["selection"], re.IGNORECASE)
    data["baseline"] = {key: row for key, row in rows(reference).items()
                        if selection.search(f"{key.rsplit('/', 1)[0]}_loader.prefab")}
    keys = sorted(set().union(*data.values()))
    pairs = [("baseline", "editor"), ("editor", "il2cpp"), ("editor", "mono"), ("mono", "il2cpp")]
    mismatches = dict.fromkeys(pairs, 0)
    clock_mismatches = dict.fromkeys(pairs, 0)
    with (evidence / "comparison.csv").open("w", newline="") as csv_file:
        writer = csv.writer(csv_file)
        writer.writerow(["key", *(f"{label}_{field}" for label in data
                                   for field in ("hash", "steps", "result", "startTicks")),
                         *(f"{a}_vs_{b}_differs" for a, b in pairs)])
        for key in keys:
            current = {label: entries.get(key) for label, entries in data.items()}
            values = {label: outcome(row) for label, row in current.items()}
            clocks = {label: row.get("startTicks") if row else None for label, row in current.items()}
            different = [values[a] != values[b] for a, b in pairs]
            for pair, differs in zip(pairs, different):
                a, b = pair
                mismatches[pair] += differs
                clock_mismatches[pair] += clocks[a] != clocks[b]
            writer.writerow([key, *(field for label in data for field in (*values[label], clocks[label])),
                             *different])
    lines = [f"### {scope}: {len(keys)} entries", ""]
    for a, b in pairs:
        pair = (a, b)
        lines.append(f"- {a} vs {b}: {mismatches[pair]} results differ, "
                     f"{clock_mismatches[pair]} start clocks differ.")
    summary = "\n".join(lines) + "\n\n"
    (evidence / "summary.md").write_text(summary)
    print(summary, end="")
    if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary_file, "a") as output:
            output.write(summary)


def main():
    version = Path("ProjectSettings/ProjectVersion.txt").read_text().split()[1]
    editor = f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity"
    EVIDENCE.mkdir(parents=True, exist_ok=True)
    for scope, selection in (("pilot", PILOT), ("full", ".*")):
        record(editor, scope, selection)
        compare(scope)


if __name__ == "__main__":
    main()
