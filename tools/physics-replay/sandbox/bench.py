"""Measure where a sandbox player's time goes, and whether cheaper graphics keep the strict hashes.

Runs in the offline sandbox image like smoke.py (`.github/scripts/simhost-smoke.sh ... bench`,
or `linux-simhost-smoke.yml` with `bench: true`).

Timing, one player at a time for each graphics profile (player.py --graphics):
  start     supervisor start until the player listens
  restart   a fresh load after an attempt: the player exits and starts again,
            which every acceptance attempt pays
  bulk      frames/s of one step request of FRAMES frames (game code, physics
            and the renderer's per-frame work; no protocol)
  step1     frames/s of one request per frame (adds the JSON round trip)
  observe   frames/s of a step and a state of every guide kind per frame, as
            a closed-loop guide does
  rss       the player's and Xvfb's peak resident memory

Strict comparison, one player per run: `full`, `full` again (the control: a
run must repeat itself) and `small` all at once, then `full` alone (a run with
no other player busy must repeat the concurrent ones).
  guides    every packaged guide on the same fixed seed list
            (`guides --seed-list`): each attempt's hash, frames, end,
            completion and challenges
  fresh     every Nth blueprint, one fresh load each (a new player process
            each), every shown run-bar gadget pressed at launch, --corpus-frames
            frames
  chained   every blueprint after one fresh load, loaded at the clock the
            previous one left (fresh: false), the same input, until
            --chain-seconds runs out; compared on the blueprints every run
            reached
A profile is identical when every compared value equals the first `full`
run's. bench.json has everything; bench-summary.md the verdict. The exit code
is 1 when the control run differs from the first (the comparison means
nothing then) or a run could not start, else 0, whatever the verdicts.
"""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
RS_SIM = os.path.join(ROOT, "tools", "physics-replay", "sim", "rs_sim.py")
sys.path.insert(0, os.path.dirname(RS_SIM))
sys.path.insert(0, HERE)

import guide_header  # noqa: E402
import player  # noqa: E402
import rs_sim  # noqa: E402

TIMING_LEVEL = rs_sim.BIRD_LEVEL
TIMING_BLUEPRINT = rs_sim.BIRD_BLUEPRINT
TIMING_GADGET = "Engine"
SEED = rs_sim.SELFTEST_SEED
# Fixed seeds in the acceptance range: the same perturbations in every run.
GUIDE_SEEDS = [rs_sim.MIN_ACCEPTANCE_SEED + 7919 * k for k in range(1, 11)]
COMPARED_ATTEMPT = ("hash", "frame", "ended", "completed", "completionTime", "reached", "error", "challenges")
# Runs at once, then runs alone after them.
RUNS = (("full", "full"), ("full-again", "full"), ("small", "small"))
ALONE = (("full-alone", "full"),)
# Runs that must equal the first full run for the comparison to mean anything.
CONTROLS = ("full-again", "full-alone")


def peak_rss(pid):
    try:
        with open(f"/proc/{pid}/status", encoding="utf-8") as handle:
            for line in handle:
                if line.startswith("VmHWM:"):
                    return int(line.split()[1]) * 1024
    except (OSError, TypeError):
        pass
    return None


class Bench:
    def __init__(self, binary, out, slot_dir, frames, corpus_frames, fresh_every, chain_seconds, profiles):
        self.binary = binary
        self.out = out
        self.slot_dir = slot_dir
        self.frames = frames
        self.corpus_frames = corpus_frames
        self.fresh_every = fresh_every
        self.chain_seconds = chain_seconds
        self.profiles = profiles
        os.makedirs(out, exist_ok=True)
        self.log_handle = open(os.path.join(out, "bench.log"), "w", encoding="utf-8")
        self.lock = threading.Lock()

    def log(self, text):
        with self.lock:
            print(text, flush=True)
            self.log_handle.write(text + "\n")
            self.log_handle.flush()

    def player(self, graphics):
        return player.SandboxPlayer(self.binary, slot_dir=self.slot_dir, xvfb="bundled", graphics=graphics)

    # Timing.

    def fresh_attempt(self, connection, max_frames):
        sim = rs_sim.Sim(TIMING_LEVEL, TIMING_BLUEPRINT, SEED, connection=connection, max_frames=max_frames)
        started = time.monotonic()
        sim.load()
        seconds = time.monotonic() - started
        sim.gadget(TIMING_GADGET)
        return sim, seconds

    @staticmethod
    def end(sim):
        result, hashes = sim.result, sim.hashes()
        sim.request("end")
        sim.loaded = False
        return result, hashes

    def timing(self, graphics):
        frames = self.frames
        entry = {"graphics": graphics}
        item = self.player(graphics)
        started = time.monotonic()
        try:
            item.start(timeout=300)
        except Exception as error:
            item.stop()
            return dict(entry, error=f"start: {error}")
        entry["start"] = round(time.monotonic() - started, 2)
        connection = rs_sim.Connection(item.endpoint_path)
        try:
            # A first attempt warms the player up (asset and shader loads); not measured.
            sim, entry["warmUpLoad"] = self.fresh_attempt(connection, frames)
            sim.step(min(200, frames))
            self.end(sim)
            sim, entry["firstLoad"] = self.fresh_attempt(connection, frames)
            began = time.monotonic()
            sim.step(frames)
            entry["bulk"] = round(sim.frame / (time.monotonic() - began), 1)
            bulk_result, bulk_hashes = self.end(sim)

            sim, entry["restart"] = self.fresh_attempt(connection, frames)
            began = time.monotonic()
            while not sim.ended and sim.frame < frames:
                sim.step(1)
            entry["step1"] = round(sim.frame / (time.monotonic() - began), 1)
            _, step_hashes = self.end(sim)

            sim, entry["restartAgain"] = self.fresh_attempt(connection, frames)
            began = time.monotonic()
            while not sim.ended and sim.frame < frames:
                sim.step(1)
                sim.query(kinds=list(rs_sim.GUIDE_KINDS))
            entry["observe"] = round(sim.frame / (time.monotonic() - began), 1)
            _, observe_hashes = self.end(sim)
            entry["frames"] = bulk_result["frame"]
            entry["hash"] = bulk_result["hash"]
            # Stepping in one request or many, observing or not, is the same run.
            entry["sameRunEveryWay"] = bulk_hashes == step_hashes == observe_hashes
            entry["playerRss"] = peak_rss(item.process.pid if item.process else None)
            entry["xvfbRss"] = peak_rss(item.xvfb.pid if item.xvfb else None)
            entry["restarts"] = item.restarts
        except Exception as error:
            entry["error"] = f"{type(error).__name__}: {error}"
        finally:
            try:
                connection.request("shutdown")
            except Exception:
                pass
            connection.close()
            item.stop()
        return entry

    # Strict comparison.

    def blueprints(self, connection):
        found = []
        for level in guide_header.find_levels(ROOT):
            for slot in connection.request("inventory", level=level)["blueprints"]:
                if not slot["missing"]:
                    found.append((level, slot["blueprint"]))
        return found

    def run_blueprint(self, connection, level, blueprint, fresh):
        sim = rs_sim.Sim(level, blueprint, SEED, connection=connection, max_frames=self.corpus_frames, fresh=fresh)
        loaded = {}
        request = sim.request

        def keep_load(command, **fields):
            reply = request(command, **fields)
            if command == "load":
                loaded.update(reply)
            return reply

        sim.request = keep_load
        entry = {}
        try:
            sim.load()
            entry["launchTicks"] = loaded.get("launchTicks")
            pressed = []
            shown = [gadget for gadget in sim.describe(["gadget"]) if gadget.get("shown")]
            for gadget in shown:
                # A part type with several buttons (a bottle pointing up and
                # one pointing left) needs the direction.
                several = sum(other["partType"] == gadget["partType"] for other in shown) > 1
                press = (gadget["partType"], gadget.get("direction") if several else None)
                if press in [tuple(item) for item in pressed]:
                    continue
                pressed.append(list(press))
                sim.gadget(*press)
            entry["pressed"] = pressed
            try:
                sim.finish(self.corpus_frames)
            except rs_sim.SimError as error:
                entry["error"] = str(error)
            result = sim.result
            hashes = sim.hashes()
            entry.update(frame=result["frame"], ended=result["ended"], completed=result["completed"],
                         hash=result["hash"], trajectory=hashlib.sha256(",".join(hashes).encode()).hexdigest()[:16])
        except rs_sim.SimError as error:
            entry["error"] = str(error)
        finally:
            if sim.loaded:
                try:
                    request("end")
                except (rs_sim.SimError, OSError):
                    pass
        return entry

    def compare_run(self, label, graphics, results):
        entry = {"label": label, "graphics": graphics}
        results[label] = entry
        item = self.player(graphics)
        try:
            item.start(timeout=300)
        except Exception as error:
            entry["error"] = f"start: {error}"
            item.stop()
            return
        connection = None
        try:
            report = os.path.join(self.out, f"compare-{label}-guides.json")
            began = time.monotonic()
            with open(os.path.join(self.out, f"compare-{label}-guides.log"), "w", encoding="utf-8") as log:
                subprocess.run([sys.executable, "-I", "-B", RS_SIM, "--host", item.endpoint_path, "guides",
                                "--seed-list", ",".join(map(str, GUIDE_SEEDS)), "--report", report],
                               stdout=log, stderr=subprocess.STDOUT)
            entry["guideSeconds"] = round(time.monotonic() - began, 1)
            guides = {}
            with open(report, encoding="utf-8") as handle:
                for guide in json.load(handle)["guides"]:
                    guides[guide["guide"]] = [{key: attempt.get(key) for key in COMPARED_ATTEMPT}
                                              for attempt in guide["attempts"]]
            entry["guides"] = guides
            entry["attemptSeconds"] = round(entry["guideSeconds"] / max(1, sum(map(len, guides.values()))), 2)
            self.log(f"{label}: guides done in {entry['guideSeconds']} s")

            connection = rs_sim.Connection(item.endpoint_path)
            every = self.blueprints(connection)
            entry["fresh"] = {}
            began = time.monotonic()
            entry["freshExpected"] = len(every[::self.fresh_every])
            entry["chainedExpected"] = len(every)
            for level, blueprint in every[::self.fresh_every]:
                entry["fresh"][f"{level}/{blueprint}"] = self.run_blueprint(connection, level, blueprint, True)
            entry["freshSeconds"] = round(time.monotonic() - began, 1)
            self.log(f"{label}: {len(entry['fresh'])} fresh blueprints in {entry['freshSeconds']} s")

            entry["chained"] = {}
            began = time.monotonic()
            for index, (level, blueprint) in enumerate(every):
                if time.monotonic() - began > self.chain_seconds:
                    break
                entry["chained"][f"{level}/{blueprint}"] = self.run_blueprint(connection, level, blueprint, index == 0)
            entry["chainedSeconds"] = round(time.monotonic() - began, 1)
            self.log(f"{label}: {len(entry['chained'])} of {len(every)} chained blueprints in {entry['chainedSeconds']} s")
            entry["playerRss"] = peak_rss(item.process.pid if item.process else None)
        except Exception as error:
            entry["error"] = f"{type(error).__name__}: {error}"
            self.log(f"{label}: {entry['error']}")
        finally:
            if connection is not None:
                try:
                    connection.request("shutdown")
                except Exception:
                    pass
                connection.close()
            item.stop()

    def collect_logs(self):
        """Every slot's supervisor and Unity logs, for a run that failed."""
        root = os.environ.get("RS_SIM_DATA", "/mnt/data")
        for name in sorted(os.listdir(root)) if os.path.isdir(root) else []:
            if not name.startswith("rs-simhost-slot-"):
                continue
            for log in ("player.log", "unity.log", "unity.log.previous"):
                source = os.path.join(root, name, log)
                if os.path.exists(source):
                    os.makedirs(os.path.join(self.out, name), exist_ok=True)
                    shutil.copyfile(source, os.path.join(self.out, name, log))

    @staticmethod
    def differences(reference, other):
        """(cases compared, problems). A case missing from either run, a run
        that did not finish its corpus, or a case without a hash is a
        problem: only a complete, successful match is identical."""
        found, compared = [], 0
        for run in (reference, other):
            if not run.get("guides"):
                found.append(f"{run.get('label')}: no guide was graded")
            for part in ("fresh", "chained"):
                if run.get(part + "Expected") is None or len(run.get(part, {})) != run.get(part + "Expected"):
                    found.append(f"{run.get('label')}: {len(run.get(part, {}))} of {run.get(part + 'Expected')} {part} "
                                 "blueprints ran")
        for guide in sorted(set(reference.get("guides", {})) | set(other.get("guides", {}))):
            mine, theirs = reference.get("guides", {}).get(guide), other.get("guides", {}).get(guide)
            compared += len(mine or [])
            if not mine or not theirs or len(mine) != len(GUIDE_SEEDS) or any(not a.get("hash") for a in mine + theirs):
                found.append(f"guide {guide}: incomplete ({len(theirs or [])} vs {len(mine or [])} attempts, or no hash)")
            elif theirs != mine:
                found.append(f"guide {guide}: {json.dumps(theirs)[:300]} vs {json.dumps(mine)[:300]}")
        for part in ("fresh", "chained"):
            mine, theirs = reference.get(part, {}), other.get(part, {})
            for key in sorted(set(mine) | set(theirs)):
                compared += 1
                a, b = mine.get(key), theirs.get(key)
                if a is None or b is None:
                    found.append(f"{part} {key}: missing from {'the reference' if a is None else other.get('label')}")
                elif a.get("error") or b.get("error") or not a.get("hash") or not b.get("hash"):
                    found.append(f"{part} {key}: failed: {json.dumps(b)[:300]} vs {json.dumps(a)[:300]}")
                elif a != b:
                    found.append(f"{part} {key}: {json.dumps(b)} vs {json.dumps(a)}")
        return compared, found

    def run(self):
        report = {"frames": self.frames, "corpusFrames": self.corpus_frames, "seed": SEED, "guideSeeds": GUIDE_SEEDS, "timing": {}, "comparison": {}}
        failed = []
        for graphics in self.profiles:
            self.log(f"timing {graphics} ...")
            entry = self.timing(graphics)
            report["timing"][graphics] = entry
            self.log(f"timing {graphics}: {json.dumps(entry, sort_keys=True)}")
        results = {}
        threads = [threading.Thread(target=self.compare_run, args=(label, graphics, results))
                   for label, graphics in RUNS if graphics in self.profiles]
        for thread in threads:
            thread.start()
        for thread in threads:
            thread.join()
        for label, graphics in ALONE:
            if graphics in self.profiles:
                self.compare_run(label, graphics, results)
        self.collect_logs()
        with open(os.path.join(self.out, "compare-runs.json"), "w", encoding="utf-8") as handle:
            json.dump(results, handle, indent=1, sort_keys=True)
        reference = results.get("full", {})
        for label, entry in results.items():
            if entry.get("error"):
                failed.append(f"{label}: {entry['error']}")
            if label == "full":
                continue
            compared, found = self.differences(reference, entry)
            verdict = {"compared": compared, "identical": not found and compared > 0 and not entry.get("error"),
                       "differences": len(found), "first": found[:20],
                       "guideAttempts": sum(map(len, entry.get("guides", {}).values())),
                       "fresh": len(entry.get("fresh", {})), "chained": len(entry.get("chained", {})),
                       "attemptSeconds": entry.get("attemptSeconds"), "freshSeconds": entry.get("freshSeconds"),
                       "chainedSeconds": entry.get("chainedSeconds"), "playerRss": entry.get("playerRss")}
            report["comparison"][label] = verdict
            if label in CONTROLS and not verdict["identical"]:
                failed.append(f"the control run {label} differs from the first full run")
        report["comparison"]["full"] = {key: reference.get(key) for key in
                                        ("attemptSeconds", "freshSeconds", "chainedSeconds", "playerRss", "error")}
        report["failed"] = failed
        with open(os.path.join(self.out, "bench.json"), "w", encoding="utf-8") as handle:
            json.dump(report, handle, indent=1, sort_keys=True)
        summary = self.summary(report)
        with open(os.path.join(self.out, "bench-summary.md"), "w", encoding="utf-8") as handle:
            handle.write(summary)
        self.log(summary)
        return 1 if failed else 0

    @staticmethod
    def summary(report):
        mib = lambda value: f"{value / (1 << 20):.0f}" if value else "-"
        lines = ["## SimHost player bench", "",
                 f"Timing on {TIMING_LEVEL} {TIMING_BLUEPRINT}, {report['frames']} frames, one player at a time.", "",
                 "| graphics | start s | restart s | bulk f/s | step1 f/s | observe f/s | player MiB | Xvfb MiB | error |",
                 "|---|---|---|---|---|---|---|---|---|"]
        for graphics, entry in report["timing"].items():
            restart = entry.get("restart")
            lines.append(f"| {graphics} | {entry.get('start', '-')} | {restart if restart is not None else '-'} | "
                         f"{entry.get('bulk', '-')} | {entry.get('step1', '-')} | {entry.get('observe', '-')} | "
                         f"{mib(entry.get('playerRss'))} | {mib(entry.get('xvfbRss'))} | {entry.get('error', '')} |")
        lines += ["", "Strict comparison with the first `full` run (all runs at once, one player each).", "",
                  "| run | identical | compared | differences | guide attempts | fresh | chained | s/attempt | player MiB |",
                  "|---|---|---|---|---|---|---|---|---|"]
        for label, verdict in report["comparison"].items():
            if label == "full":
                lines.append(f"| full | reference | - | - | - | - | - | {verdict.get('attemptSeconds')} | "
                             f"{mib(verdict.get('playerRss'))} |")
                continue
            lines.append(f"| {label} | {'yes' if verdict['identical'] else 'NO'} | {verdict['compared']} | "
                         f"{verdict['differences']} | {verdict['guideAttempts']} | {verdict['fresh']} | {verdict['chained']} | "
                         f"{verdict['attemptSeconds']} | {mib(verdict['playerRss'])} |")
        for label, verdict in report["comparison"].items():
            for line in verdict.get("first") or []:
                lines.append(f"- {label}: {line[:400]}")
        for line in report["failed"]:
            lines.append(f"- FAILED: {line}")
        return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--binary", default=os.path.join(ROOT, "player", "RiseAndSwine.x86_64"))
    parser.add_argument("--out", default="/mnt/data/simhost-bench")
    parser.add_argument("--slot-dir", default=os.environ.get("RS_SIM_SLOT_DIR"))
    parser.add_argument("--frames", type=int, default=1000, help="frames of each timing attempt")
    parser.add_argument("--corpus-frames", type=int, default=300, help="frames of each compared blueprint")
    parser.add_argument("--fresh-every", type=int, default=15, help="one fresh-load blueprint in this many")
    parser.add_argument("--chain-seconds", type=float, default=1500.0,
                        help="stop the chain after this long; an unfinished chain fails the comparison")
    parser.add_argument("--profiles", default="full,small")
    args = parser.parse_args()
    profiles = [profile for profile in args.profiles.split(",") if profile]
    return Bench(os.path.abspath(args.binary), os.path.abspath(args.out), args.slot_dir, args.frames,
                 args.corpus_frames, args.fresh_every, args.chain_seconds, profiles).run()


if __name__ == "__main__":
    raise SystemExit(main())
