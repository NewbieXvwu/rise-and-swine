"""Session telemetry for the sandbox: one JSON line per command, standard library only.

Every `rs_sim.py` command, every process that opens a SimHost connection
through the library, every `player.py --daemon` start and every guide that an
acceptance run grades appends one line to a shared file
(/mnt/data/rs-sim-telemetry.jsonl, or RS_SIM_TELEMETRY). `rs_sim.py stats`
summarizes it: where the wall time of a session went, simulating or idle
between commands (the agent thinking, uploading or reading).

A line records the wall start and end (epoch seconds), the command, slot,
level/blueprint/target, frames simulated, attempts, outcome and two gaps:
`sinceLastEnd`, the time since any process last finished a command, and
`idleBefore`, the same gap but 0 when another command was still running. A
small state file next to the log (`.state`, under `.lock`) holds the last end
and the running commands for that.

Lines are chained: each holds the SHA-256 of the line before it (`prev`) and a
sequence number, so `stats` reports a line that was edited, removed or
inserted later. That makes tampering visible, not impossible.

Off the sandbox (no writable /mnt/data and no RS_SIM_TELEMETRY) nothing is
written. A failure to write never fails the command; it prints one warning.
"""
import atexit
import fcntl
import hashlib
import json
import os
import socket
import sys
import time

DEFAULT_PATH = "/mnt/data/rs-sim-telemetry.jsonl"
VERSION = 1
# Kinds that count as work: while one runs, the VM is not idle. A runner or a
# session daemon lives for hours and mostly waits; their work is in the
# commands and jobs they serve.
BUSY_KINDS = ("command", "job")
_ARGV_CHARS = 1000
_warned = []
_current = []


def path():
    value = os.environ.get("RS_SIM_TELEMETRY")
    if value:
        return value
    if os.path.isdir("/mnt/data") and os.access("/mnt/data", os.W_OK):
        return DEFAULT_PATH
    return None


def _warn(error):
    if not _warned:
        _warned.append(error)
        print(f"warning: telemetry not written: {error}", file=sys.stderr)


class _Locked:
    def __init__(self, log):
        self.lock_path = log + ".lock"
        self.handle = None

    def __enter__(self):
        directory = os.path.dirname(os.path.abspath(self.lock_path))
        os.makedirs(directory, exist_ok=True)
        self.handle = open(self.lock_path, "a+")
        fcntl.flock(self.handle, fcntl.LOCK_EX)
        return self

    def __exit__(self, *exc):
        fcntl.flock(self.handle, fcntl.LOCK_UN)
        self.handle.close()


def _alive(pid):
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except OSError:
        return True
    return True


def _read_state(log):
    try:
        with open(log + ".state", encoding="utf-8") as handle:
            state = json.load(handle)
        if isinstance(state, dict):
            state.setdefault("running", {})
            return state
    except (OSError, ValueError):
        pass
    return {"lastEnd": None, "running": {}}


def _write_state(log, state):
    temporary = log + ".state.tmp"
    with open(temporary, "w", encoding="utf-8") as handle:
        json.dump(state, handle, sort_keys=True)
    os.replace(temporary, log + ".state")


def _last_line(log):
    """The file's last complete line (bytes, without the newline), or None."""
    try:
        with open(log, "rb") as handle:
            handle.seek(0, os.SEEK_END)
            size = handle.tell()
            if size == 0:
                return None
            chunk = b""
            position = size
            while position > 0:
                step = min(65536, position)
                position -= step
                handle.seek(position)
                chunk = handle.read(step) + chunk
                body = chunk.rstrip(b"\n")
                if b"\n" in body:
                    return body.rsplit(b"\n", 1)[1]
            return chunk.rstrip(b"\n") or None
    except FileNotFoundError:
        return None


def chain_hash(line):
    return hashlib.sha256(line).hexdigest()


def _append(log, record):
    """Appends one record with its sequence number and the previous line's hash.
    The caller holds the lock."""
    last = _last_line(log)
    sequence = 0
    if last is not None:
        try:
            sequence = int(json.loads(last).get("seq", -1)) + 1
        except (ValueError, AttributeError, TypeError):
            sequence = -1
    record = dict(record, v=VERSION, seq=sequence, prev=chain_hash(last) if last is not None else None)
    line = json.dumps(record, sort_keys=True, separators=(",", ":"), default=str)
    with open(log, "a", encoding="utf-8") as handle:
        handle.write(line + "\n")
        handle.flush()
        os.fsync(handle.fileno())


def append(record):
    """One line outside a command's own (a graded guide, a player restart)."""
    log = path()
    if not log:
        return
    try:
        with _Locked(log):
            _append(log, dict(record, host=socket.gethostname(), pid=os.getpid()))
    except OSError as error:
        _warn(error)


class Command:
    """One command's line: begin() at start, finish() at the end."""

    def __init__(self, kind, command, argv=None, **fields):
        self.kind = kind
        self.fields = {key: value for key, value in fields.items() if value is not None}
        self.fields["command"] = command
        if argv is not None:
            self.fields["argv"] = " ".join(argv)[:_ARGV_CHARS]
        self.frames = 0
        self.attempts = 0
        self.start = None
        self.token = None
        self.finished = False

    def begin(self):
        self.start = time.time()
        self.token = f"{os.getpid()}-{self.start:.6f}"
        log = path()
        if log:
            try:
                with _Locked(log):
                    state = _read_state(log)
                    running = {token: entry for token, entry in state["running"].items()
                               if isinstance(entry, dict) and _alive(entry.get("pid", 0))}
                    last = state.get("lastEnd")
                    self.fields["sinceLastEnd"] = round(self.start - last, 3) if last else None
                    self.fields["concurrent"] = len(running)
                    self.fields["idleBefore"] = (0.0 if running else
                                                 round(max(0.0, self.start - last), 3) if last else None)
                    if self.kind in BUSY_KINDS:
                        running[self.token] = {"pid": os.getpid(), "start": self.start, "command": self.fields["command"]}
                    state["running"] = running
                    _write_state(log, state)
            except OSError as error:
                _warn(error)
        _current.append(self)
        return self

    def update(self, **fields):
        self.fields.update({key: value for key, value in fields.items() if value is not None})

    def finish(self, outcome, **fields):
        if self.finished:
            return
        self.finished = True
        if self in _current:
            _current.remove(self)
        self.update(**fields)
        end = time.time()
        log = path()
        if not log:
            return
        record = dict(self.fields, kind=self.kind, start=round(self.start, 3), end=round(end, 3),
                      wall=round(end - self.start, 3), frames=self.frames, attempts=self.attempts,
                      outcome=outcome, host=socket.gethostname(), pid=os.getpid())
        try:
            with _Locked(log):
                state = _read_state(log)
                state["running"].pop(self.token, None)
                if self.kind in BUSY_KINDS:
                    state["lastEnd"] = max(end, state.get("lastEnd") or 0)
                _write_state(log, state)
                _append(log, record)
        except OSError as error:
            _warn(error)


def current():
    return _current[-1] if _current else None


def begin(kind, command, argv=None, **fields):
    return Command(kind, command, argv, **fields).begin()


def ensure_library_command():
    """A process that drives a SimHost without the command line (a script that
    imports rs_sim) still gets a line, written when it exits."""
    if _current:
        return
    command = begin("command", "library", argv=[os.path.basename(sys.argv[0] or "python")] + sys.argv[1:])
    atexit.register(lambda: command.finish("exit"))


def count_frames(frames):
    if frames > 0 and _current:
        _current[-1].frames += frames


def count_attempt():
    if _current:
        _current[-1].attempts += 1


# Reading and summarizing a log.


def read(log):
    """(records, problems): every parsed line, and each break in the chain."""
    records, problems = [], []
    previous = None
    expected = 0
    with open(log, "rb") as handle:
        for number, raw in enumerate(handle, 1):
            line = raw.rstrip(b"\n")
            if not line:
                continue
            try:
                record = json.loads(line)
            except ValueError:
                problems.append(f"line {number}: not JSON")
                previous = line
                expected += 1
                continue
            wanted = chain_hash(previous) if previous is not None else None
            if record.get("prev") != wanted:
                problems.append(f"line {number}: the previous line was changed, removed or inserted")
            if record.get("seq") != expected:
                problems.append(f"line {number}: sequence {record.get('seq')}, expected {expected}")
                if isinstance(record.get("seq"), int):
                    expected = record["seq"]
            records.append(record)
            previous = line
            expected += 1
    return records, problems


def union(intervals):
    """Merged [start, end] intervals, sorted."""
    merged = []
    for start, end in sorted(intervals):
        if merged and start <= merged[-1][1]:
            merged[-1][1] = max(merged[-1][1], end)
        else:
            merged.append([start, end])
    return merged


GAP_BUCKETS = ((10, "<10 s"), (30, "10-30 s"), (60, "30 s-1 min"), (300, "1-5 min"), (900, "5-15 min"),
               (3600, "15-60 min"), (float("inf"), ">1 h"))


def summarize(records, top=15):
    """The numbers `rs_sim.py stats` prints, as a dict."""
    timed = [r for r in records if isinstance(r.get("start"), (int, float)) and isinstance(r.get("end"), (int, float))]
    busy_records = [r for r in timed if r.get("kind") in BUSY_KINDS]
    summary = {"records": len(records)}
    if not timed:
        return dict(summary, wall=0.0)
    first = min(r["start"] for r in timed)
    last = max(r["end"] for r in timed)
    wall = last - first
    busy = union([[r["start"], r["end"]] for r in busy_records])
    busy_seconds = sum(end - start for start, end in busy)
    gaps = [b[0] - a[1] for a, b in zip(busy, busy[1:])]
    histogram = []
    lower = 0
    for upper, label in GAP_BUCKETS:
        inside = [gap for gap in gaps if lower <= gap < upper]
        histogram.append({"bucket": label, "count": len(inside), "seconds": round(sum(inside), 1)})
        lower = upper
    summary.update(first=first, last=last, wall=round(wall, 1), busy=round(busy_seconds, 1),
                   idle=round(wall - busy_seconds, 1), idleGaps=histogram)

    slots = {}
    for record in busy_records:
        slot = record.get("slot")
        if slot is None:
            continue
        entry = slots.setdefault(slot, {"intervals": [], "frames": 0, "frameSeconds": 0.0, "commands": 0})
        entry["intervals"].append([record["start"], record["end"]])
        entry["commands"] += 1
        if record.get("frames"):
            entry["frames"] += record["frames"]
            entry["frameSeconds"] += record["end"] - record["start"]
    for record in timed:
        if record.get("kind") == "player-restart" and record.get("slot") is not None:
            entry = slots.setdefault(record["slot"], {"intervals": [], "frames": 0, "frameSeconds": 0.0, "commands": 0})
            entry["restarts"] = entry.get("restarts", 0) + 1
            entry["restartSeconds"] = entry.get("restartSeconds", 0.0) + record["end"] - record["start"]
    summary["slots"] = {}
    for slot, entry in sorted(slots.items(), key=lambda item: str(item[0])):
        seconds = sum(end - start for start, end in union(entry["intervals"]))
        summary["slots"][str(slot)] = {
            "busy": round(seconds, 1), "busyPercent": round(100 * seconds / wall, 1) if wall else 0.0,
            "commands": entry["commands"], "frames": entry["frames"],
            "framesPerSecond": round(entry["frames"] / entry["frameSeconds"], 1) if entry["frameSeconds"] else None,
            "restarts": entry.get("restarts", 0),
            "restartSeconds": round(entry.get("restartSeconds", 0.0), 1)}

    commands = {}
    for record in busy_records:
        name = record.get("command", "?")
        entry = commands.setdefault(name, {"count": 0, "seconds": 0.0, "frames": 0, "failed": 0})
        entry["count"] += 1
        entry["seconds"] += record["end"] - record["start"]
        entry["frames"] += record.get("frames") or 0
        entry["failed"] += record.get("outcome") not in ("ok", "exit")
    summary["commands"] = {name: dict(entry, seconds=round(entry["seconds"], 1)) for name, entry in
                           sorted(commands.items(), key=lambda item: -item[1]["seconds"])}

    # Acceptance on seeds the caller chose (`guides --seed-list`) repeats a
    # run; it is no acceptance of its own.
    summary["pinnedSeedAcceptance"] = sum(1 for r in busy_records if r.get("command") == "guides"
                                          and r.get("seedSource") == "given")
    jobs = [r for r in busy_records if r.get("job")]
    waits = [r["queueWait"] for r in jobs if isinstance(r.get("queueWait"), (int, float))]
    summary["jobs"] = {"count": len(jobs), "queueWaitMean": round(sum(waits) / len(waits), 1) if waits else None,
                       "queueWaitMax": round(max(waits), 1) if waits else None}

    # Time per blueprint: graded guides carry their own time; a command that
    # graded several guides is not counted again for its blueprints.
    targets = {}
    for record in timed:
        if record.get("kind") not in BUSY_KINDS + ("guide",) or record.get("children") or not record.get("level"):
            continue
        key = f"{record['level']}/{record.get('blueprint') or '?'}"
        entry = targets.setdefault(key, {"seconds": 0.0, "frames": 0, "commands": 0, "targets": set(),
                                         "accepted": False})
        entry["seconds"] += record["end"] - record["start"]
        entry["frames"] += record.get("frames") or 0
        entry["commands"] += 1
        if record.get("target") is not None:
            entry["targets"].add(json.dumps(record["target"]))
        entry["accepted"] = entry["accepted"] or bool(record.get("accepted"))
    ranked = sorted(targets.items(), key=lambda item: -item[1]["seconds"])
    summary["blueprints"] = len(targets)
    summary["blueprintSeconds"] = round(sum(entry["seconds"] for entry in targets.values()), 1)
    summary["topBlueprints"] = [
        {"blueprint": key, "seconds": round(entry["seconds"], 1), "frames": entry["frames"],
         "commands": entry["commands"], "targets": [json.loads(t) for t in sorted(entry["targets"])],
         "accepted": entry["accepted"]} for key, entry in ranked[:top]]
    return summary


BUDGET_SECONDS = 45 * 60
BUDGET_APPROACHES = 3
# Three approaches close a target only after this much eligible time: on
# 2026-12-10 the sandbox closed 35 primary targets with three one-seed drafts
# each, a median of 145 s and as little as 9 s of the 45-minute budget.
BUDGET_FLOOR_SECONDS = 20 * 60


def blueprint_budget(records, key):
    """The work spent on one blueprint, for PRO_TASK.md's per-target budget.

    Eligible time is the union of the intervals of every command and graded
    guide on the blueprint, each from the pause before it (the agent's
    thinking; not for a job, which the runner starts) to its end: time on
    another blueprint does not count, and two overlapping jobs count once.
    An approach is a guide file graded on the blueprint, by `trial` or
    `guides`; its revisions are its distinct SHA-256s. The budget is spent
    at 45 minutes, or at three approaches once 20 minutes have been spent."""
    level, _, blueprint = key.rpartition("/")
    intervals, approaches = [], {}
    for record in records:
        if record.get("level") != level or record.get("blueprint") != blueprint:
            continue
        if record.get("kind") not in BUSY_KINDS + ("guide",) or record.get("children"):
            continue
        if not isinstance(record.get("start"), (int, float)) or not isinstance(record.get("end"), (int, float)):
            continue
        thought = 0.0 if record.get("job") else (record.get("idleBefore") or 0.0)
        intervals.append([record["start"] - thought, record["end"]])
        guide = record.get("guide")
        if guide and (record.get("kind") == "guide" or record.get("command") == "trial"):
            entry = approaches.setdefault(guide, {"guide": guide, "revisions": set(), "trials": 0, "acceptances": 0,
                                                  "accepted": False, "deliverable": False, "bestPasses": None})
            if record.get("guideSha256"):
                entry["revisions"].add(record["guideSha256"])
            if record.get("kind") == "guide":
                entry["acceptances"] += 1
                entry["accepted"] = entry["accepted"] or bool(record.get("accepted"))
                entry["deliverable"] = entry["deliverable"] or bool(record.get("deliverable"))
                if isinstance(record.get("passes"), int):
                    entry["bestPasses"] = max(entry["bestPasses"] or 0, record["passes"])
            else:
                entry["trials"] += 1
    eligible = sum(end - start for start, end in union(intervals))
    listed = [dict(entry, revisions=len(entry["revisions"])) for _, entry in sorted(approaches.items())]
    return {"blueprint": key, "eligibleSeconds": round(eligible, 1), "budgetSeconds": BUDGET_SECONDS,
            "approaches": listed, "budgetApproaches": BUDGET_APPROACHES,
            "budgetFloorSeconds": BUDGET_FLOOR_SECONDS,
            "firstStart": min((start for start, _ in intervals), default=None),
            "lastEnd": max((end for _, end in intervals), default=None),
            "budgetSpent": eligible >= BUDGET_SECONDS
            or (len(listed) >= BUDGET_APPROACHES and eligible >= BUDGET_FLOOR_SECONDS)}


# Acceptance discipline, read from the same lines. `rs_sim.py guides` refuses
# an acceptance run in a sandbox whose telemetry shows no 10/10 trial of the
# revision, or a target that already had its two acceptance runs. The CI
# smoke's package check passes --package-acceptance, so it is not bound by a
# sandbox session's rules; off the sandbox there is no log at all.

def trial_of(records, guide, sha256):
    """The last trial of this exact guide revision, or None.

    A revision is a guide path and its SHA-256: the same content saved under
    another name is another approach."""
    found = None
    for record in records:
        if (record.get("kind") == "command" and record.get("command") == "trial"
                and record.get("guide") == guide and record.get("guideSha256") == sha256):
            found = record
    return found


def accepted_revision(records, guide, logic_sha256=None, sha256=None):
    """The latest accepted (every seed passed) revision of this guide with the same logic.

    A guide whose current source matches no accepted revision by SHA-256 may
    still match one by `guideLogicSha256`: docstrings, comments and
    formatting-only print calls do not change the guide logic (guide_header),
    so such a revision needs no new acceptance."""
    found = None
    for record in records:
        if record.get("kind") != "guide" or record.get("command") != "guides" or record.get("packageAcceptance"):
            continue
        if record.get("guide") != guide or record.get("seedSource") == "given":
            continue
        passed = record.get("everySeedPassed") if "everySeedPassed" in record else record.get("deliverable")
        if not (record.get("accepted") and passed):
            continue
        if ((logic_sha256 is not None and record.get("guideLogicSha256") == logic_sha256)
                or (sha256 is not None and record.get("guideSha256") == sha256)):
            found = record
    return found


def acceptance_runs(records, level, blueprint, target):
    """How many complete acceptance gradings this target has had.

    One `guides` line per guide of a completed run; `--seed-list` repeats a
    run and accepts nothing, so it does not count. A run cut short before a
    guide finished leaves no line for it."""
    wanted = json.dumps(target, sort_keys=True)
    count = 0
    for record in records:
        if record.get("kind") != "guide" or record.get("command") != "guides" or record.get("packageAcceptance"):
            continue
        if record.get("seedSource") == "given" or record.get("target") is None:
            continue
        if (record.get("level"), record.get("blueprint"),
                json.dumps(record.get("target"), sort_keys=True)) == (level, blueprint, wanted):
            count += 1
    return count


def _duration(seconds):
    if seconds is None:
        return "-"
    if seconds >= 3600:
        return f"{seconds / 3600:.2f} h"
    if seconds >= 60:
        return f"{seconds / 60:.1f} min"
    return f"{seconds:.1f} s"


def format_summary(log, summary, problems):
    lines = [f"telemetry {log}: {summary['records']} records, "
             + ("chain intact" if not problems else f"{len(problems)} chain problems: " + "; ".join(problems[:5]))]
    if not summary.get("wall"):
        lines.append("no timed records")
        return "\n".join(lines)
    wall = summary["wall"]
    stamp = lambda value: time.strftime("%Y-%m-%d %H:%M:%S", time.gmtime(value))
    lines.append(f"session {stamp(summary['first'])} to {stamp(summary['last'])} UTC: {_duration(wall)} wall")
    lines.append(f"busy (a command or job running): {_duration(summary['busy'])} ({100 * summary['busy'] / wall:.0f}%); "
                 f"idle (nothing running: thinking, uploads): {_duration(summary['idle'])} ({100 * summary['idle'] / wall:.0f}%)")
    lines.append("idle gaps between busy periods:")
    for bucket in summary["idleGaps"]:
        if bucket["count"]:
            lines.append(f"  {bucket['bucket']:>11}: {bucket['count']:5d} gaps, {_duration(bucket['seconds'])}")
    lines.append("slots:")
    for slot, entry in summary["slots"].items():
        rate = f"{entry['framesPerSecond']} frames/s" if entry["framesPerSecond"] else "no frames"
        lines.append(f"  slot {slot}: busy {_duration(entry['busy'])} ({entry['busyPercent']}%), {entry['commands']} commands, "
                     f"{entry['frames']} frames, {rate}, {entry['restarts']} player restarts ({_duration(entry['restartSeconds'])})")
    lines.append("commands:")
    for name, entry in summary["commands"].items():
        lines.append(f"  {name:>12}: {entry['count']:5d} runs, {_duration(entry['seconds'])}, {entry['frames']} frames, "
                     f"{entry['failed']} not ok")
    if summary.get("pinnedSeedAcceptance"):
        lines.append(f"WARNING: {summary['pinnedSeedAcceptance']} acceptance runs used given seeds (--seed-list); "
                     "they repeat a run and accept nothing")
    jobs = summary["jobs"]
    if jobs["count"]:
        lines.append(f"jobs: {jobs['count']}, queue wait mean {_duration(jobs['queueWaitMean'])}, max {_duration(jobs['queueWaitMax'])}")
    lines.append(f"blueprints worked on: {summary['blueprints']}, {_duration(summary['blueprintSeconds'])} in all; most time:")
    for entry in summary["topBlueprints"]:
        lines.append(f"  {_duration(entry['seconds']):>9} {entry['blueprint']} targets {entry['targets'] or '-'}, "
                     f"{entry['commands']} commands, {entry['frames']} frames{', accepted' if entry['accepted'] else ''}")
    return "\n".join(lines)
