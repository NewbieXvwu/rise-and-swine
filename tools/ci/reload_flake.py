"""Tells whether a failed Unity test run failed only because Unity's own
com.unity.pipeline package logged an error during a domain reload, so the
local Unity check may run it once more (tools/ci/unity-test-run.sh).

Usage:
  reload_flake.py mark <editor-log>
      prints a mark of the Editor log as it is now: which file it is and how
      long; taken before the run is requested.
  reload_flake.py judge <editor-log> <mark> <status-file>
      <status-file> holds the run's final status as `unity command test
      status` gave it. Exits 0 when the run may be retried, and prints why;
      exits 1 when it may not, and prints why only when some test failed
      with the domain reload message (so the check's log says that this one
      is not the known flake); exits 2 on bad arguments.

The Test Framework (com.unity.test-framework) fails the test that is running
with "Errors occurred during domain reload." and no stack trace when the
console's error count went up between two points it does not log:
TestRunnerStateSerializer.SaveContext, when the test yields EnterPlayMode,
and RestoreContext, when the test resumes after the reload. Every Play mode
entry reloads the domain, and com.unity.pipeline 1.0.1 stops its HTTP
server then: the listener's pending accept, or an /api/exec request that is
still being answered, completes on a thread that the reload aborts, and
BasePipelineServer logs the ThreadAbortException (HandleRequests, line 697)
or ObjectDisposedException (HandleExecRequest, line 2699; ProcessRequest,
line 869) with Debug.LogError. Nothing in the project can catch that.

The rule is an allowlist, so that an error this script does not know of
stops the retry instead of passing as noise. A run may be retried only when
all of these hold:
- it completed; one test failed, with exactly that message, and every other
  result is Passed or Skipped;
- the Editor log is the file it was when the run was requested, and the
  part written since holds this run's own start and end (the
  TestResultCollector's "Run started" and "Run finished");
- the reload that failed the test is known: the run's last domain reload,
  when that test is the only one that ran (a test stops at the reload that
  failed it: the next step of its body sees the failure and ends it), or
  the run's only reload; and it is a Play mode entry;
- the window of that reload holds nothing but the lines of BENIGN_LINES
  (what a Play mode exit and entry, the domain reload and the asset garbage
  collection around them log), the Test Framework's and Pipeline's own
  lines, and Pipeline's server stop errors, each exactly as the package
  logs it and only while the reload stops the server; and at least one of
  those errors.

The window is where the error count can have been taken at the latest, to
the first line that is surely after it was compared. It starts at the end of
the Play mode exit before the reload (the test cannot yield EnterPlayMode
before ExitPlayMode has seen the Editor stop playing), or at the run's start
when the reload is the run's first; it ends at the run's end, since
RestoreContext has no line of its own and Pipeline's "Reattaching" line may
come before it (TestJobRunner.ExecuteCallback runs delayCall first when the
Editor is not active). So a line between that Play mode exit and the reload
stops the retry even when it came before the test yielded: the log does not
say.
"""

import hashlib
import json
import os
import re
import sys

MESSAGE = "Errors occurred during domain reload."

# This run's own first and last lines (Pipeline's TestResultCollector logs
# them for each run it is asked for).
RUN_STARTED = "[TestResultCollector] Run started: "
RUN_FINISHED = "[TestResultCollector] Run finished: "
# Every domain reload logs this line once, and a Play mode entry's reload
# logs PLAY_MODE_RELOAD just before it.
RELOAD_BEGINS = "Begin MonoManager ReloadAssembly"
PLAY_MODE_RELOAD = "Reloading assemblies for play mode."
# The end of a Play mode exit.
EXITED_PLAY_MODE = re.compile(r"Serialization during ExitPlayMode: .*")
# Pipeline stops its server when a reload starts and starts it again in the
# new domain: its stop errors are logged in between.
SERVER_STOPPED = "Pipeline Server stopped"
DOMAIN_RELOADED = "Scripting: successfully reloaded assembly"

# The last line of a log entry of a managed call in a batchmode Editor log,
# naming the source file and line of the call; a blank line is before it.
FILENAME = re.compile(r"\(Filename: (.*) Line: (-?\d+)\)")
# A managed stack frame: "Namespace.Type:Method (arguments)", with or
# without " (at file:line)".
FRAME = re.compile(r"[^\s:()]+:[^\s()]+ ?\(.*\)")
# The frames a batchmode Editor log puts first in the stack of every
# Debug.Log and Debug.LogError (object) call, and the frame that says which.
LOG_FRAMES = (
    "UnityEngine.Debug:ExtractStackTraceNoAlloc (byte*,int,string)",
    "UnityEngine.StackTraceUtility:ExtractStackTrace () "
    "(at /Users/bokken/build/output/unity/unity/Runtime/Export/Scripting/StackTrace.cs:23)",
    "UnityEngine.DebugLogHandler:Internal_Log (UnityEngine.LogType,UnityEngine.LogOption,string,UnityEngine.Object)",
    "UnityEngine.DebugLogHandler:LogFormat (UnityEngine.LogType,UnityEngine.Object,string,object[])",
    "UnityEngine.Logger:Log (UnityEngine.LogType,object)",
)
DEBUG_LOG = "UnityEngine.Debug:Log (object)"
DEBUG_LOG_ERROR = "UnityEngine.Debug:LogError (object)"
PIPELINE_FILE = r"\./Library/PackageCache/com\.unity\.pipeline@[0-9a-f]+/"
SERVER_FILE = PIPELINE_FILE + r"Runtime/Common/BasePipelineServer\.cs"

# Pipeline's server stop errors (BasePipelineServer.cs of com.unity.pipeline
# 1.0.1), each as the log has it: its message lines, then the exception's
# own trace ("  at ..." lines) when the message holds one, the frame that
# logged it, and the line of the call. The frames after that one are the
# thread pool's and the server's own.
SERVER_STOP_ERRORS = (
    {
        "message": [re.escape("System.Threading.ThreadAbortException: Thread was being aborted.")],
        "trace": True,
        "caller": r"Unity\.Pipeline\.BasePipelineServer/<HandleRequests>d__\d+:MoveNext \(\) \(at %s:697\)" % SERVER_FILE,
        "line": 697,
    },
    {
        "message": [re.escape("Failed to handle /api/exec request: Cannot access a disposed object."),
                    re.escape("Object name: 'System.Net.HttpListenerResponse'.")],
        "trace": False,
        "caller": r"Unity\.Pipeline\.BasePipelineServer/<HandleExecRequest>d__\d+:MoveNext \(\) \(at %s:2699\)" % SERVER_FILE,
        "line": 2699,
    },
    {
        "message": [re.escape("Pipeline: unhandled error serving POST /api/exec: "
                              "System.ObjectDisposedException: Cannot access a disposed object."),
                    re.escape("Object name: 'System.Net.HttpListenerResponse'.")],
        "trace": True,
        "caller": r"Unity\.Pipeline\.BasePipelineServer/<ProcessRequest>d__\d+:MoveNext \(\) \(at %s:869\)" % SERVER_FILE,
        "line": 869,
    },
)
# A line of an exception's own trace in the server stop errors: a frame of
# the runtime's or of the server's, or the separator of a rethrow.
SERVER_TRACE = re.compile(r"  at (System\.|Unity\.Pipeline\.BasePipelineServer\.)\S.*"
                          r"|--- End of stack trace from previous location where exception was thrown ---")
# The frames after the caller of a server stop error.
SERVER_FRAMES = re.compile(r"(System\.|Unity\.Pipeline\.BasePipelineServer[/:])\S.*")

# The Debug.Log calls a window may hold: the run's start (in the window of
# the run's first reload) and Pipeline resuming the run after a reload.
INFO_ENTRIES = (
    {
        "message": re.escape(RUN_STARTED) + r"\d+ test\(s\)",
        "caller": r"Unity\.Pipeline\.Editor\.Testing\.TestResultCollector:RunStarted \(.*\) \(at %s"
                  r"Editor/Testing/TestResultCollector\.cs:58\)" % PIPELINE_FILE,
        "file": PIPELINE_FILE + r"Editor/Testing/TestResultCollector\.cs",
        "line": 58,
    },
    {
        "message": re.escape("[PipelineTestRunner] Reattaching result collector after domain reload"),
        "caller": r"Unity\.Pipeline\.Editor\.Testing\.PipelineTestRunner:CheckForPendingTests \(\) \(at %s"
                  r"Editor/Testing/PipelineTestRunner\.cs:473\)" % PIPELINE_FILE,
        "file": PIPELINE_FILE + r"Editor/Testing/PipelineTestRunner\.cs",
        "line": 473,
    },
)

NUMBER = r"\d+(?:\.\d+)?"
SIZE = NUMBER + r" (?:[KMG]B|B)"
TIMES = r"%s ms / %s KB \(read %s ms / %s KB, write %s ms / %s KB\)" % ((NUMBER,) * 6)
# Every other line a window may hold, each a whole line: what a Play mode
# exit and entry, its domain reload and the asset garbage collection around
# them log in the integration Editor (~/rs-logs/int-editor.log, 12-11), and
# the Test Framework's own lines.
BENIGN_LINES = re.compile("|".join("(?:%s)" % p for p in (
    r"",
    # The reload and the new domain starting.
    r"Reloading assemblies for play mode\.",
    r"Reloading assemblies after forced synchronous recompile\.",
    re.escape(RELOAD_BEGINS),
    re.escape(SERVER_STOPPED),
    r"Symbol file LoadedFromMemory is not a mono symbol file",
    r"\[MODES\] ModeService\[none\]\.(?:Initialize|LoadModes)",
    r"\[Licensing::Client\] Successfully resolved entitlement details",
    r"\[Licensing::Module\] License group:",
    r"  (?:Id|Product|Type|Expiration): [\w .:-]+",
    r"Native extension for \w+ target not found",
    r"Start HTTP server: port:\d+",
    r"Pipeline: Descriptor written to /\S+/Library/Pipeline/\.unity-pipeline-port",
    r"ScheduleIndexationOnStartup MainProcess:True IndexOnStartup:True",
    re.escape(DOMAIN_RELOADED),
    r"- Finished resetting the current domain, in  %s seconds" % NUMBER,
    # The reload's and the asset refresh's timings.
    r"Domain Reload Profiling: \d+ms",
    r"\t+[A-Za-z][\w.]*(?: [A-Za-z][\w.]*)*:? %sms(?: \(%sms without children\))?" % (NUMBER, NUMBER),
    r"\t+[A-Za-z][\w.]* \(\d+ms\)",
    r"\t+(?:Read|Write): \d+ms, \d+ bytes",
    r"Asset Pipeline Refresh \(id=[0-9a-f]+\): Total: %s seconds - Initiated by \w+\(\w+(?: \| \w+)*\)" % NUMBER,
    r"\t\(Values over %sms\)" % NUMBER,
    r"\tSummary:",
    r"\t\tImports: total=\d+ \(actual=\d+, local cache=\d+, cache server=\d+\)",
    r"\t\tAsset DB (?:Process|Callback) [Tt]ime: managed=\d+ ms, native=\d+ ms",
    r"\t\tScripting: domain reloads=\d+, domain reload time=\d+ ms, compile time=\d+ ms, other=\d+ ms",
    r"\t\tSerialization: total=%s ms / %s KB \(read=%s ms / %s KB, write=%s ms / %s KB\)" % ((NUMBER,) * 6),
    r"\t\tProject Asset Count: scripts=\d+, non-scripts=\d+",
    r"\t\tAsset File Changes: new=\d+, changed=\d+, moved=\d+, deleted=\d+",
    r"\t\tScan Filter Count: \d+",
    # Play mode's scene backup, and its serialization.
    r"Loaded scene 'Temp/__Backupscenes/\d+\.backup'",
    r"\t(?:Deserialize|Integration|Integration of assets|Thread Wait Time|Total Operation Time): +%s ms" % NUMBER,
    r"Serialization during (?:Enter|Exit)PlayMode: " + TIMES,
    r"\tDomainReload: " + TIMES,
    r"SpriteAtlasPacking completed in %s sec" % NUMBER,
    # Unloading unused assets, and Mono finalizing the threads of the old
    # domain.
    r"Unloading \d+ Unused Serialized files \(Serialized files now loaded: \d+\)",
    r"Unloading \d+ unused Assets / \((?:%s|Unknown)\)\. Loaded Objects now: \d+\." % SIZE,
    r"Memory consumption went from %s to %s\." % (SIZE, SIZE),
    r"Total: {0} ms \(FindLiveObjects: {0} ms CreateObjectMapping: {0} ms MarkObjects: {0} ms  DeleteObjects: {0} ms\)"
    .format(NUMBER),
    r"Thread 0x[0-9a-f]+ may have been prematurely finalized",
    # What the Test Framework logs without a stack trace: a test setting
    # LogAssert.ignoreFailingMessages, and the run's results file, just
    # before the run's end.
    r"IgnoreFailingMessages:(?:true|false)",
    r"Saving results to: /.*/TestResults\.xml",
)))
# How much of the log's start the mark hashes: the header has the Editor's
# start time, so a new Editor's log differs even at the same length.
MARK_HEAD = 4096


def mark(path):
    """The mark of the log at path as it is now, or "none" when there is
    none: "<device>:<inode>:<size>:<hash of its first bytes>"."""
    try:
        with open(path, "rb") as f:
            stat = os.fstat(f.fileno())
            # No further than the size: the Editor may write more meanwhile.
            head = f.read(min(stat.st_size, MARK_HEAD))
    except OSError:
        return "none"
    return "%d:%d:%d:%s" % (stat.st_dev, stat.st_ino, stat.st_size, hashlib.sha1(head).hexdigest())


def read_since(path, log_mark):
    """(lines since the mark, line number of the first, ""), or (None, 0,
    why) when the log is not the file the mark was taken of."""
    parts = log_mark.split(":")
    if log_mark == "none":
        return None, 0, "there was no Editor log when the run was requested"
    if len(parts) != 4 or not all(re.fullmatch(r"[0-9]+", p) for p in parts[:3]):
        return None, 0, "the Editor log's mark %r is not one reload_flake.py makes" % log_mark
    device, inode, offset = (int(p) for p in parts[:3])
    try:
        with open(path, "rb") as f:
            stat = os.fstat(f.fileno())
            data = f.read()
    except OSError as error:
        return None, 0, "the Editor log cannot be read (%s)" % error
    head = data[:min(offset, MARK_HEAD)]
    if (stat.st_dev, stat.st_ino) != (device, inode) or len(data) < offset or \
            hashlib.sha1(head).hexdigest() != parts[3]:
        return None, 0, "the Editor log is not the file it was when the run was requested (a new Editor?)"
    first_line = data.count(b"\n", 0, offset) + 1
    return data[offset:].decode("utf-8", errors="replace").splitlines(), first_line, ""


def run_section(lines):
    """(start, end) indexes of this run's RUN_STARTED and RUN_FINISHED lines,
    or None when either is missing."""
    start = next((i for i, line in enumerate(lines) if line.startswith(RUN_STARTED)), None)
    if start is None:
        return None
    end = next((i for i in range(start + 1, len(lines)) if lines[i].startswith(RUN_FINISHED)), None)
    return None if end is None else (start, end)




def log_entry(lines, i, end, message, trace, kind, caller, rest, file, line):
    """The index after the log entry at lines[i], or None when it is not
    this one: message (a regular expression for each line), then with trace
    one line or more of an exception's own trace (SERVER_TRACE), then
    LOG_FRAMES, the frame kind (Debug.Log or Debug.LogError), caller (the
    frame that logged it), frames that match rest, a blank line, and the
    "(Filename: ...)" of file (a regular expression) and line."""
    for pattern in message:
        if i >= end or not re.fullmatch(pattern, lines[i]):
            return None
        i += 1
    if trace:
        if i >= end or not SERVER_TRACE.fullmatch(lines[i]):
            return None
        while i < end and SERVER_TRACE.fullmatch(lines[i]):
            i += 1
    for frame in LOG_FRAMES + (kind,):
        if i >= end or lines[i] != frame:
            return None
        i += 1
    if i >= end or not re.fullmatch(caller, lines[i]):
        return None
    i += 1
    while i < end and FRAME.fullmatch(lines[i]) and re.fullmatch(rest, lines[i]):
        i += 1
    if i + 1 >= end or lines[i] != "":
        return None
    match = FILENAME.fullmatch(lines[i + 1])
    if not match or not re.fullmatch(file, match.group(1)) or match.group(2) != str(line):
        return None
    return i + 2



def server_stop_error(lines, i, end):
    """(index after it, its line in BasePipelineServer.cs) when one of
    Pipeline's server stop errors starts at lines[i], or None."""
    for error in SERVER_STOP_ERRORS:
        after = log_entry(lines, i, end, error["message"], error["trace"], DEBUG_LOG_ERROR, error["caller"],
                          SERVER_FRAMES.pattern, SERVER_FILE, error["line"])
        if after is not None:
            return after, error["line"]
    return None


def info_entry(lines, i, end):
    """The index after the Debug.Log of INFO_ENTRIES that starts at
    lines[i], or None."""
    for entry in INFO_ENTRIES:
        after = log_entry(lines, i, end, [entry["message"]], False, DEBUG_LOG, entry["caller"], FRAME.pattern,
                          entry["file"], entry["line"])
        if after is not None:
            return after
    return None


def scan(lines, first, end):
    """Reads lines[first:end] as a reload's window: (the server stop errors
    in it, as (index, line in BasePipelineServer.cs), and the index of its
    first line that is none of the allowed ones, or None)."""
    found = []
    stopping = False
    i = first
    while i < end:
        if stopping:
            error = server_stop_error(lines, i, end)
            if error is not None:
                found.append((i, error[1]))
                i = error[0]
                continue
        after = info_entry(lines, i, end)
        if after is not None:
            i = after
            continue
        if not BENIGN_LINES.fullmatch(lines[i]):
            return found, i
        # The server stop errors only count while a reload stops the server.
        if lines[i] == SERVER_STOPPED:
            stopping = True
        elif lines[i] == DOMAIN_RELOADED:
            stopping = False
        i += 1
    return found, None


def failed_reload_window(lines, start, end, several_tests):
    """(index of the first line of the window of the reload that failed the
    test, "") for the run between the lines start and end, or (None, why)
    when that reload is not known for sure."""
    begins = [i for i in range(start + 1, end) if lines[i] == RELOAD_BEGINS]
    if not begins:
        return None, "the run did not reload the domain"
    if several_tests and len(begins) > 1:
        # The log does not say which test was running in which reload.
        return None, "the run ran more than one test and reloaded the domain %d times" % len(begins)
    last = begins[-1]
    j = last - 1
    while j > start and lines[j].startswith("Reloading assemblies") and lines[j] != PLAY_MODE_RELOAD:
        j -= 1
    if lines[j] != PLAY_MODE_RELOAD:
        return None, "the run's last domain reload was not a Play mode entry"
    if len(begins) == 1:
        return start, ""
    # The previous reload's Play mode ended before the test could yield
    # EnterPlayMode, which takes the error count.
    exits = [i for i in range(begins[-2] + 1, j) if EXITED_PLAY_MODE.fullmatch(lines[i])]
    if not exits:
        return None, "the Editor log has no Play mode exit between the run's last two domain reloads"
    return exits[-1], ""


def judge(status, path, log_mark):
    """(may_retry, why): why is empty when no test failed with MESSAGE."""
    results = [r for r in status.get("results") or [] if isinstance(r, dict)]
    with_message = [r for r in results if r.get("status") == "Failed" and r.get("message") == MESSAGE]
    if not with_message:
        return False, ""
    names = ", ".join(str(r.get("fullName")) for r in with_message)
    head = "not retried: %s failed with %r" % (names, MESSAGE)
    if status.get("status") != "completed":
        return False, "%s, but the run did not complete (%s)" % (head, status.get("status"))
    if len(with_message) > 1:
        return False, "%s: more than one test, and the Editor log does not say which reload was whose" % head
    others = [r for r in results if r is not with_message[0] and r.get("status") not in ("Passed", "Skipped")]
    if others:
        return False, "%s, but %s" % (head, ", ".join(
            "%s is %s" % (r.get("fullName"), r.get("status")) for r in others[:5]))
    lines, first_line, why = read_since(path, log_mark)
    if lines is None:
        return False, "%s, but %s" % (head, why)
    section = run_section(lines)
    if section is None:
        return False, "%s, but the Editor log since the request has no %r and %r of the run" % (
            head, RUN_STARTED.strip(), RUN_FINISHED.strip())
    start, end = section
    # Skipped results count too: a [UnityTest] can enter Play mode and only
    # then Assert.Ignore, so a skipped test may own a reload of the run.
    first, why = failed_reload_window(lines, start, end, len(results) > 1)
    if first is None:
        return False, "%s, but %s" % (head, why)
    found, unknown = scan(lines, first, end)
    window = "log lines %d to %d" % (first_line + first, first_line + end)
    if unknown is not None:
        return False, "%s, but its reload's window (%s) has a line this script does not know, log line %d: %r" % (
            head, window, first_line + unknown, lines[unknown][:120])
    if not found:
        return False, "%s, but its reload's window (%s) has no error of Pipeline's server stopping" % (head, window)
    return True, ("%s failed with %r, and its reload's window (%s) has nothing but what a reload logs and Pipeline's "
                  "server stop error (BasePipelineServer.cs:%s, log line %s): Unity's pipeline server stopping, not "
                  "the test" % (names, MESSAGE, window, ", ".join(str(line) for _, line in found),
                                ", ".join(str(first_line + i) for i, _ in found)))


def main(argv):
    if len(argv) == 3 and argv[1] == "mark":
        print(mark(argv[2]))
        return 0
    if len(argv) != 5 or argv[1] != "judge":
        print("usage: reload_flake.py mark <editor-log> | judge <editor-log> <mark> <status-file>", file=sys.stderr)
        return 2
    try:
        with open(argv[4], encoding="utf-8") as f:
            status = json.load(f)
    except (OSError, ValueError) as error:
        print("reload_flake: cannot read the status: %s" % error, file=sys.stderr)
        return 1
    if not isinstance(status, dict):
        return 1
    may_retry, why = judge(status, argv[2], argv[3])
    if why:
        print(why)
    return 0 if may_retry else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
