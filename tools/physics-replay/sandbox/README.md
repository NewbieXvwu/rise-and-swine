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
tools/physics-replay/sim/      rs_sim.py, guide_header.py, level_index.py (stdlib only)
tools/physics-replay/level_index.json  package level/loader/blueprint index
tools/physics-replay/guides/   the guide programs
tools/physics-replay/sandbox/  slot lock, player supervisor and the Pro task prompt
```

## Start one simulation player

The supervisor takes one of the four shared simulation slots, starts the player
under Xvfb with the system Mesa software renderer, waits for the TCP port, and
restarts the player after each `restart` reply. It releases the slot when the
controller sends `shutdown` or the supervisor exits.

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
python3 -I -B tools/physics-replay/sim/rs_sim.py --host /mnt/data/player-1.json \
  guides --report /mnt/data/guides.json
```

`guides --report <path>` writes the full JSON report and appends one JSON line
per finished attempt and per finished guide to `<path>.jsonl`.

A session can be driven with `session start ...` and the rest of the CLI. The
same four slots are used by every agent and sub-agent on the VM; do not start a
player without the supervisor.

## Rendering

Screenshots need an X display. `player.py` starts `Xvfb :90+slot` at
1920×1080 itself (manual Xvfb, so a missing `xauth` cannot break a run). The
player runs with `-force-glcore` and `LIBGL_ALWAYS_SOFTWARE=1`; the sandbox has
Mesa llvmpipe and OpenGL 4.5. Screenshots are capped at 2048 pixels on the long
edge, leave out the desktop RCAS sharpening (it renders black under llvmpipe),
and free their render textures after encoding.

## Determinism

A fresh `load` launches at the same game-clock tick in every player process, so
the same guide and seed repeat bit for bit across restarts on one machine.
PhysX results depend on the CPU model, as the replay baselines do: a long run
can end differently on another CPU. Acceptance runs on the sandbox's own CPU;
a guide must hold across seeds, not depend on one frame's exact hash.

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
(Python 3.13, Xvfb, system Mesa), and runs the package with `--network none`,
4 CPUs and 4 GiB. `sandbox/smoke.py`:

- loads the selftest level three times, each in a new player process, and
  requires the same launch tick, events and hashes;
- runs `rs_sim.py selftest` (a guide, pauses with observations and
  screenshots, exact rewind, the bird level, stable ids, refused actions);
- runs the `describe` command, requires collider fields and only the staging
  (`SplashScreen`) and attempt scenes loaded (no MainMenu), then a fresh load
  that must restart the player once and render a real frame;
- starts **four** players, renders in each, and records their peak RSS
  (failing over 4 GiB);
- starts two named sessions, one found by `--host slot:N`.

It needs no Unity license. The job uploads `ci-output` (logs, each slot's
`unity.log`, JSONL, PNGs) as the `simhost-smoke` artifact.

## Building

The player is built only by CI (`bash .github/scripts/unity-linux.sh build
linux`), and the sandbox archive by `package linux-simhost`. The bootstrap in
`Assets/Scripts/Assembly-CSharp/Replay/SimHostBootstrap.cs` starts only when the
player is launched with `-rs-sim-port`; a normal Linux player is unchanged.
