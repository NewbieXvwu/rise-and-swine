"""Tests of tools/ci/unity_test_plan.py: which Edit Mode test requests a local
Unity check makes, and which replays it leaves to the parity check."""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import unity_test_plan as test_plan  # noqa: E402

PLAN = os.path.join(HERE, "unity_test_plan.py")


def test(name, *categories, explicit=False, assembly="RiseAndSwine.Tests"):
    return {"FullName": name, "Mode": "EditMode", "Assembly": assembly,
            "Categories": list(categories) or ["Uncategorized"], "Explicit": explicit}


# The Edit Mode tests as test list reports them once PhysicsReplayTests.cs
# carries its categories.
TESTS = [
    test("AudioTests.A"),
    test("SaveCompatTests.B"),
    test("PhysicsReplayTests.ReplayHooksAreInert"),
    test("PhysicsReplayTests.FilteredStrictMatchesBaseline", "PhysicsReplay"),
    test("PhysicsReplayTests.SimHostInvariance", "PhysicsReplay"),
    test("PhysicsReplayTests.Strict", "PhysicsReplayCoveredByParity"),
    test("PhysicsReplayTests.BakedPilotLevelsMatchBytes", "PhysicsReplayCoveredByParity"),
    test("PhysicsReplayTests.BakedLevelsMatchBytes", explicit=True),
    test("PhysicsReplayTests.Statistical", explicit=True),
]


def selected(tests, request):
    """What the pipeline runs for one request (PipelineTestRunner.ShouldIncludeTest)."""
    _, kind, value = request
    return {t["FullName"] for t in tests if not t["Explicit"] and (
        kind == "-" or any(c.lower() == value.lower() for c in t["Categories"]))}


class PlanTests(unittest.TestCase):
    def run_plan(self, tests, parity):
        requests, skipped, why = test_plan.plan(tests, parity)
        runs = [selected(tests, r) for r in requests]
        everything = {t["FullName"] for t in tests if not t["Explicit"]}
        # No test runs twice, and nothing is lost but what was skipped.
        self.assertEqual(sum(len(r) for r in runs), len(set().union(*runs)))
        self.assertEqual(set().union(*runs) | set(skipped), everything)
        self.assertFalse(set().union(*runs) & set(skipped))
        return requests, skipped, why

    def test_quick_tests_first_and_replays_last(self):
        requests, skipped, why = self.run_plan(TESTS, parity=False)
        self.assertIsNone(why)
        self.assertEqual(requests, [("first", "Category", "Uncategorized"),
                                    ("last", "Category", "PhysicsReplay"),
                                    ("last", "Category", "PhysicsReplayCoveredByParity")])
        self.assertEqual(skipped, [])

    def test_the_parity_check_covers_strict_and_the_pilot(self):
        requests, skipped, _ = self.run_plan(TESTS, parity=True)
        self.assertNotIn(("last", "Category", "PhysicsReplayCoveredByParity"), requests)
        self.assertEqual(skipped, ["PhysicsReplayTests.BakedPilotLevelsMatchBytes", "PhysicsReplayTests.Strict"])

    def test_another_test_in_the_covered_category_is_not_skipped(self):
        tests = TESTS + [test("PhysicsReplayTests.SomethingNew", "PhysicsReplayCoveredByParity")]
        requests, skipped, _ = self.run_plan(tests, parity=True)
        self.assertIn(("last", "Category", "PhysicsReplayCoveredByParity"), requests)
        self.assertEqual(skipped, [])

    def test_a_tree_without_categories_runs_as_before(self):
        # Every tree before the categories: one request, everything in it,
        # Strict included even when the parity check runs.
        tests = [test("AudioTests.A"), test("PhysicsReplayTests.Strict"), test("X.Explicit", explicit=True)]
        requests, skipped, why = self.run_plan(tests, parity=True)
        self.assertEqual(requests, [("first", "Category", "Uncategorized")])
        self.assertEqual(skipped, [])
        self.assertIsNone(why)

    def test_an_unknown_category_runs_between_the_quick_tests_and_the_replays(self):
        tests = TESTS + [test("RenderingTests.Slow", "Rendering")]
        requests, _, _ = self.run_plan(tests, parity=False)
        self.assertEqual([r[2] for r in requests],
                         ["Uncategorized", "Rendering", "PhysicsReplay", "PhysicsReplayCoveredByParity"])

    def test_a_test_in_two_categories_falls_back_to_one_request(self):
        tests = TESTS + [test("Twice", "PhysicsReplay", "Rendering")]
        requests, skipped, why = self.run_plan(tests, parity=True)
        self.assertEqual(requests, [("first", "-", "-")])
        self.assertEqual(skipped, [])
        self.assertIn("Twice", why)

    def test_categories_match_without_case(self):
        tests = [test("A"), test("B", "physicsreplay"), test("C", "PhysicsReplay")]
        requests, _, why = self.run_plan(tests, parity=False)
        self.assertIsNone(why)
        self.assertEqual(len(requests), 2)

    def test_no_tests_is_one_request(self):
        requests, skipped, why = test_plan.plan([test("X", explicit=True)], parity=True)
        self.assertEqual(requests, [("first", "-", "-")])
        self.assertEqual(skipped, [])
        self.assertTrue(why)


def status(*names):
    return {"status": "completed", "results": [{"fullName": n, "status": "Passed", "duration": 1.0} for n in names]}


RAN_WITH_PARITY = [
    status("AudioTests.A", "SaveCompatTests.B", "PhysicsReplayTests.ReplayHooksAreInert"),
    status("PhysicsReplayTests.FilteredStrictMatchesBaseline", "PhysicsReplayTests.SimHostInvariance"),
]


class VerifyTests(unittest.TestCase):
    def test_the_planned_tests_ran(self):
        self.assertIsNone(test_plan.verify(TESTS, RAN_WITH_PARITY, parity=True))
        everything = RAN_WITH_PARITY + [status("PhysicsReplayTests.Strict", "PhysicsReplayTests.BakedPilotLevelsMatchBytes")]
        self.assertIsNone(test_plan.verify(TESTS, everything, parity=False))

    def test_a_test_that_did_not_run_fails(self):
        # Without parity Strict and the pilot are planned.
        why = test_plan.verify(TESTS, RAN_WITH_PARITY, parity=False)
        self.assertIn("planned but not run: PhysicsReplayTests.BakedPilotLevelsMatchBytes, PhysicsReplayTests.Strict", why)

    def test_a_test_that_ran_twice_or_was_not_planned_fails(self):
        why = test_plan.verify(TESTS, RAN_WITH_PARITY + [status("AudioTests.A", "Other.C")], parity=True)
        self.assertIn("ran more than once: AudioTests.A", why)
        self.assertIn("run but not planned: Other.C", why)

    def test_a_planned_test_that_did_not_pass_fails(self):
        # GPT-6.2-Astra's review of #502: a group whose tests all came back
        # Skipped passed the check.
        ran = [dict(s, results=[dict(r, status="Skipped", message="Ignored") if r["fullName"] == "AudioTests.A" else r
                                for r in s["results"]]) for s in RAN_WITH_PARITY]
        why = test_plan.verify(TESTS, ran, parity=True)
        self.assertIn("did not pass: AudioTests.A (Skipped: Ignored)", why)
        inconclusive = [dict(s, results=[dict(r, status="Inconclusive") for r in s["results"]]) for s in RAN_WITH_PARITY]
        self.assertIn("did not pass:", test_plan.verify(TESTS, inconclusive, parity=True))

    def test_two_planned_tests_of_one_name_need_two_results(self):
        # DeepSeek's review of #506: a result names no assembly, and the
        # check counted names as a set, so one passing result covered both.
        tests = [test("Dup.T", assembly="A"), test("Dup.T", assembly="B"), test("Other")]
        one = [status("Dup.T", "Other")]
        self.assertIn("planned but not run: Dup.T (1 of 2 ran)", test_plan.verify(tests, one, parity=False))
        self.assertIsNone(test_plan.verify(tests, [status("Dup.T", "Other"), status("Dup.T")], parity=False))
        three = [status("Dup.T", "Other"), status("Dup.T", "Dup.T")]
        self.assertIn("ran more than once: Dup.T (3 times, 2 planned)", test_plan.verify(tests, three, parity=False))
        skipped = [status("Dup.T", "Other"), {"status": "completed", "results": [{"fullName": "Dup.T", "status": "Skipped"}]}]
        self.assertIn("did not pass: Dup.T (Skipped)", test_plan.verify(tests, skipped, parity=False))

    def test_a_test_allowed_not_to_pass_may_skip_but_not_fail(self):
        audio = "AudioOutputTests.PlayOnAwakeStopsNativePlaybackAndKeepsItsTime"
        self.assertIn(audio, test_plan.ALLOWED_NOT_PASSED)
        tests = [test("A"), test(audio), test("Save")]

        def ran(audio_state, save_state):
            return [{"status": "completed", "results": [{"fullName": "A", "status": "Passed"},
                                                        {"fullName": audio, "status": audio_state},
                                                        {"fullName": "Save", "status": save_state}]}]
        self.assertIsNone(test_plan.verify(tests, ran("Inconclusive", "Passed"), parity=False))
        self.assertIn("did not pass", test_plan.verify(tests, ran("Failed", "Passed"), parity=False))
        # Only for this check: the maintainer's save is not on the machine.
        self.assertIn("did not pass: Save", test_plan.verify(tests, ran("Passed", "Skipped"), parity=False))
        self.assertIsNone(test_plan.verify(tests, ran("Passed", "Skipped"), parity=False, allowed=["Save"]))

    def test_explicit_tests_are_not_expected(self):
        self.assertIsNone(test_plan.verify([test("A"), test("B", explicit=True)], [status("A")], parity=False))


class CommandTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root)

    def plan(self, text, *args):
        path = os.path.join(self.root, "editor-list.json")
        with open(path, "w", encoding="utf-8") as f:
            f.write(text)
        result = subprocess.run([sys.executable, "-I", PLAN, path, *args], capture_output=True, text=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        return [line.split("\t") for line in result.stdout.splitlines()], result.stderr

    def test_reads_the_stream_test_list_writes(self):
        # `test list --format json` writes one object per test.
        lines, _ = self.plan("\n".join(json.dumps(t) for t in TESTS) + "\n", "--parity")
        self.assertEqual(lines, [["run", "first", "Category", "Uncategorized"],
                                 ["run", "last", "Category", "PhysicsReplay"],
                                 ["skip", "PhysicsReplayTests.BakedPilotLevelsMatchBytes"],
                                 ["skip", "PhysicsReplayTests.Strict"]])

    def test_reads_an_array(self):
        lines, _ = self.plan(json.dumps(TESTS))
        self.assertEqual(len([line for line in lines if line[0] == "run"]), 3)

    def test_verify(self):
        statuses = os.path.join(self.root, "editor.json")
        with open(statuses, "w", encoding="utf-8") as f:
            f.write("\n".join(json.dumps(x) for x in RAN_WITH_PARITY) + "\n")
        listing = os.path.join(self.root, "list.json")
        with open(listing, "w", encoding="utf-8") as f:
            f.write("\n".join(json.dumps(t) for t in TESTS))
        ok = subprocess.run([sys.executable, "-I", PLAN, "--verify", listing, "--parity", statuses],
                            capture_output=True, text=True, timeout=30)
        self.assertEqual((ok.returncode, ok.stdout), (0, ""), ok.stderr)
        allowed = subprocess.run([sys.executable, "-I", PLAN, "--verify", listing, "--parity", statuses,
                                  "--allow-not-passed", "Other.Name"], capture_output=True, text=True, timeout=30)
        self.assertEqual((allowed.returncode, allowed.stdout), (0, ""), allowed.stderr)
        bad = subprocess.run([sys.executable, "-I", PLAN, "--verify", listing, statuses],
                             capture_output=True, text=True, timeout=30)
        self.assertEqual(bad.returncode, 1)
        self.assertIn("planned but not run", bad.stdout)

    def test_a_fixture_with_explicit_resolves_its_tests(self):
        # GPT's review of #352: test list reports [Explicit] from a test's
        # own run state only; a run also leaves out the tests of a fixture
        # whose class has it, which verify then found "planned but not run".
        listing = os.path.join(self.root, "list.json")
        tests = [test("RiseAndSwine.Tests.Quick.A"), test("RiseAndSwine.Tests.Slow.A"),
                 test('RiseAndSwine.Tests.Slow.Case("x")'), test("RiseAndSwine.Tests.SlowOther.A"),
                 test("RiseAndSwine.Tests.Quick.Long"), test("RiseAndSwine.Tests.Quick.LongerName"),
                 test("RiseAndSwine.Tests.Quick.Marked", explicit=True)]
        with open(listing, "w", encoding="utf-8") as f:
            f.write("\n".join(json.dumps(t) for t in tests))
        names = os.path.join(self.root, "explicit.txt")
        # The exact names the Editor gives (explicit-tests.eval): every test
        # of the Slow fixture, and one method. A name only matches itself.
        with open(names, "w", encoding="utf-8") as f:
            f.write('RiseAndSwine.Tests\tRiseAndSwine.Tests.Slow.A\nRiseAndSwine.Tests\tRiseAndSwine.Tests.Slow.Case("x")\n'
                    'RiseAndSwine.Tests\tRiseAndSwine.Tests.Quick.Long\n\n')
        result = subprocess.run([sys.executable, "-I", PLAN, "--resolve", listing, names],
                                capture_output=True, text=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        explicit = {t["FullName"]: t["Explicit"] for t in test_plan.read_tests(result.stdout)}
        self.assertEqual(explicit, {
            "RiseAndSwine.Tests.Quick.A": False,
            "RiseAndSwine.Tests.Slow.A": True,
            'RiseAndSwine.Tests.Slow.Case("x")': True,
            "RiseAndSwine.Tests.SlowOther.A": False,
            "RiseAndSwine.Tests.Quick.Long": True,
            "RiseAndSwine.Tests.Quick.LongerName": False,
            "RiseAndSwine.Tests.Quick.Marked": True,
        })
        # What a run of the resolved list leaves out is not expected.
        resolved = os.path.join(self.root, "resolved.json")
        with open(resolved, "w", encoding="utf-8") as f:
            f.write(result.stdout)
        statuses = os.path.join(self.root, "ran.json")
        with open(statuses, "w", encoding="utf-8") as f:
            f.write(json.dumps({"status": "completed", "results": [
                {"fullName": "RiseAndSwine.Tests.Quick.A", "status": "Passed"},
                {"fullName": "RiseAndSwine.Tests.SlowOther.A", "status": "Passed"},
                {"fullName": "RiseAndSwine.Tests.Quick.LongerName", "status": "Passed"}]}))
        for listed, code in ((resolved, 0), (listing, 1)):
            with self.subTest(listed=listed):
                check = subprocess.run([sys.executable, "-I", PLAN, "--verify", listed, statuses],
                                       capture_output=True, text=True, timeout=30)
                self.assertEqual(check.returncode, code, check.stdout)

    @staticmethod
    def answer(text):
        return "rs-explicit:" + text.encode("utf-8").hex().upper() + ":rs-explicit-end"

    def read_answer(self, output):
        return subprocess.run([sys.executable, "-I", PLAN, "--explicit-answer"], input=output,
                              capture_output=True, text=True, timeout=30)

    def resolve(self, tests, names):
        listing = os.path.join(self.root, "list.json")
        with open(listing, "w", encoding="utf-8") as f:
            f.write("\n".join(json.dumps(t) for t in tests))
        path = os.path.join(self.root, "explicit.txt")
        with open(path, "w", encoding="utf-8") as f:
            f.write("".join("%s\t%s\n" % name for name in names))
        return subprocess.run([sys.executable, "-I", PLAN, "--resolve", listing, path],
                              capture_output=True, text=True, timeout=30)

    def test_a_name_marks_its_own_assemblys_test_only(self):
        # DeepSeek's review of #354: the same full name in another assembly,
        # or the other test mode, is another test.
        tests = [test("Shared.Name", assembly="Editor.Tests"), test("Shared.Name", assembly="Play.Tests"),
                 test("Other.Test", assembly="Play.Tests")]
        result = self.resolve(tests, [("Play.Tests", "Shared.Name")])
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual([t["Explicit"] for t in test_plan.read_tests(result.stdout)], [False, True, False])

    def test_names_that_would_leave_a_group_with_nothing_to_run_fail(self):
        # DeepSeek's review of #354: a group the names empty would be left out
        # whole and the check would still pass.
        tests = [test("A.One", "Slow", assembly="Editor.Tests"), test("A.Two", "Slow", assembly="Editor.Tests"),
                 test("A.Three", assembly="Editor.Tests"), test("B.Only", assembly="Other.Tests"),
                 test("B.Marked", assembly="Other.Tests", explicit=True)]
        for names, emptied in (([("Editor.Tests", "A.One"), ("Editor.Tests", "A.Two")], "category Slow"),
                               ([("Other.Tests", "B.Only")], "assembly Other.Tests")):
            with self.subTest(emptied=emptied):
                result = self.resolve(tests, names)
                self.assertEqual(result.returncode, 1, result.stdout)
                self.assertIn("leave no test to run in %s" % emptied, result.stderr)
        # A group with a test left to run is fine, and so is one that had
        # nothing to run before (all its tests [Explicit] in the list).
        result = self.resolve(tests, [("Editor.Tests", "A.One")])
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_a_complete_answer_gives_its_names_however_it_is_quoted(self):
        text = 'test\tA\tA.B\ntest\tA\tA.C(1, "x")\nwarning\tBroken.Tests: could not load\nend\t2'
        for output in (self.answer(text) + "\n",
                       json.dumps({"success": True, "data": {"result": self.answer(text)}}),
                       "Compiling...\n\"" + self.answer(text) + "\"\n"):
            with self.subTest(output=output[:30]):
                result = self.read_answer(output)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(result.stdout.splitlines(), ["A\tA.B", 'A\tA.C(1, "x")'])
                self.assertIn("could not read Broken.Tests: could not load", result.stderr)

    def test_a_warning_over_several_lines_does_not_fail_the_answer(self):
        # DeepSeek's review of #354: an exception message with line breaks
        # failed the answer, and so every check. The eval now writes it on
        # one line; the reader takes the rest of one as the warning's.
        text = "warning\tBroken.Tests: could not load\n  at Some.Method()\n\ntest\tA\tA.B\nend\t1"
        result = self.read_answer(self.answer(text))
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout.splitlines(), ["A\tA.B"])
        self.assertIn("could not load   at Some.Method()", result.stderr)
        # Not after a test line: that is no warning to continue.
        result = self.read_answer(self.answer("test\tA\tA.B\n  at Some.Method()\nend\t1"))
        self.assertEqual(result.returncode, 1)
        self.assertIn("unknown answer line", result.stderr)

    def test_an_answer_with_no_tests_is_complete(self):
        result = self.read_answer(self.answer("end\t0"))
        self.assertEqual((result.returncode, result.stdout), (0, ""), result.stderr)

    def test_an_incomplete_answer_fails(self):
        # DeepSeek's review of #354: a cut-off answer read as a shorter list.
        for text, why in (("test\tA\tA.B\ntest\tA\tA.C", "no end line"),
                          ("test\tA\tA.B\nend\t2", "names 1 tests but its end line says 2"),
                          ("test\tA\tA.B\nend\t1\ntest\tA\tA.C", "goes on after its end line"),
                          ("test\tA.B\nend\t1", "without an assembly and a name")):
            with self.subTest(why=why):
                result = self.read_answer(self.answer(text))
                self.assertEqual(result.returncode, 1)
                self.assertIn(why, result.stderr)
        result = self.read_answer("explicit:A.B;A.C")
        self.assertEqual(result.returncode, 1)
        self.assertIn("no answer", result.stderr)

    def test_an_unreadable_list_runs_everything(self):
        # Never fewer tests than one unfiltered request runs.
        lines, stderr = self.plan("not json", "--parity")
        self.assertEqual(lines, [["run", "first", "-", "-"]])
        self.assertIn("cannot read", stderr)


if __name__ == "__main__":
    unittest.main()
