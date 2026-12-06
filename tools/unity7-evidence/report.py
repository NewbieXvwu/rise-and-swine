"""Summarize the Unity 7.0 evidence spike's artifacts as Markdown.

Usage: python3 -I tools/unity7-evidence/report.py <artifacts-dir> > report.md

<artifacts-dir> holds the downloaded artifacts of one unity7-evidence.yml run:
replay-6.7/ and replay-7.0/ (strict replay evidence from
compare_macos_players.py, the statistical sample, the capture, the Editor log
lines of the physics module) and harmony-6.7/, harmony-7.0/ (the I6 probe).
Every part is optional; a missing one is reported as missing.
"""

import json
import math
import re
import statistics
import sys
from pathlib import Path

BASELINE = Path("tools/physics-replay/baselines/osxeditor-arm64.strict.json")


def load(path):
    return json.loads(path.read_text()) if path and path.exists() else None


def first(root, pattern):
    return next(iter(sorted(root.glob(pattern))), None) if root.exists() else None


def rows(report):
    return {row["key"]: row for row in report["results"]} if report else {}


def outcome(row):
    if row is None:
        return None
    if row.get("missing"):
        return ("missing",)
    return (row.get("hash"), row.get("simulatedSteps"), bool(row.get("passes")))


def step_hashes(path):
    found = {}
    if path and path.exists():
        for line in path.read_text().splitlines():
            key, _, hashes = line.partition("\t")
            found[key] = hashes.split(",") if hashes else []
    return found


def first_step(a, b):
    if a is None or b is None:
        return None
    step = next((i + 1 for i, (x, y) in enumerate(zip(a, b)) if x != y), None)
    if step is None and len(a) != len(b):
        step = min(len(a), len(b)) + 1
    return step


def classify(reference, other, ref_steps=None, other_steps=None):
    """Counts of identical / hash-only / steps / result differences, and the first differing steps."""
    counts = {"rows": 0, "identical": 0, "hash only": 0, "steps differ": 0, "result flips": 0, "absent": 0}
    flips, steps = [], []
    for key, row in reference.items():
        if row.get("missing"):
            continue
        counts["rows"] += 1
        mine = other.get(key)
        if mine is None or mine.get("missing"):
            counts["absent"] += 1
            continue
        if outcome(row) == outcome(mine):
            counts["identical"] += 1
            continue
        if bool(row.get("passes")) != bool(mine.get("passes")):
            counts["result flips"] += 1
            flips.append(f"{key} ({'pass' if row.get('passes') else 'fail'} → {'pass' if mine.get('passes') else 'fail'})")
        elif row.get("simulatedSteps") != mine.get("simulatedSteps"):
            counts["steps differ"] += 1
        else:
            counts["hash only"] += 1
        if ref_steps is not None and other_steps is not None:
            step = first_step(ref_steps.get(key), other_steps.get(key))
            if step:
                steps.append((step, key))
    return counts, flips, sorted(steps)


def strict_section(art, out):
    baseline = rows(load(BASELINE))
    runs = {}
    for label in ("6.7", "7.0"):
        full = art / f"replay-{label}" / "strict-replay" / "evidence" / "full"
        for run in ("editor", "IL2CPP", "CoreCLR"):
            report = load(full / f"{run}.json")
            if report:
                runs[(label, run)] = (rows(report), step_hashes(full / f"{run}.steps.tsv"), report.get("unity"))
    out.append("## Strict replay, full campaign (120 steps)\n")
    if not runs:
        out.append("No strict replay report was found.\n")
        return
    out.append("| Comparison | Rows | Identical | Hash only | Steps differ | Result flips | Not run | First differing step (min / median) |")
    out.append("| --- | --- | --- | --- | --- | --- | --- | --- |")
    pairs = [
        (("baseline",), ("6.7", "editor")),
        (("baseline",), ("7.0", "editor")),
        (("6.7", "editor"), ("7.0", "editor")),
        (("6.7", "IL2CPP"), ("7.0", "IL2CPP")),
        (("6.7", "CoreCLR"), ("7.0", "CoreCLR")),
        (("6.7", "editor"), ("6.7", "IL2CPP")),
        (("6.7", "IL2CPP"), ("6.7", "CoreCLR")),
        (("7.0", "editor"), ("7.0", "CoreCLR")),
        (("7.0", "IL2CPP"), ("7.0", "CoreCLR")),
    ]
    details = []
    for a, b in pairs:
        if a == ("baseline",):
            ref, ref_steps, name_a = baseline, None, "checked-in 6.7 baseline"
        elif a in runs:
            ref, ref_steps, _ = runs[a]
            name_a = f"{a[0]} {a[1]}"
        else:
            continue
        if b not in runs:
            continue
        other, other_steps, _ = runs[b]
        counts, flips, steps = classify(ref, other, ref_steps, other_steps if ref_steps is not None else None)
        span = f"{steps[0][0]} / {statistics.median(s for s, _ in steps):g}" if steps else ""
        out.append(f"| {name_a} → {b[0]} {b[1]} | {counts['rows']} | {counts['identical']} | {counts['hash only']} | "
                   f"{counts['steps differ']} | {counts['result flips']} | {counts['absent']} | {span} |")
        if flips or steps:
            details.extend(["", f"**{name_a} → {b[0]} {b[1]}**", ""])
            if steps:
                details.append(f"- first differing steps: earliest {', '.join(f'{k} (step {s})' for s, k in steps[:5])}")
                histogram = {}
                for s, _ in steps:
                    bucket = "1" if s == 1 else "2-5" if s <= 5 else "6-20" if s <= 20 else "21-60" if s <= 60 else "61-120"
                    histogram[bucket] = histogram.get(bucket, 0) + 1
                details.append("- by first differing step: " + ", ".join(
                    f"{bucket}: {histogram[bucket]}" for bucket in ("1", "2-5", "6-20", "21-60", "61-120") if bucket in histogram))
            if flips:
                details.append(f"- result flips ({len(flips)}): " + "; ".join(flips[:40]))
    out.append("")
    out.extend(details)
    out.append("")


def merged_statistical(art, label):
    """Every statistical report of a version (one file, or one per shard chunk) as one report."""
    paths = sorted(art.glob(f"replay-{label}/**/statistical*.json")) + sorted(art.glob(f"stat-{label}-*/**/statistical*.json"))
    merged = None
    for path in paths:
        report = load(path)
        if merged is None:
            merged = dict(report, results=[])
        merged["results"].extend(report["results"])
    return merged


def statistical_section(art, out):
    out.append("## Statistical sample (1,000 steps per seed)\n")
    a = merged_statistical(art, "6.7")
    b = merged_statistical(art, "7.0")
    if not a or not b:
        out.append(f"Missing: {'6.7 ' if not a else ''}{'7.0' if not b else ''}\n")
        return
    ra, rb = rows(a), rows(b)
    keys = sorted(k for k in ra.keys() & rb.keys() if not ra[k]["missing"] and not rb[k]["missing"])
    outside, flips, passes_a, passes_b, timing = [], [], 0, 0, []
    for key in keys:
        x, y = ra[key], rb[key]
        passes_a += x["passes"]
        passes_b += y["passes"]
        p, q = x["passes"] / x["runs"], y["passes"] / y["runs"]
        pooled = (x["passes"] + y["passes"]) / (x["runs"] + y["runs"])
        tolerance = 0.05 + 1.96 * math.sqrt(pooled * (1 - pooled) * (1 / x["runs"] + 1 / y["runs"]))
        if abs(p - q) > tolerance:
            outside.append(f"{key}: {x['passes']}/{x['runs']} → {y['passes']}/{y['runs']} (tolerance {tolerance:.1%})")
        if (x["passes"] > 0) != (y["passes"] > 0):
            flips.append(f"{key}: {x['passes']}/{x['runs']} → {y['passes']}/{y['runs']}")
        sa, sb = x.get("CompletionSteps") or [], y.get("CompletionSteps") or []
        if sa and sb:
            timing.append((key, statistics.median(sa), statistics.median(sb), statistics.mean(sa), statistics.mean(sb)))
    runs_a, runs_b = sum(ra[k]["runs"] for k in keys), sum(rb[k]["runs"] for k in keys)
    out.append(f"{len(keys)} blueprints; {passes_a}/{runs_a} attempts passed in 6.7 ({passes_a / runs_a:.1%}), "
               f"{passes_b}/{runs_b} in 7.0 ({passes_b / runs_b:.1%}). "
               f"Seeds per blueprint {a['results'][0]['runs'] if a['results'] else '?'} (6.7) and {b['results'][0]['runs'] if b['results'] else '?'} (7.0); Unity {a.get('unity')} → {b.get('unity')}.\n")
    out.append(f"- Outside the replay tolerance (5 points + 1.96 pooled SE): **{len(outside)}**")
    for line in outside:
        out.append(f"  - {line}")
    out.append(f"- Blueprints that never pass in one version but pass in the other: **{len(flips)}**")
    for line in flips:
        out.append(f"  - {line}")
    if timing:
        deltas = [mb - ma for _, ma, mb, _, _ in timing]
        relative = [(mb - ma) / ma for _, ma, mb, _, _ in timing if ma]
        big = [t for t in timing if t[1] and abs(t[2] - t[1]) / t[1] > 0.10]
        out.append(f"- Completion time (steps to the goal, median per blueprint) for {len(timing)} blueprints passing in both: "
                   f"median change {statistics.median(deltas):+g} steps ({statistics.median(relative):+.1%}), "
                   f"largest {max(deltas, key=abs):+g} steps; {len(big)} blueprints moved more than 10 %")
        for key, ma, mb, xa, xb in sorted(big, key=lambda t: -abs(t[2] - t[1]))[:15]:
            out.append(f"  - {key}: median {ma:g} → {mb:g}, mean {xa:.1f} → {xb:.1f}")
    out.append("")


def harmony_section(art, out):
    out.append("## Harmony probe\n")
    for label in ("6.7", "7.0"):
        summary = first(art / f"harmony-{label}", "**/summary.txt")
        out.append(f"### Unity {label}\n")
        if not summary:
            out.append("No probe summary.\n")
            continue
        table = ["| Player | Signature / Harmony | Exit | Result |", "| --- | --- | --- | --- |"]
        current = None
        for line in summary.read_text().splitlines():
            match = re.match(r"^(\S+) (\S+): process exit (\d+), (\d+) float values$", line)
            if match:
                current = [match.group(1), match.group(2), match.group(3), []]
                table.append(current)
                continue
            if current is None or not isinstance(current, list):
                continue
            if line.startswith("I6 Hook "):
                current[3].append(line[len("I6 Hook "):])
            elif line.startswith("I6 Install failure "):
                current[3].append("FAIL " + line[len("I6 Install failure "):][:160])
            elif line.startswith("I6 Runtime ") and label == "7.0":
                current[3].append(line[len("I6 Runtime "):][:80])
        out.append("\n".join(r if isinstance(r, str) else f"| {r[0]} | {r[1]} | {r[2]} | {'<br>'.join(r[3]) or 'floats only'} |" for r in table))
        tail = [line for line in summary.read_text().splitlines()
                if line.startswith(("IL2CPP vs", "Mod against")) or ": build exit" in line or ": codesign exit" in line]
        if tail:
            out.append("")
            out.extend(f"- {line}" for line in tail)
        out.append("")


def engine_section(art, out):
    out.append("## Engine\n")
    for label in ("6.7", "7.0"):
        root = art / f"replay-{label}"
        lines = set()
        for log in list(root.glob("**/*.log")) if root.exists() else []:
            try:
                for line in log.read_text(errors="replace").splitlines():
                    if line.startswith("[Physics::Module] ") and ("SDK Version" in line or "Name:" in line or "Integration Version" in line):
                        lines.add(line.strip())
            except OSError:
                pass
        out.append(f"- Unity {label}: " + ("; ".join(sorted(lines)) if lines else "no physics module lines found"))
    errors = first(art / "replay-7.0", "**/compile-errors.txt")
    if errors:
        text = errors.read_text().strip()
        out.append(f"- 7.0 compile errors (StandaloneOSX): {len(text.splitlines()) if text else 0}")
        out.extend(f"  - {line}" for line in text.splitlines()[:20])
    out.append("")


def main():
    art = Path(sys.argv[1])
    out = ["# Unity 7.0 evidence\n"]
    engine_section(art, out)
    strict_section(art, out)
    statistical_section(art, out)
    harmony_section(art, out)
    capture = first(art, "capture-compare/report.md")
    out.append("## Capture (main menu and episode 1, levels 1-5)\n")
    out.append(capture.read_text() if capture else "No capture comparison.\n")
    print("\n".join(out))


if __name__ == "__main__":
    main()
