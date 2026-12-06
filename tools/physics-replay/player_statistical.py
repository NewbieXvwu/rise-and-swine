"""Run the statistical physics replay layer in a macOS replay player.

Run by the `macOS Release` workflow with `statistical_replay=true`
(tools/physics-replay/README.md, "Statistical layer in the players"):

    player_statistical.py plan <plan.json>
        In the build job, with the Editor that built the player: writes the
        batch plan (MacReplayBuild.ExportStatisticalPlan) for the levels in
        $PHYSICS_REPLAY_FILTER and the seeds in $PHYSICS_REPLAY_SEEDS. Like
        every statistical plan, it spaces the start clocks for 50 seeds (the
        baseline's count), so a run with fewer seeds replays the first seeds
        of a 50-seed run at the same clocks and with the same seeds.

    player_statistical.py run <app> <plan.json> <out> [--shard I --shards N]
                          [--workers K] [--backend NAME] [--budget-minutes M]
        On any macOS arm64 machine, without Unity or a license: replays this
        shard's batches of the plan (every N-th from the I-th) in K parallel
        workers. Each worker runs its batches one after another, each in a new
        `-batchmode` player process (the native clock starts with the process,
        so a batch cannot share one), and the last batch of a worker writes
        <out>/<backend>-s<I>-w<W>.statistical.json. Exits with 1 when the
        measurement is incomplete: a batch failed or timed out, a worker wrote
        no report, a planned level has no row, a row has fewer runs than the
        plan's seeds, or the time budget ran out.

compare_statistical.py merges the shard reports and compares two result sets.
"""

import argparse
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import plistlib
import signal
import subprocess
import sys
import time


LEVEL_PREFIX = "Assets/Resources/levels/"
LOADER_SUFFIX = "_loader.prefab"
# One level with six blueprints and 50 seeds of 1,000 steps took about two
# minutes in the Editor; a batch that takes this long has hung.
BATCH_TIMEOUT = 1800
SAMPLE_TIMEOUT = 60


def level_of(loader_path):
    """`Assets/Resources/levels/episode_1/level_05_loader.prefab` → `episode_1/level_05`."""
    return loader_path[len(LEVEL_PREFIX):-len(LOADER_SUFFIX)]


def shard_batches(plan, shard, shards, workers):
    """The batch indices of each worker of this shard: every shards-th batch from the shard-th, dealt in turn."""
    mine = [index for index in range(len(plan["batches"])) if index % shards == shard]
    return [mine[worker::workers] for worker in range(workers) if mine[worker::workers]]


def worker_session(plan, indices, backend, report, profiles):
    """The plan narrowed to these batches, writing its report to `report`."""
    batches = [plan["batches"][index] for index in indices]
    return dict(plan, batches=batches, results=[], totalSeconds=0.0,
                levelCount=sum(len(batch["loaderPaths"]) for batch in batches),
                platform=f"osxplayer-arm64-{backend.lower()}", outputPath=str(report), profileRoot=str(profiles))


def describe_exit(code):
    if code < 0:
        try:
            return f"died with {signal.Signals(-code).name}"
        except ValueError:
            return f"died with signal {-code}"
    return f"exited with {code}"


def missing_levels(batches, report):
    """The planned levels with no row in the report."""
    keys = [row["key"] for row in report["results"]] if report else []
    levels = {key.rsplit("/", 1)[0] for key in keys}
    return [level_of(path) for batch in batches for path in batch["loaderPaths"] if level_of(path) not in levels]


def short_rows(report, samples):
    """The replayable rows that ran fewer or more seeds than planned."""
    return [row["key"] for row in report["results"] if not row.get("missing") and row.get("runs") != samples]


def executable_of(app):
    with (Path(app) / "Contents/Info.plist").open("rb") as info:
        return Path(app) / "Contents/MacOS" / plistlib.load(info)["CFBundleExecutable"]


def run_worker(executable, plan, indices, backend, label, out, env, deadline):
    """Runs one worker's batches; returns its errors."""
    report = out / f"{label}.statistical.json"
    session_path = out / f"{label}.session.json"
    session = worker_session(plan, indices, backend, report, out / f"{label}-profiles")
    session_path.write_text(json.dumps(session))
    logs = out / "logs"
    errors = []
    for position in range(len(indices)):
        level = level_of(session["batches"][position]["loaderPaths"][0])
        if time.monotonic() >= deadline:
            errors.append(f"{label}: {len(indices) - position} batch(es) from {level} not started, the time budget ran out")
            break
        print(f"{label} {position + 1}/{len(indices)} {level}", flush=True)
        log = logs / f"{label}-{position:03}.log"
        with log.with_suffix(".out").open("w") as output:
            process = subprocess.Popen(
                [executable, "-batchmode", "-logFile", log, "-rsReplaySession", session_path, str(position)],
                env=env, stdout=output, stderr=subprocess.STDOUT)
            try:
                code = process.wait(BATCH_TIMEOUT)
                problem = None if code == 0 else describe_exit(code)
            except subprocess.TimeoutExpired:
                try:
                    subprocess.run(["sample", str(process.pid), "3", "-file", str(log.with_suffix(".sample.txt"))],
                                   stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT, check=False, timeout=SAMPLE_TIMEOUT)
                except (OSError, subprocess.TimeoutExpired):
                    pass
                finally:
                    # A stuck `sample` must not leave the player alive.
                    process.kill()
                    process.wait()
                problem = f"timed out after {BATCH_TIMEOUT} s"
        if problem:
            # The next batches still run: the session file keeps every
            # finished batch's rows, and the last batch writes the report.
            errors.append(f"{label}: batch {position + 1}/{len(indices)} ({level}) {problem}, see {log.name}")
    written = json.loads(report.read_text()) if report.exists() else None
    if written is None:
        errors.append(f"{label}: wrote no report")
    else:
        gone = missing_levels(session["batches"], written)
        if gone:
            errors.append(f"{label}: {len(gone)} planned level(s) have no row, first {gone[0]}")
        short = short_rows(written, plan["samples"])
        if short:
            errors.append(f"{label}: {len(short)} row(s) did not run {plan['samples']} seeds, first {short[0]}")
    return errors


def run(args):
    plan = json.loads(Path(args.plan).read_text())
    if not plan.get("statistical"):
        raise SystemExit(f"{args.plan} is not a statistical plan.")
    out = Path(args.out)
    (out / "logs").mkdir(parents=True, exist_ok=True)
    executable = executable_of(args.app)
    # The plan fixes the replay; a variable left in the environment must not change it.
    env = {name: value for name, value in os.environ.items() if not name.startswith("PHYSICS_REPLAY_")}
    deadline = time.monotonic() + 60 * args.budget_minutes
    workers = shard_batches(plan, args.shard, args.shards, args.workers)
    print(f"Shard {args.shard + 1}/{args.shards}: {sum(map(len, workers))} of {len(plan['batches'])} batches, "
          f"{plan['samples']} seeds, {plan['steps']} steps, {len(workers)} worker(s)", flush=True)
    with ThreadPoolExecutor(max_workers=max(1, len(workers))) as pool:
        futures = [pool.submit(run_worker, executable, plan, indices, args.backend,
                               f"{args.backend}-s{args.shard}-w{worker}", out, env, deadline)
                   for worker, indices in enumerate(workers)]
        errors = [error for future in futures for error in future.result()]
    if errors:
        text = "Incomplete measurement:\n" + "".join(f"- {error}\n" for error in errors)
        print(text)
        (out / f"errors-s{args.shard}.txt").write_text(text)
        raise SystemExit(1)


def plan(args):
    version = Path("ProjectSettings/ProjectVersion.txt").read_text().split()[1]
    editor = f"/Applications/Unity/Hub/Editor/{version}/Unity.app/Contents/MacOS/Unity"
    target = Path(args.plan).resolve()
    target.parent.mkdir(parents=True, exist_ok=True)
    target.unlink(missing_ok=True)
    env = dict(os.environ)
    env.update(PHYSICS_REPLAY_RECORD="1", PHYSICS_REPLAY_EXPORT_PLAN=str(target))
    log = target.with_name("plan-editor.log")
    subprocess.run([editor, "-batchmode", "-nographics", "-quit", "-projectPath", str(Path.cwd()),
                    "-buildTarget", "StandaloneOSX", "-logFile", str(log),
                    "-executeMethod", "MacReplayBuild.ExportStatisticalPlan"], env=env, check=True, timeout=1800)
    exported = json.loads(target.read_text())
    print(f"{target}: {len(exported['batches'])} batches, {exported['samples']} seeds over {exported['SampleSlots']} slots, "
          f"{exported['steps']} steps, selection {exported['selection']!r}")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    commands = parser.add_subparsers(dest="command", required=True)
    planning = commands.add_parser("plan")
    planning.add_argument("plan")
    planning.set_defaults(handler=plan)
    running = commands.add_parser("run")
    running.add_argument("app")
    running.add_argument("plan")
    running.add_argument("out")
    running.add_argument("--shard", type=int, default=0)
    running.add_argument("--shards", type=int, default=1)
    running.add_argument("--workers", type=int, default=os.cpu_count() or 1)
    running.add_argument("--backend", default="IL2CPP")
    running.add_argument("--budget-minutes", type=float, default=300)
    running.set_defaults(handler=run)
    args = parser.parse_args(argv)
    if args.command == "run" and not 0 <= args.shard < args.shards:
        parser.error("--shard must be in [0, --shards)")
    if args.command == "run" and args.workers < 1:
        parser.error("--workers must be at least 1")
    args.handler(args)


if __name__ == "__main__":
    sys.exit(main())
