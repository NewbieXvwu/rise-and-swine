#!/usr/bin/env python3
"""Split the Edit Mode tests of a local Unity check into ordered requests.

Usage:
    test_plan.py <test-list.json> [--parity]

<test-list.json> is what `unity command test list --mode editor --format json`
wrote (one JSON object per test, or an array of them). Prints one line per
request, tab-separated, in the order local-unity-check.sh runs them:

    run <TAB> <phase> <TAB> <filter-type> <TAB> <filter>
    skip <TAB> <test full name>

<phase> is "first" for the requests that run before the Play Mode tests and
"last" for the slow physics replays, which run after them. <filter-type> is
Category, or "-" (and <filter> "-") for one request without a filter: every
test that is not [Explicit]. A skip line names a test left out because the full baked level
parity check (--parity, PhysicsReplayTests.BakedLevelsMatchBytes) runs later
in the same check and asserts everything it does.

The pipeline's test filter takes one value: a substring of a name or an
assembly, or one category, matched exactly. Unity puts a test without a
[Category] in "Uncategorized", so one Category request runs every quick
test, and the slow replays carry their own category (REPLAY and COVERED in
PhysicsReplayTests.cs). Every test that is not [Explicit] must be selected
by exactly one request (or skipped): when that does not hold, for instance a
test with two categories, the plan is the single request without a filter,
which runs everything as before, with the reason on stderr. An empty list
gives that plan too.

A test is skipped only when it is in COVERED_BY_PARITY. Putting another
test in the COVERED category does not skip it: that category is then run.
"""

import json
import sys

UNCATEGORIZED = "Uncategorized"
# The Play mode physics replays every check runs (PhysicsReplayTests.cs).
REPLAY = "PhysicsReplay"
# The replays the full parity check covers when it runs.
COVERED = "PhysicsReplayCoveredByParity"
# BakedLevelsMatchBytes replays every level and blueprint from the binary
# data in its own Play sessions, at the same canonical start times, against
# the same strict baseline, with the same comparison (hash, steps, result,
# and the same set of entries) that Strict makes, so it fails wherever
# Strict would. It also loads every level, the pilot levels included, from
# its baked prefab and requires the same scene, hashes and full physics
# traces, which is what BakedPilotLevelsMatchBytes asks of the pilot levels.
COVERED_BY_PARITY = frozenset({
    "PhysicsReplayTests.Strict",
    "PhysicsReplayTests.BakedPilotLevelsMatchBytes",
})

# Category requests in order; categories nobody listed here run between the
# quick tests and the replays.
FIRST = (UNCATEGORIZED,)
LAST = (REPLAY, COVERED)


def read_tests(text):
    """The test records in a `test list` output: an array or a stream of objects."""
    decoder = json.JSONDecoder()
    tests = []
    position = 0
    while True:
        while position < len(text) and text[position].isspace():
            position += 1
        if position >= len(text):
            return tests
        value, position = decoder.raw_decode(text, position)
        tests.extend(value if isinstance(value, list) else [value])


def plan(tests, parity):
    """Returns (requests, skipped, why): requests is a list of (phase, filter
    type, filter); why says why the plan is the single unfiltered request,
    or is None."""
    candidates = [test for test in tests if not test.get("Explicit")]
    everything = [("first", "-", "-")]
    if not candidates:
        return everything, [], "the list has no test to run"
    categories = []
    for test in candidates:
        for category in test.get("Categories") or []:
            if category.lower() not in (known.lower() for known in categories):
                categories.append(category)
    ordered = [c for c in FIRST if c in categories]
    ordered += [c for c in categories if c not in FIRST and c not in LAST]
    ordered += [c for c in LAST if c in categories]

    covered = [test["FullName"] for test in candidates if in_category(test, COVERED)]
    skip_covered = parity and bool(covered) and set(covered) <= COVERED_BY_PARITY
    if parity and covered and not skip_covered:
        print(f"test_plan: {COVERED} holds tests the parity check does not cover "
              f"({', '.join(sorted(set(covered) - COVERED_BY_PARITY))}): it runs", file=sys.stderr)

    for test in candidates:
        chosen = [c for c in ordered if in_category(test, c)]
        if len(chosen) != 1:
            return everything, [], (f"{test['FullName']} is in {len(chosen)} of the categories "
                                    f"{', '.join(ordered) or '(none)'}, not one")
    requests = []
    for category in ordered:
        if category == COVERED and skip_covered:
            continue
        phase = "last" if category in LAST else "first"
        requests.append((phase, "Category", category))
    return requests, sorted(covered) if skip_covered else [], None


def in_category(test, category):
    return any(c.lower() == category.lower() for c in test.get("Categories") or [])


def main(argv):
    args = argv[1:]
    parity = "--parity" in args
    args = [a for a in args if a != "--parity"]
    if len(args) != 1:
        print(__doc__.strip(), file=sys.stderr)
        return 2
    with open(args[0], encoding="utf-8") as f:
        text = f.read()
    try:
        tests = read_tests(text)
    except ValueError as error:
        print(f"test_plan: cannot read {args[0]}: {error}", file=sys.stderr)
        tests = []
    requests, skipped, why = plan(tests, parity)
    if why:
        print(f"test_plan: one request for every Edit Mode test: {why}", file=sys.stderr)
    for phase, kind, value in requests:
        print(f"run\t{phase}\t{kind}\t{value}")
    for name in skipped:
        print(f"skip\t{name}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
