#!/usr/bin/env python3
"""Records or checks a screenshot baseline without committing the images.

Usage:
  python3 -I tools/screenshots/manifest.py write <run-dir> <manifest.json> [--note TEXT]
  python3 -I tools/screenshots/manifest.py check <run-dir> <manifest.json>

<run-dir> is the --out directory of capture.py (one sub-directory per window
size). The manifest stores, per size, the run's settings from capture.json and
a SHA-256 of every image's decoded RGB pixels (so a re-encoded PNG still
matches). The run settings include the shots the run was asked for
("expected") and those it could not take, with the stage it stopped at
("failed"). `check` reports images that are missing, extra or different and a
different list of expected shots, and exits 1 if there are any; it also lists
the shots the manifest's own run could not take.

Needs Pillow.
"""
import argparse
import hashlib
import json
import os
import sys

from PIL import Image


def pixel_hash(path):
    with Image.open(path) as image:
        rgb = image.convert("RGB")
        digest = hashlib.sha256()
        digest.update(("%dx%d\n" % rgb.size).encode())
        digest.update(rgb.tobytes())
        return digest.hexdigest()


def read_run(run_dir):
    runs = {}
    for size in sorted(os.listdir(run_dir)):
        capture_path = os.path.join(run_dir, size, "capture.json")
        if not os.path.isfile(capture_path):
            continue
        with open(capture_path, encoding="utf-8") as stream:
            capture = json.load(stream)
        images = {}
        for entry in capture["captures"]:
            images[entry["id"]] = pixel_hash(os.path.join(run_dir, size, entry["file"]))
        runs[size] = {"run": {k: v for k, v in capture.items() if k != "captures"}, "images": images}
    return runs


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("command", choices=["write", "check"])
    parser.add_argument("run_dir")
    parser.add_argument("manifest")
    parser.add_argument("--note", default="")
    args = parser.parse_args()
    runs = read_run(args.run_dir)
    if not runs:
        sys.exit("No capture.json under %s" % args.run_dir)
    if args.command == "write":
        manifest = {"note": args.note, "sizes": runs}
        with open(args.manifest, "w", encoding="utf-8") as stream:
            json.dump(manifest, stream, indent=1, sort_keys=True)
            stream.write("\n")
        print("Wrote %s: %s" % (args.manifest, ", ".join("%s %d images" % (s, len(r["images"])) for s, r in runs.items())))
        return 0
    with open(args.manifest, encoding="utf-8") as stream:
        manifest = json.load(stream)
    problems = []
    for size, expected in manifest["sizes"].items():
        actual = runs.get(size, {"images": {}})["images"]
        for image_id, digest in sorted(expected["images"].items()):
            if image_id not in actual:
                problems.append("%s %s: missing" % (size, image_id))
            elif actual[image_id] != digest:
                problems.append("%s %s: different pixels" % (size, image_id))
        for image_id in sorted(set(actual) - set(expected["images"])):
            problems.append("%s %s: not in the manifest" % (size, image_id))
        asked = expected["run"].get("expected")
        run = runs.get(size, {"run": {}})["run"]
        if asked is not None and run.get("expected") is not None and sorted(asked) != sorted(run["expected"]):
            problems.append("%s: the run was asked for other shots than the manifest's run" % size)
        for image_id in sorted(set(asked or []) - set(expected["images"])):
            # Recorded, not a problem of this check: the manifest's own run
            # could not take it (see "failed"), and compare.py fails on it.
            print("note: %s %s: expected but not taken in the manifest's run" % (size, image_id))
    for problem in problems:
        print(problem)
    print("%d problem(s)" % len(problems))
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
