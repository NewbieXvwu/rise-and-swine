"""Tests of tools/ci/reload_flake.py: which failed test runs the local Unity
check runs once more. The log pieces are the integration Editor's own, of
12-11 (test_reload_flake.log says where each is from), put together as the
full baked level parity check logs its Play sessions."""

import hashlib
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


def read_pieces():
    pieces = {}
    name = None
    with open(os.path.join(HERE, "test_reload_flake.log"), encoding="utf-8") as f:
        for line in f:
            if line.startswith("=== "):
                name = line.split()[1]
                pieces[name] = ""
            elif name is not None:
                pieces[name] += line
    return pieces


PIECES = read_pieces()
RUN_START = PIECES["RUN_START"]
FIRST_GAP = PIECES["FIRST_GAP"]
RELOAD_HEAD = PIECES["RELOAD_HEAD"]
RELOAD_TAIL = PIECES["RELOAD_TAIL"]
SESSION = PIECES["SESSION_START"] + PIECES["SESSION_END"]
EXIT = PIECES["EXIT"]
CURL = PIECES["CURL"]
GAP = PIECES["GAP"]
RUN_END = PIECES["RUN_END"]
GAME_ERROR = PIECES["GAME_ERROR"]
EXEC_ERRORS = PIECES["EXEC_ERRORS"]

# BasePipelineServer.HandleRequests logging the ThreadAbortException of its
# listener's accept, as the note quotes it from the failure of 12-11 02:36
# (that log has been rotated away since).
PIPELINE_ACCEPT_ERROR = """System.Threading.ThreadAbortException: Thread was being aborted.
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

# The review of #545: errors in shapes a list of error words or frames would
# miss. Each must stop the retry wherever it is in the window.
LOG_ERROR_FORMAT = """Level 'episode_1/level_01' has no data
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.StackTraceUtility:ExtractStackTrace () (at /Users/bokken/build/output/unity/unity/Runtime/Export/Scripting/StackTrace.cs:23)
UnityEngine.DebugLogHandler:Internal_Log (UnityEngine.LogType,UnityEngine.LogOption,string,UnityEngine.Object)
UnityEngine.DebugLogHandler:LogFormat (UnityEngine.LogType,UnityEngine.Object,string,object[])
UnityEngine.Logger:LogFormat (UnityEngine.LogType,string,object[])
UnityEngine.Debug:LogErrorFormat (string,object[])
RiseAndSwine.Levels.LevelLoader:Load () (at Assets/Scripts/Game/Levels/LevelLoader.cs:120)

(Filename: Assets/Scripts/Game/Levels/LevelLoader.cs Line: 120)

"""
# Debug.LogFormat(LogType.Error, LogOption.NoStacktrace, ...): one line.
NO_STACKTRACE_ERROR = "Contraption could not be restored\n"
NATIVE_ERRORS = (
    "Stack overflow.\n",
    "Out of memory.\n",
    "Unable to load DLL 'libsteam_api': The specified module could not be found.\n",
    "The referenced script on this Behaviour is missing!\n",
    "Release of invalid GC handle. The handle is from a previous domain. The release operation is skipped.\n",
)
# An error of BasePipelineServer's that is not its server stopping.
TEST_STATUS_ERROR = """HandleTestStatusRequest failed: Object reference not set to an instance of an object
UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)
UnityEngine.StackTraceUtility:ExtractStackTrace () (at /Users/bokken/build/output/unity/unity/Runtime/Export/Scripting/StackTrace.cs:23)
UnityEngine.DebugLogHandler:Internal_Log (UnityEngine.LogType,UnityEngine.LogOption,string,UnityEngine.Object)
UnityEngine.DebugLogHandler:LogFormat (UnityEngine.LogType,UnityEngine.Object,string,object[])
UnityEngine.Logger:Log (UnityEngine.LogType,object)
UnityEngine.Debug:LogError (object)
Unity.Pipeline.BasePipelineServer/<HandleTestStatusRequest>d__150:MoveNext () (at ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs:1906)
System.Threading._ThreadPoolWaitCallback:PerformWaitCallback ()

(Filename: ./Library/PackageCache/com.unity.pipeline@c0af79690db1/Runtime/Common/BasePipelineServer.cs Line: 1906)

"""


def reload(*errors, play_mode=True):
    """A domain reload: its errors are logged right after Pipeline stopped
    its server, as on 12-11."""
    head = RELOAD_HEAD if play_mode else RELOAD_HEAD.replace("Reloading assemblies for play mode.\n", "")
    return head + "".join(errors) + RELOAD_TAIL


def run(*reloads, gaps=None, tail=""):
    """The log of a request of the parity check: its run's start, then one
    Play session after another, each entered with the given reload; before
    every reload after the first the previous session ends with a Play mode
    exit and its gap (GAP when not given), then `tail` before the run's
    end."""
    text = RUN_START + FIRST_GAP + reloads[0]
    for n, each in enumerate(reloads[1:]):
        text += SESSION + (gaps[n] if gaps else EXIT + GAP) + each
    return text + tail + RUN_END


def status(*results, state="completed"):
    return {
        "status": state,
        "summary": {"total": len(results), "failed": sum(1 for r in results if r.get("status") == "Failed")},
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

    def assertRetried(self, log, run_status=None):
        may, why = self.judge(run_status or status(failed(PARITY)), log)
        self.assertTrue(may, why)
        return why

    def assertNotRetried(self, log, said, run_status=None):
        may, why = self.judge(run_status or status(failed(PARITY)), log)
        self.assertFalse(may, why)
        self.assertIn(said, why)
        return why

    def test_the_parity_check_failing_in_its_last_reload_is_retried(self):
        # 12-11: the parity check failed after Pipeline logged its server
        # stop error in a reload. The game's network check failed in an
        # earlier session's exit; only the last reload's window counts.
        why = self.assertRetried(run(reload(), reload(), reload(PIPELINE_ACCEPT_ERROR),
                                     gaps=[EXIT + CURL + GAP, EXIT + GAP]))
        self.assertIn("BasePipelineServer.cs:697", why)
        self.assertIn(PARITY, why)

    def test_the_exec_errors_are_server_stop_errors_too(self):
        why = self.assertRetried(run(reload(), reload(EXEC_ERRORS)))
        self.assertIn("BasePipelineServer.cs:2699, 869", why)

    def test_a_run_whose_only_reload_stopped_pipeline_with_an_error_is_retried(self):
        self.assertRetried(run(reload(PIPELINE_ACCEPT_ERROR)))

    def test_the_log_line_is_counted_from_the_start_of_the_log(self):
        before = "line\n" * 10
        may, why = self.judge(status(failed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR)), before)
        self.assertTrue(may, why)
        line = 11 + (RUN_START + FIRST_GAP + RELOAD_HEAD).count("\n")
        self.assertIn("log line %d)" % line, why)
        self.assertIn("log lines 11 to", why)

    def test_a_curl_error_after_the_last_play_mode_exit_is_not_retried(self):
        # The Test Framework takes the error count when the test yields
        # EnterPlayMode, and the log does not say when that was: anything
        # after the Play mode exit before the reload may be after it.
        self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR), gaps=[EXIT + CURL + GAP]), "Curl error 35")

    def test_the_reviewers_errors_are_not_retried_wherever_they_are_in_the_window(self):
        errors = (LOG_ERROR_FORMAT, NO_STACKTRACE_ERROR, TEST_STATUS_ERROR) + NATIVE_ERRORS
        for error in errors:
            first = error.splitlines()[0][:40]
            with self.subTest(error=first):
                # In the reload, next to Pipeline's error: before it, after it.
                self.assertNotRetried(run(reload(), reload(error, PIPELINE_ACCEPT_ERROR)), first)
                self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR, error)), first)
                # Between the Play mode exit and the reload.
                self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR), gaps=[EXIT + error + GAP]), first)
                # After the reload, before the run's end.
                self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR), tail=error), first)

    def test_a_native_error_right_before_pipelines_exception_is_not_taken_for_its_message(self):
        for error in NATIVE_ERRORS:
            with self.subTest(error=error):
                self.assertNotRetried(run(reload(error.rstrip("\n") + "\n" + PIPELINE_ACCEPT_ERROR)), error.strip()[:20])

    def test_a_game_error_in_the_window_is_not_retried(self):
        self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR, GAME_ERROR)), "[ModLoader] Active profile")
        self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR), tail=GAME_ERROR), "[ModLoader]")

    def test_a_server_error_of_another_exception_is_not_a_server_stop(self):
        other = PIPELINE_ACCEPT_ERROR.replace("System.Threading.ThreadAbortException: Thread was being aborted.",
                                              "System.NullReferenceException: Object reference not set to an instance "
                                              "of an object")
        self.assertNotRetried(run(reload(), reload(other)), "System.NullReferenceException")
        # Nor another line of the same server's.
        moved = PIPELINE_ACCEPT_ERROR.replace(".cs:697)", ".cs:701)").replace("Line: 697", "Line: 701")
        self.assertNotRetried(run(reload(), reload(moved)), "System.Threading.ThreadAbortException")

    def test_a_server_stop_error_only_counts_while_a_reload_stops_the_server(self):
        self.assertNotRetried(run(reload(), reload(), gaps=[EXIT + PIPELINE_ACCEPT_ERROR + GAP]),
                              "System.Threading.ThreadAbortException")
        self.assertNotRetried(run(reload(), reload(), tail=PIPELINE_ACCEPT_ERROR),
                              "System.Threading.ThreadAbortException")

    def test_a_pipeline_error_in_an_earlier_reload_does_not_count(self):
        self.assertNotRetried(run(reload(PIPELINE_ACCEPT_ERROR), reload()), "no error of Pipeline's server stopping")
        self.assertNotRetried(run(reload(PIPELINE_ACCEPT_ERROR), reload(), reload()), "no error of Pipeline's")

    def test_a_run_without_pipeline_errors_is_not_retried(self):
        self.assertNotRetried(run(reload(), reload()), "no error of Pipeline's server stopping")

    def test_a_last_reload_that_is_not_a_play_mode_entry_is_not_retried(self):
        self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR, play_mode=False)),
                              "not a Play mode entry")

    def test_no_play_mode_exit_between_the_last_two_reloads_is_not_retried(self):
        self.assertNotRetried(run(reload(), reload(PIPELINE_ACCEPT_ERROR), gaps=[GAP]), "no Play mode exit")

    def test_a_run_without_a_reload_is_not_retried(self):
        self.assertNotRetried(RUN_START + FIRST_GAP + RUN_END, "did not reload the domain")

    def test_several_tests_and_several_reloads_are_not_retried(self):
        # The review of #545: A's reload logged a game error, B's only
        # Pipeline's; the log does not say which reload was A's.
        self.assertNotRetried(run(reload(GAME_ERROR), reload(PIPELINE_ACCEPT_ERROR)), "more than one test",
                              status(failed("A"), passed("B")))

    def test_several_tests_and_one_reload_are_judged_from_the_run_s_start(self):
        self.assertRetried(run(reload(PIPELINE_ACCEPT_ERROR)), status(failed("A"), passed("B"), passed("C")))
        # What the others logged before it is in the window.
        self.assertNotRetried(RUN_START + GAME_ERROR + FIRST_GAP + reload(PIPELINE_ACCEPT_ERROR) + RUN_END,
                              "[ModLoader]", status(failed("A"), passed("B")))

    def test_a_skipped_test_may_own_a_reload(self):
        # A test can enter Play mode and then Assert.Ignore: its reload, not the
        # failed test's, might be the last one, so several reloads are refused.
        self.assertNotRetried(run(reload(GAME_ERROR), reload(PIPELINE_ACCEPT_ERROR)), "reloaded the domain 2 times",
                              status(failed(PARITY), skipped("B")))
        self.assertRetried(run(reload(PIPELINE_ACCEPT_ERROR)), status(failed(PARITY), skipped("B")))

    def test_any_result_but_passed_or_skipped_beside_it_is_not_retried(self):
        log = run(reload(PIPELINE_ACCEPT_ERROR))
        for other in ({"fullName": "B", "status": "Inconclusive"}, {"fullName": "B"}, failed("B", "Expected 1")):
            with self.subTest(other=other):
                self.assertNotRetried(log, "B is", status(failed(PARITY), other))

    def test_more_than_one_test_failing_with_the_message_is_not_retried(self):
        self.assertNotRetried(run(reload(PIPELINE_ACCEPT_ERROR)), "more than one test",
                              status(failed("A"), failed("B")))

    def test_another_message_is_not_retried_and_says_nothing(self):
        self.assertEqual(self.judge(status(failed(PARITY, "Expected 1 but was 2")), run(reload(PIPELINE_ACCEPT_ERROR))),
                         (False, ""))

    def test_a_run_that_did_not_complete_is_not_retried(self):
        self.assertNotRetried(run(reload(PIPELINE_ACCEPT_ERROR)), "did not complete",
                              status(failed(PARITY), state="timed out"))

    def test_a_passing_run_is_not_retried(self):
        self.assertEqual(self.judge(status(passed(PARITY)), run(reload(PIPELINE_ACCEPT_ERROR))), (False, ""))

    def test_a_log_without_the_run_s_start_or_end_is_not_retried(self):
        log = run(reload(PIPELINE_ACCEPT_ERROR))
        self.assertNotRetried(log[len(RUN_START):], "has no")
        self.assertNotRetried(log[:-len(RUN_END)], "has no")

    def test_the_previous_request_s_log_does_not_count(self):
        # The mark is taken before the request; a Pipeline error the previous
        # request left after it is outside this run's start and end.
        may, why = self.judge(status(failed(PARITY)), PIPELINE_ACCEPT_ERROR + run(reload()))
        self.assertFalse(may)
        may, why = self.judge(status(failed(PARITY)), run(reload()), before=run(reload(PIPELINE_ACCEPT_ERROR)))
        self.assertFalse(may)
        self.assertIn("no error of Pipeline's", why)

    def test_the_mark_reads_no_further_than_the_size_it_records(self):
        with open(self.log, "w", encoding="utf-8") as f:
            f.write("Date: 1\n")
        _, _, size, digest = reload_flake.mark(self.log).split(":")
        self.assertEqual(size, "8")
        self.assertEqual(digest, hashlib.sha1(b"Date: 1\n").hexdigest())

    def test_a_log_that_is_not_the_marked_file_is_not_read(self):
        with open(self.log, "w", encoding="utf-8") as f:
            f.write(run(reload()))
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
