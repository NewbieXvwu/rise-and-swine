"""Compare two statistical physics replay result sets, per blueprint.

Usage:
    compare_statistical.py [options] <baseline> <candidate>

Each side is a report (`*.statistical.json`) or a folder whose
`*.statistical.json` reports, such as the shards of one player run
(player_statistical.py), are merged into one. The baseline is normally the
6.7 IL2CPP player's result set; the Editor's checked-in report has the same
format, without completion times.

Per blueprint it applies the replay's two measures of feel:

- Pass rate: the two rates may differ by at most 5 percentage points plus
  1.96 pooled standard errors, the tolerance of PhysicsReplay.Compare.
- Completion time: when both sides passed at least MIN_TIMED_PASSES seeds,
  the median step at which they reached the goal may move by at most 10 %
  of the baseline's median, either way.

The candidate's levels are compared; the baseline must cover them and may
have more. Both sides must use the same steps and timestep.

Options:
    --merged FILE    write the merged candidate report to FILE
    --summary FILE   append the Markdown summary to FILE (also printed, and
                     appended to $GITHUB_STEP_SUMMARY)
    --plan FILE      a player plan: every planned level must have a row in
                     the candidate
    --report-only    exit 0 even when a blueprint is outside tolerance
    --labels A B     names of the two sides in the summary

Exit status: 0 within tolerance, 1 when a blueprint is outside tolerance or
the blueprint inventory differs, 2 when the inputs cannot be compared.
"""

import argparse
import json
import math
import os
from pathlib import Path
import statistics
import sys


MIN_TIMED_PASSES = 3
TIME_TOLERANCE = 0.10
LEVEL_PREFIX = "Assets/Resources/levels/"
LOADER_SUFFIX = "_loader.prefab"


class Unusable(Exception):
    """The inputs cannot be compared."""


def level_of(key):
    return key.rsplit("/", 1)[0]


def reports_in(path):
    path = Path(path)
    if path.is_file():
        return [path]
    found = sorted(path.rglob("*.statistical.json"))
    if not found:
        raise Unusable(f"{path} has no *.statistical.json report")
    return found


def merge(paths):
    """One report from several reports of the same run; rows must not repeat."""
    merged = None
    seen = {}
    for path in paths:
        report = json.loads(Path(path).read_text())
        if merged is None:
            merged = dict(report, results=[], seconds=0.0, selection=report.get("selection"))
        for field in ("unity", "platform", "steps", "timestep"):
            if report.get(field) != merged.get(field):
                raise Unusable(f"{path}: {field} {report.get(field)!r} differs from {merged.get(field)!r} in {paths[0]}")
        if report.get("selection") != merged["selection"]:
            merged["selection"] = None
        merged["seconds"] += report.get("seconds") or 0.0
        for row in report["results"]:
            if row["key"] in seen:
                raise Unusable(f"{row['key']} is in both {seen[row['key']]} and {path}")
            seen[row["key"]] = path
            merged["results"].append(row)
    return merged


def load_side(path):
    return merge(reports_in(path))


def tolerance(a, b):
    pooled = (a["passes"] + b["passes"]) / (a["runs"] + b["runs"])
    return 0.05 + 1.96 * math.sqrt(pooled * (1 - pooled) * (1 / a["runs"] + 1 / b["runs"]))


def planned_levels(plan):
    return [path[len(LEVEL_PREFIX):-len(LOADER_SUFFIX)] for batch in plan["batches"] for path in batch["loaderPaths"]]


def compare(baseline, candidate, labels=("baseline", "candidate"), plan=None):
    """Returns (summary lines, gate failures by kind, problems that make the comparison unusable)."""
    unusable = []
    for field in ("steps", "timestep"):
        if baseline.get(field) != candidate.get(field):
            unusable.append(f"{field} differ: {baseline.get(field)} in the {labels[0]}, {candidate.get(field)} in the {labels[1]}")
    base_rows = {row["key"]: row for row in baseline["results"]}
    cand_rows = {row["key"]: row for row in candidate["results"]}
    levels = sorted({level_of(key) for key in cand_rows})
    base_levels = {level_of(key) for key in base_rows}
    uncovered = [level for level in levels if level not in base_levels]
    if uncovered:
        unusable.append(f"the {labels[0]} does not cover {len(uncovered)} level(s) of the {labels[1]}, first {uncovered[0]}")
    if plan is not None:
        unplanned = [level for level in planned_levels(plan) if level not in set(levels)]
        if unplanned:
            unusable.append(f"{len(unplanned)} planned level(s) have no row in the {labels[1]}, first {unplanned[0]}")
        # A row that ran fewer seeds would only widen its own tolerance.
        short = [key for key, row in cand_rows.items() if not row.get("missing") and row.get("runs") != plan["samples"]]
        if short:
            unusable.append(f"{len(short)} row(s) of the {labels[1]} did not run the plan's {plan['samples']} seeds, first {short[0]}")
    level_set = set(levels)
    keys = sorted(key for key in base_rows.keys() | cand_rows.keys() if level_of(key) in level_set)

    inventory, stale, outside, flips, timed, moved, untimed = [], [], [], [], [], [], 0
    for key in keys:
        a, b = base_rows.get(key), cand_rows.get(key)
        if a is None or b is None or bool(a.get("missing")) != bool(b.get("missing")):
            inventory.append(key)
            continue
        if a.get("missing"):
            continue
        if a.get("staleClock"):
            stale.append(key)
            continue
        if not a["runs"] or not b["runs"]:
            inventory.append(key)
            continue
        limit = tolerance(a, b)
        p, q = a["passes"] / a["runs"], b["passes"] / b["runs"]
        if abs(p - q) > limit:
            outside.append(f"`{key}`: {a['passes']}/{a['runs']} → {b['passes']}/{b['runs']} (tolerance {limit:.1%})")
        if (a["passes"] > 0) != (b["passes"] > 0):
            flips.append(f"`{key}`: {a['passes']}/{a['runs']} → {b['passes']}/{b['runs']}")
        sa, sb = a.get("CompletionSteps") or [], b.get("CompletionSteps") or []
        if len(sa) >= MIN_TIMED_PASSES and len(sb) >= MIN_TIMED_PASSES:
            ma, mb = statistics.median(sa), statistics.median(sb)
            timed.append(mb - ma)
            if abs(mb - ma) > TIME_TOLERANCE * ma:
                relative = f" ({(mb - ma) / ma:+.1%})" if ma > 0 else ""
                moved.append(f"`{key}`: median {ma:g} → {mb:g} steps{relative}, "
                             f"{len(sa)} and {len(sb)} passing seeds")
        elif a["passes"] and b["passes"]:
            untimed += 1

    compared = [key for key in keys if key not in inventory and key not in stale and not base_rows[key].get("missing")]
    runs = [sum(rows[key]["runs"] for key in compared) for rows in (base_rows, cand_rows)]
    passes = [sum(rows[key]["passes"] for key in compared) for rows in (base_rows, cand_rows)]
    lines = [
        f"**{labels[0]}** ({baseline.get('platform')}, Unity {baseline.get('unity')}) → "
        f"**{labels[1]}** ({candidate.get('platform')}, Unity {candidate.get('unity')}); "
        f"{candidate.get('steps')} steps per attempt.",
        "",
        "| | Levels | Blueprints | Attempts | Passed |",
        "| --- | --- | --- | --- | --- |",
    ]
    for label, run_count, pass_count in zip(labels, runs, passes):
        rate = f" ({pass_count / run_count:.1%})" if run_count else ""
        lines.append(f"| {label} | {len(levels)} | {len(compared)} | {run_count} | {pass_count}{rate} |")
    lines.append("")
    if base_levels - level_set:
        lines.append(f"The {labels[0]} has {len(base_levels - level_set)} more level(s), not compared.")
        lines.append("")

    def section(title, items):
        lines.append(f"- {title}: **{len(items)}**")
        lines.extend(f"  - {item}" for item in items)

    section("Pass rate outside tolerance (5 points + 1.96 pooled SE)", outside)
    section("Never passes on one side, passes on the other", flips)
    if timed:
        lines.append(f"- Completion time: {len(timed)} blueprints with at least {MIN_TIMED_PASSES} passing seeds on both sides, "
                     f"median change {statistics.median(timed):+g} steps, largest {max(timed, key=abs):+g}")
    elif untimed:
        lines.append(f"- Completion time: not compared, a side has no completion steps "
                     f"(an Editor report, or fewer than {MIN_TIMED_PASSES} passing seeds)")
    section(f"Median completion time moved more than {TIME_TOLERANCE:.0%}", moved)
    if untimed and timed:
        lines.append(f"- {untimed} blueprints passing on both sides have fewer than {MIN_TIMED_PASSES} passing seeds on a side; "
                     "their times are not compared")
    if inventory:
        section("Blueprint inventory differs (missing on one side, or no runs)", [f"`{key}`" for key in inventory])
    if stale:
        section(f"Baseline rows recorded under the stale pre-batch clock (re-record the {labels[0]})", [f"`{key}`" for key in stale])
    failures = {"pass rate outside tolerance": len(outside), "completion time moved": len(moved),
                "inventory differs": len(inventory), "stale baseline rows": len(stale)}
    return lines, {kind: count for kind, count in failures.items() if count}, unusable


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("baseline")
    parser.add_argument("candidate")
    parser.add_argument("--merged")
    parser.add_argument("--summary")
    parser.add_argument("--plan")
    parser.add_argument("--report-only", action="store_true")
    parser.add_argument("--labels", nargs=2, default=("baseline", "candidate"))
    args = parser.parse_args(argv)
    try:
        candidate = load_side(args.candidate)
        if args.merged:
            Path(args.merged).write_text(json.dumps(candidate, indent=4) + "\n")
        baseline = load_side(args.baseline)
        plan = json.loads(Path(args.plan).read_text()) if args.plan else None
        lines, failures, unusable = compare(baseline, candidate, tuple(args.labels), plan)
    except (Unusable, OSError, ValueError, KeyError, TypeError, ZeroDivisionError) as error:
        print(f"Cannot compare: {type(error).__name__}: {error}", file=sys.stderr)
        return 2
    if unusable:
        lines[:0] = ["**Cannot compare:**", *(f"- {problem}" for problem in unusable), ""]
    elif failures:
        lines.append("")
        breakdown = ", ".join(f"{count} {kind}" for kind, count in failures.items())
        lines.append(f"**Gate failed: {breakdown}.**" + (" Reported only." if args.report_only else ""))
    else:
        lines.append("")
        lines.append("**Every compared blueprint is within tolerance.**")
    text = "\n".join(lines) + "\n\n"
    print(text, end="")
    for target in (args.summary, os.environ.get("GITHUB_STEP_SUMMARY")):
        if target:
            with open(target, "a") as output:
                output.write(text)
    if unusable:
        return 2
    return 1 if failures and not args.report_only else 0


if __name__ == "__main__":
    sys.exit(main())
