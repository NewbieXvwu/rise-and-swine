"""Tests of tools/ci/reload_flake.py: which failed test runs the local Unity
check runs once more. The log pieces are cut from the integration Editor's
log of 12-11, when PhysicsReplayTests.BakedLevelsMatchBytes failed with
"Errors occurred during domain reload." (local-check-518.log)."""

import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT = os.path.join(HERE, "reload_flake.py")
sys.path.insert(0, HERE)

import reload_flake  # noqa: E402

MESSAGE = "Errors occurred during domain reload."
PARITY = "PhysicsReplayTests.BakedLevelsMatchBytes"

RELOAD_START = """Reloading assemblies for play mode.
Reloading assemblies after forced synchronous recompile.
Begin MonoManager ReloadAssembly
"""

# BasePipelineServer.HandleRequests logging the ThreadAbortException of its
# listener's accept, as on 12-11.
PIPELINE_ACCEPT_ERROR = """Pipeline Server stopped
System.Threading.ThreadAbortException: Thread was being aborted.
  at System.Threading.Tasks.TaskFactory`1[TResult].FromAsyncCoreLogic (System.IAsyncResult iar) [0x00026] in <e3cffdd8459346e38ced10911ce25f04>:0
  at Unity.Pipeline.BasePipelineServer.HandleRequests () [0x00026] in ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs:675
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.StackTraceUtility:ExtractStackTrace () (at /Users/bokken/build/output/unity/unity/Runtime/Export/Scripting/StackTrace.cs:23)
UnityEngine.DebugLogHandler:Internal_Log (UnityEngine.LogType,UnityEngine.LogOption,string,UnityEngine.Object)
UnityEngine.DebugLogHandler:LogFormat (UnityEngine.LogType,UnityEngine.Object,string,object[])
UnityEngine.Logger:Log (UnityEngine.LogType,object)
UnityEngine.Debug:LogError (object)
Unity.Pipeline.BasePipelineServer/<HandleRequests>d__103:MoveNext () (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs:697)
System.Threading._ThreadPoolWaitCallback:PerformWaitCallback ()

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs Line: 697)

"""

# The Play mode start of a ModLoader Play test, which expects this error and
# sets LogAssert.ignoreFailingMessages for it.
GAME_ERROR = """[ModLoader] Active profile format 99 requires updating the game (supported format: 1).
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.Logger:Log (UnityEngine.LogType,object)
UnityEngine.Debug:LogError (object)
RiseAndSwine.ModLoader.UnityModLog:LogError (string,string) (at Assets/Scripts/ModLoader/ModDiscovery.cs:41)

(Filename: Assets/Scripts/ModLoader/ModDiscovery.cs Line: 41)

"""

# Pipeline's start of a run, the first line of a request's log: a plain
# Debug.Log, not an error.
GAME_LOG = """[TestResultCollector] Run started: 447 test(s)
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.Logger:Log (UnityEngine.LogType,object)
UnityEngine.Debug:Log (object)
Unity.Pipeline.Editor.Testing.TestResultCollector:RunStarted (UnityEditor.TestTools.TestRunner.Api.ITestAdaptor) (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/TestResultCollector.cs:58)

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/TestResultCollector.cs Line: 58)

"""

RELOAD_END = """Scripting: successfully reloaded assembly
Domain Reload Profiling: 2823ms
			LogAssemblyErrors (12ms)
Loaded scene 'Temp/__Backupscenes/0.backup'
[PipelineTestRunner] Reattaching result collector after domain reload
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.Debug:Log (object)
Unity.Pipeline.Editor.Testing.PipelineTestRunner:CheckForPendingTests () (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/PipelineTestRunner.cs:473)

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/PipelineTestRunner.cs Line: 473)

"""

RUN_END = """[TestResultCollector] Run finished: 1 total, 0 passed, 1 failed
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.Debug:Log (object)
Unity.Pipeline.Editor.Testing.TestResultCollector:RunFinished (UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor) (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/TestResultCollector.cs:110)

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/TestResultCollector.cs Line: 110)

"""

# A test's own error after its Play mode has started: the reload is over.
TEST_ERROR = """Something the test logged
UnityEngine.Debug:LogError (object)
SomeTest:Run () (at Assets/Tests/SomeTest.cs:12)

(Filename: Assets/Tests/SomeTest.cs Line: 12)

"""

# A native error: no managed stack, so no (Filename: ...) line.
NATIVE_ERROR = "Release of invalid GC handle. The handle is from a previous domain. The release operation is skipped.\n"

# What the Test Framework logs when a test sets LogAssert.ignoreFailingMessages.
IGNORE_FAILING = "\nIgnoreFailingMessages:true\n"

# A plain Debug.Log of Pipeline's server: not an error.
PIPELINE_LOG = """Pipeline Server started on port 51234
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.Debug:Log (object)
Unity.Pipeline.BasePipelineServer:Start () (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs:120)

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs Line: 120)

"""


def reload(*parts):
    return RELOAD_START + "".join(parts) + RELOAD_END


def run(*parts):
    """One test request's log: the Pipeline's run start and end around it."""
    return GAME_LOG + "".join(parts) + RUN_END


def status(*results, state="completed"):
    return {
        "status": state,
        "summary": {"total": len(results), "failed": sum(1 for r in results if r["status"] == "Failed")},
        "results": list(results),
    }


def failed(name, message=MESSAGE):
    return {"fullName": name, "status": "Failed", "message": message, "stackTrace": None}


def passed(name):
    return {"fullName": name, "status": "Passed"}


def skipped(name):
    return {"fullName": name, "status": "Skipped"}


class JudgeTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp(prefix="rs-reload-flake-test-")
        self.addCleanup(shutil.rmtree, self.root)
        self.log = os.path.join(self.root, "int-editor.log")

    def judge(self, run_status, log, before=""):
        """Judges a run that logged `log` after an Editor log that held
        `before` when it was requested."""
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(before)
        log_mark = reload_flake.mark(self.log)
        with open(self.log, "a", encoding="utf-8") as f:
            f.write(log)
        return reload_flake.judge(run_status, self.log, log_mark)

    def test_the_12_11_failure_is_retried(self):
        may, why = self.judge(status(failed(PARITY)), run(reload(), reload(PIPELINE_ACCEPT_ERROR), reload()))
        self.assertTrue(may, why)
        self.assertIn("BasePipelineServer.cs:697", why)
        self.assertIn(PARITY, why)

    def test_the_log_line_is_counted_from_the_start_of_the_log(self):
        before = "line\n" * 10
        may, why = self.judge(status(failed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR)), before)
        self.assertTrue(may, why)
        line = 10 + GAME_LOG.count("\n") + RELOAD_START.count("\n") + PIPELINE_ACCEPT_ERROR.count("\n") - 1
        self.assertIn("(log line %d)" % line, why)

    def test_the_reviewers_case_another_tests_pipeline_reload_does_not_excuse_a_game_error(self):
        # A's own reload logged a game error and A failed; B's reload, in the
        # same request, was Pipeline's alone and B passed (it ignores failing
        # messages). The log does not say which reload was A's.
        for log in (run(reload(GAME_ERROR), reload(PIPELINE_ACCEPT_ERROR)),
                    run(reload(PIPELINE_ACCEPT_ERROR), reload(GAME_ERROR))):
            may, why = self.judge(status(failed("A"), passed("B")), log)
            self.assertFalse(may)
            self.assertIn("ran 2 tests and reloaded the domain 2 times", why)
        # Nor when every reload is clean but one: A's reload is not known.
        may, why = self.judge(status(failed("A"), passed("B")), run(reload(), reload(PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)

    def test_a_request_of_several_tests_that_reloaded_once_is_retried(self):
        # Only the failed test can have entered Play mode.
        may, why = self.judge(status(failed("A"), passed("B"), passed("C")), run(reload(PIPELINE_ACCEPT_ERROR)))
        self.assertTrue(may, why)

    def test_skipped_tests_did_not_run(self):
        may, why = self.judge(status(failed(PARITY), skipped("B")), run(reload(), reload(PIPELINE_ACCEPT_ERROR)))
        self.assertTrue(may, why)

    def test_errors_before_the_reload_count_as_the_reload_s(self):
        # The Test Framework counts errors from the test's yield, before
        # Unity says it reloads, so whatever was logged since the last
        # reload (or the run's start) counts.
        may, why = self.judge(status(failed("A"), passed("B")), run(GAME_ERROR, reload(PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)
        self.assertIn("ModDiscovery.cs:41", why)
        may, why = self.judge(status(failed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR), TEST_ERROR, reload()))
        self.assertFalse(may)
        self.assertIn("SomeTest.cs:12", why)

    def test_an_error_after_the_last_reload_is_not_a_reload_s(self):
        may, why = self.judge(status(failed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR), TEST_ERROR))
        self.assertTrue(may, why)
        # Nor is Pipeline's own error there one.
        may, why = self.judge(status(failed(PARITY)), run(reload(), PIPELINE_ACCEPT_ERROR))
        self.assertFalse(may)
        self.assertIn("logged no error", why)

    def test_a_reload_with_an_error_of_the_game_as_well_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR, GAME_ERROR)))
        self.assertFalse(may)
        self.assertIn("ModDiscovery.cs:41", why)

    def test_a_native_error_in_the_reload_is_not_retried(self):
        # No managed stack: only its words say it is an error.
        may, why = self.judge(status(failed(PARITY)), run(reload(NATIVE_ERROR, PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)
        self.assertIn("Release of invalid GC handle", why)
        # Right before Pipeline's exception, with no line between.
        joined = PIPELINE_ACCEPT_ERROR.replace("Pipeline Server stopped\n", "Pipeline Server stopped\n" + NATIVE_ERROR)
        may, why = self.judge(status(failed(PARITY)), run(reload(joined)))
        self.assertFalse(may)
        self.assertIn("Release of invalid GC handle", why)
        for line in ("Assertion failed on expression: 'm_Handle'\n", "Curl error 35: Cert verify failed.\n",
                     "Fatal error in GC\n", "Crash!!!\n"):
            may, why = self.judge(status(failed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR, line)))
            self.assertFalse(may, line)

    def test_lines_every_reload_logs_are_not_errors(self):
        may, why = self.judge(status(failed(PARITY)), run(reload(IGNORE_FAILING, PIPELINE_ACCEPT_ERROR)))
        self.assertTrue(may, why)

    def test_a_reload_that_never_ended_is_not_retried(self):
        # Its section ends at the next reload, which does not swallow the
        # errors after it either.
        may, why = self.judge(status(failed(PARITY)),
                              run(RELOAD_START, PIPELINE_ACCEPT_ERROR, reload(), TEST_ERROR))
        self.assertFalse(may)
        self.assertIn("did not end", why)
        may, why = self.judge(status(failed(PARITY)), run(RELOAD_START, PIPELINE_ACCEPT_ERROR, TEST_ERROR))
        self.assertFalse(may)
        self.assertIn("did not end", why)

    def test_the_reviewers_boundary_the_previous_requests_teardown_does_not_count(self):
        # The mark is taken before the request, and the previous request's
        # last reload may still be logged after it: only what follows this
        # run's own start counts.
        may, why = self.judge(status(failed(PARITY)), reload(PIPELINE_ACCEPT_ERROR) + run(reload()),
                              before=run(reload()))
        self.assertFalse(may)
        self.assertIn("logged no error", why)

    def test_a_log_without_the_run_s_start_or_end_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY)), reload(PIPELINE_ACCEPT_ERROR))
        self.assertFalse(may)
        self.assertIn("Run started", why)
        may, why = self.judge(status(failed(PARITY)), GAME_LOG + reload(PIPELINE_ACCEPT_ERROR))
        self.assertFalse(may)
        self.assertIn("Run finished", why)

    def test_a_pipeline_error_before_the_request_does_not_count(self):
        may, why = self.judge(status(failed(PARITY)), run(reload()), before=run(reload(PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)
        self.assertIn("not retried", why)

    def test_a_reload_without_a_pipeline_error_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY)), run(reload(), reload(PIPELINE_LOG)))
        self.assertFalse(may)
        self.assertIn("logged no error", why)

    def test_more_than_one_test_failing_with_the_message_is_not_retried(self):
        may, why = self.judge(status(failed("A"), failed("B")),
                              run(reload(PIPELINE_ACCEPT_ERROR), reload(PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)
        self.assertIn("more than one test", why)

    def test_another_failure_in_the_run_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY), failed("Other", "Expected 1 but was 2")),
                              run(reload(PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)
        self.assertIn("Other failed otherwise", why)

    def test_another_message_is_not_retried_and_says_nothing(self):
        for message in ("Errors occurred during domain reload", "Expected 1 but was 2", None):
            may, why = self.judge(status(failed(PARITY, message)), run(reload(PIPELINE_ACCEPT_ERROR)))
            self.assertFalse(may)
            self.assertEqual(why, "")

    def test_a_run_that_did_not_complete_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY), state="timed out"), run(reload(PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)
        self.assertIn("did not complete", why)

    def test_a_passing_run_is_not_retried(self):
        self.assertEqual(self.judge(status(passed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR))), (False, ""))

    def test_a_log_that_is_not_the_marked_file_is_not_read(self):
        before = run(reload())
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(before)
        log_mark = reload_flake.mark(self.log)
        # A new Editor: the old log renamed away (editor_reset.py), a new one
        # longer than the mark's offset, holding a run of its own.
        os.replace(self.log, self.log + ".prev")
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(run(reload(PIPELINE_ACCEPT_ERROR)) * 3)
        may, why = reload_flake.judge(status(failed(PARITY)), self.log, log_mark)
        self.assertFalse(may)
        self.assertIn("not the file it was", why)

    def test_a_log_rewritten_in_place_is_not_read(self):
        with open(self.log, "w", encoding="utf-8") as f:
            f.write("Date: 1\n" + run(reload()))
        log_mark = reload_flake.mark(self.log)
        with open(self.log, "w", encoding="utf-8") as f:
            f.write("Date: 2\n" + run(reload()) + run(reload(PIPELINE_ACCEPT_ERROR)))
        may, why = reload_flake.judge(status(failed(PARITY)), self.log, log_mark)
        self.assertFalse(may)
        self.assertIn("not the file it was", why)

    def test_a_log_shorter_than_the_mark_is_not_read(self):
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(run(reload()) * 2)
        log_mark = reload_flake.mark(self.log)
        with open(self.log, "r+", encoding="utf-8") as f:
            f.truncate(10)
        may, why = reload_flake.judge(status(failed(PARITY)), self.log, log_mark)
        self.assertFalse(may)
        self.assertIn("not the file it was", why)

    def test_no_log_when_requested_is_not_read(self):
        log_mark = reload_flake.mark(self.log)
        self.assertEqual(log_mark, "none")
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(run(reload(PIPELINE_ACCEPT_ERROR)))
        may, why = reload_flake.judge(status(failed(PARITY)), self.log, log_mark)
        self.assertFalse(may)
        self.assertIn("no Editor log", why)
        may, why = reload_flake.judge(status(failed(PARITY)), self.log, "12")
        self.assertFalse(may)
        self.assertIn("not one reload_flake.py makes", why)


class CommandLineTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root)
        self.log = os.path.join(self.root, "int-editor.log")
        self.status = os.path.join(self.root, "status.json")

    def run_script(self, *args):
        return subprocess.run([sys.executable, "-I", SCRIPT, *args], capture_output=True, text=True, timeout=60)

    def write(self, log, run_status, before=""):
        """Writes `before` to the log, marks it, appends `log`; returns the mark."""
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(before)
        result = self.run_script("mark", self.log)
        self.assertEqual(result.returncode, 0, result.stderr)
        with open(self.log, "a", encoding="utf-8") as f:
            f.write(log)
        with open(self.status, "w", encoding="utf-8") as f:
            json.dump(run_status, f)
        return result.stdout.strip()

    def test_a_retry_exits_0_and_says_why(self):
        log_mark = self.write(run(reload(PIPELINE_ACCEPT_ERROR)), status(failed(PARITY)), before=run(reload()))
        result = self.run_script("judge", self.log, log_mark, self.status)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("BasePipelineServer.cs:697", result.stdout)

    def test_no_retry_exits_1(self):
        log_mark = self.write(run(reload(GAME_ERROR)), status(failed(PARITY)))
        result = self.run_script("judge", self.log, log_mark, self.status)
        self.assertEqual(result.returncode, 1)
        self.assertIn("not retried", result.stdout)

    def test_a_missing_log_is_marked_none_and_no_retry(self):
        missing = os.path.join(self.root, "none.log")
        self.assertEqual(self.run_script("mark", missing).stdout.strip(), "none")
        self.write("", status(failed(PARITY)))
        result = self.run_script("judge", missing, "none", self.status)
        self.assertEqual(result.returncode, 1)

    def test_a_status_that_is_not_json_is_no_retry(self):
        log_mark = self.write(run(reload(PIPELINE_ACCEPT_ERROR)), {})
        with open(self.status, "w", encoding="utf-8") as f:
            f.write("not json")
        self.assertEqual(self.run_script("judge", self.log, log_mark, self.status).returncode, 1)

    def test_bad_arguments_exit_2(self):
        self.assertEqual(self.run_script(self.log, "0", self.status).returncode, 2)
        self.assertEqual(self.run_script("judge", self.log).returncode, 2)
        self.assertEqual(self.run_script("mark").returncode, 2)


if __name__ == "__main__":
    unittest.main()
