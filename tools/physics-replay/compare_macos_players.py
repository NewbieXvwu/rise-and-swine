"""Record the same strict replay in the Editor and the macOS replay players, and compare them.

Run by the `macOS Release` workflow with `strict_replay=true`, after
`unity-macos.sh build replay` (MacReplayBuild) has built one player per
scripting backend under $RS_REPLAY_OUTPUT/<backend>/StrictReplay.app.

For a scope (the pilot, then the full campaign) the Editor runs
PhysicsReplayTests.Strict as a recording and exports its batch plan
(PHYSICS_REPLAY_EXPORT_PLAN); every player then runs each batch of that plan
in a fresh process. Every process also writes the trajectory hash after each
step (PHYSICS_REPLAY_STEP_HASHES), so a differing row shows the first step at
which it parts from the Editor. The evidence directory gets each report, log
and step-hash file, the crash reports of players that died, comparison.csv and
summary.md (also the job summary). A batch that times out is sampled
(`sample`) before it is stopped, so a hang shows where it waits.

With $RS_REPLAY_BASE_EVIDENCE set to the evidence folder of the same
comparison on the merge base (the `macos-strict-replay` artifact of a run on
that commit), each run of each scope, the Editor and every backend, is also
compared row by row with the same run on the merge base. Here a difference is
a failure: a refactor that must not change behaviour (the H3g note's X
slices) has to give every backend the hashes, steps and results it gave on
the merge base. Comparing each player only with this run's Editor would hide
a new difference in a row where a player already differs from the Editor.
`compare_macos_players.py compare-base HEAD BASE` compares two downloaded
evidence folders the same way without running anything.

The run stops starting Editor recordings and player batches once
$RS_REPLAY_BUDGET_MINUTES (default 80) have passed, so it still writes its
summary inside the step's timeout; what it did not run is reported.

Differences are the measurement, not a failure. The script exits with 1 when
the measurement is incomplete: the Editor failed, a backend did not build or
did not finish a scope, a report's rows did not match the plan, or the time
budget ran out.

`compare_macos_players.py level-source [regex]` is the level source check in
the players instead (the baked levels note, I3): the Editor only exports the
check's plan (MacReplayBuild.ExportLevelSourcePlan) for the levels the regex
selects (LEVEL_SOURCE by default), and each player runs every batch of it in a
fresh process, each level loaded from its binary data and then from its baked
level, both through a copy of the loader with its serialized m_dataSource set.
The player's last batch compares the two runs (PhysicsReplay.
CompleteLevelSourceCheck): every blueprint's hash, steps, result and physics
trace, and every level's PhysX state once loaded, byte for byte. Here a
difference is a failure: the script exits with 1 when the check found one,
when a batch failed or did not run, or when a player log says a level did not
load its baked level or stopped loading it.
"""

import csv
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import signal
import subprocess
import sys
import time


PILOT = r"^(episode_1/level_(05|15|22|30)|episode_2/scenario_69|episode_3/level_09)_loader\.prefab$"
# The level baker's six pilot levels (PhysicsReplayTests.BakedPilotLevelsMatchBytes)
# and episode 1, the first unit to switch to its baked levels.
LEVEL_SOURCE = (r"^(episode_1(_cave)?/[^/]+|episode_6/episode_6_level_(iii|24|17)|episode_race/level_race_02"
                r"|episode_3/level_01|episode_6_sandbox/episode_6_dark sandbox)_loader\.prefab$")
# What LevelLoader logs when a level set to Baked did not load its baked level.
BAKED_LEVEL_FAILURES = ("did not load its baked level", "stopped loading its baked level")
SCOPES = (("pilot", PILOT), ("full", ".*"))
BACKENDS = os.environ.get("RS_REPLAY_BACKENDS", "IL2CPP Mono2x CoreCLR").split()
PLATFORM = "osxeditor-arm64"
REPORT = Path(f"Library/PhysicsReplay/{PLATFORM}.strict.json")
BASELINE = Path(f"tools/physics-replay/baselines/{PLATFORM}.strict.json")
# Only the recording needs it; compare-base works on downloaded folders.
OUTPUT = Path(os.environ.get("RS_REPLAY_OUTPUT", "."))
EVIDENCE = OUTPUT / "evidence"
CRASH_REPORTS = Path.home() / "Library/Logs/DiagnosticReports"
BATCH_TIMEOUT = 300
SAMPLE_TIMEOUT = 60
CRASH_REPORT_DELAY = 5
DEADLINE = time.monotonic() + 60 * float(os.environ.get("RS_REPLAY_BUDGET_MINUTES", "80"))


def out_of_time():
    return time.monotonic() >= DEADLINE


def load_json(path):
    return json.loads(path.read_text())


def step_hashes(path):
    """Each key's trajectory hash after every step, from a PHYSICS_REPLAY_STEP_HASHES file."""
    if not path.exists():
        return {}
    rows = {}
    for line in path.read_text().splitlines():
        key, _, hashes = line.partition("\t")
        rows[key] = hashes.split(",") if hashes else []
    return rows


def describe_exit(code):
    if code < 0:
        try:
            return f"died with {signal.Signals(-code).name}"
        except ValueError:
            return f"died with signal {-code}"
    return f"exited with {code}"


def collect_crash_reports(since, destination):
    """Copies the macOS crash reports written since `since` (the players' native stacks)."""
    if not CRASH_REPORTS.is_dir():
        return
    for report in CRASH_REPORTS.iterdir():
        if report.is_file() and report.stat().st_mtime >= since:
            destination.mkdir(parents=True, exist_ok=True)
            shutil.copy2(report, destination / report.name)


def record_editor(editor, evidence, selection, env):
    """Runs the Editor's strict recording; returns an error, or None."""
    plan_path = evidence / "plan.json"
    REPORT.unlink(missing_ok=True)
    try:
        subprocess.run(
            [editor, "-batchmode", "-projectPath", str(Path.cwd()),
             "-buildTarget", "StandaloneOSX", "-logFile", evidence / "editor.log",
             "-runTests", "-testPlatform", "EditMode", "-testFilter", r"^PhysicsReplayTests\.Strict$",
             "-testResults", evidence / "editor-tests.xml"],
            env=dict(env, PHYSICS_REPLAY_RECORD="1", PHYSICS_REPLAY_STEPS="120",
                     PHYSICS_REPLAY_FILTER=selection, PHYSICS_REPLAY_EXPORT_PLAN=str(plan_path),
                     PHYSICS_REPLAY_STEP_HASHES=str(evidence / "editor.steps.tsv")),
            check=True, timeout=1800,
        )
    except (subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
        return f"the Editor recording failed: {error}"
    if not REPORT.exists() or not plan_path.exists():
        return "the Editor wrote no report or plan"
    shutil.copyfile(REPORT, evidence / "editor.json")
    return None


def sample_player(pid, destination):
    """Writes a stack sample of a hung player; returns why sampling failed, or None."""
    try:
        subprocess.run(["sample", str(pid), "3", "-file", str(destination)],
                       stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT,
                       check=False, timeout=SAMPLE_TIMEOUT)
    except (OSError, subprocess.TimeoutExpired) as error:
        return f"the stack sample failed: {error}"
    return None


def run_player(backend, scope, evidence, plan, env, overrides=None, report=None):
    """Runs every batch of the plan in a fresh player process; returns an error, or None.

    `overrides` replaces fields of the plan's session; `report` is the file the
    last batch must have written (the backend's report by default).
    """
    app = OUTPUT / backend / "StrictReplay.app"
    failed = OUTPUT / backend / "build-failed.txt"
    # The build script records a failure even when the Editor got far enough to
    # leave a runnable app behind, so the marker wins over the app.
    if failed.exists():
        lines = failed.read_text().splitlines()
        return "did not build" + (f": {lines[0]}" if lines else " (no reason recorded)")
    if not app.exists():
        return "did not build"
    with (app / "Contents/Info.plist").open("rb") as info:
        executable = app / "Contents/MacOS" / plistlib.load(info)["CFBundleExecutable"]
    report = report or evidence / f"{backend}.json"
    # What an earlier run left in the folder must not stand for this one: a
    # report it wrote would hide a missing one, and its logs would be read
    # as this run's.
    report.unlink(missing_ok=True)
    (evidence / f"{backend}.steps.tsv").unlink(missing_ok=True)
    for stale in evidence.glob(f"{backend}-[0-9]*"):
        if stale.is_file():
            stale.unlink()
    session_path = OUTPUT / f"{scope}-{backend}-session.json"
    session = dict(plan, platform=f"osxplayer-arm64-{backend.lower()}", outputPath=str(evidence / f"{backend}.json"),
                   profileRoot=str(OUTPUT / f"{scope}-{backend}-profiles"), **(overrides or {}))
    session_path.write_text(json.dumps(session))
    batches = len(session["batches"])
    for index in range(batches):
        if out_of_time():
            return f"batch {index + 1}/{batches} not started: the time budget ran out"
        print(f"{scope} {backend} batch {index + 1}/{batches}", flush=True)
        started = time.time()
        log = evidence / f"{backend}-{index:02}.log"
        with (evidence / f"{backend}-{index:02}.out").open("w") as output:
            process = subprocess.Popen(
                [executable, "-batchmode", "-logFile", log, "-rsReplaySession", session_path, str(index)],
                env=dict(env, PHYSICS_REPLAY_STEP_HASHES=str(evidence / f"{backend}.steps.tsv")),
                stdout=output, stderr=subprocess.STDOUT)
            try:
                code = process.wait(BATCH_TIMEOUT)
                problem = None if code == 0 else describe_exit(code)
            except subprocess.TimeoutExpired:
                sample = evidence / f"{backend}-{index:02}.sample.txt"
                sample_problem = None
                try:
                    sample_problem = sample_player(process.pid, sample)
                finally:
                    # A stuck or missing `sample` must not leave the player alive.
                    process.kill()
                    process.wait()
                problem = f"timed out after {BATCH_TIMEOUT} s (stack sample in {sample.name})"
                if sample_problem:
                    problem += f"; {sample_problem}"
        if problem:
            time.sleep(CRASH_REPORT_DELAY)  # ReportCrash writes its report after the process has gone.
            collect_crash_reports(started - 1, evidence / f"{backend}-crash")
            return f"batch {index + 1}/{batches} {problem}"
    if not report.exists():
        return "finished every batch but wrote no report"
    return None


def outcome(row):
    if row is None:
        return None
    if row.get("missing"):
        return ("missing",)
    return (row.get("hash"), row.get("simulatedSteps"), bool(row.get("passes")))


def compare_rows(order, reference, other, reference_steps, other_steps):
    """Identical, differing, absent and extra rows of `other` against `reference`, with the first difference."""
    identical = differing = absent = 0
    first = None
    for key in order:
        if key not in other:
            absent += 1
            continue
        if outcome(reference.get(key)) == outcome(other[key]):
            identical += 1
            continue
        differing += 1
        if first is None:
            first = key
            a, b = reference_steps.get(key), other_steps.get(key)
            if a is not None and b is not None:
                step = next((i + 1 for i, (x, y) in enumerate(zip(a, b)) if x != y), None)
                if step is None and len(a) != len(b):
                    step = min(len(a), len(b)) + 1
                first += f" (step {step})" if step else " (same steps, different result)"
    extra = len(set(other) - set(order))
    return identical, differing, absent, extra, first


def compare(scope, evidence, errors):
    editor = load_json(evidence / "editor.json")
    order = [row["key"] for row in editor["results"]]
    runs = {"editor": {row["key"]: row for row in editor["results"]}}
    steps = {"editor": step_hashes(evidence / "editor.steps.tsv")}
    for backend in BACKENDS:
        path = evidence / f"{backend}.json"
        if path.exists():
            report = load_json(path)
            if any(report[field] != editor[field] for field in ("unity", "selection", "steps", "timestep")):
                errors.append(f"{scope} {backend}: the report used a different engine, selection or timestep")
            runs[backend] = {row["key"]: row for row in report["results"]}
            missing = [key for key in order if key not in runs[backend]]
            extra = sorted(set(runs[backend]) - set(order))
            if missing or extra:
                details = []
                if missing:
                    details.append(f"{len(missing)} missing row(s), first {missing[0]}")
                if extra:
                    details.append(f"{len(extra)} extra row(s), first {extra[0]}")
                errors.append(f"{scope} {backend}: incomplete report: " + "; ".join(details))
        else:
            # A player that died part-way still wrote the step hashes of the
            # attempts it finished.
            runs[backend] = {}
        steps[backend] = step_hashes(evidence / f"{backend}.steps.tsv")

    selection = re.compile(editor["selection"], re.IGNORECASE)
    baseline = {row["key"]: row for row in load_json(BASELINE)["results"]
                if selection.search(f"{row['key'].rsplit('/', 1)[0]}_loader.prefab")}

    lines = [f"### {scope}: {len(order)} rows", "",
             "| Run | Status | Identical to the Editor | Differing | Not run | Extra | First differing row (step) |",
             "| --- | --- | --- | --- | --- | --- | --- |"]
    identical, differing, absent, extra, first = compare_rows(order, runs["editor"], baseline, {}, {})
    lines.append(f"| Editor vs checked-in baseline | | {identical} | {differing} | {absent} | {extra} | {first or ''} |")
    for backend in BACKENDS:
        status = errors_for(errors, scope, backend) or "finished"
        identical, differing, absent, extra, first = compare_rows(order, runs["editor"], runs[backend], steps["editor"], steps[backend])
        if not runs[backend]:
            # Without a report, count the attempts that wrote step hashes.
            done = [key for key in order if key in steps[backend]]
            same = sum(steps[backend][key] == steps["editor"].get(key) for key in done)
            identical, differing, absent = same, len(done) - same, len(order) - len(done)
            extra = len(set(steps[backend]) - set(order))
            first = next((key for key in done if steps[backend][key] != steps["editor"].get(key)), None)
            status += " (counted from step hashes)"
        lines.append(f"| {backend} player | {status} | {identical} | {differing} | {absent} | {extra} | {first or ''} |")
    players = [backend for backend in BACKENDS if runs[backend]]
    for i, a in enumerate(players):
        for b in players[i + 1:]:
            identical, differing, absent, extra, first = compare_rows(order, runs[a], runs[b], steps[a], steps[b])
            lines.append(f"| {b} vs {a} player | | {identical} (to {a}) | {differing} | {absent} | {extra} | {first or ''} |")

    labels = ["baseline", "editor", *BACKENDS]
    tables = dict(runs, baseline=baseline)
    with (evidence / "comparison.csv").open("w", newline="") as csv_file:
        writer = csv.writer(csv_file)
        writer.writerow(["key", *(f"{label}_{field}" for label in labels for field in ("hash", "steps", "result", "startTicks"))])
        for key in order:
            cells = []
            for label in labels:
                row = tables[label].get(key)
                if row is None:
                    cells += ["", "", "absent", ""]
                elif row.get("missing"):
                    cells += ["", "", "missing", row.get("startTicks", "")]
                else:
                    cells += [row.get("hash"), row.get("simulatedSteps"), "pass" if row.get("passes") else "fail", row.get("startTicks", "")]
            writer.writerow([key, *cells])

    if base := os.environ.get("RS_REPLAY_BASE_EVIDENCE"):
        lines += ["", *compare_with_base(scope, evidence, Path(base), errors)]

    summary = "\n".join(lines) + "\n\n"
    (evidence / "summary.md").write_text(summary)
    print(summary, end="")
    if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary_file, "a") as output:
            output.write(summary)


# What a run's identity is made of: a report from another engine, level
# selection, step count or timestep is not the same measurement.
REPORT_FIELDS = ("unity", "selection", "steps", "timestep")


def compare_with_base(scope, evidence, base_root, errors):
    """Each run of a scope against the same run on the merge base; appends every difference to
    `errors` and returns the summary lines."""
    lines = [f"#### {scope}: against the merge base", "",
             "| Run | Identical to the merge base | Differing | Only on the merge base | Only here | First differing row (step) |",
             "| --- | --- | --- | --- | --- | --- |"]
    base = base_root / scope
    if problem := base_problem(evidence.parent, base_root):
        errors.append(f"{scope} merge base: {problem}")
        return [*lines[:2], f"Not compared: {problem}."]
    if not (base / "editor.json").exists():
        errors.append(f"{scope} merge base: no {scope} evidence in {base_root}")
        return [*lines[:2], f"Not compared: the merge base has no {scope} evidence."]
    for run in ("editor", *BACKENDS):
        name = "Editor" if run == "editor" else f"{run} player"
        here, there = evidence / f"{run}.json", base / f"{run}.json"
        if not here.exists() or not there.exists():
            missing = "here" if not here.exists() else "on the merge base"
            errors.append(f"{scope} {run}: no report {missing} to compare with the merge base")
            lines.append(f"| {name} | no report {missing} | | | | |")
            continue
        report, base_report = load_json(here), load_json(there)
        if changed := [field for field in REPORT_FIELDS if report.get(field) != base_report.get(field)]:
            errors.append(f"{scope} {run}: the merge base's report has another {', '.join(changed)}")
            lines.append(f"| {name} | another {', '.join(changed)} | | | | |")
            continue
        rows = {row["key"]: row for row in report["results"]}
        base_rows = {row["key"]: row for row in base_report["results"]}
        order = [row["key"] for row in base_report["results"]]
        identical, differing, only_base, only_here, first = compare_rows(
            order, base_rows, rows, step_hashes(base / f"{run}.steps.tsv"), step_hashes(evidence / f"{run}.steps.tsv"))
        lines.append(f"| {name} | {identical} | {differing} | {only_base} | {only_here} | {first or ''} |")
        if differing or only_base or only_here:
            details = [f"{count} {what}" for count, what in
                       ((differing, "differing"), (only_base, "only on the merge base"), (only_here, "only here")) if count]
            errors.append(f"{scope} {run}: differs from the merge base: {', '.join(details)} row(s)"
                          + (f", first {first}" if first else ""))
    return lines


def base_problem(evidence_root, base_root):
    """Why the merge base's evidence cannot be compared with this run's, or None."""
    if not base_root.is_dir():
        return f"{base_root} is not a folder"
    if (base_root / "errors.txt").exists():
        first = next(iter((base_root / "errors.txt").read_text().splitlines()[1:2]), "").lstrip("- ")
        return "its own run did not finish cleanly" + (f" ({first})" if first else "")
    # Strict hashes can depend on the CPU (README, Linux baselines), so both
    # runs must have had the same one. A run that did not record its CPU (one
    # from before the workflow wrote machine.txt) cannot show that.
    machine, base_machine = evidence_root / "machine.txt", base_root / "machine.txt"
    for path, side in ((machine, "this run"), (base_machine, "the merge base's run")):
        if not path.exists():
            return f"{side} recorded no CPU ({path.name}); rerun it with the current workflow"
    if machine.read_text().strip() != base_machine.read_text().strip():
        return (f"it ran on another CPU ({base_machine.read_text().strip()}, here {machine.read_text().strip()}); "
                "run both on the same runner type")
    return None


def compare_base(head_root, base_root):
    """compare-base: every scope of two evidence folders; returns the errors."""
    errors = []
    if (head_root / "errors.txt").exists():
        first = next(iter((head_root / "errors.txt").read_text().splitlines()[1:2]), "").lstrip("- ")
        errors.append("this run did not finish cleanly" + (f" ({first})" if first else ""))
    commits = [(root / "commit.txt").read_text().strip() if (root / "commit.txt").exists() else "unknown"
               for root in (head_root, base_root)]
    sections = [f"Comparing {commits[0]} with its merge base {commits[1]}.", ""]
    for scope, _ in SCOPES:
        evidence = head_root / scope
        # A run that finished cleanly recorded every scope; one that lacks a
        # scope was stopped before writing errors.txt.
        if not (evidence / "editor.json").exists():
            errors.append(f"{scope}: no {scope} evidence in {head_root}")
            continue
        sections += [*compare_with_base(scope, evidence, base_root, errors), ""]
    summary = "\n".join(sections) + "\n"
    print(summary, end="")
    return errors


def compare_base_main(argv):
    if len(argv) != 2:
        print("usage: compare_macos_players.py compare-base HEAD_EVIDENCE BASE_EVIDENCE", file=sys.stderr)
        return 2
    if errors := compare_base(Path(argv[0]), Path(argv[1])):
        print("Differs from the merge base, or not comparable:\n" + "".join(f"- {error}\n" for error in errors))
        return 1
    return 0


def errors_for(errors, scope, backend):
    prefix = f"{scope} {backend}: "
    return "; ".join(error[len(prefix):] for error in errors if error.startswith(prefix))


def export_level_source_plan(editor, evidence, selection, env):
    """Has the Editor write the level source check's plan; returns an error, or None."""
    plan_path = evidence / "plan.json"
    plan_path.unlink(missing_ok=True)
    try:
        subprocess.run(
            [editor, "-batchmode", "-nographics", "-quit", "-projectPath", str(Path.cwd()),
             "-buildTarget", "StandaloneOSX", "-logFile", evidence / "plan-editor.log",
             "-executeMethod", "MacReplayBuild.ExportLevelSourcePlan"],
            env=dict(env, PHYSICS_REPLAY_FILTER=selection, PHYSICS_REPLAY_EXPORT_PLAN=str(plan_path)),
            check=True, timeout=1800,
        )
    except (subprocess.CalledProcessError, subprocess.TimeoutExpired) as error:
        return f"the Editor did not export the plan: {error}"
    if not plan_path.exists():
        return "the Editor wrote no plan"
    return None


def baked_level_failures(evidence, backend):
    """Each line of the backend's player logs that says a level did not load its baked level."""
    found = []
    for log in sorted(evidence.glob(f"{backend}-*.log")):
        for number, line in enumerate(log.read_text(errors="replace").splitlines(), 1):
            if any(text in line for text in BAKED_LEVEL_FAILURES):
                found.append(f"{log.name}:{number}: {line.strip()}")
    return found


def level_source(selection, editor, env):
    """The level source check in each player; returns the errors."""
    evidence = EVIDENCE / "level-source"
    evidence.mkdir(parents=True, exist_ok=True)
    print(f"level source: exporting the plan for {selection!r}", flush=True)
    if error := export_level_source_plan(editor, evidence, selection, env):
        return [f"level-source Editor: {error}"]
    plan = load_json(evidence / "plan.json")
    errors = []
    sections = [f"### Level source check in the players: {selection}", "",
                f"{len(plan['batches'])} batches, each level loaded from its binary data and then from its baked level.", ""]
    for backend in BACKENDS:
        # A fresh folder: the comparison, logs and traces are this run's only.
        folder = evidence / backend
        shutil.rmtree(folder, ignore_errors=True)
        folder.mkdir()
        table = folder / "level-source-check.md"
        if error := run_player(backend, "level-source", folder, plan, env,
                               overrides={"traceFolder": str(folder / "traces")}, report=table):
            errors.append(f"level-source {backend}: {error}")
        if failures := baked_level_failures(folder, backend):
            errors.append(f"level-source {backend}: {len(failures)} baked level(s) did not load, first {failures[0]}")
        sections += [f"#### {backend} player", "", table.read_text() if table.exists() else "No comparison was written.", ""]
    summary = "\n".join(sections) + "\n"
    (evidence / "summary.md").write_text(summary)
    print(summary, end="")
    if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary_file, "a") as output:
            output.write(summary)
    return errors


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    version = Path("ProjectSettings/ProjectVersion.txt").read_text().split()[1]
    editor = f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity"
    env = {name: value for name, value in os.environ.items() if not name.startswith("PHYSICS_REPLAY_")}
    if argv[:1] == ["level-source"]:
        errors = level_source(argv[1] if len(argv) > 1 and argv[1] else LEVEL_SOURCE, editor, env)
        if errors:
            text = "Level source check failed:\n" + "".join(f"- {error}\n" for error in errors)
            print(text)
            (EVIDENCE / "errors.txt").write_text(text)
            if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
                with open(summary_file, "a") as output:
                    output.write(text)
            raise SystemExit(1)
        return
    errors = []
    failed_backends = set()
    for scope, selection in SCOPES:
        evidence = EVIDENCE / scope
        evidence.mkdir(parents=True, exist_ok=True)
        if out_of_time():
            errors.append(f"{scope} Editor: not started, the time budget ran out")
            break
        print(f"{scope}: Editor recording, {shutil.disk_usage('.').free / 2**30:.1f} GB free", flush=True)
        if error := record_editor(editor, evidence, selection, env):
            errors.append(f"{scope} Editor: {error}")
            break
        plan = load_json(evidence / "plan.json")
        for backend in BACKENDS:
            if backend in failed_backends:
                errors.append(f"{scope} {backend}: skipped after the pilot failed")
                continue
            if error := run_player(backend, scope, evidence, plan, env):
                errors.append(f"{scope} {backend}: {error}")
                failed_backends.add(backend)
        compare(scope, evidence, errors)
    if errors:
        text = "Incomplete measurement, or a difference from the merge base:\n" + "".join(f"- {error}\n" for error in errors)
        print(text)
        (EVIDENCE / "errors.txt").write_text(text)
        if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
            with open(summary_file, "a") as output:
                output.write(text)
        raise SystemExit(1)


if __name__ == "__main__":
    if sys.argv[1:2] == ["compare-base"]:
        raise SystemExit(compare_base_main(sys.argv[2:]))
    if "RS_REPLAY_OUTPUT" not in os.environ:
        raise SystemExit("RS_REPLAY_OUTPUT is not set")
    main()
