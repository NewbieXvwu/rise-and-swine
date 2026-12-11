# Linux offline SimHost package

This directory ships with the `rise-and-swine-linux-simhost.tar.zst` artifact
built by `.github/workflows/linux-unity.yml`. Unpack it under `/mnt/data`:

```sh
tar --zstd -xf rise-and-swine-linux-simhost.tar.zst -C /mnt/data
cd /mnt/data/rise-and-swine-linux-simhost
```

It contains:

```
player/RiseAndSwine.x86_64     IL2CPP Linux x64 player with the SimHost bootstrap
tools/physics-replay/sim/      rs_sim.py, guide_api.py, guide_header.py, level_index.py (stdlib only)
tools/physics-replay/level_index.json  package level/loader/blueprint index
tools/physics-replay/guides/   the guide programs
tools/physics-replay/sandbox/  slot lock, player supervisor and the Pro task prompt
xvfb/                          Debian 13 Xvfb, xkbcomp, their libraries and keyboard data
```

The player's IL2CPP backup folder (`*_BackUpThisFolder_ButDontShipItWithYourGame`,
the generated C++) is not in the package.

## Start one simulation player

The supervisor takes one of the shared simulation slots (four on the 4-core,
4 GiB sandbox; see [Slots](#slots)), starts the player
under its own Xvfb with the system Mesa software renderer, waits for the TCP port, and
restarts the player after each `restart` reply. It releases the slot when the
controller sends `shutdown` or the supervisor exits. `endpoint.json` carries
the player's `status` (`starting`, `ready` or `stopped`): the controller waits
while a player is starting and fails at once when the supervisor stopped or
died. A player that does not listen within 180 s is ended and counted as a
crash, and one that exits before it listens is counted at once; after three crashes the supervisor stops. In `guides`, a host lost
during an attempt (a crash, or no player coming back) runs that attempt again
once; a second loss stops the run with exit 3, and nothing counts against the
guide.

```sh
cd /mnt/data/rise-and-swine-linux-simhost
python3 tools/physics-replay/sandbox/player.py \
  --binary player/RiseAndSwine.x86_64 \
  --daemon --ready-file /mnt/data/player-1.json
cat /mnt/data/player-1.json
```

`--daemon` returns in under 40 s with the endpoint JSON when ready, or with
`{"state":"starting"}`; poll `player.py --status --ready-file <path>` in that
case. The slot decides the port, save root, `state.txt`, `endpoint.json` and
Unity log; do not pass a fixed `--port`. Use a unique ready-file path per
player. In another command, drive it with the normal controller, reading the
address from the endpoint file (or `--host slot:N`):

```sh
nohup python3 -I -B tools/physics-replay/sim/rs_sim.py --host /mnt/data/player-1.json \
  guides --report /mnt/data/guides.json > /mnt/data/guides.log 2>&1 &
tail -n 20 /mnt/data/guides.log
```

**A tool call has a time limit.** The player takes about 50 s to start, and
`selftest`, `guides` and `coverage` restart it for fresh loads, so they outlive
one call: a call that runs them in the foreground ends in a timeout with no
output. Always start these three in the background with `nohup ... >
/mnt/data/<name>.log 2>&1 &`, then poll the log with `tail` in later calls.
They print one line per stage or attempt as they go. Stepping (about 0.8 s
per 100 frames), `state` and screenshots (about 1 s) are quick enough for a
single call.

```sh
nohup python3 -I -B tools/physics-replay/sim/rs_sim.py --host /mnt/data/player-1.json \
  selftest --pause 0 > /mnt/data/selftest.log 2>&1 &
nohup python3 -I -B tools/physics-replay/sim/rs_sim.py --host /mnt/data/player-2.json \
  coverage --report /mnt/data/coverage.json > /mnt/data/coverage.log 2>&1 &
tail -n 20 /mnt/data/selftest.log
```

`guides --report <path>` writes the full JSON report and appends one JSON line
per finished attempt and per finished guide to `<path>.jsonl`.

If the ready file does not exist yet (the player has not started, or failed),
`rs_sim.py` says `ready file ... not found; is the player running?`; check
`player.py --status --ready-file <path>` and the slot's logs.

A session can be driven with `session start ...` and the rest of the CLI. The
same slots are used by every agent and sub-agent on the VM; do not start a
player without the supervisor.

## Jobs: keep every slot busy

Acceptance runs and authoring trials do not need the agent while they run.
Submit them as jobs and keep working:

```sh
python3 -I -B tools/physics-replay/sim/rs_sim.py jobs submit --name l05 -- \
  guides --filter '^episode_1/level_05/' --report /mnt/data/reports/l05.json
python3 -I -B tools/physics-replay/sim/rs_sim.py jobs submit -- \
  trial tools/physics-replay/guides/episode_1/level_05/bellows-dash.py --count 5
python3 -I -B tools/physics-replay/sim/rs_sim.py jobs status
python3 -I -B tools/physics-replay/sim/rs_sim.py jobs wait <id> [<id>...] --timeout 30
python3 -I -B tools/physics-replay/sim/rs_sim.py jobs result <id> --tail 40
python3 -I -B tools/physics-replay/sim/rs_sim.py jobs cancel <id>
```

`submit` checks the command, prints `{"id": ..., "queued": N, "runner": ...}`
at once and starts the runner when none runs (`/mnt/data/rs-sim-jobs/`, or
`RS_SIM_JOBS`; one runner per VM, `runner.lock`, log in `runner.log`). A job
is one `guides`, `trial`, `coverage` or `describe` (without `--screenshot`)
command; it may not pass `--host` or `--shutdown`, since the runner gives it
a player, and an acceptance job may not pass `--seed-list`: it always draws
its seeds from the OS (repeat a run by hand; telemetry and `stats` flag
such runs). The checks read the parsed options, so abbreviations do not
slip past. A job without `--report` writes `report.json` in its own
directory; a job whose report or output path another queued or running job
writes is refused. Ids start with a sequence number, so they sort in
submission order. Submissions and a runner's exit share `queue.lock`, so a
job never waits without a runner, and `status` and `wait` start one when
jobs are queued and none runs. When three player starts fail in a row with
no job running, the queued jobs fail with the reason. The runner starts players through `player.py --daemon` on free
slots only, never more than the slot count, keeps each one for the next job,
and runs queued jobs first submitted first on every idle player. A player
idle for 300 s with nothing queued is shut down so its slot is free for an
agent's own session; the runner exits after 600 s with nothing to do. Each
job's directory holds `job.json`, `status.json` (`queued`, `running`, `done`,
`failed`, `cancelled`; slot, times, exit code) and `output.log`. `wait`
returns after `--timeout` seconds (default 40, under the tool limit) with
exit code 3 while a job still runs. Acceptance in a job is the same `guides`
command: it draws its own seeds from the OS when it starts.

`trial <guide.py> [--seeds 1,2,3 | --count N] [--report path]` grades one
guide exactly as acceptance does (own process, the jitter) on authoring seeds
below 2^20, prints each seed's outcome and accepts nothing. A 10/10 trial of
the revision is what unlocks `guides` for it in a sandbox.

`stats --blueprint <level>/<blueprint>` prints, as JSON, the work spent on
one target for the Pro task's budget: eligible time (every command, trial
and graded guide on it, each from the pause before it to its end, overlaps
counted once), each guide file graded on it with its revisions, trials and
acceptance runs, and whether the budget is spent.

## Telemetry

Every `rs_sim.py` command (a job's too), every process that opens a SimHost
connection through the library, every `player.py --daemon` start, every
player restart and every guide that `guides` grades appends one JSON line to
`/mnt/data/rs-sim-telemetry.jsonl` (`RS_SIM_TELEMETRY` moves it; with no
writable `/mnt/data` and no variable, nothing is written). A line has the
wall start and end, command, slot, level, blueprint and target, frames
simulated, attempts, outcome, and `idleBefore`: the time since any command
last finished, or 0 when another was still running (a long gap is the agent
thinking, reading or uploading). Each line holds the SHA-256 of the one
before, so an edited, removed or inserted line shows. `rs_sim.py stats
[--json]` summarizes a session: total wall, busy and idle time with a
histogram of idle gaps, each slot's busy share, frames per second and player
restarts, each command's time, job queue waits, and the blueprints that took
the most time.

## Rendering

Screenshots need an X display. Every supervisor starts its own Xvfb, the
size of its player's window (640×360 by default, see below), on a free display (`-displayfd`) and ignores an inherited `DISPLAY`:
players that share a display take the focus from each other as they start.
The SimHost also ignores focus changes (`ReplayFixture.IgnoreFocusLoss`), so a
lost focus can no longer pause a level. `player.py` uses the package's Xvfb in
`xvfb/` (`--xvfb bundled`), or a system `Xvfb` when the package has none
(`--xvfb system` forces it). The bundled Xvfb needs no root and nothing
installed: it runs with its own `LD_LIBRARY_PATH` and `-xkbdir`, and starts in
`xvfb/` because it runs `./bin/xkbcomp` (Debian's build names
`/usr/bin/xkbcomp`; `.github/scripts/simhost-xvfb.sh` changes those bytes),
and writes its compiled keymaps to `xvfb/xkb-output/` (a symlink to
`share/X11/xkb/xkb-output`, since xkbcomp resolves the path from its keymap
directory), because the built-in
directory `/var/lib/xkb` needs root and the fallback `/tmp` is not writable in
every sandbox.
Without root it cannot create `/tmp/.X11-unix` and listens on the abstract
socket, which X clients find. Some sandboxes refuse Unix sockets altogether
(Xvfb logs "Failed to find a socket to listen on"); `player.py` then starts
the server again listening on TCP only, with access control off since the
sandbox is offline, and the player uses `DISPLAY=127.0.0.1:N`.
`--xvfb-transport tcp` skips the Unix attempt; the smoke's render player uses
it. It uses the sandbox's own libGL and Mesa. The endpoint JSON names the
display, the Xvfb used and its transport (`xvfbTransport`). The player runs with
`-force-glcore` and `LIBGL_ALWAYS_SOFTWARE=1`; the sandbox has Mesa llvmpipe
and OpenGL 4.5. Screenshots are capped at 2048 pixels on the long
edge, leave out the desktop RCAS sharpening (it renders black under llvmpipe),
and free their render textures after encoding.

## Graphics profiles and where the time goes

`player.py --graphics small` (the default) runs a 640x360 window on a
640x360 Xvfb; `--graphics full` runs the 1920x1080 window on a 1920x1080
Xvfb described above. `jobs runner --graphics` (or `RS_SIM_JOB_GRAPHICS`)
picks the profile of the job players, `small` by default. Both profiles give
identical strict hashes on the same machine (bench run 47491114674, below),
so `small` is the default for every simulation player. Screenshots do not
depend on the window: they render the cameras into a texture of the
requested size (up to 2048 pixels), through the same two render slots; the
smoke's 1280x720 renders run on `small` players. A player started with
`-batchmode -nographics` was tried and dropped: no blueprint built a pig in
it (bench run 47466962032), and Unity never ends a frame there, so nothing
waiting for the end of a frame would run.

`sandbox/bench.py` (`linux-simhost-smoke.yml` with `bench: true`, in the
same offline container as the smoke) measures each profile one player at a
time on the bird level, after a warm-up attempt: start-up, the restart that
every fresh attempt costs (each acceptance attempt is a fresh load, which
restarts the player process), frames per second stepping in one request,
one request per frame, and one step plus a state of every guide kind per
frame, and peak memory. Then it runs `full`, `full` again (a control) and
`small` at once, one player each, and `full` once more alone: every packaged
guide on the same ten fixed seeds, a fresh load of every 15th blueprint and
a chain of every blueprint (one fresh load, then loads at the clock the
previous one left), each with every shown run-bar gadget pressed at launch.
It compares every hash, end and completion with the first `full` run and
fails when a `full` control differs. `bench-summary.md` and `bench.json` in
the `simhost-bench` artifact hold the result.

Run 47491114674 (head 91a79216, the end-of-frame fix in; 4 CPUs, one player
at a time, after a warm-up): `full` ran 476.9 frames/s in one request, 661.0
with one request per frame and 393.2 with a step and a full guide
observation per frame, at 798 MiB; `small` ran 1016.6, 886.9 and 430.3
frames/s at 649 MiB, about 2.1 times `full` in one request. `full`, `full`
again, `full` alone and `small` differed in 0 of 708 compared cases (60
guide attempts, 41 fresh and 607 chained blueprints).

First measurements (run 47466962032, 4 CPUs, before the end-of-frame fix
below; one player at a time): `full` started in 1.0 s, restarted in 2.2 s,
and ran 353 frames/s in one request, 496 with one request per frame and 294
with a step and a full guide observation per frame, at 799 MiB; `small` ran
724, 629 and 314 frames/s at 650 MiB. With four players at once an
acceptance attempt took about 3.1 s in either profile, most of it the
restart and the guide's per-frame round trips.

The host draws one frame in 1,000 (`OnDemandRendering.renderFrameInterval`),
and Unity resumes `WaitForEndOfFrame` only on a frame it draws. The dark
levels build their light colliders after the end of the launch frame
(`LightManager.UpdateLights`), so in the host they appeared at whichever
frame was drawn next, which depends on how many frames the host spent
waiting for its controller: the same chain of blueprints gave different
hashes for 7 of 607 episode 6 dark-level blueprints in two `full` players
(run 47466962032). The host now runs the pending light updates at the end
of every frame (`SimHost.EndOfFrame`), as a player that draws every frame
does; the Editor's strict replay already ran them before step 1. Other
`WaitForEndOfFrame` users still wait for a drawn frame: `AudioVolumeFader`
only changes volumes, and `InGameFlightMenu` lays out its left-hand buttons
once after it wakes, which matters only to a tap on those buttons.

## Determinism

A fresh `load` launches at the same game-clock tick in every player process, so
the same guide and seed repeat bit for bit across restarts on one machine.
PhysX results depend on the CPU model, as the replay baselines do: a long run
can end differently on another CPU.

The seed alone changes only `Contraption.GameplayRandom`, which most
contraptions never use. Acceptance (`rs_sim.py guides`) therefore draws new
seeds from the OS for every run (recorded in the report; `--seed-list`
repeats a run) and runs each seed as another try of a player: the guide
takes over 0–15 frames after the launch (the run goes on without input until
then, and the guide counts its frames from there) and every action applies
after a reaction delay of 0–3 frames. The guide runs in its own Python process
(`guide_api.py`) that can only observe state, act and step; it never sees
the seed, the start lag, the delays, the game clock, the level timer, `get` or
`describe`, and an audit hook
ends it on any file, import other than `math`, network or process access.
The seeds reach the report only after every guide of the run has finished. A guide passes
only if it reaches `MIN_PASS` (8 of 10; a header may ask for more, not less) under that
jitter, which an open-loop sequence timed to one trajectory does not. A guide
that never observes may pass too, but only with `OPEN_LOOP = True` in its
header; each attempt reports its `observations`. Each
report entry also says `everySeedPassed` (10 of 10) and `deliverable`
(every seed passed and the guide does not print), which the Pro task requires
before it delivers a guide, since the maintainer's CI grades on its own CPU,
seeds and start lags and still accepts at `MIN_PASS`; the log marks a guide
that passes `MIN_PASS` but misses a seed `MARG` and a 10/10 guide that prints
`PRNT`. In the sandbox, `guides` refuses a revision with no 10/10 trial in
this session's telemetry and refuses a target that already had two acceptance
runs, before it loads a player. The CI smoke's package check passes
`--package-acceptance`, which skips those authoring rules: it has no trials
and must run every packaged guide. A revision whose guide logic (the AST without
docstrings, comments and formatting-only prints) equals an accepted revision's
is reported under `unchanged` and needs no new acceptance. Each attempt's
report records its `perturbation`.

## Coverage

`rs_sim.py coverage --report /mnt/data/coverage.json` launches every blueprint
once and lists its targets: the goal and each challenge. A challenge that the
blueprint's structure rules out is listed as `infeasible`, with the `rule` and
the `evidence` (part types and challenge), so it is no work:
`fixed_prototype_contains_forbidden_type` (a "don't use part X" challenge whose
blueprint contains X) and `transport_type_absent_from_initial_running_parts`
(a transport challenge whose part type is not in the launched contraption).
Each blueprint's design target is `primary`: the goal for `one-star`, every
challenge at once for a `three-star` blueprint. `--filter <regex>` limits the
levels. A blueprint that cannot be launched is listed under `errors` and the
command exits with 1. Only these structural verdicts make a target
`infeasible`; anything else is `unsolved` and stays on the work list.

The package's `xvfb/` holds each bundled package's Debian copyright file, the
full licence texts they cite (`licenses/common-licenses/`), `MANIFEST.txt`
and `SOURCES.txt` (each Debian source package and version, with its
snapshot.debian.org URL).

## Slots

`slots.py` flocks one of `slot-0` … `slot-<count-1>` in `/mnt/data/rs-sim-slots`
(`RS_SIM_SLOT_DIR` overrides it). The kernel drops the lock if the process
dies. On acquire, a slot file naming a live process group whose owner is dead
is killed before reuse, so a crashed supervisor cannot leak an extra player.
The cap is across the whole VM, not per agent. The count is one player per
CPU (affinity, lowered by a cgroup `cpu.max` quota), as many as fit in memory
(`MemTotal`, lowered by a cgroup limit, less 256 MiB, at 850 MiB per player),
and at most 8: four on the 4-core, 4 GiB sandbox and in the CI container. The
850 MiB is the CI smoke's measurement: four players that each rendered a
1280x720 frame peaked at 3421 MiB together (VmHWM). `RS_SIM_SLOTS` overrides
the count, still capped at 8; set it for every process on the VM or for none,
since each process reads it. `python3 tools/physics-replay/sandbox/slots.py
--count` prints the count, its inputs and how many slots are free. Slot N's
root is `/mnt/data/rs-simhost-slot-N` (`RS_SIM_DATA` moves `/mnt/data` for
the slot roots): it holds `endpoint.json`, `state.txt`,
`sessions/`, the supervisor's `player.log` (stdout, Xvfb) and the player's
`unity.log` (`-logFile`; the run before the last restart or crash is kept as
`unity.log.previous`). Read `unity.log` first when a command fails.

## CI smoke test

`.github/workflows/linux-unity.yml` has a `simhost-smoke` job after the Unity
job, and `.github/workflows/linux-simhost-smoke.yml` runs the same steps
against an earlier run's artifact (`run_id`). It downloads the `linux-simhost`
artifact, builds the Debian 13 image in `.github/simhost-smoke/Dockerfile`
(Python 3.13 and system Mesa, and like the sandbox no Xvfb), and runs the package
with `--network none`, 4 CPUs and 4 GiB. `sandbox/smoke.py`:

- requires the package to have no IL2CPP do-not-ship folder and the image to
  have no system Xvfb, so every player runs the bundled one, with `DISPLAY`
  set to a display that does not exist;

- loads the selftest level three times, each in a new player process, and
  requires the same launch tick, events and hashes;
- runs `rs_sim.py selftest` (a guide, pauses with observations and
  screenshots, exact rewind, the bird level, stable ids, refused actions);
- runs the `describe` command, requires collider fields and only the staging
  (`SplashScreen`) and attempt scenes loaded (no MainMenu), then a fresh load
  that must restart the player once and render a real frame;
- runs `coverage` on the selftest level, and checks that the four balloons of
  `episode_6/episode_6_level_20` `one-star` (two Balloons2 parts) have four
  ids;
- starts **four** players on four different displays, renders in each, and
  records their peak RSS (failing over 4 GiB);
- starts two named sessions, one found by `--host slot:N`;
- runs the acceptance of every packaged guide on four players and fails on
  any header problem, a non-zero exit, a guide missing from the reports, or a
  guide below its `MIN_PASS`;
- fails if any player's `unity.log` is missing or empty, lacks the
  `SimHost offline:` and `SimHost listening on` lines, or shows a network
  attempt (`playfabapi.com`, a curl error): the SimHost never
  connects anywhere (no PlayFab, no reachability check), so a sandbox that
  reviews outgoing connections sees none.

It needs no Unity license. The job uploads `ci-output` (logs, each slot's
`unity.log`, JSONL, PNGs, the session telemetry and its `stats`) as the
`simhost-smoke` artifact. The smoke also logs the derived slot count and
each player's peak memory. `linux-simhost-smoke.yml` with `bench: true` runs
`bench.py` instead and uploads `simhost-bench`.

## Building

The player is built only by CI (`bash .github/scripts/unity-linux.sh build
linux`), and the sandbox archive by `package linux-simhost`. The bootstrap in
`Assets/Scripts/Assembly-CSharp/Replay/SimHostBootstrap.cs` starts only when the
player is launched with `-rs-sim-port`; a normal Linux player is unchanged.
