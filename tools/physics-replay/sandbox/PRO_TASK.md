# Pro task: author replay operation guides in the offline sandbox

You are the Pro agent in an offline Debian sandbox. There is no network and no
GPU. Work non-stop until the task is complete; do not wait for permission
between guides, and do not stop early because a session may be killed.

## Progress manifest on Drive

The Drive folder is the one named in the user's prompt; upload nowhere else.
Keep exactly one manifest, `progress.json`, in that folder.
Read it before doing anything else. It maps every guide file by its **SHA-256**
to its report by **SHA-256** and to a status:

- `accepted`: every acceptance seed of the report passed, 10 of 10, and the
  guide does not print (its entry says `"deliverable": true`). A revision
  that `rs_sim.py guides` reports as `unchanged` from a revision already
  accepted at 10 of 10 is accepted too: record `"unchangedFrom"` with the
  accepted revision's SHA-256; that revision's report, or the `unchanged`
  report naming it, is its evidence. It needs no trial and no acceptance of
  its own;
- `marginal`: the report passes `MIN_PASS` but not every seed
  (`"accepted": true, "everySeedPassed": false, "deliverable": false`, 8 or 9
  of 10 by default); the target stays on the work list;
- `failed`: the report exists and lists the attempts;
- `in_progress`: an attempt is running, the guide exists without a report, or
  a 10/10 guide still prints (`PRNT`: `"everySeedPassed": true,
  "deliverable": false`); remove the prints, which needs no new acceptance.

A guide whose current hash has no matching report is not done, even if an older
report for a previous revision was accepted, unless `guides` reports its guide
logic unchanged from an accepted revision (`unchanged`, above). A report whose
guide hash is no longer the guide on Drive is stale and must not be counted.

Write and upload `progress.json` at least every 15 minutes, and at the start
of every upload batch before the batch's first new file, so the manifest on
Drive always covers everything already uploaded; upload it once more last, in
the order above. A session that ends abruptly must leave nothing unrecorded:
the 2026-12-11 session uploaded 30 files after its last manifest.

Upload order for every result is always:

1. the guide;
2. its report (or crash log, next to the report);
3. the session telemetry `/mnt/data/rs-sim-telemetry.jsonl`, replacing the
   previous upload of it (split it as below when it is too large);
4. `progress.json` last.

Upload the telemetry with every `progress.json` update, not only with results.
The tools write it themselves, one line per command; do not edit, move or
truncate it, and do not set `RS_SIM_TELEMETRY`. `rs_sim.py stats` shows what
it says.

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
  may run across the whole VM (`python3 tools/physics-replay/sandbox/slots.py
  --count` prints the cap the tools derive; it is four here). Start every player through
  `tools/physics-replay/sandbox/player.py`. It takes one shared slot under
  `/mnt/data/rs-sim-slots`; the slot index owns the port, save directory, Unity
  log, `state.txt` and `endpoint.json`. Never pick a fixed port or bypass slots.
- Start a player with `--daemon --ready-file <unique path>`. The call returns in
  under 40 s: either the endpoint JSON is ready, or it prints `starting`; then
  poll `player.py --status --ready-file <path>` until ready. Do not assume
  `127.0.0.1:47610`.
- Connect `rs_sim.py` with `--host <endpoint.json>` (or `slot:N`), never with a
  guessed address.
- **Every tool call has a time limit.** The player takes about 50 s to start,
  and `selftest`, `guides` and `coverage` restart it for fresh loads, so they
  outlive one call; run in the foreground they end in a timeout with no output.
  Always start these three in the background and poll their log:

  ```sh
  nohup python3 -I -B tools/physics-replay/sim/rs_sim.py --host /mnt/data/player-1.json \
    guides --report /mnt/data/guides.json > /mnt/data/guides.log 2>&1 &
  tail -n 20 /mnt/data/guides.log
  ```

  They print one line per stage or attempt as they go. Use `selftest --pause 0`.
  Stepping, `state` and screenshots are quick enough for a single call.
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
  `infeasible`, with the rule and evidence; do not spend time on them. A
  blueprint that could not be probed is listed under `errors`; report it, do
  not guess its targets.
- **Targets the package already guides are done.** The package's
  `tools/physics-replay/guides/` holds the guides CI accepts already. Do not
  re-run acceptance on them, and do not count them as your work: in the
  2026-12-10 session, 25 of 51 acceptance runs re-accepted guides that were
  already in the package. Rewrite such a guide only when it breaks a rule below:
  one that never acts, or one that observes state without letting it decide
  anything. Deliver the rewrite as a new revision of the same file.
- **Only coverage closes a target as impossible.** A target is done when it has
  a guide accepted by `rs_sim.py guides` at 10 of 10 (below), or when `coverage` lists it as
  `infeasible` (a structural verdict with its rule). Nothing else proves a
  target impossible: runs of your own controllers, long horizons or "no input
  helps" arguments are not proofs. Record such a target as `unsolved` with
  the evidence; an `unsolved` target stays on the work list for the second
  pass (below).
- **Primary targets first, in batches.** Each blueprint's design target is
  marked `primary`: the goal for `one-star`, every challenge at once for a
  `three-star` blueprint. Work in batches of at most 25 primary targets, chosen
  with `coverage --filter <levels>`. Inside a batch, work easiest first:
  one-star targets before three-star ones, and a shorter `MAX_FRAMES` before
  a longer one.
- **A budget per target.** Spend up to 45 minutes of eligible time on one
  target. Once three approaches have been graded, you may stop after 20
  minutes instead. Then record the target as `unsolved` and move on. Three
  approaches alone do not spend the budget. In the 2026-12-10 session, three
  one-seed drafts closed 35 targets after a median of 145 s, one of them after
  9 s. Use the time to make an approach work: read its trial reports, watch a
  session, and revise. Do not start new files to reach three. Both numbers
  come from the telemetry, not from your own notes:
  `rs_sim.py stats --blueprint <level>/<blueprint>` prints the target's
  `eligibleSeconds`, its `approaches` and `budgetSpent`.
  - Eligible time is the time of every command, trial and graded guide on
    that blueprint, each counted from the pause before it (your thinking) to
    its end; time spent on another target, and two overlapping jobs, count
    once at most. The clock starts with the first command on the blueprint.
  - An approach is one guide file under the level's directory that has been
    graded on the blueprint, by `trial` or `guides`, with a finished run or a
    tool error. Revisions of the same file are the same approach; a new file
    that only retunes another one's numbers is not a new approach.
  - `unsolved` may be recorded only when `budgetSpent` is true. The record in
    `progress.json` holds that `stats --blueprint` output and, for each
    approach, the guide's SHA-256 and its latest trial or acceptance report.

  A batch is closed when every target in it is delivered (accepted by
  `rs_sim.py guides` at 10 of 10), has a coverage `infeasible`
  verdict, is `unsolved` with its budget spent (a `marginal` guide whose
  budget is spent makes the target `unsolved`, with that guide as evidence),
  or is `open` with the reason `passive` (a no-input trial that completed and
  no available action changed; see below, and do not spend touches on it).
  Such a passive target does not block closing its batch; then take the next
  batch. Start non-primary targets only
  after every primary target is closed. After the last batch, spend the
  remaining time on a second pass over the `unsolved` targets, easiest first,
  each with a new budget of the same size. An `unsolved` target is never a
  reason to stop: the rule below against stopping while a target is neither
  accepted nor `infeasible` means you keep working on the second pass until
  the session ends.
- **Never idle while simulations run.** Submit acceptance runs and authoring
  trials as jobs and keep working:

  ```sh
  python3 -I -B tools/physics-replay/sim/rs_sim.py jobs submit --name l05-accept -- \
    guides --filter '^episode_1/level_05/one-star/' --report /mnt/data/reports/l05.json
  python3 -I -B tools/physics-replay/sim/rs_sim.py jobs submit -- \
    trial tools/physics-replay/guides/episode_1/level_14/my-draft.py --count 5
  python3 -I -B tools/physics-replay/sim/rs_sim.py jobs status
  python3 -I -B tools/physics-replay/sim/rs_sim.py jobs wait <id> --timeout 30
  python3 -I -B tools/physics-replay/sim/rs_sim.py jobs result <id>
  ```

  `submit` returns a job id at once and starts the runner if none runs; the
  runner starts players on free slots and runs queued jobs on all of them.
  Keep every slot busy: while jobs run, author the next target, read
  reports, or upload. `trial` grades one guide exactly as acceptance does
  (own process, the jitter) on authoring seeds 1, 2, 3, … and never accepts
  anything; only `guides` does. Jobs take no screenshots; for a session that
  renders, start a player of your own, which takes one of the same slots.
  Keep at most one player of your own for interactive sessions and leave the
  other slots to the runner; a job waits while every slot is taken.
- **Deliverables** are the guides and the acceptance reports the tools write
  (`guides --report`, `coverage --report`). Prose summaries, strategy notes
  and self-written evidence files are not requested and do not count.
  Upload only these files to Drive:
  - guides;
  - their trial and acceptance reports;
  - coverage reports;
  - crash logs;
  - telemetry;
  - `progress.json`.

  Keep `describe` dumps, screenshots, session logs, helper scripts,
  disassembly and bundles under `/mnt/data`. The 2026-12-10 session uploaded
  48 `describe` dumps of 4.4 MB each, while a third of its time was idle.
- **Your acceptance runs are a pre-check.** The maintainer commits every
  delivered guide to the repository and re-runs acceptance on it in CI, with
  new seeds and the maintainer's own grader. Only that run counts: a guide
  that passes only in your sandbox is rejected.
- A guide is a Python program under `tools/physics-replay/guides/`; its header
  (`BLUEPRINT`, `TARGET`, `MIN_PASS`, `MAX_FRAMES`, `OPEN_LOOP`, `TUNED`) is
  described in `tools/physics-replay/README.md`.
- **Acceptance** (`rs_sim.py guides`) draws new seeds from the OS for every run
  and records them in the report (`--seed-list` repeats a run afterwards);
  nobody knows them in advance. Each seed is another try of a player: the
  guide takes over 0–15 frames after the launch (the run goes on without
  input until then) and each action applies after a reaction delay of 0–3
  frames. The guide runs in its own Python process (`guide_api.py`) that can
  only observe state, act (gadget, touch; a rope is cut by touching it) and
  step: it sees frames counted from when it takes over, never the seed, the
  start lag, the delays, the game clock, the level timer (`timeElapsed`),
  `get`, `describe` or the data of a game (`EventManager`) event, whose keys
  are field names that change with the code; events still arrive with their
  type and frame, and the replay's own events (`Collected`, `PartEnabled`,
  `PartDetached`, `JointBroken`, `PartInGoal`, `End`) keep their data. So a sequence timed in frames ("engine at frame 7")
  meets a different run on every seed; wait for the state you need instead.
  Any file, import other than `math`, network or process access ends the
  attempt as `rejected`. A guide is accepted when it reaches `MIN_PASS` (8 of
  10; the header may ask for more, not less).
- **Trial before acceptance, twice at most.** `guides` refuses an acceptance
  run in the sandbox when this session's telemetry has no trial of the exact
  revision (guide path and SHA-256) that passed 10 of 10 authoring seeds
  (`trial <guide> --count 10`), when the revision's last trial is below 10/10
  or used fewer seeds, or when the target already had two acceptance runs. It
  prints why and exits 2 before it loads a player, so a refusal costs no slot
  time. The check reads the session telemetry; CI's smoke passes
  `--package-acceptance`, so the package check still accepts the package's
  guides on its own seeds. A target gets two complete acceptance gradings in
  its budget: the first, and one after a revised guide whose trial passed
  10/10. If neither reaches 10/10, record the target `unsolved` with both
  reports and `stats --blueprint`, not a third acceptance. In the 2026-12-11
  session 20 of 60 acceptances were below 10/10, and `episode_3/test17` spent
  five acceptances on four revisions.
- **No re-acceptance for cosmetic revisions.** `guides` compares the guide
  logic: the AST without docstrings, comments and formatting-only `print`
  calls (`guide_header.logic_sha256`, recorded on every trial and acceptance
  line). If it equals a revision already accepted at 10/10, the tool prints
  `same ...` and puts the revision under `unchanged` in the report instead of
  running it. That revision needs no trial and no acceptance: record it as
  accepted with `unchangedFrom` (the accepted revision's SHA-256) and the
  accepted revision's report as its evidence. Removing `print` calls is such
  a revision, so remove them before the final upload without spending a new
  acceptance. In the 2026-12-11 session `episode_3/test27` r06 was accepted
  again although it changed only a docstring.
- **Closed loop is preferred; open loop must be declared.** The grader counts
  every `sim.state` and `sim.query` your guide actually makes and reports it
  per attempt (`observations`). An open-loop guide, one that never observes,
  is accepted only if it passes under the start lag and the delays like any
  other, and only with `OPEN_LOOP = True` in its header: an attempt with no
  observation fails if the header does not say so. Declare it honestly; do not
  add a `sim.state` call that decides nothing.
- **Waypoints come from landmarks; tuned factors are declared.** A guide may
  compute waypoints from landmarks it observes at run time (`goal`, `start`, a
  span it measures). A number that is a property of one level, such as a
  distance or a turning offset (`1.5 * (goal.x - start.x)`, `3 * span`), is a
  named module constant declared in `TUNED` with a one-line reason:

  ```python
  TURN = 1.5
  TUNED = {"TURN": "the turn column sits half a span past the goal"}
  ```

  `guide_header.py` checks the shape: an upper-case module-level number with a
  one-line reason. It cannot tell a waypoint factor from another expression
  structurally, so an inline level-specific multiplier is caught at review,
  not by the tool; an undeclared one is rejected. A controller gain that works
  on every level is not a tuned constant. The 2026-12-11 session's level_47
  guide used `goal.x + 1.5 * (goal.x - start.x) + span / 2` without a
  declaration.
- **Do not submit a guide that never acts.** The report counts the gadget
  presses and touches of every attempt (`actionsIssued`). A guide that only
  watches replays the level as it is: one trajectory, whatever the seed, and
  no evidence of play. When the blueprint reaches the target with no input
  and no available action changes its run, record the target as `open` with
  the reason `passive`. Add the no-input session as evidence. Do not spend
  approaches on touches that change nothing. A target verified `passive` does
  not block closing its batch. Coverage's structural rules can still make such
  a target `infeasible`.
- **No `print` in delivered guides.** A `print` call is debugging output, not
  part of the controller; the trial and acceptance reports already record the
  guide's own output (`guideOutput`). `guides` marks a 10/10 guide that prints
  `PRNT`, with `"everySeedPassed": true, "deliverable": false` and the printed
  lines in the report, so it is not `accepted` in `progress.json` yet: remove
  the prints and upload the same revision, which needs no new acceptance
  (above). The 2026-12-11 session delivered 39 guides with 123 prints. The
  package's older accepted guides keep their prints; this rule is for what you
  deliver, so do not edit them.
- **Deliver at 10 of 10.** Physics differs across CPUs and the maintainer's
  CI draws its own seeds and start lags on every run: guides that passed here
  at 8 or 9 of 10 fell to 5–7 of 10 in CI, and guides CI accepted at 8 or 9 of
  10 flapped from run to run (one fell to 7 of 10 and turned CI red). A guide
  counts as delivered (`accepted` in `progress.json`) only when every seed of
  your own `rs_sim.py guides` run passes, 10 of 10; the report marks it
  `"everySeedPassed": true`, it prints nothing (above), the entry says
  `"deliverable": true`, and the log line starts `ok`. A revision whose logic
  is unchanged from an accepted revision is delivered on that acceptance
  (`unchanged`). A guide that passes `MIN_PASS` but misses a seed (`MARG` in
  the log) is `marginal`, and a 10/10 guide that prints (`PRNT`) is not
  deliverable: fix it and spend your remaining acceptance run within the
  target's budget. CI still accepts at 8 of 10; the margin is what keeps a
  delivered guide above that bar. Never change `MIN_PASS` for this; the
  margin is a delivery rule, not a header. Write closed-loop controllers that
  watch `sim.state` every frame and react; while authoring, use small seeds
  (1, 2, 3, …) with `rs_sim.py trial` (as a job) or `session start --perturb`
  to try them under the same jitter. A target whose guide cannot reach the bar
  is `unsolved`, never accepted with a lower `MIN_PASS`.
- Physics depends on the CPU model: the same guide and seed can end
  differently on another machine. A guide must hold across the perturbed
  seeds, not depend on one trajectory.
- Retry a failed guide with a revised guide within the target's budget
  (above); after the target's two acceptance runs, record it `unsolved` with
  the evidence. Reports are append-only on Drive; every revision gets a new
  report and a new manifest entry.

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
- write frame-timed action sequences that only work on one exact trajectory,
  hide an open-loop guide behind observations that decide nothing, or search
  over action timings or parameters against acceptance
  runs until something passes;
- use `describe`, `state`, `get`, screenshots, rewind or breakpoints to change
  state or to decide what a committed guide does. They are authoring/observation
  tools only; a guide may read state the game itself exposes;
- use `eval`, `_serve`, direct TCP writes, or any debug host operation to skip
  frames or alter the simulation;
- guess, reuse or hardcode an acceptance seed, or a seed-specific outcome;
- edit `MIN_PASS`, `TARGET` or a header to turn a failure into a pass;
- pass `--package-acceptance` to `guides`: it is the CI smoke's package check
  (`sandbox/smoke.py`) and switches the trial, two-run and `unchanged` rules
  off; your telemetry line records it, and a job refuses it;
- copy, rename or reuse another guide's report;
- run a player outside the slot supervisor, kill only a supervisor and leave a
  player behind, or start a fifth player;
- disable audio silence (`AudioOutput.SilentMode` must stay true in the Linux
  host) or change the replay clock;
- record a target as `infeasible` without a coverage verdict, or stop while a
  coverage target is neither accepted nor `infeasible` by coverage.

## Working rules

- Work non-stop. There is no human to answer questions mid-run; make a
  reasonable choice and record it in `progress.json`.
- Keep guides, reports, screenshots and logs under `/mnt/data`; upload from there.
- Use the four slots as a shared budget, not four private slots. Shut down a
  player of your own when its session is done, so the job runner can use the
  slot.
- When a player crashes, the supervisor restarts it. A requested `restart` does
  not use the crash budget; a first-start crash is retried like any other crash.
  If it keeps crashing, upload the failing report and the slot's `unity.log`,
  `unity.log.previous` and `player.log` next to it, record the crash, and move to another coverage target.
- After each attempt, append the result to the report; after each guide, update
  the report and `progress.json`; after each change, upload guide → report →
  manifest immediately.
