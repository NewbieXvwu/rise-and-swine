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
tools/physics-replay/sim/      rs_sim.py and guide_header.py (stdlib only)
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

`--daemon` returns as soon as the player listens, inside the sandbox's
45-second tool limit. The slot decides the port, save root and log; do not pass
a shared `--port`. Use a unique ready-file path per player. In another command,
drive it with the normal controller, reading the address from the ready file:

```sh
python3 -I -B tools/physics-replay/sim/rs_sim.py --host 127.0.0.1:47610 \
  guides --report /mnt/data/guides.json
```

A session can be driven with `session start ...` and the rest of the CLI. The
same four slots are used by every agent and sub-agent on the VM; do not start a
player without the supervisor.

## Rendering

Screenshots need an X display. `player.py` uses `xvfb-run -a` when it is
installed. Otherwise start `Xvfb :99 -screen 0 1280x720x24 &` and export
`DISPLAY=:99`. The player runs with `-force-glcore` and
`LIBGL_ALWAYS_SOFTWARE=1`; the sandbox has Mesa 25 llvmpipe and OpenGL 4.5. Do
not ship Mesa or use lavapipe/OSMesa.

## Slots

`slots.py` flocks one of `slot-0` … `slot-3` in `/mnt/data/rs-sim-slots`
(`RS_SIM_SLOT_DIR` overrides it). The kernel drops the lock if the process
dies, so a killed session cannot leave a slot stuck. The cap is four players
across the whole VM, not four per agent.

## CI smoke test

`.github/workflows/linux-unity.yml` has a `simhost-smoke` job after the Unity
job. It downloads the `linux-simhost` artifact, builds the Debian 13 image in
`.github/simhost-smoke/Dockerfile` (Python 3.13, Xvfb, system Mesa), and runs
the package with `--network none`, 4 CPUs and 4 GiB. `sandbox/smoke.py` starts
the player through the slot supervisor, runs `rs_sim.py selftest`, checks the
`describe` JSONL and a non-black PNG, and starts two players plus two sessions
at once. It needs no Unity license. The job uploads `ci-output` (log,
`describe.jsonl`, `screenshot.png`) as the `simhost-smoke` artifact.

## Building

The player is built only by CI (`bash .github/scripts/unity-linux.sh build
linux`), and the sandbox archive by `package linux-simhost`. The bootstrap in
`Assets/Scripts/Assembly-CSharp/Replay/SimHostBootstrap.cs` starts only when the
player is launched with `-rs-sim-port`; a normal Linux player is unchanged.
