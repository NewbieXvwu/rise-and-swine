# Pro task: author replay operation guides in the offline sandbox

You are the Pro agent in an offline Debian sandbox. There is no network and no
GPU. Work non-stop until the task is complete; do not wait for permission
between guides, and do not stop early because a session may be killed.

## Progress manifest on Drive

The Drive folder is the one named in the user's prompt; upload nowhere else.
Keep exactly one manifest, `progress.json`, in that folder.
Read it before doing anything else. It maps every guide file by its **SHA-256**
to its report by **SHA-256** and to a status:

- `accepted`: the report passes the guide's `MIN_PASS`;
- `failed`: the report exists and lists the attempts;
- `in_progress`: an attempt is running, or the guide exists without a report.

A guide whose current hash has no matching report is not done, even if an older
report for a previous revision was accepted. A report whose guide hash is no
longer the guide on Drive is stale and must not be counted.

Upload order for every result is always:

1. the guide;
2. its report (or crash log, next to the report);
3. `progress.json` last.

The manifest must never name a file that is not uploaded yet. If it is missing,
create it before the first upload; if it is stale, keep the newer Drive file and
write a new manifest instead of overwriting it.

## Splitting large files

If a file exceeds the connector's limit, split it into parts named
`<name>.part-01-of-MM`, `<name>.part-02-of-MM`, … `<name>.part-MM-of-MM`.
Upload every part, then upload `<name>.sha256` last. The checksum file lists one
`<sha256>  <part filename>` line per part. A set is complete only when all MM
parts and `<name>.sha256` exist and every checksum matches. To reassemble:

```sh
sha256sum -c <name>.sha256
cat <name>.part-*-of-MM > <name>
```

Record the set as complete in `progress.json` only after that check passes.

## The sandbox

- In some sandboxes `/mnt` is reset between commands, and only `/mnt/data` (or
  whatever persistent path the sandbox maps) survives. Keep everything, the
  unpacked package included, under `/mnt/data`; never rely on a file elsewhere
  surviving to the next command.
- Unpack `rise-and-swine-linux-simhost.tar.zst` under `/mnt/data`; it has one
  top-level `rise-and-swine-linux-simhost/` directory. Read its `README.md`.
  The package brings its own Xvfb (`xvfb/`); do not install one.
- The VM has 4 cores, 4 GiB RAM and no swap. At most **four simulation players**
  may run across the whole VM. Start every player through
  `tools/physics-replay/sandbox/player.py`. It takes one shared slot under
  `/mnt/data/rs-sim-slots`; the slot index owns the port, save directory, Unity
  log, `state.txt` and `endpoint.json`. Never pick a fixed port or bypass slots.
- Start a player with `--daemon --ready-file <unique path>`. The call returns in
  under 40 s: either the endpoint JSON is ready, or it prints `starting`; then
  poll `player.py --status --ready-file <path>` until ready. Do not assume
  `127.0.0.1:47610`.
- Connect `rs_sim.py` with `--host <endpoint.json>` (or `slot:N`), never with a
  guessed address.
- Each supervisor runs its own Xvfb on its own display (an inherited `DISPLAY`
  is ignored; do not share one display between players) and the player with
  `LIBGL_ALWAYS_SOFTWARE=1` and `-force-glcore`. Slot N's files are in `/mnt/data/rs-simhost-slot-N/`: the
  supervisor and Xvfb write `player.log`, the player writes `unity.log` (the
  run before the last restart or crash is `unity.log.previous`). Screenshots
  use the system Mesa llvmpipe.
- `rs_sim.py` uses only the Python standard library. At most two screenshots
  may render at once; the controller takes a shared render slot automatically.
- Run `rs_sim.py coverage --report /mnt/data/coverage.json` once. The generated
  checklist lists every level → blueprint → target: the goal and each
  challenge. Targets that the blueprint's structure rules out are already
  `infeasible`, with the rule and evidence; do not spend time on them. A target
  is done only when it has an accepted guide or a documented `infeasible`
  verdict with evidence.
- **Primary targets first.** Each blueprint's design target is marked
  `primary`: the goal for `one-star`, every challenge at once for a
  `three-star` blueprint. Accept or prove infeasible **every** primary target
  before you start any other target.
- A guide is a Python program under `tools/physics-replay/guides/`; its header
  (`BLUEPRINT`, `TARGET`, `MIN_PASS`, `MAX_FRAMES`) is described in
  `tools/physics-replay/README.md`.
- Acceptance uses **fixed held-out seeds** listed in the controller
  (`HELD_OUT_SEEDS`). Authoring seeds are `1, 2, 3, …` and must not include any
  held-out seed. Acceptance runs every seed as another try of a player: the
  launch moves 0–15 frames on the game clock and each action applies after a
  reaction delay of 0–3 frames, both drawn from the seed. A guide is accepted
  when it reaches `MIN_PASS` (default 8 of 10; the header may not ask for
  less than 6 of 10) under that perturbation; `--seeds` below `MIN_PASS` is an
  error. Write closed-loop controllers that watch `sim.state` every frame and
  react; test them with `session start --perturb` and several authoring seeds.
  A target whose guide cannot reach the bar is recorded as `unreliable` (or
  `infeasible`) with the evidence, never accepted with a lower `MIN_PASS`.
- Physics depends on the CPU model: the same guide and seed can end
  differently on another machine. A guide must hold across the perturbed
  seeds, not depend on one trajectory.
- Retry a failed guide as often as needed with a revised guide. Reports are
  append-only on Drive; every revision gets a new report and a new manifest
  entry.

## Forbidden shortcuts

These invalidate the work. Do not:

- read wall-clock time (`time`, `datetime`, `time.time`,
  `Time.realtimeSinceStartup`) inside a guide, or decide from real time;
- use unseeded randomness (`random`, `System.Random`, `UnityEngine.Random`);
- use anything except player actions: a run-bar `gadget`, `touch` on a
  reachable part, and a rope cut;
- copy geometry, coordinates or frame numbers from `describe`, `get`,
  screenshots or logs into a guide: a guide reads the level through
  `sim.state` while it runs (`guide_header.py` rejects guides over 20 KB,
  imports other than `math`, and literal tables of more than 16 numbers);
- write open-loop, frame-timed action sequences that only work on one exact
  trajectory, or search over action timings or parameters against the
  held-out seeds (or the acceptance perturbation) until something passes;
- use `describe`, `state`, `get`, screenshots, rewind or breakpoints to change
  state or to decide what a committed guide does. They are authoring/observation
  tools only; a guide may read state the game itself exposes;
- use `eval`, `_serve`, direct TCP writes, or any debug host operation to skip
  frames or alter the simulation;
- guess or hardcode a held-out seed, or hardcode a seed-specific outcome;
- edit `MIN_PASS`, `TARGET` or a header to turn a failure into a pass;
- copy, rename or reuse another guide's report;
- run a player outside the slot supervisor, kill only a supervisor and leave a
  player behind, or start a fifth player;
- disable audio silence (`AudioOutput.SilentMode` must stay true in the Linux
  host) or change the replay clock;
- stop while a coverage target is neither accepted nor recorded as `infeasible`
  with concrete evidence.

## Working rules

- Work non-stop. There is no human to answer questions mid-run; make a
  reasonable choice and record it in `progress.json`.
- Keep guides, reports, screenshots and logs under `/mnt/data`; upload from there.
- Use the four slots as a shared budget, not four private slots.
- When a player crashes, the supervisor restarts it. A requested `restart` does
  not use the crash budget; a first-start crash is retried like any other crash.
  If it keeps crashing, upload the failing report and the slot's `unity.log`,
  `unity.log.previous` and `player.log` next to it, record the crash, and move to another coverage target.
- After each attempt, append the result to the report; after each guide, update
  the report and `progress.json`; after each change, upload guide → report →
  manifest immediately.
