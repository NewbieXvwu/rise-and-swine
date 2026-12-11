"""A job queue for the sandbox players: submit a run, keep working, collect it later.

    rs_sim.py jobs submit [--name NAME] -- guides --filter '^episode_1/level_05/' --report /mnt/data/r.json
    rs_sim.py jobs status
    rs_sim.py jobs wait <id>... [--timeout 40]
    rs_sim.py jobs result <id> [--tail 40]
    rs_sim.py jobs cancel <id>...
    rs_sim.py jobs runner [--players N] [--graphics small]

`submit` checks the command and returns its id at once. A job is one
`rs_sim.py` command that needs a player: `guides` (acceptance, which draws
its own seeds from the OS as always), `trial`, `coverage` or `describe`
without a screenshot. The runner gives it `--host`; a job may not name one,
nor `--shutdown`. Jobs never take screenshots: start a player of your own
for a session that renders.

One runner per VM holds `runner.lock` in the job directory
(/mnt/data/rs-sim-jobs, or RS_SIM_JOBS); `submit` starts it when none runs. It
starts players through `sandbox/player.py --daemon` on free slots only, at
most the slot count, keeps each player for the next job, and runs every
queued job on an idle player, first submitted first. A player idle for
`--idle-timeout` seconds while nothing is queued is shut down, so its slot is
free for an agent's own session; the runner exits after `--linger` seconds
with nothing to do.

Each job is a directory `<id>/` with `job.json` (the command), `status.json`
(queued, running, done, failed or cancelled; slot, times, exit code) and
`output.log` (the command's output).
"""
import fcntl
import json
import os
import signal
import subprocess
import sys
import time

from guide_api import SimError

DEFAULT_DIRECTORY = "/mnt/data/rs-sim-jobs"
ALLOWED = ("guides", "trial", "coverage", "describe")
# The runner owns the player: its address and its life.
FORBIDDEN = ("--host", "--shutdown", "--screenshot")
TERMINAL = ("done", "failed", "cancelled")
MAX_LAUNCH_FAILURES = 3
RS_SIM = os.path.join(os.path.dirname(os.path.abspath(__file__)), "rs_sim.py")


def job_directory():
    path = os.environ.get("RS_SIM_JOBS") or DEFAULT_DIRECTORY
    os.makedirs(path, exist_ok=True)
    return path


def write_json(path, value):
    temporary = path + ".tmp"
    with open(temporary, "w", encoding="utf-8") as handle:
        json.dump(value, handle, indent=1, sort_keys=True)
        handle.write("\n")
    os.replace(temporary, path)


def read_json(path, default=None):
    try:
        with open(path, encoding="utf-8") as handle:
            return json.load(handle)
    except (OSError, ValueError):
        return default


def alive(pid):
    if not isinstance(pid, int) or pid <= 0:
        return False
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except OSError:
        return True
    return True


def validate(words, build_parser):
    """(rs_sim arguments, parsed options) of a job; raises SimError.

    The checks read the parsed options, so an abbreviation (`--shut`,
    `--seed`) cannot slip past them."""
    if words and words[0] == "--":
        words = words[1:]
    if not words:
        raise SimError("jobs submit needs an rs_sim command: jobs submit -- guides --filter ...")
    if words[0] not in ALLOWED:
        raise SimError(f"a job runs {', '.join(ALLOWED)}, not {words[0]}; sessions and selftest need a player of your own")
    try:
        options = build_parser().parse_args(words)
    except SystemExit:
        raise SimError(f"rs_sim.py {' '.join(words)} does not parse (see the message above)") from None
    if options.host is not None or getattr(options, "shutdown", False):
        raise SimError("a job may not pass --host or --shutdown: the runner gives it a player and keeps it")
    if getattr(options, "screenshot", None):
        raise SimError("a job takes no screenshots; use a player of your own")
    # Acceptance in a job always draws its seeds from the OS. `guides
    # --seed-list` (repeating an earlier run) stays a direct command, whose
    # report says seedSource "given" and whose telemetry line says so too.
    if options.command == "guides" and options.seed_list:
        raise SimError("an acceptance job draws its own seeds; --seed-list is for repeating a run by hand")
    if options.command == "guides" and options.package_acceptance:
        raise SimError("--package-acceptance is the CI smoke's package check; a sandbox accepts only after a trial")
    return words, options


def outputs(words, options, cwd):
    """The files a job writes, as absolute paths."""
    found = []
    if getattr(options, "report", None):
        found.append(os.path.abspath(os.path.join(cwd, options.report)))
    if options.command == "describe":
        found.append(os.path.abspath(os.path.join(cwd, options.output)))
    return found


class _FileLock:
    def __init__(self, path):
        self.path = path
        self.handle = None

    def __enter__(self):
        self.handle = open(self.path, "a+")
        fcntl.flock(self.handle, fcntl.LOCK_EX)
        return self

    def __exit__(self, *exc):
        fcntl.flock(self.handle, fcntl.LOCK_UN)
        self.handle.close()


class Queue:
    def __init__(self, path=None):
        self.path = path or job_directory()

    def job_path(self, job_id, name=""):
        if not job_id or "/" in job_id or job_id.startswith("."):
            raise SimError(f"no job {job_id}")
        return os.path.join(self.path, job_id, name)

    def locked(self):
        """The queue lock: submissions, ids and a runner's exit take it, so a
        job is never submitted between a runner's last look and its exit."""
        return _FileLock(os.path.join(self.path, "queue.lock"))

    def submit(self, words, name=None, cwd=None, options=None, start_runner=None):
        """Queues a job; start_runner() (under the queue lock) makes sure a runner takes it."""
        cwd = cwd or os.getcwd()
        with self.locked():
            sequence = int(read_json(os.path.join(self.path, "sequence.json"), {"next": 1})["next"])
            # Ids sort in submission order: the sequence first.
            job_id = f"j{sequence:07d}-{time.strftime('%Y%m%d-%H%M%S', time.gmtime())}"
            if options is not None and options.command in ("guides", "trial", "coverage") and not options.report:
                # Every acceptance and trial leaves its evidence in its own directory.
                words = words + ["--report", os.path.join(self.path, job_id, "report.json")]
                options.report = words[-1]
            written = outputs(words, options, cwd) if options is not None else []
            for other in self.ids():
                if self.status(other).get("state") in TERMINAL:
                    continue
                clash = set(written) & set(self.job(other).get("outputs") or [])
                if clash:
                    raise SimError(f"job {other} writes {sorted(clash)[0]} too; give this job another path")
            write_json(os.path.join(self.path, "sequence.json"), {"next": sequence + 1})
            staging = os.path.join(self.path, f".{job_id}.tmp")
            os.makedirs(staging)
            write_json(os.path.join(staging, "job.json"), {"id": job_id, "name": name, "args": words, "cwd": cwd,
                                                           "submitted": time.time(), "outputs": written})
            write_json(os.path.join(staging, "status.json"), {"state": "queued", "tries": 0})
            # A job appears whole or not at all.
            os.rename(staging, self.job_path(job_id))
            runner = start_runner() if start_runner else None
        return job_id, runner

    def ids(self):
        return sorted(name for name in os.listdir(self.path)
                      if name.startswith("j") and os.path.isfile(os.path.join(self.path, name, "job.json")))

    def job(self, job_id):
        job = read_json(self.job_path(job_id, "job.json"))
        if job is None:
            raise SimError(f"no job {job_id} in {self.path}")
        return job

    def status(self, job_id):
        return read_json(self.job_path(job_id, "status.json"), {"state": "queued", "tries": 0})

    def set_status(self, job_id, **fields):
        status = self.status(job_id)
        status.update(fields)
        write_json(self.job_path(job_id, "status.json"), status)
        return status

    def runner_running(self):
        handle = open(os.path.join(self.path, "runner.lock"), "a+")
        with handle:
            try:
                fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError:
                return True
            fcntl.flock(handle, fcntl.LOCK_UN)
            return False

    def start_runner(self):
        """Starts a detached runner unless one holds the lock (a second one exits at once)."""
        if self.runner_running():
            return "running"
        with open(os.path.join(self.path, "runner.log"), "a", encoding="utf-8") as log:
            subprocess.Popen([sys.executable, "-I", "-B", RS_SIM, "jobs", "runner"], stdout=log, stderr=subprocess.STDOUT,
                             stdin=subprocess.DEVNULL, start_new_session=True, cwd=self.path)
        return "started"


def default_player_command(binary, graphics, slot_dir=None):
    player = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "sandbox", "player.py")

    def command(ready_file):
        words = [sys.executable, "-I", "-B", player, "--binary", binary, "--daemon", "--ready-file", ready_file,
                 "--graphics", graphics, "--slot-timeout", "5"]
        if slot_dir:
            words += ["--slot-dir", slot_dir]
        return words
    return command


class Player:
    def __init__(self, ready_file, launcher):
        self.ready_file = ready_file
        self.launcher = launcher
        self.started = time.monotonic()
        self.endpoint = None
        self.job = None
        self.idle_since = time.monotonic()
        self.failed = None

    def poll(self):
        """starting, ready or failed."""
        if self.failed:
            return "failed"
        if self.endpoint is None:
            if os.path.exists(self.ready_file):
                self.endpoint = read_json(self.ready_file)
                if not isinstance(self.endpoint, dict) or "address" not in self.endpoint:
                    self.endpoint = None
                    return "starting"
                self.idle_since = time.monotonic()
            elif os.path.exists(self.ready_file + ".error"):
                with open(self.ready_file + ".error", encoding="utf-8") as handle:
                    self.failed = handle.read().strip() or "the player did not start"
                return "failed"
            elif self.launcher.poll() not in (None, 0):
                self.failed = f"player.py exited with {self.launcher.returncode}"
                return "failed"
            elif time.monotonic() - self.started > 300:
                self.failed = "the player was not ready within 300 s"
                return "failed"
            else:
                return "starting"
        if not alive(self.endpoint.get("pid")):
            self.failed = "the supervisor exited"
            return "failed"
        return "ready"

    def stop(self, shutdown):
        if self.endpoint and alive(self.endpoint.get("pid")):
            try:
                shutdown(self.endpoint["address"])
            except Exception:
                pass
            deadline = time.monotonic() + 15
            while alive(self.endpoint.get("pid")) and time.monotonic() < deadline:
                if self.launcher is not None:
                    # A player that is our own child would stay a zombie.
                    self.launcher.poll()
                time.sleep(0.1)
            if alive(self.endpoint.get("pid")):
                try:
                    os.kill(self.endpoint["pid"], signal.SIGTERM)
                except OSError:
                    pass
        elif self.launcher is not None and self.launcher.poll() is None:
            self.launcher.terminate()
        for path in (self.ready_file, self.ready_file + ".error"):
            try:
                os.remove(path)
            except OSError:
                pass


def player_shutdown(connection_class):
    def shutdown(address):
        """Asks a player to exit; its supervisor then releases the slot."""
        connection = connection_class(address, timeout=5)
        try:
            connection.request("shutdown")
        finally:
            connection.close()
    return shutdown


class Runner:
    def __init__(self, queue, player_command, capacity, free_slots, shutdown, idle_timeout=300.0, linger=600.0,
                 log=print, poll=0.25):
        self.queue = queue
        self.player_command = player_command
        self.capacity = capacity
        self.free_slots = free_slots
        self.idle_timeout = idle_timeout
        self.linger = linger
        self.shutdown = shutdown
        self.log = log
        self.poll_interval = poll
        self.players = []
        self.running = {}
        self.counter = 0
        # Player starts that failed in a row; at MAX_LAUNCH_FAILURES the
        # queued jobs fail with the reason instead of waiting forever.
        self.launch_failures = 0
        self.players_dir = os.path.join(queue.path, "players")

    def run(self):
        lock = open(os.path.join(self.queue.path, "runner.lock"), "a+")
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            lock.close()
            self.log("another runner holds the queue")
            return 0
        os.makedirs(self.players_dir, exist_ok=True)
        self.recover()
        write_json(os.path.join(self.queue.path, "runner.json"),
                   {"pid": os.getpid(), "started": time.time(), "capacity": self.capacity})
        self.log(f"runner {os.getpid()}: up to {self.capacity} players")
        quiet_since = time.monotonic()
        try:
            while True:
                busy = self.tick()
                if busy:
                    quiet_since = time.monotonic()
                elif time.monotonic() - quiet_since > self.linger:
                    # Under the queue lock: a submission either comes before
                    # this look (and keeps the runner) or after the runner
                    # lock is free (and starts a new runner).
                    with self.queue.locked():
                        if not self.queued():
                            self.log("nothing to do; the runner exits")
                            fcntl.flock(lock, fcntl.LOCK_UN)
                            return 0
                    quiet_since = time.monotonic()
                time.sleep(self.poll_interval)
        finally:
            for job_id in list(self.running):
                self.kill(job_id, "the runner stopped")
            for player in self.players:
                player.stop(self.shutdown)
            fcntl.flock(lock, fcntl.LOCK_UN)
            lock.close()

    def recover(self):
        """Cleans up after a runner that died without its finally: its players
        still hold slots and its jobs still run with nobody to collect them.
        Such a job goes back to the queue, once."""
        for name in os.listdir(self.players_dir):
            path = os.path.join(self.players_dir, name)
            endpoint = read_json(path) if name.endswith(".json") else None
            if isinstance(endpoint, dict) and alive(endpoint.get("pid")):
                self.log(f"shutting down {name}, left by an earlier runner")
                orphan = Player(path, None)
                orphan.endpoint = endpoint
                orphan.stop(self.shutdown)
            try:
                os.remove(path)
            except OSError:
                pass
        for job_id in self.queue.ids():
            status = self.queue.status(job_id)
            if status.get("state") == "running":
                if alive(status.get("pid")):
                    try:
                        os.killpg(status["pid"], signal.SIGKILL)
                    except OSError:
                        pass
                if status.get("tries", 0) >= 2:
                    self.queue.set_status(job_id, state="failed", error="lost twice with its runner", ended=time.time())
                else:
                    self.queue.set_status(job_id, state="queued", error="requeued: its runner stopped")

    def queued(self):
        jobs = []
        for job_id in self.queue.ids():
            status = self.queue.status(job_id)
            if status.get("state") != "queued":
                continue
            if os.path.exists(self.queue.job_path(job_id, "cancel")):
                self.queue.set_status(job_id, state="cancelled", ended=time.time())
                continue
            jobs.append(job_id)
        return jobs

    def tick(self):
        """One pass; True while there is work or a player."""
        self.reap()
        queued = self.queued()
        for player in list(self.players):
            state = player.poll()
            if state == "failed":
                self.log(f"player {player.ready_file}: {player.failed}")
                if player.job:
                    self.kill(player.job, f"its player failed: {player.failed}")
                elif player.endpoint is None:
                    self.launch_failures += 1
                    if self.launch_failures >= MAX_LAUNCH_FAILURES and not self.running:
                        for job_id in queued:
                            self.queue.set_status(job_id, state="failed", ended=time.time(),
                                                  error=f"{self.launch_failures} player starts failed; last: {player.failed}")
                        self.log(f"{self.launch_failures} player starts failed; failed {len(queued)} queued jobs")
                        queued = []
                        self.launch_failures = 0
                player.stop(self.shutdown)
                self.players.remove(player)
            elif state == "ready":
                self.launch_failures = 0
        idle = [p for p in self.players if p.poll() == "ready" and p.job is None]
        for job_id in list(queued):
            if not idle:
                break
            self.start_job(job_id, idle.pop(0))
            queued.remove(job_id)
        # More players for what is still queued, on free slots only. A player
        # launched in the last few seconds may not hold its slot yet.
        starting = [p for p in self.players if p.endpoint is None]
        recent = sum(1 for p in starting if time.monotonic() - p.started < 3)
        wanted = min(len(queued) - len(starting), self.capacity - len(self.players))
        if wanted > 0:
            for _ in range(min(wanted, self.free_slots() - recent)):
                self.counter += 1
                ready_file = os.path.join(self.players_dir, f"player-{self.counter}.json")
                launcher = subprocess.Popen(self.player_command(ready_file), stdout=subprocess.DEVNULL,
                                            stderr=subprocess.DEVNULL, stdin=subprocess.DEVNULL)
                self.players.append(Player(ready_file, launcher))
                self.log(f"starting player {self.counter} for {len(queued)} queued jobs")
        if not queued:
            for player in list(self.players):
                if player.job is None and player.endpoint and time.monotonic() - player.idle_since > self.idle_timeout:
                    self.log(f"player {player.ready_file} idle for {self.idle_timeout:.0f} s; shutting it down")
                    player.stop(self.shutdown)
                    self.players.remove(player)
        return bool(queued or self.running or self.players)

    def start_job(self, job_id, player):
        job = self.queue.job(job_id)
        status = self.queue.status(job_id)
        output = open(self.queue.job_path(job_id, "output.log"), "a", encoding="utf-8")
        env = dict(os.environ, RS_SIM_JOB_ID=job_id, RS_SIM_JOB_SUBMITTED=str(job["submitted"]))
        command = [sys.executable, "-I", "-B", RS_SIM, "--host", player.ready_file] + job["args"]
        cwd = job.get("cwd") if os.path.isdir(job.get("cwd") or "") else self.queue.path
        process = subprocess.Popen(command, stdout=output, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                                   cwd=cwd, env=env, start_new_session=True)
        output.close()
        player.job = job_id
        self.running[job_id] = (process, player)
        self.queue.set_status(job_id, state="running", pid=process.pid, slot=player.endpoint.get("slot"),
                              started=time.time(), tries=status.get("tries", 0) + 1,
                              queueWait=round(time.time() - job["submitted"], 3))
        self.log(f"job {job_id} on slot {player.endpoint.get('slot')}: {' '.join(job['args'])}")

    def reap(self):
        for job_id, (process, player) in list(self.running.items()):
            if os.path.exists(self.queue.job_path(job_id, "cancel")) and process.poll() is None:
                self.kill(job_id, "cancelled", state="cancelled")
                continue
            code = process.poll()
            if code is None:
                continue
            del self.running[job_id]
            player.job = None
            player.idle_since = time.monotonic()
            status = self.queue.status(job_id)
            self.queue.set_status(job_id, state="done" if code == 0 else "failed", exit=code, ended=time.time(),
                                  wall=round(time.time() - status.get("started", time.time()), 3))
            self.log(f"job {job_id} {'done' if code == 0 else f'failed ({code})'}")

    def kill(self, job_id, reason, state="failed"):
        entry = self.running.pop(job_id, None)
        if entry:
            process, player = entry
            try:
                os.killpg(process.pid, signal.SIGTERM)
                process.wait(timeout=10)
            except (OSError, subprocess.TimeoutExpired):
                try:
                    os.killpg(process.pid, signal.SIGKILL)
                except OSError:
                    pass
                process.wait()
            player.job = None
            player.idle_since = time.monotonic()
        self.queue.set_status(job_id, state=state, error=reason, ended=time.time())
        self.log(f"job {job_id} {state}: {reason}")


def describe(queue, job_id):
    job, status = queue.job(job_id), queue.status(job_id)
    label = job.get("name") or " ".join(job["args"])[:80]
    extra = ""
    if status.get("state") in TERMINAL and status.get("wall") is not None:
        extra = f" exit {status.get('exit')} after {status['wall']:.0f} s"
    elif status.get("state") == "running":
        extra = f" on slot {status.get('slot')} for {time.time() - status.get('started', time.time()):.0f} s"
    return f"{job_id} {status.get('state'):>9}{extra}: {label}"


def tail_lines(path, count):
    try:
        with open(path, "rb") as handle:
            handle.seek(0, os.SEEK_END)
            size = handle.tell()
            handle.seek(max(0, size - 256 * 1024))
            return handle.read().decode("utf-8", "replace").splitlines()[-count:]
    except OSError:
        return []


def command(args, root, build_parser, connection_class):
    """`rs_sim.py jobs ...`."""
    import argparse
    queue = Queue()
    words = list(args.words)
    if args.action == "submit":
        name = None
        if len(words) >= 2 and words[0] == "--name":
            name, words = words[1], words[2:]
        words, options = validate(words, build_parser)
        job_id, runner = queue.submit(words, name=name, options=options, start_runner=queue.start_runner)
        position = sum(1 for other in queue.ids() if queue.status(other).get("state") == "queued")
        print(json.dumps({"id": job_id, "queued": position, "runner": runner}))
        return 0
    if args.action == "runner":
        parser = argparse.ArgumentParser(prog="rs_sim.py jobs runner")
        parser.add_argument("--players", type=int, help="at most this many players (default: the slot count)")
        parser.add_argument("--graphics", default=os.environ.get("RS_SIM_JOB_GRAPHICS", "small"),
                            choices=["full", "small"],
                            help="the players' window (sandbox/player.py --graphics); small by default")
        parser.add_argument("--binary", default=os.environ.get("RS_SIM_PLAYER_BINARY") or
                            os.path.join(root, "player", "RiseAndSwine.x86_64"))
        parser.add_argument("--slot-dir", default=os.environ.get("RS_SIM_SLOT_DIR"))
        parser.add_argument("--idle-timeout", type=float, default=300.0,
                            help="shut down a player idle this long while nothing is queued")
        parser.add_argument("--linger", type=float, default=600.0, help="exit after this long with nothing to do")
        options = parser.parse_args(words)
        sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "sandbox"))
        import slots
        directory = slots.SlotDirectory(options.slot_dir)
        capacity = min(options.players or directory.count, directory.count)
        runner = Runner(queue, default_player_command(os.path.abspath(options.binary), options.graphics, options.slot_dir),
                        capacity, directory.free, player_shutdown(connection_class), options.idle_timeout, options.linger,
                        log=lambda text: print(f"[{time.strftime('%H:%M:%S')}] {text}", flush=True))
        return runner.run()
    if args.action in ("status", "wait"):
        # A runner that could not start (or died) must not leave jobs waiting.
        with queue.locked():
            if any(queue.status(job_id).get("state") == "queued" for job_id in queue.ids()):
                queue.start_runner()
    if args.action == "status":
        ids = queue.ids()
        states = [queue.status(job_id).get("state") for job_id in ids]
        runner = read_json(os.path.join(queue.path, "runner.json"), {})
        print(f"runner: {'running, pid ' + str(runner.get('pid')) if queue.runner_running() else 'not running'}; "
              + ", ".join(f"{state} {states.count(state)}" for state in ("queued", "running", "done", "failed", "cancelled")
                          if states.count(state)))
        shown = [job_id for job_id, state in zip(ids, states) if state not in TERMINAL]
        shown += [job_id for job_id, state in zip(ids, states) if state in TERMINAL][-10:]
        for job_id in sorted(shown):
            print(describe(queue, job_id))
        return 0
    if args.action == "wait":
        timeout = 40.0
        if "--timeout" in words:
            index = words.index("--timeout")
            timeout = float(words[index + 1])
            words = words[:index] + words[index + 2:]
        if not words:
            raise SimError("jobs wait <id>... [--timeout S]")
        for job_id in words:
            queue.job(job_id)
        deadline = time.monotonic() + timeout
        while any(queue.status(job_id).get("state") not in TERMINAL for job_id in words):
            if time.monotonic() > deadline:
                break
            time.sleep(0.5)
        for job_id in words:
            print(describe(queue, job_id))
        # 3: still running after the timeout; wait again or do something else.
        return 0 if all(queue.status(job_id).get("state") in TERMINAL for job_id in words) else 3
    if args.action == "result":
        count = 40
        if "--tail" in words:
            index = words.index("--tail")
            count = int(words[index + 1])
            words = words[:index] + words[index + 2:]
        if len(words) != 1:
            raise SimError("jobs result <id> [--tail N]")
        job_id = words[0]
        print(json.dumps({"job": queue.job(job_id), "status": queue.status(job_id)}, indent=1, sort_keys=True))
        print("\n".join(tail_lines(queue.job_path(job_id, "output.log"), count)))
        return 0
    if args.action == "cancel":
        if not words:
            raise SimError("jobs cancel <id>...")
        for job_id in words:
            queue.job(job_id)
            if queue.status(job_id).get("state") in TERMINAL:
                continue
            open(queue.job_path(job_id, "cancel"), "w").close()
            if not queue.runner_running() and queue.status(job_id).get("state") == "queued":
                queue.set_status(job_id, state="cancelled", ended=time.time())
            print(f"{job_id}: cancel requested")
        return 0
    raise SimError(f"unknown jobs action {args.action}")
