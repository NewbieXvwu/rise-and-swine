#!/usr/bin/env python3
"""Build the offline cake race baseline from data shipped with the game.

Every level used by ``weekly_cake_race_tracks`` already carries a default
opponent replay (``m_jsonReplay``) in ``Assets/ScriptableObject/CakeRaceData.asset``.
This script reads those replays and the optional read-only opponent sample from
``sample_opponents.py``, picks the most complete run for each level, and writes
``Assets/Resources/cakerace/offline_baseline.json``.

A baseline keeps the run's real cake indices and collect times: online replays
are sparse and the offline opponent should be sparse too, not a five-cake run
invented from a one-cake replay. Only the fractions (collect time divided by
the level time limit) are stored, so the runtime can scale them to the level's
time limit.

Run from the repository root::

    python3 -I tools/cakerace/build_offline_baseline.py
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CAKE_RACE_DATA = os.path.join(ROOT, "Assets", "ScriptableObject", "CakeRaceData.asset")
RAW_APP_CONFIG = os.path.join(ROOT, "Assets", "Resources", "rawAppConfig.bytes")
SAMPLES = os.path.join(ROOT, "tools", "cakerace", "sampled_opponents.json")
OUTPUT = os.path.join(ROOT, "Assets", "Resources", "cakerace", "offline_baseline.json")

# Only used when a level has no usable replay at all.
FALLBACK_CAKES = {0: 0.86, 1: 0.76, 2: 0.66, 3: 0.56, 4: 0.46}
FALLBACK_FINISH = 0.36


def read_text(path):
    with open(path, encoding="utf-8") as handle:
        return handle.read()


def entry_blocks(text):
    """Split the CakeRaceData.asset YAML into one block per data entry."""
    return re.split(r"^  - m_episodeIndex:", text, flags=re.M)[1:]


def field(block, name):
    match = re.search(r"^    %s: (.*)$" % re.escape(name), block, re.M)
    return match.group(1).strip() if match else ""


def replay_from_block(block):
    match = re.search(r'^    m_jsonReplay: "(.*)"\s*$', block, re.M)
    if not match or not match.group(1):
        return None
    try:
        # The YAML value is a double-quoted string with JSON-style escapes;
        # unescape it first, then parse the replay JSON itself.
        return json.loads(json.loads('"%s"' % match.group(1)))
    except (ValueError, TypeError):
        return None


def load_cake_race_data():
    """Return {uniqueIdentifier: {timeLimit, replay}} for special race levels."""
    levels = {}
    for block in entry_blocks(read_text(CAKE_RACE_DATA)):
        identifier = field(block, "m_identifier")
        if not identifier:
            continue
        try:
            track = int(field(block, "m_trackIndex"))
            time_limit = int(field(block, "m_timeLimit"))
        except ValueError:
            continue
        unique = "%s_%d" % (identifier, track)
        levels[unique] = {"timeLimit": time_limit, "replay": replay_from_block(block)}
    return levels


def load_weekly_tracks():
    config = json.loads(read_text(RAW_APP_CONFIG))
    seasons = config["gameconfiguration"]["weekly_cake_race_tracks"]
    tracks = set()
    for value in seasons.values():
        tracks.update(value.split(","))
    return sorted(tracks)


def load_samples():
    """Return {uniqueIdentifier: [replay dicts]} and the sample timestamp."""
    if not os.path.exists(SAMPLES):
        return {}, None
    data = json.loads(read_text(SAMPLES))
    samples = {}
    for sample in data.get("samples", []):
        unique = sample.get("uniqueIdentifier")
        if not unique:
            continue
        samples.setdefault(unique, []).append({"collectTimes": sample.get("collectTimes", {})})
    return samples, data.get("sampledAt")


def fractions(collect_times, time_limit):
    """Return ({cakeIndex: fraction}, finish fraction) for one replay."""
    cakes = {}
    finish = None
    scale = float(time_limit * 100)
    if scale <= 0:
        return cakes, finish
    for key, value in (collect_times or {}).items():
        try:
            index = int(key)
            hundredths = int(value)
        except (TypeError, ValueError):
            continue
        fraction = hundredths / scale
        if index < 0:
            if -0.01 <= fraction <= 1.0:
                finish = max(0.0, fraction)
            continue
        if 0.0 <= fraction <= 1.0:
            cakes[index] = fraction
    return cakes, finish


def pick_run(candidates, time_limit):
    """Pick the most complete run; ties go to the finish closest to half time."""
    best = None
    best_key = None
    best_index = -1
    for index, replay in enumerate(candidates):
        cakes, finish = fractions(replay.get("collectTimes"), time_limit)
        if not cakes and finish is None:
            continue
        completeness = len(cakes)
        middle = -abs((finish if finish is not None else 0.5) - 0.5)
        key = (completeness, middle)
        if best_key is None or key > best_key:
            best = (cakes, finish)
            best_key = key
            best_index = index
    return best, best_index


def build_level(info, observations, sampled_at):
    candidates = []
    default_used = False
    if info["replay"]:
        candidates.append(info["replay"])
        default_used = True
    candidates.extend(observations)

    picked, picked_index = pick_run(candidates, info["timeLimit"])
    sampled_used = picked_index >= 0 and picked_index != 0 or (picked_index == 0 and not default_used)
    if picked is None:
        cakes = dict(FALLBACK_CAKES)
        finish = FALLBACK_FINISH
        source = "fallback"
    else:
        cakes, finish = picked
        source = "sampled opponent" if sampled_used else "default replay"
        if finish is None:
            finish = min(cakes.values()) - 0.08
        if finish < 0.0:
            finish = 0.02
        if cakes:
            finish = min(finish, min(cakes.values()) - 0.02)
        finish = min(max(finish, 0.02), 0.9)

    result = {
        "timeLimit": info["timeLimit"],
        "cakes": {str(index): round(cakes[index], 4) for index in sorted(cakes)},
        "finish": round(finish, 4),
        "source": source,
        "candidates": len(candidates),
        "sampledOpponents": len(observations),
    }
    if sampled_at and observations:
        result["sampledAt"] = sampled_at
    return result


def main():
    levels = load_cake_race_data()
    weekly = load_weekly_tracks()
    samples, sampled_at = load_samples()

    missing = [unique for unique in weekly if unique not in levels]
    if missing:
        print("No CakeRaceData entry for: %s" % ", ".join(missing), file=sys.stderr)
        return 1

    baseline = {}
    for unique in weekly:
        baseline[unique] = build_level(levels[unique], samples.get(unique, []), sampled_at)

    document = {
        "version": 1,
        "description": (
            "Offline cake race baseline. Collect times are fractions of the level "
            "time limit; cake indices match the level's cake locations. The run is "
            "taken from the shipped default replay or a sampled opponent."
        ),
        "levels": baseline,
    }
    os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
    with open(OUTPUT, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(document, handle, indent=2, sort_keys=True)
        handle.write("\n")
    print("Wrote %s (%d levels)." % (os.path.relpath(OUTPUT, ROOT), len(baseline)))
    return 0


if __name__ == "__main__":
    sys.exit(main())
