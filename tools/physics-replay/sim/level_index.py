"""The package's level index: loader names, blueprints and challenges.

The sandbox archive does not contain Assets/Resources/levels (only the built
player does), so guide validation must not stat the loader prefab there. The
package step writes this index next to the controller and guide_header reads it
when it exists. Without an index (a source checkout), it is rebuilt from the
loader prefabs.
"""
import argparse
import json
import os
import re

INDEX = os.path.join("tools", "physics-replay", "level_index.json")
STAR_SLOTS = ["one-star", "three-star", "three-star-2", "three-star-3", "three-star-4", "three-star-5"]


def _loader_assets(path):
    bundle = name = None
    with open(path, encoding="utf-8-sig") as handle:
        for line in handle:
            match = re.match(r"\s*assetBundle:\s*(\S+)", line)
            if match:
                bundle = match.group(1)
            match = re.match(r"\s*assetName:\s*(\S+)", line)
            if match:
                name = match.group(1)
    return bundle, name


def build(root):
    base = os.path.join(root, "Assets", "Resources", "levels")
    levels = []
    for directory, _, files in os.walk(base):
        for filename in sorted(files):
            if not filename.endswith("_loader.prefab"):
                continue
            path = os.path.join(directory, filename)
            level = os.path.relpath(path, base).replace(os.sep, "/")[:-len("_loader.prefab")]
            bundle, asset = _loader_assets(path)
            levels.append({
                "level": level,
                "loader": level + "_loader",
                "assetBundle": bundle,
                "assetName": asset,
                "blueprints": list(STAR_SLOTS),
                "challenges": [],
            })
    levels.sort(key=lambda item: item["level"])
    return {"version": 1, "levels": levels}


def load(root):
    path = os.path.join(root, INDEX)
    if os.path.exists(path):
        with open(path, encoding="utf-8") as handle:
            return json.load(handle)
    return build(root)


def entries(root):
    return {item["level"]: item for item in load(root)["levels"]}


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--root", default=".")
    parser.add_argument("--output", default=INDEX)
    args = parser.parse_args()
    index = build(args.root)
    with open(args.output, "w", encoding="utf-8") as handle:
        json.dump(index, handle, indent=1, sort_keys=True)
        handle.write("\n")
    print(f"{len(index['levels'])} levels -> {args.output}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
