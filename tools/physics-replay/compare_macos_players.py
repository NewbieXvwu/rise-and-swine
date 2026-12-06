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

The run stops starting Editor recordings and player batches once
$RS_REPLAY_BUDGET_MINUTES (default 80) have passed, so it still writes its
summary inside the step's timeout; what it did not run is reported.

Differences are the measurement, not a failure. The script exits with 1 when
the measurement is incomplete: the Editor failed, a backend did not build or
did not finish a scope, a report's rows did not match the plan, or the time
budget ran out.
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
import tarfile
import time


PILOT = r"^(episode_1/level_(05|15|22|30)|episode_2/scenario_69|episode_3/level_09)_loader\.prefab$"
SCOPES = (("pilot", PILOT), ("full", ".*"))
BACKENDS = os.environ.get("RS_REPLAY_BACKENDS", "IL2CPP Mono2x CoreCLR").split()
PLATFORM = "osxeditor-arm64"
REPORT = Path(f"Library/PhysicsReplay/{PLATFORM}.strict.json")
BASELINE = Path(f"tools/physics-replay/baselines/{PLATFORM}.strict.json")
OUTPUT = Path(os.environ["RS_REPLAY_OUTPUT"])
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
    steps = str(int(os.environ.get("RS_REPLAY_STEPS") or "0") or 120)
    run_env = dict(env, PHYSICS_REPLAY_RECORD="1", PHYSICS_REPLAY_STEPS=steps,
                   PHYSICS_REPLAY_FILTER=selection, PHYSICS_REPLAY_EXPORT_PLAN=str(plan_path),
                   PHYSICS_REPLAY_STEP_HASHES=str(evidence / "editor.steps.tsv"))
    if sample_slots := os.environ.get("RS_REPLAY_SAMPLE_SLOTS"):
        run_env["PHYSICS_REPLAY_SAMPLE_SLOTS"] = sample_slots
    if batch_size := os.environ.get("RS_REPLAY_BATCH_SIZE"):
        run_env["PHYSICS_REPLAY_BATCH_SIZE"] = batch_size
    if os.environ.get("RS_REPLAY_TRACE") == "1":
        run_env["PHYSICS_REPLAY_TRACE"] = str(evidence / "trace" / "editor")
    try:
        subprocess.run(
            [editor, "-batchmode", "-projectPath", str(Path.cwd()),
             "-buildTarget", "StandaloneOSX", "-logFile", evidence / "editor.log",
             "-runTests", "-testPlatform", "EditMode", "-testFilter", r"^PhysicsReplayTests\.Strict$",
             "-testResults", evidence / "editor-tests.xml"],
            env=run_env,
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


def run_player(backend, scope, evidence, plan, env):
    """Runs every batch of the plan in a fresh player process; returns an error, or None."""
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
    session_path = OUTPUT / f"{scope}-{backend}-session.json"
    session = dict(plan, platform=f"osxplayer-arm64-{backend.lower()}", outputPath=str(evidence / f"{backend}.json"),
                   profileRoot=str(OUTPUT / f"{scope}-{backend}-profiles"))
    session_path.write_text(json.dumps(session))
    batches = len(session["batches"])
    for index in range(batches):
        if out_of_time():
            return f"batch {index + 1}/{batches} not started: the time budget ran out"
        print(f"{scope} {backend} batch {index + 1}/{batches}", flush=True)
        started = time.time()
        log = evidence / f"{backend}-{index:02}.log"
        player_env = dict(env, PHYSICS_REPLAY_STEP_HASHES=str(evidence / f"{backend}.steps.tsv"))
        if os.environ.get("RS_REPLAY_TRACE") == "1":
            player_env["PHYSICS_REPLAY_TRACE"] = str(evidence / "trace" / backend)
        with (evidence / f"{backend}-{index:02}.out").open("w") as output:
            process = subprocess.Popen(
                [executable, "-batchmode", "-logFile", log, "-rsReplaySession", session_path, str(index)],
                env=player_env,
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
    if not (evidence / f"{backend}.json").exists():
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

    summary = "\n".join(lines) + "\n\n"
    (evidence / "summary.md").write_text(summary)
    print(summary, end="")
    if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary_file, "a") as output:
            output.write(summary)


def errors_for(errors, scope, backend):
    prefix = f"{scope} {backend}: "
    return "; ".join(error[len(prefix):] for error in errors if error.startswith(prefix))


def parse_trace_sections(path):
    """Splits a PhysicsTrace file into [(heading, [lines...]), ...]."""
    sections = []
    heading = "(header)"
    lines = []
    for line in path.read_text().splitlines():
        if line.startswith("# "):
            if lines:
                sections.append((heading, lines))
            heading = line
            lines = []
        else:
            lines.append(line)
    if lines or heading != "(header)":
        sections.append((heading, lines))
    return sections


def first_diff_step(a, b):
    step = next((i + 1 for i, (x, y) in enumerate(zip(a, b)) if x != y), None)
    if step is None and len(a) != len(b):
        step = min(len(a), len(b)) + 1
    return step


def summarize_traces(scope, evidence):
    """Summarizes per-step divergences and first trace differences between IL2CPP and CoreCLR."""
    editor_report = evidence / "editor.json"
    if not editor_report.exists():
        return
    order = [row["key"] for row in load_json(editor_report)["results"]]
    steps = {name: step_hashes(evidence / f"{name}.steps.tsv") for name in ("editor", *BACKENDS)}
    lines = [f"### {scope}: per-step trace summary", ""]
    if "IL2CPP" in BACKENDS and "CoreCLR" in BACKENDS:
        il2 = steps["IL2CPP"]
        clr = steps["CoreCLR"]
        edt = steps["editor"]
        lines.append("| Blueprint | First IL2CPP != CoreCLR step | Editor vs IL2CPP | Editor vs CoreCLR |")
        lines.append("| --- | --- | --- | --- |")
        diff_keys = []
        for key in order:
            a, b, e = il2.get(key, []), clr.get(key, []), edt.get(key, [])
            if not a and not b:
                continue
            step = first_diff_step(a, b)
            e_il2 = first_diff_step(e, a)
            e_clr = first_diff_step(e, b)
            step_label = str(step) if step else "identical"
            lines.append(f"| `{key}` | {step_label} | {e_il2 or 'identical'} | {e_clr or 'identical'} |")
            if step is not None:
                diff_keys.append((key, step))
        lines.append("")
        trace_dir = evidence / "trace"
        for key, step in diff_keys:
            safe = key.replace("/", "_").replace(":", "_") + ".txt"
            path_a = trace_dir / "IL2CPP" / safe
            path_b = trace_dir / "CoreCLR" / safe
            lines.append(f"#### `{key}` (first step hash diff: step {step})")
            if not path_a.exists() or not path_b.exists():
                lines.append(f"- Missing trace file ({path_a.exists()}, {path_b.exists()})")
                continue
            sec_a = parse_trace_sections(path_a)
            sec_b = parse_trace_sections(path_b)
            shown = 0
            for idx in range(max(len(sec_a), len(sec_b))):
                ha, la = sec_a[idx] if idx < len(sec_a) else ("(end)", [])
                hb, lb = sec_b[idx] if idx < len(sec_b) else ("(end)", [])
                if ha != hb or la != lb:
                    lines.append(f"- First differing trace section: `{ha}` vs `{hb}`")
                    diffs = []
                    for li in range(max(len(la), len(lb))):
                        xa = la[li] if li < len(la) else "(end)"
                        xb = lb[li] if li < len(lb) else "(end)"
                        if xa != xb:
                            diffs.append((li + 1, xa, xb))
                    for line_no, xa, xb in diffs[:30]:
                        lines.append(f"  - L{line_no} IL2CPP: `{xa}`")
                        lines.append(f"  - L{line_no} CoreCLR: `{xb}`")
                    if len(diffs) > 30:
                        lines.append(f"  - ... ({len(diffs) - 30} more differing lines in this section)")
                    shown += 1
                    if shown >= 2:
                        break
            if shown == 0:
                lines.append("- Trace files are identical!")
            lines.append("")
    trace_root = evidence / "trace"
    if trace_root.is_dir():
        archive = evidence / "trace.tar.gz"
        with tarfile.open(archive, "w:gz") as tar:
            tar.add(trace_root, arcname="trace")
        shutil.rmtree(trace_root)
    summary_text = "\n".join(lines) + "\n"
    (evidence / "trace-summary.md").write_text(summary_text)
    print(summary_text, end="")
    if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(summary_file, "a") as output:
            output.write(summary_text)


def main():
    version = Path("ProjectSettings/ProjectVersion.txt").read_text().split()[1]
    editor = f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity"
    env = {name: value for name, value in os.environ.items() if not name.startswith("PHYSICS_REPLAY_")}
    errors = []
    failed_backends = set()
    scopes = (("diag", custom_filter),) if (custom_filter := os.environ.get("RS_REPLAY_FILTER")) else SCOPES
    for scope, selection in scopes:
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
        if os.environ.get("RS_REPLAY_TRACE") == "1":
            summarize_traces(scope, evidence)
    if errors:
        text = "Incomplete measurement:\n" + "".join(f"- {error}\n" for error in errors)
        print(text)
        (EVIDENCE / "errors.txt").write_text(text)
        if summary_file := os.environ.get("GITHUB_STEP_SUMMARY"):
            with open(summary_file, "a") as output:
                output.write(text)
        raise SystemExit(1)


if __name__ == "__main__":
    main()
