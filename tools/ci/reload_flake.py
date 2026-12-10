"""Tells whether a failed Unity test run failed only because Unity's own
com.unity.pipeline package logged an error during a domain reload, so the
local Unity check may run it once more (tools/ci/unity-test-run.sh).

Usage: reload_flake.py <editor-log> <offset> <status-file>

<status-file> holds the run's final status as `unity command test status`
gave it, <editor-log> is the Editor's -logFile, and <offset> its size in
bytes when the run was requested. Exits 0 when the run may be retried, and
prints why; exits 1 when it may not, and prints why only when some test
failed with the domain reload message (so the check's log says that this
one is not the known flake); exits 2 on bad arguments.

The Test Framework fails the test that is running when the console's error
count went up between saving its state before a domain reload and
restoring it afterwards (TestRunnerStateSerializer.RestoreContext), with
"Errors occurred during domain reload." and no stack trace. Every Play mode
entry reloads the domain, and com.unity.pipeline 1.0.1 stops its HTTP
server then: the listener's pending accept or an /api/exec request that is
still being answered completes on a thread pool thread that the reload
aborts, and BasePipelineServer logs the ThreadAbortException or
ObjectDisposedException with Debug.LogError (HandleRequests,
HandleExecRequest, ProcessRequest). Nothing in the project can catch that.

A run may be retried only when both hold:
- it completed, and every failed test failed with exactly that message;
- in the Editor log written since the request, at least as many domain
  reloads as there are such tests had an error logged from
  com.unity.pipeline and no managed error from anywhere else
  (Debug.LogError, Debug.LogException, Debug.LogAssertion, or a logged
  exception), since one reload fails at most the one test it interrupted.
Other reloads of the run may have errors of their own: a test that expects
them sets LogAssert.ignoreFailingMessages (the ModLoader Play tests do), and
the log does not say which test a reload belongs to. A native error has no
managed stack in the log and is not seen. Either way a real failure fails
the one retry as well, unless it is itself intermittent.
"""

import json
import re
import sys

MESSAGE = "Errors occurred during domain reload."

# A log entry of a managed call ends with this line in a batchmode Editor
# log, naming the source file and line of the call that logged it.
FILENAME = re.compile(r"^\(Filename: (.*) Line: (-?\d+)\)$")
# The managed frames that only an error's stack trace has.
ERROR_FRAMES = (
    "UnityEngine.Debug:LogError",
    "UnityEngine.Debug:LogException",
    "UnityEngine.Debug:LogAssertion",
    "UnityEngine.DebugLogHandler:Internal_LogException",
    "UnityEngine.DebugLogHandler:LogException",
    "UnityEngine.StackTraceUtility:ExtractStringFromExceptionInternal",
)
PIPELINE = "/com.unity.pipeline@"
# A domain reload starts with these lines: "Reloading assemblies for play
# mode." and the like, then RELOAD_BEGINS.
RELOAD_STARTS = "Reloading assemblies"
RELOAD_BEGINS = "Begin MonoManager ReloadAssembly"
# What com.unity.pipeline logs once it has resumed the run after the reload.
# The Test Framework has restored the test's state by then, and the errors
# logged when Play mode starts, before that, still count (the ModLoader
# Play tests set LogAssert.ignoreFailingMessages for theirs).
RELOAD_ENDS = "[PipelineTestRunner] Reattaching result collector after domain reload"


def reload_errors(lines, first_line):
    """The managed errors logged in each domain reload of the log's lines: a
    list of (pipeline, other) per reload, each a list of "file:line (log
    line N)". A reload runs from its first RELOAD_STARTS line to
    RELOAD_ENDS, or to the next reload or the end of the log when that never
    comes."""
    reloads = []
    current = None
    begun = False
    entry_is_error = False
    for number, raw in enumerate(lines, first_line):
        line = raw.rstrip("\r\n")
        if line.startswith(RELOAD_STARTS) or line == RELOAD_BEGINS:
            # The lines of one reload until its RELOAD_BEGINS; any of them
            # after that starts the next one.
            if current is None or begun:
                current = ([], [])
                reloads.append(current)
                begun = False
                entry_is_error = False
            begun = begun or line == RELOAD_BEGINS
            continue
        if line.startswith(ERROR_FRAMES):
            entry_is_error = True
            continue
        match = FILENAME.match(line)
        if match:
            if current is not None and entry_is_error:
                source = match.group(1)
                where = "%s:%s (log line %d)" % (source.rsplit("/", 1)[-1], match.group(2), number)
                (current[0] if PIPELINE in source else current[1]).append(where)
            entry_is_error = False
            continue
        if line.startswith(RELOAD_ENDS):
            # The entry of this message itself is not an error, and the
            # errors after it are not the reload's.
            current = None
            begun = False
    return reloads


def judge(status, log_bytes, offset):
    """(may_retry, why): why is empty when no test failed with MESSAGE."""
    results = status.get("results") or []
    failed = [r for r in results if isinstance(r, dict) and r.get("status") == "Failed"]
    with_message = [r for r in failed if r.get("message") == MESSAGE]
    if not with_message:
        return False, ""
    names = ", ".join(str(r.get("fullName")) for r in with_message)
    if status.get("status") != "completed":
        return False, "not retried: the run did not complete (%s)" % status.get("status")
    if len(with_message) != len(failed):
        others = ", ".join(str(r.get("fullName")) for r in failed if r.get("message") != MESSAGE)
        return False, "not retried: %s failed with %r, but %s failed otherwise" % (names, MESSAGE, others)
    if offset > len(log_bytes):
        return False, ("not retried: %s failed with %r, and the Editor log is shorter than when the run "
                       "was requested (a new Editor?), so what was logged cannot be read" % (names, MESSAGE))
    first_line = log_bytes.count(b"\n", 0, offset) + 1
    lines = log_bytes[offset:].decode("utf-8", errors="replace").splitlines()
    reloads = reload_errors(lines, first_line)
    pipeline_only = [errors for errors, other in reloads if errors and not other]
    if len(pipeline_only) < len(with_message):
        mixed = [where for errors, other in reloads if errors and other for where in other]
        return False, ("not retried: %s failed with %r, but only %d domain reload(s) of the run had errors "
                       "from com.unity.pipeline alone%s" % (
                           names, MESSAGE, len(pipeline_only),
                           " (others with it: %s)" % ", ".join(mixed[:5]) if mixed else ""))
    return True, ("%s failed with %r, and in %d domain reload(s) of the run com.unity.pipeline, and nothing "
                  "else, logged an error (%s): Unity's pipeline server stopping, not the test"
                  % (names, MESSAGE, len(pipeline_only), ", ".join(errors[0] for errors in pipeline_only[:5])))


def main(argv):
    if len(argv) != 4 or not re.fullmatch(r"[0-9]+", argv[2]):
        print("usage: reload_flake.py <editor-log> <offset> <status-file>", file=sys.stderr)
        return 2
    try:
        with open(argv[3], encoding="utf-8") as f:
            status = json.load(f)
    except (OSError, ValueError) as error:
        print("reload_flake: cannot read the status: %s" % error, file=sys.stderr)
        return 1
    if not isinstance(status, dict):
        return 1
    try:
        with open(argv[1], "rb") as f:
            log_bytes = f.read()
    except OSError:
        log_bytes = b""
    may_retry, why = judge(status, log_bytes, int(argv[2]))
    if why:
        print(why)
    return 0 if may_retry else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv))
