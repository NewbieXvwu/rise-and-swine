"""Smoke-test the packaged Linux SimHost in the offline sandbox image.

Runs inside the debian:13 container from .github/simhost-smoke/Dockerfile with
--network none. It starts the player through the shared slot supervisor, runs
the controller selftest (a guide, describe and rewind), checks a rendered PNG,
and starts two players/sessions at once to prove the slot directory works.
"""
import argparse
import json
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(HERE)))
RS_SIM = os.path.join(ROOT, "tools", "physics-replay", "sim", "rs_sim.py")
sys.path.insert(0, os.path.dirname(RS_SIM))
sys.path.insert(0, HERE)

import player
import rs_sim
import slots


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
        return player.SandboxPlayer(self.binary, port=0, root=os.path.join(self.out, name),
                                    slot_dir=self.slot_dir)

    def check_png(self, path):
        image = rs_sim.Image.from_png(open(path, "rb").read())
        non_black = sum(1 for pixel in image.pixels if pixel != (0, 0, 0))
        if image.width < 100 or image.height < 100 or non_black < 100:
            raise SystemExit(f"{path} is {image.width}x{image.height} with {non_black} non-black pixels")
        self.log(f"screenshot {image.width}x{image.height}, {non_black} non-black pixels")

    def check_describe(self, path):
        lines = 0
        with open(path, encoding="utf-8") as handle:
            for line in handle:
                if line.strip():
                    json.loads(line)
                    lines += 1
        if lines < 10:
            raise SystemExit(f"{path} has only {lines} JSONL records")
        self.log(f"describe wrote {lines} JSONL records")

    def run(self):
        with self.start("single") as single:
            self.log(f"single player {single.address} slot {single.slot.index}")
            self.command(single.address, "selftest", "--pause", "0.05", "--shutdown")

        with self.start("render") as render:
            self.log(f"render player {render.address} slot {render.slot.index}")
            describe = os.path.join(self.out, "describe.jsonl")
            screenshot = os.path.join(self.out, "screenshot.png")
            self.command(render.address, "describe", "episode_1/level_05", "one-star", describe,
                     "--screenshot", screenshot)
            self.check_describe(describe)
            self.check_png(screenshot)
            self.shutdown(render.address)

        first = self.start("session-a")
        second = self.start("session-b")
        try:
            first.start()
            second.start()
            self.log(f"two players: {first.address} slot {first.slot.index}, {second.address} slot {second.slot.index}")
            self.command(first.address, "session", "start", "episode_1/level_05", "one-star",
                     "--seed", "3", "--name", "smoke-a", "--timeout", "60")
            self.command(second.address, "session", "start", "episode_1/level_05", "one-star",
                     "--seed", "3", "--name", "smoke-b", "--timeout", "60")
            self.command(first.address, "status", "--name", "smoke-a")
            self.command(second.address, "status", "--name", "smoke-b")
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
        self.log("smoke passed")
        self.log_handle.close()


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
