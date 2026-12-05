"""A stand-in SimHost player for the tests: TCP, one JSON line per request.

Run as a process, it takes a slot like sandbox/player.py, writes the ready
file with its address and serves until `shutdown`:

    python3 -I -B fake_host.py --ready-file R [--slot-dir D] [--step-seconds S]

It answers inventory, load, step, state, act, result, hashes, end and
shutdown with a level that does nothing; enough for coverage, describe and
the job queue.
"""
import argparse
import json
import os
import socket
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.dirname(HERE), "sandbox"))


def handle(request, attempt, step_seconds):
    command = request.get("cmd")
    if command == "inventory":
        return {"blueprints": [{"blueprint": "one-star", "missing": False}]}
    if command == "load":
        attempt.clear()
        attempt.update(frame=0, hashes=[], level=request.get("level"), blueprint=request.get("blueprint"))
        return {"frame": 0, "events": [], "launchTicks": 64, "structure": {
            "protoPartTypes": ["Pig"], "runningPartTypes": ["Pig"], "challenges": []}}
    if not attempt and command not in ("shutdown",):
        return {"ok": False, "error": "No attempt is loaded; send load first."}
    if command == "step":
        frames = request.get("frames", 1)
        time.sleep(step_seconds * frames)
        for _ in range(frames):
            attempt["frame"] += 1
            attempt["hashes"].append(f"{attempt['frame']:016x}")
        return {"frame": attempt["frame"], "ended": None, "events": []}
    if command == "state":
        return {"frame": attempt["frame"], "records": [{"kind": "frame", "id": "frame", "frame": attempt["frame"]}]}
    if command == "describe":
        return {"records": [{"kind": "level", "id": "level"}]}
    if command == "act":
        return {"queued": request}
    if command in ("result", "end"):
        result = {"level": attempt["level"], "blueprint": attempt["blueprint"], "frame": attempt["frame"],
                  "ended": None, "completed": False, "completionTime": None, "challenges": [], "actions": [],
                  "hash": attempt["hashes"][-1] if attempt["hashes"] else None}
        if command == "end":
            attempt.clear()
        return {"result": result}
    if command == "hashes":
        return {"hashes": attempt["hashes"]}
    return {"ok": False, "error": f"Unknown command {command}."}


def serve(listener, step_seconds=0.0):
    attempt = {}
    while True:
        client, _ = listener.accept()
        with client, client.makefile("rwb") as stream:
            for line in stream:
                request = json.loads(line)
                reply = {"ok": True, **({} if request.get("cmd") == "shutdown" else handle(request, attempt, step_seconds))}
                stream.write((json.dumps(reply) + "\n").encode("utf-8"))
                stream.flush()
                if request.get("cmd") == "shutdown":
                    return


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--ready-file", required=True)
    parser.add_argument("--slot-dir")
    parser.add_argument("--step-seconds", type=float, default=0.0)
    args = parser.parse_args()
    import slots
    with slots.SlotDirectory(args.slot_dir).acquire(timeout=5) as slot:
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        listener.listen()
        endpoint = {"address": f"127.0.0.1:{listener.getsockname()[1]}", "slot": slot.index, "pid": os.getpid()}
        with open(args.ready_file + ".tmp", "w", encoding="utf-8") as handle:
            json.dump(endpoint, handle)
        os.replace(args.ready_file + ".tmp", args.ready_file)
        try:
            serve(listener, args.step_seconds)
        finally:
            listener.close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
