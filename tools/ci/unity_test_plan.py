#!/usr/bin/env python3
"""Split the Edit Mode tests of a local Unity check into ordered requests.

Usage:
    unity_test_plan.py <test-list.json> [--parity]
    unity_test_plan.py --verify <test-list.json> <statuses.json> [--parity] [--allow-not-passed NAME ...]
    unity_test_plan.py --resolve <test-list.json> <explicit.txt>
    unity_test_plan.py --explicit-answer < <eval output>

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

--verify checks what ran against the plan instead of trusting the filters:
<statuses.json> holds the final status of every Edit Mode request of the
check, one JSON object per line, with every test's result (`test status
--detail full`). It exits 0 when every test of the plan ran exactly once
and nothing else ran, and every one of them Passed, and 1, saying which
tests differ, otherwise. A change in how the pipeline lists or filters
tests then fails the check instead of leaving tests out unnoticed, and so
does a group whose tests all came back Skipped or Inconclusive (an
Assert.Ignore or Assume that no longer holds, GPT-6.2-Astra's review of
#502): a test that did not pass is not a pass. The tests that may end
otherwise in every local check are in ALLOWED_NOT_PASSED, each with why;
--allow-not-passed NAME adds one for this check only (the check passes the
save trace when the maintainer's save is not on the machine).

--resolve prints the list again, one object per line, with "Explicit" set
on every test that the pipeline leaves out of a run as [Explicit]. `test
list` reports a test as [Explicit] only from the test's own run state, but a
run also leaves out every test whose method or fixture class has it
(PipelineTestRunner.IsExplicit). The list says nothing about the class, so
the Editor is asked (tools/ci/explicit-tests.eval): <explicit.txt> holds,
one per line, "<assembly> TAB <full name>" of every test a run leaves out
as [Explicit], read from NUnit's own test tree, and a listed test is
[Explicit] when its assembly and full name are one of them. Plans and checks
made from the resolved list then expect what a run does. A test the Editor
could not name stays expected, so the check fails naming it rather than
leaving it out. It fails, too, when the names would leave an assembly or a
category that had tests to run with none: that group would be left out
whole, which no later step could notice.

--explicit-answer reads the Editor's answer to that eval (the CLI's output,
however it quotes the string) and prints those lines. It fails unless the
answer is complete: its last line counts the names before it. Warnings in
the answer (an assembly or test the eval could not read) go to stderr; a
line that is no kind of answer line continues the warning before it.
"""

import json
import re
import sys
from collections import Counter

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
# Strict loads each level from the source its loader selects (episode 1
# from its baked levels since the baked levels note's first switch); the
# parity check requires each baked run to be byte for byte the binary run,
# and the binary run to match the baseline, so Strict's baked levels are
# held to the baseline too.
# Two things this rests on, to look at again when either test changes:
# - BakedLevelsMatchBytes does not fail when this machine has no strict
#   baseline (it records instead, PrepareLevelSourceCheck), where Strict
#   would. FilteredStrictMatchesBaseline, which always runs, requires the
#   baseline file, so a check without it still fails.
# - Its binary run also writes the loaded scene and a per-step physics
#   trace. Watching can only make it stricter: if it changed the physics,
#   the binary run would differ from the baseline and the check would fail.
# Nothing ties this list to what the two tests assert: a change to Strict,
# BakedPilotLevelsMatchBytes or BakedLevelsMatchBytes must keep it true.
COVERED_BY_PARITY = frozenset({
    "PhysicsReplayTests.Strict",
    "PhysicsReplayTests.BakedPilotLevelsMatchBytes",
})

# Tests the local check runs that cannot pass there, by design: they end
# Skipped or Inconclusive, never Failed, and that is no failure of the
# check. Every other test must have Passed.
ALLOWED_NOT_PASSED = {
    # Assume: the check turns on Disable Unity Audio (unity_audio.py), so
    # Unity has no audio output to play natively.
    "AudioOutputTests.PlayOnAwakeStopsNativePlaybackAndKeepsItsTime": "Unity audio is off in the local check",
}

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


def resolve(tests, names):
    """The tests, with Explicit set on those whose (assembly, full name) is
    in names. The full name alone is not enough: two assemblies, or the two
    test modes, can each have a test of that name (DeepSeek's review of
    #354)."""
    names = set(names)
    return [dict(test, Explicit=bool(test.get("Explicit")) or (test.get("Assembly"), test.get("FullName")) in names)
            for test in tests]


def emptied_groups(tests, resolved):
    """The assemblies and categories that had tests to run and have none once
    resolved: a run would leave them out whole, which a check must not take
    for a pass."""
    def runnable(group_tests):
        return [t for t in group_tests if not t.get("Explicit")]

    groups = {}
    for before, after in zip(tests, resolved):
        keys = [("assembly", before.get("Assembly"))]
        keys += [("category", c) for c in before.get("Categories") or [UNCATEGORIZED]]
        for key in keys:
            groups.setdefault(key, ([], []))
            groups[key][0].append(before)
            groups[key][1].append(after)
    return sorted(f"{kind} {name}" for (kind, name), (before, after) in groups.items()
                  if runnable(before) and not runnable(after))


ANSWER = re.compile(r"rs-explicit:([0-9A-Fa-f]*):rs-explicit-end")


class AnswerError(Exception):
    pass


def explicit_answer(output):
    """(names, warnings) from the eval's output; raises AnswerError when the
    answer is missing or incomplete."""
    found = ANSWER.findall(output)
    if not found:
        raise AnswerError("no answer in the eval's output")
    try:
        text = bytes.fromhex(found[-1]).decode("utf-8")
    except ValueError as error:
        raise AnswerError(f"the answer is not hex-encoded UTF-8: {error}")
    names, warnings, end, last = [], [], None, None
    for line in text.split("\n"):
        kind, _, value = line.partition("\t")
        if kind not in ("test", "warning", "end") and last == "warning":
            # The rest of a warning whose text spans lines: the eval writes
            # each on one line, but a warning is only words for the log, and
            # failing every check on its layout would be out of proportion.
            warnings[-1] += " " + line
            continue
        last = kind
        if end is not None:
            raise AnswerError("the answer goes on after its end line")
        if kind == "test":
            assembly, tab, name = value.partition("\t")
            if not tab or not assembly or not name:
                raise AnswerError(f"a test line without an assembly and a name: {line!r}")
            names.append((assembly, name))
        elif kind == "warning":
            warnings.append(value)
        elif kind == "end":
            end = value
        else:
            raise AnswerError(f"unknown answer line: {line!r}")
    if end is None:
        raise AnswerError("the answer has no end line: it is incomplete")
    if end != str(len(names)):
        raise AnswerError(f"the answer names {len(names)} tests but its end line says {end}")
    return names, warnings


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
        print(f"unity_test_plan: {COVERED} holds tests the parity check does not cover "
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


def ran_names(statuses):
    """Every test name in the results of the statuses, with repeats."""
    names = []
    for status in statuses:
        for result in status.get("results") or []:
            names.append(result.get("fullName"))
    return names


def verify(tests, statuses, parity, allowed=()):
    """None when the requests ran exactly the planned tests and every one of
    them Passed (but those in ALLOWED_NOT_PASSED or allowed, which may also
    end Skipped or Inconclusive), or why not."""
    _, skipped, _ = plan(tests, parity)
    # Counted, not a set: two assemblies (or both test modes) can each have a
    # test of the same full name, and a result names no assembly, so each
    # planned copy needs a result of its own (DeepSeek's review of #506).
    expected = Counter(t["FullName"] for t in tests if not t.get("Explicit") and t["FullName"] not in set(skipped))
    ran = Counter(ran_names(statuses))
    problems = []
    twice = sorted(n for n in ran if n in expected and ran[n] > expected[n])
    if twice:
        problems.append("ran more than once: " + ", ".join(
            n if expected[n] == 1 else f"{n} ({ran[n]} times, {expected[n]} planned)" for n in twice))
    missing = sorted(n for n in expected if ran[n] < expected[n])
    if missing:
        problems.append("planned but not run: " + ", ".join(
            n if expected[n] == 1 else f"{n} ({ran[n]} of {expected[n]} ran)" for n in missing))
    unplanned = sorted(n or "(no name)" for n in ran if n not in expected)
    if unplanned:
        problems.append(f"run but not planned: {', '.join(unplanned)}")
    may_skip = set(ALLOWED_NOT_PASSED) | set(allowed)
    not_passed = []
    for status in statuses:
        for result in status.get("results") or []:
            name, state = result.get("fullName"), result.get("status")
            if name in expected and state != "Passed" and not (name in may_skip and state in ("Skipped", "Inconclusive")):
                message = " ".join(str(result.get("message") or "").split())[:100]
                not_passed.append(f"{name} ({state}{': ' + message if message else ''})")
    if not_passed:
        problems.append(f"did not pass: {', '.join(sorted(not_passed))}")
    return "; ".join(problems) or None


def main(argv):
    args = argv[1:]
    parity = "--parity" in args
    args = [a for a in args if a != "--parity"]
    allowed = []
    while "--allow-not-passed" in args:
        at = args.index("--allow-not-passed")
        if at + 1 >= len(args):
            print(__doc__.strip(), file=sys.stderr)
            return 2
        allowed.append(args[at + 1])
        del args[at:at + 2]
    if args == ["--explicit-answer"]:
        try:
            names, warnings = explicit_answer(sys.stdin.read())
        except AnswerError as error:
            print(f"unity_test_plan: {error}", file=sys.stderr)
            return 1
        for warning in warnings:
            print(f"unity_test_plan: the Editor could not read {warning}", file=sys.stderr)
        for assembly, name in names:
            print(f"{assembly}\t{name}")
        return 0
    if args and args[0] == "--resolve":
        if len(args) != 3:
            print(__doc__.strip(), file=sys.stderr)
            return 2
        try:
            with open(args[1], encoding="utf-8") as f:
                tests = read_tests(f.read())
            with open(args[2], encoding="utf-8") as f:
                names = [tuple(line.rstrip("\n").split("\t", 1)) for line in f if line.strip()]
        except (OSError, ValueError) as error:
            print(f"unity_test_plan: cannot resolve {args[1]}: {error}", file=sys.stderr)
            return 1
        resolved = resolve(tests, names)
        emptied = emptied_groups(tests, resolved)
        if emptied:
            print(f"unity_test_plan: the [Explicit] tests the Editor named leave no test to run in "
                  f"{', '.join(emptied)}: a group that runs nothing is not taken for a pass", file=sys.stderr)
            return 1
        for test in resolved:
            print(json.dumps(test))
        return 0
    checking = bool(args) and args[0] == "--verify"
    if checking:
        args = args[1:]
    if len(args) != (2 if checking else 1):
        print(__doc__.strip(), file=sys.stderr)
        return 2
    with open(args[0], encoding="utf-8") as f:
        text = f.read()
    try:
        tests = read_tests(text)
    except ValueError as error:
        print(f"unity_test_plan: cannot read {args[0]}: {error}", file=sys.stderr)
        tests = []
    if checking:
        with open(args[1], encoding="utf-8") as f:
            try:
                statuses = read_tests(f.read())
            except ValueError as error:
                print(f"cannot read {args[1]}: {error}")
                return 1
        why = verify(tests, statuses, parity, allowed)
        if why:
            print(why)
            return 1
        return 0
    requests, skipped, why = plan(tests, parity)
    if why:
        print(f"unity_test_plan: one request for every Edit Mode test: {why}", file=sys.stderr)
    for phase, kind, value in requests:
        print(f"run\t{phase}\t{kind}\t{value}")
    for name in skipped:
        print(f"skip\t{name}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
