"""Smoke-test the packaged Linux SimHost in the offline sandbox image.

Runs inside the debian:13 container from .github/simhost-smoke/Dockerfile with
--network none. It starts the player through the shared slot supervisor, runs
the controller selftest (a guide, describe and rewind), checks a rendered PNG,
and starts two players/sessions at once to prove the slot directory works.
Last, every guide in the package runs its acceptance (`rs_sim.py guides`, with
the perturbed held-out seeds) on four players and must be accepted.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
RS_SIM = os.path.join(ROOT, "tools", "physics-replay", "sim", "rs_sim.py")
sys.path.insert(0, os.path.dirname(RS_SIM))
sys.path.insert(0, HERE)

import guide_header
import player
import rs_sim
import slots

LEVEL = "episode_1/level_05"
BLUEPRINT = "one-star"
SEED = rs_sim.HELD_OUT_SEEDS[0]


class Smoke:
    def __init__(self, binary, out, slot_dir):
        self.binary = binary
        self.out = out
        self.slot_dir = slot_dir
        os.makedirs(out, exist_ok=True)
        self.log_path = os.path.join(out, "smoke.log")
        self.log_handle = open(self.log_path, "w", encoding="utf-8")

    def log(self, text):
        print(text, flush=True)
        self.log_handle.write(text + "\n")
        self.log_handle.flush()

    def command(self, address, *arguments):
        command = [sys.executable, "-I", "-B", RS_SIM, "--host", address] + list(arguments)
        self.log("$ " + " ".join(command))
        result = subprocess.run(command, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        self.log(result.stdout.rstrip())
        if result.returncode != 0:
            raise SystemExit(f"rs_sim.py {' '.join(arguments)} exited with {result.returncode}")
        return result.stdout

    def shutdown(self, address):
        connection = rs_sim.Connection(address)
        try:
            connection.request("shutdown")
        finally:
            connection.close()

    def start(self, name):
        # The image has no system Xvfb: every player runs the package's.
        return player.SandboxPlayer(self.binary, slot_dir=self.slot_dir, xvfb="bundled")

    def check_package(self):
        shipped = [os.path.join(directory, name) for directory, names, _ in os.walk(ROOT) for name in names
                   if "DontShip" in name or "DoNotShip" in name]
        if shipped:
            raise SystemExit(f"the package ships IL2CPP's do-not-ship folders: {shipped}")
        if shutil.which("Xvfb"):
            raise SystemExit("the smoke image has a system Xvfb; it must test the package's")

    def check_coverage(self, endpoint):
        path = os.path.join(self.out, "coverage.json")
        self.command(endpoint, "coverage", "--filter", "^" + LEVEL + "$", "--report", path)
        with open(path, encoding="utf-8") as handle:
            report = json.load(handle)
        targets = [t for l in report["levels"] for b in l["blueprints"] for t in b["targets"]]
        if not targets or report["summary"]["targets"] != len(targets):
            raise SystemExit(f"coverage listed no targets for {LEVEL}")
        if any(t["status"] == "infeasible" and not t.get("evidence") for t in targets):
            raise SystemExit("an infeasible coverage target has no evidence")
        self.log(f"coverage of {LEVEL}: {report['summary']}")

    def check_png(self, path):
        """A real render: mostly lit and many colours, which the overlay alone never is."""
        image = rs_sim.Image.from_png(open(path, "rb").read())
        pixels = image.pixels
        triples = [bytes(pixels[i:i + 3]) for i in range(0, len(pixels), 3)]
        total = image.width * image.height
        non_black = sum(1 for triple in triples if triple != b"\0\0\0")
        colours = len(set(triples))
        self.log(f"{os.path.basename(path)} {image.width}x{image.height}, "
                 f"{non_black} of {total} pixels not black, {colours} colours")
        if image.width < 100 or image.height < 100 or non_black < total // 4 or colours < 200:
            raise SystemExit(f"{path} is not a rendered frame")

    def render(self, endpoint, name, fresh=True):
        """Load the level, describe it and render it without the overlay.

        A fresh load on a player whose clock has run an attempt makes the
        host ask for a restart; Sim.load reconnects to the restarted player.
        """
        describe = os.path.join(self.out, f"{name}.jsonl")
        png = os.path.join(self.out, f"{name}.png")
        sim = rs_sim.Sim(LEVEL, BLUEPRINT, SEED, connection=rs_sim.Connection(endpoint), fresh=fresh)
        try:
            sim.load()
            sim.describe(path=describe)
            reply = sim.screenshot(png, width=1280, height=720, camera="level")
            if reply.get("diagnostics"):
                self.log(f"{name}: blank render diagnostics {json.dumps(reply['diagnostics'], sort_keys=True)}")
            self.log(f"{name}: drawn by {reply.get('cameras')} via {reply.get('method')} with {reply.get('pipeline')} on {reply.get('graphicsDevice')}, sharpening skipped {reply.get('sharpeningSkipped')}")
        finally:
            sim.close()
        self.check_describe(describe)
        self.check_png(png)

    def check_describe(self, path):
        lines = 0
        levels = 0
        collider_fields = 0
        with open(path, encoding="utf-8") as handle:
            for line in handle:
                if line.strip():
                    record = json.loads(line)
                    lines += 1
                    if record.get("kind") == "level":
                        scenes = record.get("loadedScenes")
                        # Host mode never runs the splash -> MainMenu flow:
                        # only the staging scene and the attempt are loaded.
                        if scenes != ["SplashScreen", record.get("scene")]:
                            raise SystemExit(f"{path}: loaded scenes are {scenes}, not the staging scene and the attempt")
                        levels += 1
                    if record.get("kind") == "collider":
                        if "bounds" in record and "localToWorld" in record and "material" in record:
                            collider_fields += 1
        if levels != 1:
            raise SystemExit(f"{path} has {levels} level records")
        if lines < 10:
            raise SystemExit(f"{path} has only {lines} JSONL records")
        if collider_fields == 0:
            raise SystemExit(f"{path} has no collider record with bounds/localToWorld/material")
        self.log(f"describe wrote {lines} JSONL records, {collider_fields} colliders with reflection fields")

    @staticmethod
    def peak_rss(pid):
        try:
            with open(f"/proc/{pid}/status", encoding="utf-8") as handle:
                for line in handle:
                    if line.startswith("VmHWM:"):
                        return int(line.split()[1]) * 1024
        except OSError:
            pass
        return 0

    def collect_logs(self):
        """Copy every slot's supervisor and Unity logs into the output."""
        for index in range(slots.SLOT_COUNT):
            root = os.path.join("/mnt/data", f"rs-simhost-slot-{index}")
            for name in ("player.log", "unity.log", "unity.log.previous", "state.txt"):
                source = os.path.join(root, name)
                if os.path.exists(source):
                    target = os.path.join(self.out, f"slot-{index}")
                    os.makedirs(target, exist_ok=True)
                    shutil.copyfile(source, os.path.join(target, name))

    def run(self):
        try:
            self.run_checks()
        finally:
            self.collect_logs()

    def probe(self, endpoint, runs=3, frames=5):
        """Fresh loads of the selftest level must repeat bit for bit.

        Every fresh load after the first restarts the player, so this also
        compares separate player processes. Each run's launch tick, launch
        events and first hashes are logged before they are compared.
        """
        connection = rs_sim.Connection(endpoint)
        traces = []
        try:
            for run in range(runs):
                while True:
                    try:
                        reply = connection.request("load", level=LEVEL, blueprint=BLUEPRINT, seed=SEED, maxFrames=600)
                        break
                    except rs_sim.RestartNeeded:
                        connection.reconnect()
                events = [(event["frame"], event["type"]) for event in reply["events"]]
                frame = connection.request("state", kinds=["frame"])["records"][0]
                parts = connection.request("state", kinds=["part"], fields=["position"])["records"]
                hashes = []
                for _ in range(frames):
                    step = connection.request("step", frames=1)
                    events += [(event["frame"], event["type"]) for event in step["events"]]
                    if step["ended"]:
                        break
                hashes = connection.request("hashes")["hashes"]
                connection.request("end")
                trace = {"launchTicks": reply.get("launchTicks"), "time": frame.get("time"),
                         "gameState": frame.get("gameState"), "events": events, "hashes": hashes,
                         "parts": [(part["id"], part["position"]) for part in parts]}
                self.log(f"probe run {run}: {json.dumps(trace, sort_keys=True)}")
                traces.append(trace)
        finally:
            connection.close()
        if not traces[0]["parts"]:
            raise SystemExit("the launched contraption has no parts")
        for run, trace in enumerate(traces[1:], 1):
            if trace != traces[0]:
                raise SystemExit(f"fresh load {run} did not repeat fresh load 0")
        self.log(f"{runs} fresh loads in separate player processes repeated bit for bit")

    def run_checks(self):
        self.check_package()
        # A supervisor must ignore an inherited display: players that share
        # one take the focus from each other. This one does not exist.
        os.environ["DISPLAY"] = ":4242"
        with self.start("single") as single:
            self.log(f"single player {single.address} slot {single.slot.index} endpoint {single.endpoint_path} "
                     f"display {single.display} xvfb {single.xvfb_binary}")
            self.probe(single.endpoint_path)
            self.check_coverage(single.endpoint_path)
            self.command(single.endpoint_path, "selftest", "--pause", "0.05", "--shutdown")

        with self.start("render") as render:
            self.log(f"render player {render.address} slot {render.slot.index}")
            # The controller's own describe command, with the overlay screenshot.
            describe = os.path.join(self.out, "describe.jsonl")
            overlay = os.path.join(self.out, "overlay.png")
            self.command(render.endpoint_path, "describe", LEVEL, BLUEPRINT, describe, "--screenshot", overlay)
            self.check_describe(describe)
            # Its clock has run an attempt, so this fresh load restarts the player.
            self.render(render.endpoint_path, "render")
            if render.restarts != 1 or render.crashes != 0:
                raise SystemExit(f"the fresh load gave {render.restarts} restarts and {render.crashes} crashes, "
                                 "not one restart")
            self.log("fresh load after an attempt restarted the player once")
            self.shutdown(render.endpoint_path)

        four = [self.start(f"four-{index}") for index in range(4)]
        try:
            for index, item in enumerate(four):
                item.start()
                self.log(f"four player {index} {item.address} slot {item.slot.index} display {item.display}")
            if len({item.display for item in four}) != 4:
                raise SystemExit(f"the four players share displays: {[item.display for item in four]}")
            for index, item in enumerate(four):
                self.render(item.endpoint_path, f"four-{index}")
            peak = sum(self.peak_rss(item.process.pid) for item in four)
            self.log(f"four players peak RSS {peak / (1024 * 1024):.1f} MiB")
            if peak > 4 * 1024 * 1024 * 1024:
                raise SystemExit(f"four players used {peak / (1024 * 1024):.1f} MiB, over 4 GiB")
        finally:
            for item in four:
                item.stop()

        first = self.start("session-a")
        second = self.start("session-b")
        try:
            first.start()
            second.start()
            self.log(f"two players: {first.address} slot {first.slot.index}, {second.address} slot {second.slot.index}")
            self.command(first.endpoint_path, "session", "start", LEVEL, BLUEPRINT,
                     "--seed", "3", "--name", "smoke-a", "--timeout", "60")
            # The second session finds its player by slot name, as the README shows.
            self.command(f"slot:{second.slot.index}", "session", "start", LEVEL, BLUEPRINT,
                     "--seed", "3", "--name", "smoke-b", "--timeout", "60")
            self.command(first.endpoint_path, "status", "--name", "smoke-a")
            self.command(second.endpoint_path, "status", "--name", "smoke-b")
        finally:
            for address, name in ((first.address, "smoke-a"), (second.address, "smoke-b")):
                try:
                    self.command(address, "session", "stop", "--name", name)
                except Exception:
                    pass
            for address in (first.address, second.address):
                try:
                    self.shutdown(address)
                except Exception:
                    pass
            first.stop()
            second.stop()
        self.check_guides()
        self.log("smoke passed")
        self.log_handle.close()

    def check_guides(self):
        """Every packaged guide must reach its MIN_PASS under the acceptance perturbation."""
        headers = [header for header in (guide_header.read_header(path, ROOT)[0] for path in guide_header.find_guides(ROOT))
                   if header]
        groups = [group for group in (headers[index::4] for index in range(4)) if group]
        runners = [self.start(f"guides-{index}") for index in range(len(groups))]
        processes = []
        try:
            for index, (runner, group) in enumerate(zip(runners, groups)):
                runner.start()
                pattern = "^(" + "|".join(re.escape(header.key) for header in group) + ")$"
                report = os.path.join(self.out, f"guides-{index}.json")
                log = open(os.path.join(self.out, f"guides-{index}.log"), "w", encoding="utf-8")
                command = [sys.executable, "-I", "-B", RS_SIM, "--host", runner.endpoint_path,
                           "guides", "--filter", pattern, "--report", report]
                self.log("$ " + " ".join(command))
                processes.append((subprocess.Popen(command, stdout=log, stderr=subprocess.STDOUT), log, report))
            for process, log, _ in processes:
                process.wait()
                log.close()
        finally:
            for runner in runners:
                runner.stop()
        failed = []
        for _, log, report in processes:
            with open(log.name, encoding="utf-8") as handle:
                self.log(handle.read().rstrip())
            with open(report, encoding="utf-8") as handle:
                for entry in json.load(handle)["guides"]:
                    if not entry["accepted"]:
                        failed.append(f"{entry['guide']} {entry['passes']}/{entry['runs']} (MIN_PASS {entry['minPass']})")
        if failed:
            raise SystemExit("guides not accepted under the acceptance perturbation:\n  " + "\n  ".join(failed))
        self.log(f"all {len(headers)} guides accepted under the acceptance perturbation")


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--binary", default=os.path.join(ROOT, "player", "RiseAndSwine.x86_64"))
    parser.add_argument("--out", default="/mnt/data/simhost-smoke")
    parser.add_argument("--slot-dir", default=os.environ.get("RS_SIM_SLOT_DIR"))
    args = parser.parse_args()
    Smoke(os.path.abspath(args.binary), os.path.abspath(args.out), args.slot_dir).run()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
