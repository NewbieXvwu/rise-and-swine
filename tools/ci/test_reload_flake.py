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

# A plain Debug.Log from the game: not an error.
GAME_LOG = """[TestResultCollector] Run started: 447 test(s)
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.Logger:Log (UnityEngine.LogType,object)
UnityEngine.Debug:Log (object)
Unity.Pipeline.Editor.Testing.TestResultCollector:RunStarted (UnityEditor.TestTools.TestRunner.Api.ITestAdaptor) (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/TestResultCollector.cs:58)

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/TestResultCollector.cs Line: 58)

"""

RELOAD_END = """Scripting: successfully reloaded assembly
Domain Reload Profiling: 2823ms
Loaded scene 'Temp/__Backupscenes/0.backup'
[PipelineTestRunner] Reattaching result collector after domain reload
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.Debug:Log (object)
Unity.Pipeline.Editor.Testing.PipelineTestRunner:CheckForPendingTests () (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/PipelineTestRunner.cs:473)

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Editor/Testing/PipelineTestRunner.cs Line: 473)

"""

# A test's own error after its Play mode has started: the reload is over.
TEST_ERROR = """Something the test logged
UnityEngine.Debug:LogError (object)
SomeTest:Run () (at Assets/Tests/SomeTest.cs:12)

(Filename: Assets/Tests/SomeTest.cs Line: 12)

"""


def reload(*parts):
    return RELOAD_START + "".join(parts) + RELOAD_END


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


class JudgeTests(unittest.TestCase):
    def judge(self, run_status, log, before=""):
        data = (before + log).encode("utf-8")
        return reload_flake.judge(run_status, data, len(before.encode("utf-8")))

    def test_the_12_11_failure_is_retried(self):
        may, why = self.judge(status(failed(PARITY)), reload() + reload(PIPELINE_ACCEPT_ERROR) + reload())
        self.assertTrue(may, why)
        self.assertIn("BasePipelineServer.cs:697", why)
        self.assertIn(PARITY, why)

    def test_the_log_line_is_counted_from_the_start_of_the_log(self):
        before = "line\n" * 10
        may, why = self.judge(status(failed(PARITY)), reload(PIPELINE_ACCEPT_ERROR), before)
        self.assertTrue(may, why)
        self.assertIn("(log line %d)" % (10 + RELOAD_START.count("\n") + PIPELINE_ACCEPT_ERROR.count("\n") - 1), why)

    def test_a_pipeline_error_before_the_request_does_not_count(self):
        may, why = self.judge(status(failed(PARITY)), reload(), before=reload(PIPELINE_ACCEPT_ERROR))
        self.assertFalse(may)
        self.assertIn("not retried", why)

    def test_a_reload_with_an_error_of_the_game_as_well_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY)), reload(PIPELINE_ACCEPT_ERROR, GAME_ERROR))
        self.assertFalse(may)
        self.assertIn("ModDiscovery.cs:41", why)

    def test_errors_of_other_reloads_do_not_stop_the_retry(self):
        # The ModLoader Play tests expect theirs (ignoreFailingMessages).
        may, why = self.judge(status(failed(PARITY), passed("ModLoaderSessionPlayTests.X")),
                              reload(GAME_ERROR) + reload(PIPELINE_ACCEPT_ERROR) + TEST_ERROR)
        self.assertTrue(may, why)

    def test_a_reload_without_a_pipeline_error_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY)), reload(GAME_ERROR) + reload(GAME_LOG))
        self.assertFalse(may)
        self.assertIn("only 0 domain reload(s)", why)

    def test_a_plain_log_of_the_pipeline_is_not_an_error(self):
        may, _ = self.judge(status(failed(PARITY)), reload(GAME_LOG))
        self.assertFalse(may)

    def test_an_error_after_the_reload_ended_is_not_the_reload_s(self):
        # Pipeline's own error after the test resumed does not count as one
        # of a reload, and does not spoil the reload before it either.
        may, _ = self.judge(status(failed(PARITY)), reload() + PIPELINE_ACCEPT_ERROR)
        self.assertFalse(may)
        may, why = self.judge(status(failed(PARITY)), reload(PIPELINE_ACCEPT_ERROR) + TEST_ERROR)
        self.assertTrue(may, why)

    def test_each_failed_test_needs_a_reload_of_its_own(self):
        two = status(failed("A"), failed("B"))
        may, why = self.judge(two, reload(PIPELINE_ACCEPT_ERROR) + reload())
        self.assertFalse(may)
        self.assertIn("only 1 domain reload(s)", why)
        may, why = self.judge(two, reload(PIPELINE_ACCEPT_ERROR) + reload(PIPELINE_ACCEPT_ERROR))
        self.assertTrue(may, why)

    def test_another_failure_in_the_run_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY), failed("Other", "Expected 1 but was 2")), reload(PIPELINE_ACCEPT_ERROR))
        self.assertFalse(may)
        self.assertIn("Other failed otherwise", why)

    def test_another_message_is_not_retried_and_says_nothing(self):
        for message in ("Errors occurred during domain reload", "Expected 1 but was 2", None):
            may, why = self.judge(status(failed(PARITY, message)), reload(PIPELINE_ACCEPT_ERROR))
            self.assertFalse(may)
            self.assertEqual(why, "")

    def test_a_run_that_did_not_complete_is_not_retried(self):
        may, why = self.judge(status(failed(PARITY), state="timed out"), reload(PIPELINE_ACCEPT_ERROR))
        self.assertFalse(may)
        self.assertIn("did not complete", why)

    def test_a_passing_run_is_not_retried(self):
        self.assertEqual(self.judge(status(passed(PARITY)), reload(PIPELINE_ACCEPT_ERROR)), (False, ""))

    def test_a_log_shorter_than_the_offset_is_not_read(self):
        may, why = reload_flake.judge(status(failed(PARITY)), reload(PIPELINE_ACCEPT_ERROR).encode(), 10 ** 9)
        self.assertFalse(may)
        self.assertIn("shorter", why)


class CommandLineTests(unittest.TestCase):
    def setUp(self):
        self.root = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.root)
        self.log = os.path.join(self.root, "int-editor.log")
        self.status = os.path.join(self.root, "status.json")

    def run_script(self, *args):
        return subprocess.run([sys.executable, "-I", SCRIPT, *args], capture_output=True, text=True, timeout=60)

    def write(self, log, run_status):
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(log)
        with open(self.status, "w", encoding="utf-8") as f:
            json.dump(run_status, f)

    def test_a_retry_exits_0_and_says_why(self):
        self.write(reload(PIPELINE_ACCEPT_ERROR), status(failed(PARITY)))
        result = self.run_script(self.log, "0", self.status)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("BasePipelineServer.cs:697", result.stdout)

    def test_no_retry_exits_1(self):
        self.write(reload(GAME_ERROR), status(failed(PARITY)))
        result = self.run_script(self.log, "0", self.status)
        self.assertEqual(result.returncode, 1)
        self.assertIn("not retried", result.stdout)

    def test_a_missing_log_is_no_retry(self):
        self.write("", status(failed(PARITY)))
        result = self.run_script(os.path.join(self.root, "none.log"), "0", self.status)
        self.assertEqual(result.returncode, 1)

    def test_a_status_that_is_not_json_is_no_retry(self):
        self.write(reload(PIPELINE_ACCEPT_ERROR), {})
        with open(self.status, "w", encoding="utf-8") as f:
            f.write("not json")
        self.assertEqual(self.run_script(self.log, "0", self.status).returncode, 1)

    def test_bad_arguments_exit_2(self):
        self.assertEqual(self.run_script(self.log, "x", self.status).returncode, 2)
        self.assertEqual(self.run_script(self.log).returncode, 2)


if __name__ == "__main__":
    unittest.main()
