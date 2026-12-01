"""Match a strict physics replay report against the checked-in baselines.

Usage: python3 -I tools/physics-replay/match_baseline.py <report.json> [<baseline dir>]

Linux strict baselines are keyed by CPU (linuxeditor-x64.<cpu>.strict.json).
When a runner's CPU has no baseline of its own, PhysicsReplay records the
report without comparing it, and the Linux CI step runs this script. It
compares the report with every strict baseline of the report's platform and
succeeds when one matches exactly, by the rules PhysicsReplay.Compare applies
to a strict replay: the same Unity version, steps and timestep, the same
blueprint keys, and the same missing flag, hash, simulated steps and passes
for every entry. It prints the matching baselines, or for each baseline why
it does not match, and exits 1 when none matches.
"""

import json
import os
import sys

DEFAULT_BASELINES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "baselines")
SHOWN_DIFFERENCES = 3


def differences(report, baseline):
    """Why the report does not match the baseline; empty when it matches."""
    for field in ("platform", "unity", "steps", "timestep", "selection"):
        if report.get(field) != baseline.get(field):
            return [f"{field} {baseline.get(field)!r} → {report.get(field)!r}"]
    actual = {row["key"]: row for row in report.get("results", [])}
    expected = {row["key"]: row for row in baseline.get("results", [])}
    problems = []
    for key in sorted(actual.keys() | expected.keys()):
        current, prior = actual.get(key), expected.get(key)
        if current is None or prior is None or current.get("missing") != prior.get("missing"):
            problems.append(f"{key}: blueprint inventory changed")
        elif not current.get("missing") and any(
            current.get(field) != prior.get(field) for field in ("hash", "simulatedSteps", "passes")
        ):
            problems.append(
                f"{key}: {prior.get('hash')}/{prior.get('simulatedSteps')}/{prior.get('passes')} → "
                f"{current.get('hash')}/{current.get('simulatedSteps')}/{current.get('passes')} (hash/steps/pass)"
            )
    return problems


def candidates(report, baseline_dir):
    """The strict baselines of the report's platform, by file name."""
    prefix = f"{report.get('platform')}."
    return sorted(
        name for name in os.listdir(baseline_dir)
        if name.startswith(prefix) and name.endswith(".strict.json")
    )


def match(report, baseline_dir):
    """Returns (matching baseline names, {other name: differences})."""
    matches, others = [], {}
    for name in candidates(report, baseline_dir):
        with open(os.path.join(baseline_dir, name), encoding="utf-8") as handle:
            problems = differences(report, json.load(handle))
        if problems:
            others[name] = problems
        else:
            matches.append(name)
    return matches, others


def main(argv):
    if len(argv) not in (2, 3):
        print(__doc__.strip().splitlines()[2], file=sys.stderr)
        return 2
    with open(argv[1], encoding="utf-8") as handle:
        report = json.load(handle)
    baseline_dir = argv[2] if len(argv) == 3 else DEFAULT_BASELINES
    matches, others = match(report, baseline_dir)
    for name in matches:
        print(f"Matches {name}")
    if matches:
        return 0
    if not others:
        print(f"No strict baselines for {report.get('platform')} in {baseline_dir}.")
    for name, problems in others.items():
        print(f"Differs from {name} in {len(problems)} entr{'y' if len(problems) == 1 else 'ies'}:")
        for problem in problems[:SHOWN_DIFFERENCES]:
            print(f"  {problem}")
    return 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
