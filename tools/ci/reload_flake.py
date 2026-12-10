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

The Test Framework fails the test that is running when the console's error
count went up between saving its state before a domain reload
(TestRunnerStateSerializer.SaveContext, when the test yields EnterPlayMode)
and restoring it afterwards (RestoreContext), with "Errors occurred during
domain reload." and no stack trace. Every Play mode entry reloads the
domain, and com.unity.pipeline 1.0.1 stops its HTTP server then: the
listener's pending accept or an /api/exec request that is still being
answered completes on a thread pool thread that the reload aborts, and
BasePipelineServer logs the ThreadAbortException or ObjectDisposedException
with Debug.LogError (HandleRequests, HandleExecRequest, ProcessRequest).
Nothing in the project can catch that.

A run may be retried only when all of these hold:
- it completed, and exactly one test failed, with exactly that message;
- the Editor log is the file it was when the run was requested, and the
  part written since holds this run's own start and end (the
  TestResultCollector's "Run started" and "Run finished");
- the reloads of the failed test are known for sure: the Editor log has no
  mark of which test is running, so the run must have run that test alone,
  or reloaded the domain once (only the failed test can have entered Play
  mode then);
- in those reloads, BasePipelineServer logged an error, and nothing else
  that looks like one was logged: no other managed error, and no other line
  with a word such as "error", "exception", "assert" or "failed" in it,
  which is how native errors (no managed stack in the log) show. Each reload
  is read from the end of the reload before it (or the run's start), since
  the count is taken when the test yields, before Unity says it reloads, to
  Pipeline's "Reattaching" line after it; a reload that never got there
  stops the retry.
"""

import hashlib
import json
import os
import re
import sys

MESSAGE = "Errors occurred during domain reload."

# This run's own first and last lines (Pipeline's TestResultCollector logs
# them for each run it is asked for).
RUN_STARTED = "[TestResultCollector] Run started"
RUN_FINISHED = "[TestResultCollector] Run finished"
# A log entry of a managed call ends with this line in a batchmode Editor
# log, naming the source file and line of the call that logged it; a blank
# line and the stack trace are before it.
FILENAME = re.compile(r"^\(Filename: (.*) Line: (-?\d+)\)$")
# A managed stack frame: "Namespace.Type:Method (arguments)", with or
# without " (at file:line)".
FRAME = re.compile(r"^[^\s:()]+:[^\s()]+ ?\(.*\)$")
# The managed frames that only an error's stack trace has.
ERROR_FRAMES = (
    "UnityEngine.Debug:LogError",
    "UnityEngine.Debug:LogException",
    "UnityEngine.Debug:LogAssertion",
    "UnityEngine.Debug:Assert",
    "UnityEngine.Logger:LogError",
    "UnityEngine.Logger:LogException",
    "UnityEngine.DebugLogHandler:Internal_LogException",
    "UnityEngine.DebugLogHandler:LogException",
    "UnityEngine.StackTraceUtility:ExtractStringFromExceptionInternal",
)
# The only errors that may be retried: Pipeline's server, stopping.
PIPELINE = "/com.unity.pipeline@"
PIPELINE_SERVER = "BasePipelineServer.cs"
# The lines of an exception's text after its first: its frames, and the
# separators of inner exceptions and rethrows.
EXCEPTION_TRACE = re.compile(r"^\s+at |^\s*---")
# Any other line that looks like an error, whoever logged it. Unity's native
# errors ("Release of invalid GC handle", "Assertion failed on expression",
# "Curl error") have no managed stack, so their words are all there is.
LOOKS_LIKE_ERROR = re.compile(r"error|exception|assert|fail|fatal|crash|abort|invalid|panic|corrupt|leak|sigsegv|sigabrt",
                              re.IGNORECASE)
# Lines with such a word that every reload or test logs and are not errors:
# the domain reload's timings ("\t\t\tLogAssemblyErrors (12ms)"), and the
# Test Framework saying a test set LogAssert.ignoreFailingMessages.
NOT_ERRORS = re.compile(r"^\s+\w+ \(\d+ms\)$|^IgnoreFailingMessages:(true|false)$")
# A domain reload starts with these lines: "Reloading assemblies for play
# mode." and the like, then RELOAD_BEGINS.
RELOAD_STARTS = "Reloading assemblies"
RELOAD_BEGINS = "Begin MonoManager ReloadAssembly"
# What com.unity.pipeline logs once it has resumed the run after the reload.
# The Test Framework has restored the test's state by then, and the errors
# logged when Play mode starts, before that, still count (the ModLoader
# Play tests set LogAssert.ignoreFailingMessages for theirs).
RELOAD_ENDS = "[PipelineTestRunner] Reattaching result collector after domain reload"
# How much of the log's start the mark hashes: the header has the Editor's
# start time, so a new Editor's log differs even at the same length.
MARK_HEAD = 4096


def mark(path):
    """The mark of the log at path as it is now, or "none" when there is
    none: "<device>:<inode>:<size>:<hash of its first bytes>"."""
    try:
        with open(path, "rb") as f:
            stat = os.fstat(f.fileno())
            head = f.read(MARK_HEAD)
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


def reloads(lines, start, end):
    """The domain reloads between the lines start and end: a list of
    (first, last, ended), indexes into lines. A reload's lines run from the
    end of the one before it (or start) to its RELOAD_ENDS line; one that
    never logged that ends where the next reload starts, or at end, and is
    not ended."""
    found = []
    first = start + 1
    reloading = begun = False
    for i in range(start + 1, end):
        line = lines[i]
        if line.startswith(RELOAD_STARTS) or line == RELOAD_BEGINS:
            # The lines of one reload until its RELOAD_BEGINS; any of them
            # after that starts the next one.
            if reloading and begun:
                found.append((first, i - 1, False))
                first = i
                begun = False
            reloading = True
            begun = begun or line == RELOAD_BEGINS
        elif reloading and line.startswith(RELOAD_ENDS):
            found.append((first, i, True))
            first = i + 1
            reloading = begun = False
    if reloading:
        found.append((first, end - 1, False))
    return found


def errors(lines, start, end, first_line):
    """The errors logged between the lines start and end: a dict from line
    index to (from_pipeline_server, "where (log line N)"), one per entry or
    line that looks like an error."""
    found = {}
    covered = set()
    for i in range(start + 1, end):
        match = FILENAME.match(lines[i])
        if not match:
            continue
        # Back over the blank line and the stack trace to the message.
        top = i - 1
        while top > start and not lines[top].strip():
            top -= 1
        while top > start and FRAME.match(lines[top]):
            top -= 1
        stack = lines[top + 1:i]
        covered.update(range(top + 1, i + 1))
        if not any(frame.startswith(ERROR_FRAMES) for frame in stack):
            # Not an error; its message is read as any other line is, since
            # nothing tells it apart from a native line just before it.
            continue
        source = match.group(1)
        where = "%s:%s (log line %d)" % (source.rsplit("/", 1)[-1], match.group(2), first_line + i)
        pipeline = PIPELINE in source and source.endswith("/" + PIPELINE_SERVER)
        if pipeline:
            # Its message: an exception's text, or a line of Pipeline's own
            # followed by one; any line before that is not Pipeline's.
            while top > start and EXCEPTION_TRACE.match(lines[top]):
                top -= 1
            covered.update(range(top, i + 1))
        found[i] = (pipeline, where)
    for i in range(start + 1, end):
        line = lines[i]
        if i in covered or FRAME.match(line) or NOT_ERRORS.match(line) or not LOOKS_LIKE_ERROR.search(line):
            continue
        found[i] = (False, "%r (log line %d)" % (line.strip()[:100], first_line + i))
    return found


def judge(status, path, log_mark):
    """(may_retry, why): why is empty when no test failed with MESSAGE."""
    results = [r for r in status.get("results") or [] if isinstance(r, dict)]
    failed = [r for r in results if r.get("status") == "Failed"]
    with_message = [r for r in failed if r.get("message") == MESSAGE]
    if not with_message:
        return False, ""
    names = ", ".join(str(r.get("fullName")) for r in with_message)
    head = "not retried: %s failed with %r" % (names, MESSAGE)
    if status.get("status") != "completed":
        return False, "not retried: the run did not complete (%s)" % status.get("status")
    if len(with_message) != len(failed):
        others = ", ".join(str(r.get("fullName")) for r in failed if r.get("message") != MESSAGE)
        return False, "%s, but %s failed otherwise" % (head, others)
    if len(with_message) > 1:
        return False, "%s: more than one test, and the Editor log does not say which reload was whose" % head
    lines, first_line, why = read_since(path, log_mark)
    if lines is None:
        return False, "%s, but %s" % (head, why)
    section = run_section(lines)
    if section is None:
        return False, "%s, but the Editor log since the request has no %r and %r of the run" % (
            head, RUN_STARTED, RUN_FINISHED)
    start, end = section
    run_reloads = reloads(lines, start, end)
    ran = [r for r in results if r.get("status") != "Skipped"]
    if len(ran) > 1 and len(run_reloads) != 1:
        return False, ("%s, but the run ran %d tests and reloaded the domain %d times, and the Editor log does "
                       "not say which test a reload belongs to" % (head, len(ran), len(run_reloads)))
    found = errors(lines, start, end, first_line)
    unended = [first_line + last for _, last, ended in run_reloads if not ended]
    if unended:
        return False, "%s, but a domain reload of the run did not end (up to log line %s)" % (
            head, ", ".join(map(str, unended[:5])))
    pipeline, other = [], []
    for reload_first, last, _ in run_reloads:
        for i in range(reload_first, last + 1):
            if i in found:
                (pipeline if found[i][0] else other).append(found[i][1])
    if other:
        return False, "%s, but its domain reloads logged other errors as well: %s" % (head, "; ".join(other[:5]))
    if not pipeline:
        return False, "%s, but com.unity.pipeline logged no error in its domain reloads" % head
    return True, ("%s failed with %r, and in its domain reloads com.unity.pipeline, and nothing else, logged an "
                  "error (%s): Unity's pipeline server stopping, not the test" % (names, MESSAGE, ", ".join(pipeline[:5])))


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
