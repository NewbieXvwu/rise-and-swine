"""Supervise one headless Linux SimHost player, behind the shared slot cap.

The player exits when the controller sends "shutdown" or asks for a fresh Play
session ("restart"). This supervisor waits for the state file and starts a new
player process on the same port for a restart, so `rs_sim.py` reconnects as it
does to the Editor host. endpoint.json carries the player's status
("starting", "ready", "stopped") for the controller to wait on; a restarted
player that does not listen within 180 s is ended and counted as a crash (one
that exits before it listens is counted at once), and after three crashes the supervisor stops. One supervisor holds one of the four slots in
/mnt/data/rs-sim-slots for its whole lifetime; the slot gives it a unique
port, save/state root and log, and all processes are killed as one group.

`--daemon` returns within the sandbox's 45-second tool limit: the parent waits
for a ready file, then exits while the detached supervisor keeps running.

Every supervisor starts its own Xvfb on a free display, whatever DISPLAY it
inherited: the package's Xvfb in xvfb/ (Debian 13, see the README) when it is
there, else the system's.

`--graphics` picks the window (GRAPHICS): `small`, the default, is a 640x360
window on a 640x360 Xvfb; `full` is 1920x1080 on a 1920x1080 Xvfb. Both give
the same strict replay hashes (bench run 47491114674), and `small` steps about
twice as fast with 150 MiB less; screenshots render into a texture of the
requested size, so they do not depend on the window. A player without graphics (-nographics) builds no contraption, so
there is no such profile.
"""
import argparse
import json
import os
import select
import shutil
import signal
import socket
import subprocess
import sys
import threading
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "sim"))

import slots
import telemetry

# Xvfb screen and player window per graphics profile.
GRAPHICS = {"full": (1920, 1080), "small": (640, 360)}


def port_is_free(port):
    with socket.socket() as probe:
        try:
            probe.bind(("127.0.0.1", port))
        except OSError:
            return False
        return True


def wait_port(port, deadline, process=None):
    """Whether something listens on port before deadline. False at once when
    process, the player meant to listen there, has exited: it never will."""
    while time.monotonic() < deadline:
        try:
            with socket.create_connection(("127.0.0.1", port), timeout=1):
                return True
        except OSError:
            if process is not None and process.poll() is not None:
                return False
            time.sleep(0.2)
    return False


PACKAGE_ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))


def find_xvfb(choice="auto"):
    """(Xvfb binary, bundle directory or None): the package's, else the system's."""
    bundle = os.path.join(PACKAGE_ROOT, "xvfb")
    bundled = os.path.join(bundle, "bin", "Xvfb")
    if choice != "system" and os.access(bundled, os.X_OK):
        return bundled, bundle
    if choice == "bundled":
        raise RuntimeError(f"the package has no Xvfb at {bundled}")
    system = shutil.which("Xvfb")
    if system:
        return system, None
    raise RuntimeError(f"no Xvfb: the package has none at {bundled} and none is on PATH")


def xvfb_command(binary, bundle, displayfd, tcp=False, size=(1920, 1080)):
    """The Xvfb command line and environment, and the directory to start it in.

    tcp: listen on TCP only, for sandboxes that refuse Unix sockets (Xvfb then
    logs "Failed to find a socket to listen on"). Access control is off: the
    sandbox is offline and the server is only reachable from inside it."""
    command = [binary, "-displayfd", str(displayfd), "-screen", "0", f"{size[0]}x{size[1]}x24"]
    if tcp:
        command += ["-listen", "tcp", "-nolisten", "unix", "-nolisten", "local", "-nolisten", "inet6", "-ac"]
    else:
        command += ["-nolisten", "tcp"]
    env = dict(os.environ)
    env.pop("DISPLAY", None)
    if bundle is None:
        return command, env, None
    # The bundled Xvfb was patched to run ./bin/xkbcomp (the Debian build
    # names /usr/bin/xkbcomp), so it starts in its own directory; its
    # libraries and keyboard data are in the bundle too.
    command += ["-xkbdir", os.path.join(bundle, "share", "X11", "xkb")]
    libraries = os.path.join(bundle, "lib")
    env["LD_LIBRARY_PATH"] = libraries + (":" + env["LD_LIBRARY_PATH"] if env.get("LD_LIBRARY_PATH") else "")
    env["PATH"] = os.path.join(bundle, "bin") + os.pathsep + env.get("PATH", "")
    return command, env, bundle


def die_with_parent(parent_pid):
    """preexec_fn: SIGTERM the child when the supervisor disappears."""
    def preexec():
        try:
            import ctypes
            libc = ctypes.CDLL(None)
            libc.prctl(1, signal.SIGTERM)  # PR_SET_PDEATHSIG
        except Exception:
            pass
        if os.getppid() != parent_pid:
            os.kill(os.getpid(), signal.SIGTERM)
    return preexec


class SandboxPlayer:
    def __init__(self, binary, port=None, root=None, slot_dir=None, extra=(), ready_file=None, xvfb="auto",
                 xvfb_transport="auto", graphics="small"):
        if graphics not in GRAPHICS:
            raise ValueError(f"graphics must be one of {', '.join(GRAPHICS)}")
        self.graphics = graphics
        self.binary = os.path.abspath(binary)
        self.xvfb_transport_choice = xvfb_transport
        self.requested_port = port
        self.requested_root = root
        self.port = port
        self.root = os.path.abspath(root) if root else None
        self.slot_directory = slots.SlotDirectory(slot_dir)
        self.ready_file = ready_file
        self.extra = list(extra)
        self.slot = None
        self.process = None
        self.xvfb = None
        self.log_handle = None
        self.display = None
        self.xvfb_choice = xvfb
        self.xvfb_binary = None
        self.xvfb_transport = None
        self.stopping = False
        # Held while a player is spawned or a status published, and while
        # stop() sets `stopping`: once `stopping` is set, the watch thread
        # starts no player and publishes nothing over "stopped". A spawn that
        # already holds the lock when stop() comes finishes first, and stop()
        # then ends the player it started.
        self.lock = threading.RLock()
        self.thread = None
        self.restarts = 0
        self.crashes = 0
        self.status = None

    @property
    def address(self):
        return f"127.0.0.1:{self.port}"

    @property
    def log_path(self):
        return os.path.join(self.root, "player.log")

    @property
    def unity_log_path(self):
        return os.path.join(self.root, "unity.log")

    @property
    def state_path(self):
        return os.path.join(self.root, "state.txt")

    @property
    def endpoint_path(self):
        return os.path.join(self.root, "endpoint.json")

    def _start_xvfb(self, log):
        # Never the inherited DISPLAY: players that share a display take the
        # focus from each other as they start. -displayfd picks a free display
        # and reports it once the server accepts connections. Some sandboxes
        # refuse Unix sockets; then the server listens on 127.0.0.1 instead.
        if self.xvfb_transport_choice == "tcp":
            self._start_xvfb_on(log, tcp=True)
            return
        try:
            self._start_xvfb_on(log, tcp=False)
        except RuntimeError as unix_error:
            log.write(f"Xvfb could not listen on a Unix socket ({unix_error}); retrying on TCP 127.0.0.1\n")
            log.flush()
            self._start_xvfb_on(log, tcp=True)

    def _start_xvfb_on(self, log, tcp):
        binary, bundle = find_xvfb(self.xvfb_choice)
        self.xvfb_binary = binary
        read_end, write_end = os.pipe()
        try:
            command, env, cwd = xvfb_command(binary, bundle, write_end, tcp, GRAPHICS[self.graphics])
            self.xvfb = subprocess.Popen(
                command, env=env, cwd=cwd, stdout=log, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL,
                pass_fds=(write_end,), start_new_session=True, preexec_fn=die_with_parent(os.getpid()))
            os.close(write_end)
            write_end = None
            number = b""
            deadline = time.monotonic() + 15
            while not number.endswith(b"\n"):
                left = deadline - time.monotonic()
                if left <= 0:
                    raise RuntimeError(f"{binary} reported no display within 15 s; see {self.log_path}")
                if select.select([read_end], [], [], left)[0]:
                    chunk = os.read(read_end, 16)
                    if not chunk:
                        self.xvfb.wait(timeout=5)
                        raise RuntimeError(f"{binary} exited with {self.xvfb.returncode}; see {self.log_path}")
                    number += chunk
            self.display = ("127.0.0.1:" if tcp else ":") + number.decode("ascii").strip()
            self.xvfb_transport = "tcp" if tcp else "unix"
        finally:
            os.close(read_end)
            if write_end is not None:
                os.close(write_end)

    def _spawn(self):
        os.makedirs(self.root, exist_ok=True)
        try:
            os.remove(self.state_path)
        except FileNotFoundError:
            pass
        # Unity truncates -logFile on start; keep the previous run's log
        # (a crash or a requested restart) next to the new one.
        if os.path.exists(self.unity_log_path):
            os.replace(self.unity_log_path, self.unity_log_path + ".previous")
        if self.log_handle:
            self.log_handle.close()
        self.log_handle = open(self.log_path, "a", encoding="utf-8")
        width, height = GRAPHICS[self.graphics]
        if self.xvfb is None:
            self._start_xvfb(self.log_handle)
        env = dict(os.environ, LIBGL_ALWAYS_SOFTWARE="1", DISPLAY=self.display)
        command = [self.binary, "-force-glcore", "-screen-fullscreen", "0",
                   "-screen-width", str(width), "-screen-height", str(height)]
        command += ["-rs-sim-port", str(self.port), "-rs-sim-root", self.root,
                    "-rs-sim-state", self.state_path, "-logFile", self.unity_log_path] + self.extra
        self.process = subprocess.Popen(
            command, env=env, cwd=self.root, stdout=self.log_handle, stderr=subprocess.STDOUT,
            stdin=subprocess.DEVNULL, start_new_session=True, preexec_fn=die_with_parent(os.getpid()))
        if self.slot:
            self.slot.write(pgid=os.getpgid(self.process.pid))

    def __enter__(self):
        return self.start()

    def __exit__(self, *exc):
        self.stop()

    def start(self, timeout=180.0, slot_timeout=None):
        self.slot = self.slot_directory.acquire(timeout=timeout if slot_timeout is None else slot_timeout)
        # The slot is the identity: never let two supervisors share a port,
        # save directory or log.
        self.port = self.slot.port
        self.root = os.path.abspath(self.slot.root)
        os.makedirs(self.root, exist_ok=True)
        try:
            for attempt in range(2):
                self._spawn()
                self._publish("starting")
                if wait_port(self.port, time.monotonic() + timeout, self.process):
                    break
                if self.process.poll() is None:
                    raise TimeoutError(f"the SimHost player did not listen on {self.address}; see {self.log_path}")
                if attempt == 1:
                    raise TimeoutError(f"the SimHost player crashed during first start; see {self.log_path}")
                self.crashes += 1
            else:
                raise TimeoutError(f"the SimHost player did not start; see {self.log_path}")
        except Exception:
            self.stop()
            raise
        endpoint = self._publish("ready")
        self.slot.write(pgid=endpoint["pgid"], ready=True)
        if self.ready_file:
            with open(self.ready_file, "w", encoding="utf-8") as handle:
                json.dump(endpoint, handle)
        self.thread = threading.Thread(target=self._watch, daemon=True)
        self.thread.start()
        return self

    def _publish(self, status):
        """Rewrites endpoint.json with the player's status, which rs_sim.py
        reads while it waits for a restarted player: "ready" (listening),
        "starting" (a new player process is starting) or "stopped" (no player
        will come back on this slot from this supervisor)."""
        self.status = status
        process = self.process
        try:
            pgid = os.getpgid(process.pid) if process is not None else None
        except OSError:
            pgid = None
        endpoint = {"address": self.address, "port": self.port, "slot": self.slot.index if self.slot else None,
                    "pid": os.getpid(), "pgid": pgid, "status": status, "restarts": self.restarts,
                    "crashes": self.crashes, "root": self.root, "log": self.log_path,
                    "unity_log": self.unity_log_path, "state": self.state_path, "display": self.display,
                    "xvfb": self.xvfb_binary, "xvfbTransport": self.xvfb_transport, "graphics": self.graphics}
        temporary = self.endpoint_path + ".tmp"
        with open(temporary, "w", encoding="utf-8") as handle:
            json.dump(endpoint, handle, sort_keys=True)
            handle.write("\n")
        os.replace(temporary, self.endpoint_path)
        return endpoint

    def _note(self, text):
        if self.log_handle:
            self.log_handle.write(f"[supervisor] {text}\n")
            self.log_handle.flush()

    def _watch(self):
        while not self.stopping:
            code = self.process.wait()
            exited = time.time()
            if self.stopping:
                return
            try:
                with open(self.state_path, encoding="utf-8") as handle:
                    reason = handle.read().strip()
            except OSError:
                reason = "crash"
            if reason == "shutdown":
                with self.lock:
                    self.stopping = True
                    self._publish("stopped")
                return
            if reason == "restart":
                # A requested fresh Play session is expected work, not a crash.
                self.restarts += 1
            else:
                self.crashes += 1
                self._note(f"the player ended without a reason (exit {code}); crash {self.crashes}")
                if self.crashes > 3:
                    with self.lock:
                        self.stopping = True
                        self._publish("stopped")
                    return
            time.sleep(1.0 if reason != "restart" else 0.0)
            with self.lock:
                if self.stopping:
                    return
                self._spawn()
                self._publish("starting")
                process = self.process
            listening = wait_port(self.port, time.monotonic() + 180, process)
            # None while the player runs; a player that exited before it
            # listened is reported at once, not after 180 s.
            exit_code = None if listening else process.poll()
            outcome = "ok" if listening else "timeout" if exit_code is None else "exited"
            # A fresh attempt restarts the player: this is the price of each one.
            telemetry.append({"kind": "player-restart", "command": "player-restart", "slot": self.slot.index if self.slot else None,
                              "start": round(exited, 3), "end": round(time.time(), 3),
                              "wall": round(time.time() - exited, 3), "reason": reason, "graphics": self.graphics,
                              "outcome": outcome, "exit": exit_code})
            with self.lock:
                if self.stopping:
                    return
                if listening:
                    self._publish("ready")
                    continue
                if exit_code is not None:
                    # The next pass reads its state file and counts it.
                    self._note(f"the restarted player exited with {exit_code} before it listened")
                    continue
            # A player that never listens is stuck, not starting: end it,
            # and the next pass counts it as a crash and starts another.
            self._note("the restarted player did not listen within 180 s; ending it")
            self._terminate(self.process)

    @staticmethod
    def _terminate(process):
        if process is None or process.poll() is not None:
            return
        try:
            os.killpg(os.getpgid(process.pid), signal.SIGTERM)
        except OSError:
            process.terminate()
        try:
            process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            try:
                os.killpg(os.getpgid(process.pid), signal.SIGKILL)
            except OSError:
                process.kill()

    def end_restarts(self):
        """Start no more players, and let one a restart started finish starting.

        The player a restart started before this call keeps starting until it
        listens (at most the watch thread's 180 s), so a caller that stops it
        next finds a player that got through its start-up, not one cut off
        halfway.
        """
        with self.lock:
            self.stopping = True
        thread = self.thread
        if thread is None or thread is threading.current_thread():
            return
        while self.status == "starting" and thread.is_alive():
            time.sleep(0.1)

    def stop(self):
        with self.lock:
            self.stopping = True
        self._terminate(self.process)
        self._terminate(self.xvfb)
        if self.status is not None and self.status != "stopped":
            try:
                self._publish("stopped")
            except OSError:
                pass
        self.process = None
        self.xvfb = None
        if self.log_handle:
            self.log_handle.close()
            self.log_handle = None
        if self.slot:
            self.slot.release()
            self.slot = None

    def run_forever(self):
        while not self.stopping:
            time.sleep(0.5)
        self.stop()


def daemonize(player_factory, ready_file, timeout, slot_timeout=None):
    """Fork, start one supervisor in the child, and return once it is ready."""
    pid = os.fork()
    if pid:
        command = telemetry.begin("command", "player-start", argv=sys.argv)

        def done(code, outcome, slot=None):
            command.finish(outcome, slot=slot)
            return code

        deadline = time.monotonic() + timeout
        while time.monotonic() < deadline:
            if os.path.exists(ready_file):
                with open(ready_file, encoding="utf-8") as handle:
                    text = handle.read()
                print(text, flush=True)
                try:
                    slot = json.loads(text).get("slot")
                except ValueError:
                    slot = None
                return done(0, "ok", slot)
            if os.path.exists(ready_file + ".error"):
                with open(ready_file + ".error", encoding="utf-8") as handle:
                    print(f"error: {handle.read().strip()}", file=sys.stderr, flush=True)
                return done(1, "error")
            try:
                if os.waitpid(pid, os.WNOHANG)[0] == pid:
                    print("error: the supervisor exited before the player was ready", file=sys.stderr, flush=True)
                    return done(1, "error")
            except ChildProcessError:
                break
            time.sleep(0.2)
        # The supervisor is still alive; the caller must poll status instead
        # of treating the 45 s tool limit as a failed start.
        print(json.dumps({"state": "starting", "ready_file": ready_file}), flush=True)
        return done(0, "starting")

    os.setsid()
    devnull = os.open(os.devnull, os.O_RDWR)
    os.dup2(devnull, 0)
    os.dup2(devnull, 1)
    os.dup2(devnull, 2)
    os.close(devnull)
    player = player_factory(ready_file)

    def shutdown(*_):
        # Stop the player and Xvfb with the supervisor, never leave them behind.
        player.stop()

    # The handler runs on this thread, inside start() when the signal comes
    # then, so the lock cannot keep it out (it is reentrant). Nothing is left
    # behind: whatever start() starts after it, every way out of start() ends
    # in stop() (run_forever sees `stopping`, a failure is caught below), and
    # the player and Xvfb die with this process (die_with_parent).
    signal.signal(signal.SIGTERM, shutdown)
    try:
        player.start(slot_timeout=slot_timeout)
        player.run_forever()
    except Exception as error:
        with open(ready_file + ".error", "w", encoding="utf-8") as handle:
            handle.write(str(error))
        player.stop()
        os._exit(1)
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--binary", required=True, help="the built RiseAndSwine.x86_64")
    parser.add_argument("--port", type=int, help="default: the port owned by the acquired slot")
    parser.add_argument("--root", help="save/state directory, default: the acquired slot's root")
    parser.add_argument("--slot-dir", help="shared slot directory, default /mnt/data/rs-sim-slots")
    parser.add_argument("--ready-file", help="write the address here once the player listens")
    parser.add_argument("--daemon", action="store_true", help="detach; return once ready (45 s tool limit)")
    parser.add_argument("--startup-timeout", type=float, default=38.0)
    parser.add_argument("--slot-timeout", type=float, help="seconds to wait for a free slot (default 180)")
    parser.add_argument("--graphics", choices=sorted(GRAPHICS), default="small",
                        help="small (default): a 640x360 window; full: 1920x1080. Same hashes (README)")
    parser.add_argument("--status", action="store_true", help="report readiness from the ready file")
    parser.add_argument("--xvfb", choices=["auto", "bundled", "system"], default="auto",
                        help="the package's Xvfb (xvfb/), the system's, or the package's when it has one")
    parser.add_argument("--xvfb-transport", choices=["auto", "tcp"], default="auto",
                        help="auto: a Unix socket, TCP on 127.0.0.1 if the sandbox refuses it; tcp: TCP only")
    parser.add_argument("extra", nargs="*", help="extra player arguments")
    args = parser.parse_args()
    if args.daemon and not args.ready_file:
        parser.error("--daemon needs --ready-file")
    if args.status:
        if not args.ready_file:
            parser.error("--status needs --ready-file")
        if os.path.exists(args.ready_file):
            print(open(args.ready_file, encoding="utf-8").read().strip())
            return 0
        error = args.ready_file + ".error"
        if os.path.exists(error):
            print(open(error, encoding="utf-8").read().strip(), file=sys.stderr)
            return 1
        print(json.dumps({"state": "starting", "ready_file": args.ready_file}))
        return 0

    def factory(ready_file):
        return SandboxPlayer(args.binary, args.port, args.root, args.slot_dir, args.extra, ready_file, args.xvfb,
                             args.xvfb_transport, args.graphics)

    if args.daemon:
        return daemonize(factory, args.ready_file, args.startup_timeout, args.slot_timeout)

    player = factory(args.ready_file)
    try:
        player.start(slot_timeout=args.slot_timeout)
    except Exception as error:
        print(f"error: {error}", file=sys.stderr)
        return 1
    print(json.dumps({"address": player.address, "slot": player.slot.index if player.slot else None,
                      "root": player.root}), flush=True)

    def shutdown(*_):
        player.stop()

    signal.signal(signal.SIGTERM, shutdown)
    signal.signal(signal.SIGINT, shutdown)
    player.run_forever()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
