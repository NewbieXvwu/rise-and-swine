"""Smoke-test the packaged Linux SimHost in the offline sandbox image.

Runs inside the debian:13 container from .github/simhost-smoke/Dockerfile with
--network none. It starts the player through the shared slot supervisor, runs
the controller selftest (a guide, describe and rewind), checks a rendered PNG,
and starts two players/sessions at once to prove the slot directory works.
Last, every guide in the package runs its acceptance (`rs_sim.py guides`, with
new perturbed seeds) on four players and must be accepted. No player may try
to reach the network: every Unity log must say the SimHost is offline and show
no sign of a request.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import time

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
SEED = rs_sim.SELFTEST_SEED

# What a request leaves in the Unity log when it fails here: the container
# has no network, and Unity logs the curl error of a UnityWebRequest (a
# PlayFab call or NetworkManager's check of the title endpoint). The real
# sandbox reviews outgoing connections, so even a failed one must not happen.
NETWORK_SIGNS = re.compile(r"playfabapi\.com|Curl error|Cannot resolve destination host|"
                           r"Cannot connect to destination host|Unable to complete SSL connection")
# SimHost.Run logs both once per player process: the offline line before the
# session starts, then the port it serves.
START_UP_LINES = ("SimHost offline: kept off ", "SimHost listening on ")
# How long a player that listens may take to log it before it is stopped.
START_UP_LOG_SECONDS = 15.0


class CheckedPlayer(player.SandboxPlayer):
    """A supervised player whose every Unity log is checked for network use.

    The supervisor keeps only a slot's last two Unity logs, so each log is
    read before a restart replaces it and again when the player stops.

    A client's last request can make the host restart just as the smoke
    stops the player, so stop() first lets that restart finish: the player
    it started listens and logs its start-up lines, and only then is it
    ended and its log read. Cut off halfway, its log could not show that it
    stayed offline (run 48600240554).
    """

    def __init__(self, smoke, name, *args, **kwargs):
        super().__init__(*args, **kwargs)
        self.smoke = smoke
        self.name = name

    def _spawn(self):
        if self.root and self.process is not None:
            self.smoke.check_offline(self.name, self.unity_log_path)
        super()._spawn()

    def stop(self):
        started = self.process is not None
        if started:
            self.end_restarts()
            self.wait_for_start_up()
        super().stop()
        if started:
            self.smoke.check_offline(self.name, self.unity_log_path)

    def wait_for_start_up(self, timeout=START_UP_LOG_SECONDS):
        """Wait until a running player has logged its start-up lines.

        The host logs "listening" just after it opens its port, which is
        what the supervisor waits for. A player that has exited, or that
        never logs them, is left to check_offline to report.
        """
        deadline = time.monotonic() + timeout
        while self.process is not None and self.process.poll() is None and time.monotonic() < deadline:
            if self.smoke.has_start_up_lines(self.unity_log_path):
                return
            time.sleep(0.1)


class Smoke:
    def __init__(self, binary, out, slot_dir):
        self.binary = binary
        self.out = out
        self.slot_dir = slot_dir
        os.makedirs(out, exist_ok=True)
        self.log_path = os.path.join(out, "smoke.log")
        self.log_handle = open(self.log_path, "w", encoding="utf-8")
        self.offline_logs = 0
        self.network_problems = []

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

    def start(self, name, xvfb_transport="auto"):
        # The image has no system Xvfb: every player runs the package's.
        return CheckedPlayer(self, name, self.binary, slot_dir=self.slot_dir, xvfb="bundled",
                             xvfb_transport=xvfb_transport)

    @staticmethod
    def has_start_up_lines(path):
        try:
            with open(path, encoding="utf-8", errors="replace") as handle:
                lines = handle.read().splitlines()
        except FileNotFoundError:
            return False
        return all(any(line.startswith(start_up) for line in lines) for start_up in START_UP_LINES)

    def check_offline(self, name, path):
        """Record every sign of a network attempt in one Unity log.

        Runs on the supervisor's thread too, when a restart replaces the log.
        A log that is missing, empty or lacks the host's start-up lines cannot
        show that the player stayed offline, so it fails as well.
        """
        try:
            with open(path, encoding="utf-8", errors="replace") as handle:
                lines = handle.read().splitlines()
        except FileNotFoundError:
            self.network_problems.append(f"{name} {path}: no Unity log")
            return
        self.offline_logs += 1
        if not lines:
            self.network_problems.append(f"{name} {path}: the Unity log is empty")
            return
        self.network_problems += [f"{name} {path}:{number}: {line.strip()}"
                                  for number, line in enumerate(lines, 1) if NETWORK_SIGNS.search(line)]
        for start_up in START_UP_LINES:
            if not any(line.startswith(start_up) for line in lines):
                self.network_problems.append(f"{name} {path}: no \"{start_up}...\" line")

    def require_offline(self):
        if not self.offline_logs and not self.network_problems:
            self.network_problems.append("no player's Unity log was read")
        if self.network_problems:
            raise SystemExit("a SimHost player tried to reach the network, or its log cannot show it did not:\n  "
                             + "\n  ".join(self.network_problems))
        self.log(f"{self.offline_logs} player logs show no network attempt")

    def check_package(self):
        shipped = [os.path.join(directory, name) for directory, names, _ in os.walk(ROOT) for name in names
                   if "DontShip" in name or "DoNotShip" in name]
        if shipped:
            raise SystemExit(f"the package ships IL2CPP's do-not-ship folders: {shipped}")
        if shutil.which("Xvfb"):
            raise SystemExit("the smoke image has a system Xvfb; it must test the package's")

    def check_part_ids(self, endpoint):
        """Each Balloons2 part adds a second balloon in its cell at launch; every running part has its own id."""
        connection = rs_sim.Connection(endpoint)
        try:
            connection.request("load", level="episode_6/episode_6_level_20", blueprint="one-star", seed=1, maxFrames=10, fresh=False)
            parts = connection.request("state", kinds=["part"])["records"]
            connection.request("end")
        finally:
            connection.close()
        ids = [part["id"] for part in parts]
        balloons = sorted(part["id"] for part in parts if part["type"] == "Balloon")
        self.log(f"episode_6_level_20 one-star balloons: {balloons}")
        if len(set(ids)) != len(ids) or len(balloons) < 3 or not all(":" in b.split(":Balloon", 1)[1] for b in balloons):
            raise SystemExit(f"running part ids are not unique: {ids}")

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
        self.log(f"slot count {slots.slot_count()}: {slots.cpu_count()} CPUs, "
                 f"{(slots.memory_bytes() or 0) / (1 << 20):.0f} MiB, {slots.PLAYER_BYTES >> 20} MiB per player, "
                 f"override {os.environ.get('RS_SIM_SLOTS')}")
        # A supervisor must ignore an inherited display: players that share
        # one take the focus from each other. This one does not exist.
        os.environ["DISPLAY"] = ":4242"
        with self.start("single") as single:
            self.log(f"single player {single.address} slot {single.slot.index} endpoint {single.endpoint_path} "
                     f"display {single.display} xvfb {single.xvfb_binary}")
            self.probe(single.endpoint_path)
            self.check_coverage(single.endpoint_path)
            self.check_part_ids(single.endpoint_path)
            self.command(single.endpoint_path, "selftest", "--pause", "0.05", "--shutdown")

        # Some sandboxes refuse Unix sockets; this player renders over the
        # TCP display that player.py falls back to there.
        with self.start("render", xvfb_transport="tcp") as render:
            self.log(f"render player {render.address} slot {render.slot.index} display {render.display}")
            if not render.display.startswith("127.0.0.1:"):
                raise SystemExit(f"the TCP player got display {render.display}")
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
            each = [self.peak_rss(item.process.pid) for item in four]
            peak = sum(each)
            self.log(f"four players peak RSS {peak / (1024 * 1024):.1f} MiB "
                     f"({', '.join(f'{value / (1024 * 1024):.0f}' for value in each)} MiB)")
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
        self.require_offline()
        self.log("smoke passed")
        self.log_handle.close()

    def check_guides(self):
        """Every packaged guide must reach its MIN_PASS under the acceptance perturbation."""
        headers, problems = [], []
        for path in guide_header.find_guides(ROOT):
            header, found = guide_header.read_header(path, ROOT)
            problems += found
            if header:
                headers.append(header)
        if problems or not headers:
            raise SystemExit("packaged guides fail their header checks:\n  " + "\n  ".join(problems or ["no guides"]))
        groups = [group for group in (headers[index::4] for index in range(4)) if group]
        runners = [self.start(f"guides-{index}") for index in range(len(groups))]
        processes = []
        try:
            for index, (runner, group) in enumerate(zip(runners, groups)):
                runner.start()
                pattern = "^(" + "|".join(re.escape(header.key) for header in group) + ")$"
                report = os.path.join(self.out, f"guides-{index}.json")
                log = open(os.path.join(self.out, f"guides-{index}.log"), "w", encoding="utf-8")
                # The package check is the maintainer's acceptance, not an
                # authoring session: it has no trials and must run every guide.
                command = [sys.executable, "-I", "-B", RS_SIM, "--host", runner.endpoint_path,
                           "guides", "--package-acceptance", "--filter", pattern, "--report", report]
                self.log("$ " + " ".join(command))
                processes.append((subprocess.Popen(command, stdout=log, stderr=subprocess.STDOUT), log, report, group))
            for process, log, _, _ in processes:
                process.wait()
                log.close()
        finally:
            for runner in runners:
                runner.stop()
        failed = []
        for process, log, report, group in processes:
            with open(log.name, encoding="utf-8") as handle:
                self.log(handle.read().rstrip())
            # An acceptance that stops early leaves a report without its
            # guides: every planned guide must be there, every attempt run.
            if not os.path.exists(report):
                failed.append(f"{report} was not written (exit {process.returncode})")
                continue
            with open(report, encoding="utf-8") as handle:
                entries = json.load(handle)["guides"]
            reported = {entry["guide"] for entry in entries}
            failed += [f"{header.path} is missing from {os.path.basename(report)}" for header in group if header.path not in reported]
            for entry in entries:
                if not entry["accepted"] or len(entry["attempts"]) != entry["runs"]:
                    failed.append(f"{entry['guide']} {entry['passes']}/{entry['runs']} (MIN_PASS {entry['minPass']})")
            if process.returncode != 0:
                failed.append(f"rs_sim.py guides exited with {process.returncode} ({os.path.basename(report)})")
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
