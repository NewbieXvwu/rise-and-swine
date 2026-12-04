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

The supervisor takes one of the four shared simulation slots, starts the player
under its own Xvfb with the system Mesa software renderer, waits for the TCP port, and
restarts the player after each `restart` reply. It releases the slot when the
controller sends `shutdown` or the supervisor exits. `endpoint.json` carries
the player's `status` (`starting`, `ready` or `stopped`): the controller waits
while a player is starting and fails at once when the supervisor stopped or
died. A player that does not listen within 180 s is ended and counted as a
crash; after three crashes the supervisor stops. In `guides`, a host lost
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
same four slots are used by every agent and sub-agent on the VM; do not start a
player without the supervisor.

## Rendering

Screenshots need an X display. Every supervisor starts its own Xvfb at
1920×1080 on a free display (`-displayfd`) and ignores an inherited `DISPLAY`:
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

## Determinism

A fresh `load` launches at the same game-clock tick in every player process, so
the same guide and seed repeat bit for bit across restarts on one machine.
PhysX results depend on the CPU model, as the replay baselines do: a long run
can end differently on another CPU.

The seed alone changes only `Contraption.GameplayRandom`, which most
contraptions never use. Acceptance (`rs_sim.py guides`) therefore draws new
seeds from the OS for every run (recorded in the report; `--seed-list`
repeats a run) and runs each seed as another try of a player: the launch
moves 0–15 frames on the game clock and every action applies after a
reaction delay of 0–3 frames. The guide runs in its own Python process
(`guide_api.py`) that can only observe state, act and step; it never sees
the seed, the delays, the game clock, `get` or `describe`, and an audit hook
ends it on any file, import other than `math`, network or process access.
The seeds reach the report only after every guide of the run has finished. A guide passes
only if it reaches `MIN_PASS` (default 8 of 10, at least 6 of 10) under that
jitter, which an open-loop sequence timed to one trajectory does not. Each
attempt's report records its `perturbation`.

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

`slots.py` flocks one of `slot-0` … `slot-3` in `/mnt/data/rs-sim-slots`
(`RS_SIM_SLOT_DIR` overrides it). The kernel drops the lock if the process
dies. On acquire, a slot file naming a live process group whose owner is dead
is killed before reuse, so a crashed supervisor cannot leak a fifth player. The
cap is four players across the whole VM, not four per agent. Slot N's root is
`/mnt/data/rs-simhost-slot-N`: it holds `endpoint.json`, `state.txt`,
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
`unity.log`, JSONL, PNGs) as the `simhost-smoke` artifact.

## Building

The player is built only by CI (`bash .github/scripts/unity-linux.sh build
linux`), and the sandbox archive by `package linux-simhost`. The bootstrap in
`Assets/Scripts/Assembly-CSharp/Replay/SimHostBootstrap.cs` starts only when the
player is launched with `-rs-sim-port`; a normal Linux player is unchanged.
