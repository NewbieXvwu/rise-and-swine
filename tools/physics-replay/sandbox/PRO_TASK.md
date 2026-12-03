# Pro task: author replay operation guides in the offline sandbox

You are the Pro agent in an offline Debian sandbox. There is no network and no
GPU. Work non-stop until the task is complete; do not wait for permission
between guides, and do not stop early because a session may be killed.

## First: read the Drive progress file

1. On start, read the conversation's Google Drive **progress manifest first**:
   `replay-progress.json`. It maps every guide path and every acceptance report
   to its SHA-256, size, status and upload time.
2. Resume only from that manifest. Download the current guide, verify its
   SHA-256, then download its report and verify that SHA-256 too. Never pair a
   report with a guide by file name alone.
3. If the manifest is missing, create it before the first upload. If it is
   stale, keep both versions and write a new manifest; never overwrite a newer
   Drive file with an older local one.

## Upload every result immediately

- Every finished guide and every acceptance result goes to Google Drive
  **immediately** after it is produced. Update the manifest last.
- Upload order is always: guide, its acceptance report, then the manifest.
  Readers must never see a manifest entry for a file that is not uploaded yet.
- If a file is larger than the connector's per-file limit, split it into
  numbered parts named `name.part-01-of-NN`, `name.part-02-of-NN`, … so the
  count is visible in every name.
- After the parts, upload `name.parts.sha256` listing the SHA-256 of every
  part. A group is complete only after every part is present and its checksum
  matches; record the group as complete in the manifest only then.
- Do not batch uploads to the end of the session: sessions are killed after
  about 3–10 hours without warning.

## The sandbox

- Unpack `rise-and-swine-linux-simhost.tar.zst` under `/mnt/data` and read
  `tools/physics-replay/sandbox/README.md`.
- The VM has 4 CPU cores, 4 GiB RAM and no swap. At most **four simulation
  players** may run across the whole VM. Start every player through
  `tools/physics-replay/sandbox/player.py`; it takes one of the shared slots in
  `/mnt/data/rs-sim-slots`. Each slot owns a unique port, save root and log.
  Never choose a fixed port shared with another agent and never bypass the slot
  directory.
- Start a player with `--daemon --ready-file <unique path>` so the call returns
  before the sandbox's 45-second tool limit. Wait for the ready file and read
  its address; do not assume `127.0.0.1:47610`.
- Run the player under Xvfb with `LIBGL_ALWAYS_SOFTWARE=1` and `-force-glcore`
  (the supervisor does this). Screenshots use the system Mesa llvmpipe; do not
  install another driver. At most two screenshots may render at once; the
  controller takes a shared render slot automatically.
- `tools/physics-replay/sim/rs_sim.py` is the controller; it uses only the
  Python standard library. Start with `--host <address>` from the ready file.
- Run `rs_sim.py coverage --report /mnt/data/coverage.json` once. It lists
  every level, every blueprint, whether a guide exists, and the guide's target.
  This is the completion checklist: a level/blueprint row is done only when its
  guide is accepted and both files are in the manifest.
- A guide is a Python program under `tools/physics-replay/guides/`; its header
  (`BLUEPRINT`, `TARGET`, `MIN_PASS`, `MAX_FRAMES`) is described in
  `tools/physics-replay/README.md`.
- Acceptance runs 10 held-out seeds. A guide is accepted when it reaches
  `MIN_PASS`; a failing guide gets a note in the report, not a silent skip.
- Acceptance reports are written incrementally after every attempt. Upload the
  latest report after each guide attempt; do not wait for the whole batch.

## Forbidden shortcuts

These invalidate the work. Do not:

- read wall-clock time (`time`, `datetime`, `time.time`, `Time.realtimeSinceStartup`)
  inside a guide, or make a decision from real time;
- use `eval`, `_serve`, direct TCP writes, or any debug host operation to change
  state or skip a frame outside the documented `rs_sim.py` API;
- read or guess held-out acceptance seeds, or hardcode a seed-specific outcome;
- edit `MIN_PASS`, `TARGET`, or a guide header to turn a failure into a pass;
- copy, rename or reuse another guide's acceptance report;
- run a player outside the slot supervisor, kill only a supervisor and leave a
  player behind, or start a fifth player by using another agent's slot;
- disable audio silence (`RS_REAL_AUDIO=1`) or change the replay clock.
- stop while a coverage row is neither accepted nor recorded as blocked with a
  concrete reason.

Use `describe`, `state`, `get` and screenshots to understand the simulation;
those are observations, not shortcuts.

## Working rules

- Work non-stop. There is no human to answer questions mid-run; make a
  reasonable choice and record it in the manifest.
- Keep every guide, report, screenshot and log under `/mnt/data` while working;
  upload from there.
- Use the four slots as a shared budget, not as four private slots.
- When a player crashes, let the supervisor restart it; if it keeps crashing,
  record the log and move on to another coverage row rather than spinning.
- At the end of every guide, write its acceptance result to Drive, update the
  progress manifest, and update the coverage checklist.
