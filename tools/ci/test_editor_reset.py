"""Tests of tools/ci/editor_reset.py against a stand-in `unity` command and
a stand-in Editor.

The stand-in keeps the Editor's state in files under $FAKE_PROJECT/state:
`test` is what `test status` prints (no file: no run, which the pipeline
answers with an error and exit code 1), `editor` what `editor status`
prints (no file: ready, Play mode stopped). With `stuck`, the Editor ignores
cancel and Play mode stop; with `silent`, it answers nothing. Every request
is journalled in requests.txt. The stand-in Editor (RS_UNITY_EDITOR) is a
process with the Editor's command line that starts fresh: no run, ready.
`status --until-ready` waits for it to have started (journalled, its state
reset), as the real one waits for the Editor to answer: the stand-in runs
apart from the reset, which must not see it half started.
"""

import contextlib
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock

HERE = os.path.dirname(os.path.abspath(__file__))
RESET = os.path.join(HERE, "editor_reset.py")
LOCK = os.path.join(HERE, "editor_lock.py")
HELPER = os.path.join(HERE, "unity-test-run.sh")

sys.path.insert(0, HERE)
import editor_reset  # noqa: E402

FAKE_UNITY = r"""#!/usr/bin/env bash
state="$FAKE_PROJECT/state"
printf '%s\n' "$*" >>"$FAKE_PROJECT/requests.txt"
if [[ "$1 $2" == "status --until-ready" ]]; then
    for _ in $(seq 1 100); do [[ -f "$FAKE_PROJECT/ready" ]] && exit 0; sleep 0.1; done
    exit 1
fi
[[ ! -f "$state/silent" ]] || exit 1
case "$1 $2 $3" in
    "command test status")
        if [[ -f "$state/test" ]]; then cat "$state/test"; exit 0; fi
        echo "no_tests: No test run in progress." >&2; exit 1 ;;
    "command editor status")
        if [[ -f "$state/editor" ]]; then cat "$state/editor"; else echo '{"status":"ready","playMode":"stopped"}'; fi ;;
    "command test cancel")
        [[ -f "$state/stuck" ]] || echo '{"status":"cancelled","message":"Test run cancelled."}' >"$state/test" ;;
    "command editor.playmode stop")
        [[ -f "$state/stuck" ]] || rm -f "$state/editor" ;;
    "command test run")
        echo '{"status":"completed","summary":{"total":1,"passed":1,"failed":0,"skipped":0,"inconclusive":0},"results":[{"fullName":"PhysicsReplayTests.BakedLevelsMatchBytes","status":"Passed"}]}' >"$state/test"
        echo '{"result":"running"}' ;;
    *) exit 2 ;;
esac
"""

FAKE_EDITOR = r"""#!/usr/bin/env bash
state="$FAKE_PROJECT/state"
rm -f "$state/stuck" "$state/silent" "$state/test" "$state/editor"
echo "fresh editor $*" >>"$FAKE_PROJECT/requests.txt"
touch "$FAKE_PROJECT/ready"
exec python3 -c 'import time; time.sleep(120)' "$@"
"""


class EditorResetTests(unittest.TestCase):
    def setUp(self):
        # Its real path (macOS's temporary folder is under the /var symlink):
        # the reset starts the Editor on the real path.
        self.root = os.path.realpath(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.root, True)
        self.project = os.path.join(self.root, "project")
        self.state = os.path.join(self.project, "state")
        os.makedirs(self.state)
        os.makedirs(os.path.join(self.project, "Temp"))
        bin_dir = os.path.join(self.root, "bin")
        os.makedirs(bin_dir)
        for name, text in (("unity", FAKE_UNITY), ("fake-editor", FAKE_EDITOR)):
            path = os.path.join(bin_dir, name)
            with open(path, "w", encoding="utf-8") as f:
                f.write(text)
            os.chmod(path, 0o755)
        self.env = dict(os.environ, PATH=bin_dir + os.pathsep + os.environ.get("PATH", ""), FAKE_PROJECT=self.project,
                        RS_UNITY_EDITOR=os.path.join(bin_dir, "fake-editor"),
                        RS_EDITOR_LOG=os.path.join(self.root, "int-editor.log"),
                        RS_EDITOR_RESTART_LOG=os.path.join(self.root, "editor-restarts.log"),
                        RS_EDITOR_RESET_POLLS="3", RS_EDITOR_RESET_SECONDS="0", RS_EDITOR_KILL_WAIT="10",
                        RS_EDITOR_START_TIMEOUT="10", RS_EDITOR_QUIT_WAIT="1",
                        RS_EDITOR_LOCK_FILE=os.path.join(self.root, "rs-local-check.flock"),
                        RS_EDITOR_LEGACY_LOCK=os.path.join(self.root, "rs-local-check.lock"),
                        UNITY_TEST_POLL_SECONDS="0", UNITY_TEST_POLL_LIMIT="3")
        self.env.pop("RS_EDITOR_LOCK_HELD", None)

    def tearDown(self):
        # The fresh Editors the reset started; the stand-ins the test started
        # stop with its cleanups (after this), whatever folder they name.
        try:
            fresh = editor_reset.editor_processes(self.project)
        except editor_reset.UnclearProcess:
            fresh = []
        for pid in fresh:
            try:
                os.kill(pid, 9)
            except ProcessLookupError:
                pass

    def write(self, name, text=""):
        with open(os.path.join(self.state, name), "w", encoding="utf-8") as f:
            f.write(text)

    def start_editor(self, project=None, option="-projectPath"):
        editor = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(120)", "-batchmode",
                                   option, project or self.project, "-logFile", "/dev/null"])
        self.addCleanup(editor.wait)
        self.addCleanup(editor.kill)
        return editor

    def link(self):
        """A symlink to the project, as the merge queue's
        /private/tmp/rise-and-swine-int is to the integration worktree."""
        path = os.path.join(self.root, "link")
        os.symlink(self.project, path)
        return path

    def reset(self, project=None, *options):
        result = subprocess.run([sys.executable, "-I", LOCK, "--", sys.executable, "-I", RESET, *options, project or self.project],
                                env=self.env, capture_output=True, text=True, timeout=60)
        return result.returncode, result.stderr

    def editor_log(self, reloads):
        with open(self.env["RS_EDITOR_LOG"], "w", encoding="utf-8") as f:
            for i in range(reloads):
                f.write("Reloading assemblies\nDomain Reload Profiling: %dms\n" % (1000 + i))

    def requests(self):
        path = os.path.join(self.project, "requests.txt")
        if not os.path.exists(path):
            return []
        with open(path, encoding="utf-8") as f:
            return f.read().splitlines()

    def asked(self, text):
        return any(text in line for line in self.requests())

    def test_an_idle_editor_is_left_alone(self):
        for test in (json.dumps({"status": "completed"}), json.dumps({"status": "error", "message": "x"}), None):
            with self.subTest(test=test):
                if test is None:
                    os.remove(os.path.join(self.state, "test"))
                else:
                    self.write("test", test)
                editor = self.start_editor()
                code, stderr = self.reset()
                self.assertEqual(code, 0, stderr)
                self.assertFalse(self.asked("test cancel") or self.asked("fresh editor"), self.requests())
                self.assertIsNone(editor.poll())
                editor.kill()
                editor.wait()

    def test_a_cancelled_run_is_not_idle_and_the_editor_is_replaced(self):
        # The previous holder was killed mid-test: a test still runs, in
        # Play mode. The cancel is asked for and Play mode stopped, but
        # "cancelled" is written before the run has torn down, so it never
        # counts as finished: the Editor is replaced, and the test runner's
        # files of the old one go with it.
        self.write("test", json.dumps({"status": "running"}))
        self.write("editor", json.dumps({"status": "playing", "playMode": "playing"}))
        for name in ("pipeline_test_status.json", "pipeline_test_request.json"):
            with open(os.path.join(self.project, "Temp", name), "w", encoding="utf-8") as f:
                f.write("{}")
        editor = self.start_editor()
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertTrue(self.asked("command test cancel"))
        self.assertTrue(self.asked("command editor.playmode stop"))
        self.assertTrue(self.asked("fresh editor"))
        self.assertIsNotNone(editor.poll(), "the old Editor was terminated")
        self.assertEqual(os.listdir(os.path.join(self.project, "Temp")), [])

    def test_a_cancelled_status_an_earlier_holder_left_is_not_idle(self):
        self.write("test", json.dumps({"status": "cancelled", "message": "Test run cancelled."}))
        editor = self.start_editor()
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertFalse(self.asked("command test cancel"))
        self.assertTrue(self.asked("fresh editor"))
        self.assertIsNotNone(editor.poll())

    def test_play_mode_left_running_is_stopped_and_the_editor_kept(self):
        # Play mode with no test: stopping it is enough.
        self.write("test", json.dumps({"status": "completed"}))
        self.write("editor", json.dumps({"status": "playing", "playMode": "playing"}))
        editor = self.start_editor()
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertTrue(self.asked("command editor.playmode stop"))
        self.assertFalse(self.asked("fresh editor"))
        self.assertIsNone(editor.poll())

    def test_an_editor_that_does_not_stop_is_replaced(self):
        self.write("test", json.dumps({"status": "running"}))
        self.write("editor", json.dumps({"status": "playing", "playMode": "playing"}))
        self.write("stuck")
        editor = self.start_editor()
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertIsNotNone(editor.poll(), "the old Editor was terminated")
        self.assertTrue(self.asked("fresh editor -batchmode -projectPath %s -logFile" % self.project))
        self.assertIn("starting a fresh one", stderr)

    def test_an_editor_that_does_not_answer_is_replaced(self):
        self.write("silent")
        editor = self.start_editor()
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertIsNotNone(editor.poll(), "the old Editor was terminated")
        self.assertTrue(self.asked("fresh editor"))

    def test_an_idle_editor_that_reloaded_many_times_is_replaced(self):
        self.write("test", json.dumps({"status": "completed"}))
        self.editor_log(100)
        editor = self.start_editor()
        code, stderr = self.reset(None, "--fresh-after-reloads", "100")
        self.assertEqual(code, 0, stderr)
        self.assertIn("has reloaded its domain 100 times", stderr)
        # Asked to quit first; the stand-in does not, so it is terminated.
        self.assertTrue(self.asked("command script eval UnityEditor.EditorApplication.Exit(0)"), self.requests())
        self.assertIsNotNone(editor.poll(), "the old Editor was stopped")
        self.assertTrue(self.asked("fresh editor"))
        # The fresh Editor's log starts empty; the old one is kept.
        self.assertTrue(os.path.exists(self.env["RS_EDITOR_LOG"][:-len(".log")] + ".prev.log"))

    def test_an_editor_with_fewer_reloads_is_kept(self):
        self.write("test", json.dumps({"status": "completed"}))
        self.editor_log(99)
        editor = self.start_editor()
        code, stderr = self.reset(None, "--fresh-after-reloads", "100")
        self.assertEqual(code, 0, stderr)
        self.assertFalse(self.asked("fresh editor") or self.asked("script eval"), self.requests())
        self.assertIsNone(editor.poll())
        # Without the option the count does not matter.
        self.editor_log(500)
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertFalse(self.asked("fresh editor"))

    def test_a_missing_editor_is_started(self):
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertTrue(self.asked("fresh editor"))

    def test_a_started_editor_is_not_the_resets_child(self):
        # GPT's review of #352: a check stopped while the reset waited for a
        # fresh Editor killed the Editor too, as part of the reset's process
        # tree. launchd adopts it at once instead.
        with mock.patch.dict(os.environ, self.env), contextlib.redirect_stderr(io.StringIO()):
            self.assertTrue(editor_reset.start(self.project))
        editors = editor_reset.editor_processes(self.project)
        self.assertEqual(len(editors), 1)
        parent = subprocess.run(["ps", "-o", "ppid=", "-p", str(editors[0])], capture_output=True, text=True).stdout
        self.assertEqual(int(parent), 1)

    def test_a_missing_editor_executable_starts_nothing_and_says_so(self):
        # GPT's review of #352: the shell that launches the Editor swallowed
        # the error, and the reset waited 15 minutes for an Editor that
        # never started.
        with open(os.path.join(self.project, "Temp", "UnityLockfile"), "w", encoding="utf-8"):
            pass
        missing = os.path.join(self.root, "no-such-editor")
        env = dict(self.env, RS_UNITY_EDITOR=missing, RS_EDITOR_START_TIMEOUT="900")
        start = time.monotonic()
        with mock.patch.dict(os.environ, env), contextlib.redirect_stderr(io.StringIO()):
            self.assertFalse(editor_reset.start(self.project))
        # Waiting for the Editor would take the 900 s start timeout.
        self.assertLess(time.monotonic() - start, 60)
        self.assertTrue(os.path.exists(os.path.join(self.project, "Temp", "UnityLockfile")), "it changed the project")
        with open(self.env["RS_EDITOR_RESTART_LOG"], encoding="utf-8") as f:
            self.assertIn("%s is no executable file" % missing, f.read())

    def test_a_unity_app_bundle_is_started_by_its_executable(self):
        # The path the Hub shows is the bundle, a folder.
        bundle = os.path.join(self.root, "Unity.app")
        os.makedirs(os.path.join(bundle, "Contents", "MacOS"))
        shutil.copy(os.path.join(self.root, "bin", "fake-editor"), os.path.join(bundle, "Contents", "MacOS", "Unity"))
        with mock.patch.dict(os.environ, dict(self.env, RS_UNITY_EDITOR=bundle + "/")):
            self.assertEqual(editor_reset.editor_executable(self.project), os.path.join(bundle + "/", "Contents", "MacOS", "Unity"))
            with contextlib.redirect_stderr(io.StringIO()):
                self.assertTrue(editor_reset.start(self.project))
        self.assertTrue(self.asked("fresh editor"))

    def test_an_editor_that_exits_by_the_end_of_the_wait_is_not_a_start(self):
        # Alive after the only slice, gone when the wait ends: the Editor is
        # looked at once more before the start counts.
        env = dict(self.env, RS_EDITOR_START_TIMEOUT="0.5", RS_EDITOR_START_SLICE="10")
        with mock.patch.dict(os.environ, env), contextlib.redirect_stderr(io.StringIO()), \
                mock.patch.object(editor_reset, "unity", side_effect=lambda *a, **k: (time.sleep(1), (1, "", ""))[1]), \
                mock.patch.object(editor_reset, "running", side_effect=[True, False]) as running:
            self.assertFalse(editor_reset.start(self.project))
        self.assertEqual(running.call_count, 2)
        with open(self.env["RS_EDITOR_RESTART_LOG"], encoding="utf-8") as f:
            self.assertIn("exited before it was ready", f.read())

    def test_an_editor_that_exits_at_once_ends_the_wait(self):
        crashing = os.path.join(self.root, "bin", "crashing-editor")
        with open(crashing, "w", encoding="utf-8") as f:
            f.write("#!/bin/sh\nexit 3\n")
        os.chmod(crashing, 0o755)
        env = dict(self.env, RS_UNITY_EDITOR=crashing, RS_EDITOR_START_TIMEOUT="900", RS_EDITOR_START_SLICE="1")
        start = time.monotonic()
        with mock.patch.dict(os.environ, env), contextlib.redirect_stderr(io.StringIO()):
            self.assertFalse(editor_reset.start(self.project))
        # The stand-in `status --until-ready` gives up after 10 s.
        self.assertLess(time.monotonic() - start, 30)
        with open(self.env["RS_EDITOR_RESTART_LOG"], encoding="utf-8") as f:
            self.assertIn("exited before it was ready", f.read())

    def test_alive_does_not_guess_when_ps_cannot_be_started(self):
        self.start_editor()
        empty = os.path.join(self.root, "no-ps")
        os.makedirs(empty)
        self.env["PATH"] = empty
        self.assertEqual(self.alive(), 2)

    def test_an_idle_editor_is_left_alone_when_the_reset_is_given_a_symlink(self):
        # The incident of 2026-12-06: given a symlink to the project, the
        # reset did not see the Editor that had the real path open, and
        # started a second Editor on the same Library.
        editor = self.start_editor()
        code, stderr = self.reset(self.link())
        self.assertEqual(code, 0, stderr)
        self.assertFalse(self.asked("fresh editor"), self.requests())
        self.assertIsNone(editor.poll())
        self.assertTrue(all(line.endswith("--project-path %s --no-banner" % self.project) for line in self.requests()),
                        self.requests())

    def test_an_editor_started_through_a_symlink_is_stopped_before_a_fresh_one(self):
        self.write("silent")
        editor = self.start_editor(self.link(), option="-projectpath")
        code, stderr = self.reset()
        self.assertEqual(code, 0, stderr)
        self.assertIsNotNone(editor.poll(), "the old Editor was terminated")
        self.assertTrue(self.asked("fresh editor -batchmode -projectPath %s -logFile" % self.project))

    def test_the_processes_with_the_project_open_are_found_by_real_path(self):
        link = self.link()
        other = self.project + "2"
        os.makedirs(other)
        by_link = self.start_editor(link)
        by_hub = self.start_editor(self.project, option="-projectpath")
        self.start_editor(other)
        for project in (self.project, link):
            with self.subTest(project=project):
                self.assertEqual(sorted(editor_reset.editor_processes(project)), sorted([by_link.pid, by_hub.pid]))

    def test_no_editor_is_started_while_a_process_has_the_project_open(self):
        editor = self.start_editor(self.link())
        with mock.patch.dict(os.environ, self.env), contextlib.redirect_stderr(io.StringIO()):
            self.assertFalse(editor_reset.start(self.project))
        self.assertFalse(self.asked("fresh editor"))
        self.assertIsNone(editor.poll())
        with open(self.env["RS_EDITOR_RESTART_LOG"], encoding="utf-8") as f:
            self.assertIn("has it open", f.read())

    def test_no_editor_is_started_when_one_appears_after_the_lock_file_is_deleted(self):
        # An Editor started outside the lock between the two looks: the
        # second one, right before the launch, sees it.
        with open(os.path.join(self.project, "Temp", "UnityLockfile"), "w", encoding="utf-8"):
            pass
        with mock.patch.dict(os.environ, self.env), contextlib.redirect_stderr(io.StringIO()), \
                mock.patch.object(editor_reset, "editor_processes", side_effect=[[], [4242]]), \
                mock.patch.object(editor_reset.subprocess, "run") as run:
            self.assertFalse(editor_reset.start(self.project))
        run.assert_not_called()

    def test_a_path_with_an_option_like_part_is_matched_by_the_folder_it_names(self):
        # ps joins the arguments with spaces: "int -backup" reads like a
        # folder and an option.
        backup = self.project + " -backup"
        os.makedirs(backup)
        editor = self.start_editor(backup, option="-projectpath")
        os.rename(self.project, self.project + "2")
        try:
            self.assertEqual(editor_reset.editor_processes(backup), [editor.pid])
            self.assertEqual(editor_reset.editor_processes(self.project + "2"), [])
        finally:
            os.rename(self.project + "2", self.project)

    def test_an_editor_on_a_sibling_whose_name_starts_with_the_project_is_never_signalled(self):
        # "int" and "int -backup" both exist: the Editor of "int -backup"
        # may be read as having "int" open. Nothing is signalled or started.
        backup = self.project + " -backup"
        os.makedirs(backup)
        self.write("silent")
        editor = self.start_editor(backup)
        code, stderr = self.reset()
        self.assertEqual(code, 1, stderr)
        self.assertIn("cannot tell which folder", stderr)
        self.assertIsNone(editor.poll())
        self.assertFalse(self.asked("fresh editor"))

    def test_another_spelling_of_the_project_is_the_same_project(self):
        spelled = os.path.join(self.root, "PROJECT")
        if not os.path.isdir(spelled):
            self.skipTest("the temporary folder is on a case-sensitive volume")
        editor = self.start_editor(spelled)
        self.assertEqual(editor_reset.editor_processes(self.project), [editor.pid])

    def alive(self, project=None):
        # Not under the lock: the check's waits ask it from anywhere.
        return subprocess.run([sys.executable, "-I", RESET, "--alive", project or self.project], env=self.env,
                              capture_output=True, text=True, timeout=60).returncode

    def test_alive_says_whether_a_process_has_the_project_open(self):
        self.assertEqual(self.alive(), 1)
        editor = self.start_editor(self.link())
        self.assertEqual(self.alive(), 0)
        editor.kill()
        editor.wait()
        self.assertEqual(self.alive(), 1)
        self.assertFalse(self.requests())

    def test_an_import_worker_left_behind_is_not_a_live_editor(self):
        # GPT's review: a worker that outlives the Editor kept a crashed
        # check waiting for its time limit. The reset still counts workers.
        worker = subprocess.Popen([sys.executable, "-c", "import time; time.sleep(120)", "-adb2", "-batchMode",
                                   "-name", "AssetImportWorker0", "-projectPath", self.project, "-parentPid", "1"])
        self.addCleanup(worker.wait)
        self.addCleanup(worker.kill)
        self.assertEqual(self.alive(), 1)
        self.assertEqual(editor_reset.editor_processes(self.project), [worker.pid])
        self.start_editor()
        self.assertEqual(self.alive(), 0)

    def test_alive_does_not_guess_when_the_process_list_cannot_be_read(self):
        self.start_editor()
        broken = os.path.join(self.root, "broken-ps")
        os.makedirs(broken)
        with open(os.path.join(broken, "ps"), "w", encoding="utf-8") as f:
            f.write("#!/bin/sh\nexit 2\n")
        os.chmod(os.path.join(broken, "ps"), 0o755)
        self.env["PATH"] = broken + os.pathsep + self.env["PATH"]
        self.assertEqual(self.alive(), 2)

    def test_alive_does_not_guess_when_it_cannot_tell(self):
        # "int" and "int -backup" both exist: the Editor of "int -backup"
        # may have "int" open, so "int" is neither alive nor gone.
        backup = self.project + " -backup"
        os.makedirs(backup)
        self.start_editor(backup)
        self.assertEqual(self.alive(), 2)

    def test_it_runs_only_under_the_lock(self):
        result = subprocess.run([sys.executable, "-I", RESET, self.project], env=self.env, capture_output=True, text=True)
        self.assertEqual(result.returncode, 2)
        self.assertFalse(self.requests())

    def test_it_runs_only_under_the_lock_of_its_own_worktree(self):
        # A further integration worktree of the merge train has its own lock:
        # the first one's does not let a reset touch it, and its own does.
        project = os.path.join(self.root, "rise-and-swine-int2")
        os.rename(self.project, project)
        self.project = self.env["FAKE_PROJECT"] = project
        self.start_editor(project)
        code, err = self.reset(project)
        self.assertEqual(code, 2, err)
        self.assertIn("rs-local-check-int2.flock", err)
        self.assertFalse(self.requests())
        result = subprocess.run([sys.executable, "-I", LOCK, "--worktree", project, "--", sys.executable, "-I", RESET, project],
                                env=self.env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_a_further_worktrees_editor_starts_with_its_own_user_folder_and_port(self):
        # Two Editors share ~/Library/Application Support/<company>/<product>
        # otherwise (12-10: SimHostInvariance failed on the other Editor's
        # TestResults.xml). The first worktree's Editor keeps the user's.
        with mock.patch.dict(os.environ, {"CFFIXED_USER_HOME": "/elsewhere", "RS_SIM_PORT": "1"}):
            first = editor_reset.editor_environment(os.path.join(self.root, "rise-and-swine-int"))
            self.assertNotIn("CFFIXED_USER_HOME", first)
            self.assertNotIn("RS_SIM_PORT", first)
            project = os.path.join(self.root, "rise-and-swine-int3")
            env = editor_reset.editor_environment(project)
        self.assertEqual(env["CFFIXED_USER_HOME"], os.path.join(project, "Logs", "home"))
        self.assertEqual(env["RS_SIM_PORT"], "47613")
        self.assertTrue(os.path.isdir(env["CFFIXED_USER_HOME"]))

    def test_a_further_worktrees_editor_without_its_user_folder_is_replaced(self):
        project = os.path.join(self.root, "rise-and-swine-int2")
        os.rename(self.project, project)
        self.project = self.env["FAKE_PROJECT"] = project
        editor = self.start_editor(project)
        result = subprocess.run([sys.executable, "-I", LOCK, "--worktree", project, "--", sys.executable, "-I", RESET, project],
                                env=self.env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("runs without CFFIXED_USER_HOME=", result.stderr)
        self.assertIsNotNone(editor.poll(), "the Editor without its own user folder still runs")
        fresh = editor_reset.editor_processes(project, editor_only=True)
        self.assertEqual(len(fresh), 1)
        out = subprocess.run(["ps", "-E", "-ww", "-o", "command=", "-p", str(fresh[0])], capture_output=True, text=True).stdout
        self.assertIn("CFFIXED_USER_HOME=%s " % os.path.join(project, "Logs", "home"), out)
        self.assertIn("RS_SIM_PORT=47612 ", out)
        # The fresh one is kept the next time.
        result = subprocess.run([sys.executable, "-I", LOCK, "--worktree", project, "--", sys.executable, "-I", RESET, project],
                                env=self.env, capture_output=True, text=True, timeout=60)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(editor_reset.editor_processes(project, editor_only=True), fresh)

    def test_each_integration_worktree_has_its_own_editor_log(self):
        with mock.patch.dict(os.environ, {"HOME": self.root}):
            os.environ.pop("RS_EDITOR_LOG", None)
            self.assertEqual(editor_reset.editor_log("/x/rise-and-swine-int"), os.path.join(self.root, "rs-logs", "int-editor.log"))
            self.assertEqual(editor_reset.editor_log("/x/rise-and-swine-int2"), os.path.join(self.root, "rs-logs", "int2-editor.log"))
            self.assertEqual(editor_reset.editor_log("/x/project"), os.path.join(self.root, "rs-logs", "int-editor.log"))
            os.environ["RS_EDITOR_LOG"] = "/logs/editor.log"
            self.assertEqual(editor_reset.editor_log("/x/rise-and-swine-int2"), "/logs/editor.log")

    def test_the_next_holder_resets_the_editor_before_its_own_request(self):
        # A holder was killed mid-test and could not clean up. The next one
        # resets the Editor, then makes its request.
        self.write("test", json.dumps({"status": "running"}))
        self.write("editor", json.dumps({"status": "playing", "playMode": "playing"}))
        self.write("stuck")
        self.start_editor()
        script = (f'"{sys.executable}" -I "{RESET}" "$FAKE_PROJECT" || exit 1\n'
                  f'source "{HELPER}"\n'
                  'target=(--project-path "$FAKE_PROJECT" --no-banner)\n'
                  'project="$FAKE_PROJECT"\n'
                  'run_named_test PhysicsReplayTests.BakedLevelsMatchBytes; state="$test_state"\n'
                  'named_test_passed "$state" PhysicsReplayTests.BakedLevelsMatchBytes && echo PASSED\n')
        result = subprocess.run([sys.executable, "-I", LOCK, "--", "bash", "-c", script], env=self.env,
                                capture_output=True, text=True, timeout=60)
        self.assertEqual(result.stdout.strip(), "PASSED", result.stderr)
        requests = self.requests()
        fresh = next(i for i, line in enumerate(requests) if line.startswith("fresh editor"))
        run = next(i for i, line in enumerate(requests) if line.startswith("command test run"))
        self.assertLess(fresh, run)


if __name__ == "__main__":
    unittest.main()
