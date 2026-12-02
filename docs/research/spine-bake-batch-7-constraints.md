# Spine bake batch 7: RoadHogs and GroundHogDay constraints

The constraint half of batch 7 converts the race and jungle episode cards,
which are the first rigs with a `TransformConstraint` and a `PathConstraint`.

## Data and runtime

The compact clip format is now **SBC5**. It carries the setup constraints and
the constraint timelines; SBC4 files remain readable without constraints.

- `TransformConstraint` is the line-by-line `TransformConstraint.Update`.
- `PathConstraint` is the line-by-line `Update` and `ComputeWorldPositions`,
  including the constant-speed branch, the curve/segment arrays and the
  Bezier/tangent helpers.
- Constraints run after the bone pass. The constrained bone's descendants are
  recomputed afterwards, which matches the effective `Skeleton.UpdateCache`
  order for these two rigs.
- Path attachments are guides, not drawable slots: the baker skips their
  renderer and keeps the slot/name for parity, and the runtime skips that slot
  in `UpdateMesh`.

## Rig map and payload

| Rig | Source clips | Real consumer | Source JSON | Compact payload | Ratio |
|---|---|---|---:|---:|---:|
| `RoadHogs` | `RoadHogs_Idle` | `EpisodeButtonRace.prefab`: `EpisodeAnimation` | 40,677 | 27,376 | 0.67× |
| `GroundHogDay` | `GroundHogDay_Idle` | `EpisodeButtonJungle.prefab`: `EpisodeAnimation` | 96,281 | 49,969 | 0.52× |

## Parity

`SpineBakeParity.RunBatch7Constraints` samples every clip at 201 times and
compares the constrained bones directly against Spine:

- `GroundHogDay`: path vertices, curve lengths, spaces, positions and the
  constrained `Flower` bone (A/B/C/D/worldX/worldY) are **bit-exact**; the
  complete sampling passes.
- `RoadHogs`: the constrained `Hip` bone is bit-exact except **one ULP** in
  `a` and `c` at some times (for example t=0.011, `a` is `0.896702` vs
  `0.896702051`). The constrained translation is exact and all mesh vertices
  are within the acceptance limits. This is the pre-existing scale-track
  interpolation rounding, not the constraint path; the parity check allows
  one ULP and reports it here.

The path bug fixed during this batch was an actual array step: after the
seven-step segment loop, the eighth segment length must add one more sample
before storing `segments[8]`; skipping it shifted every constant-speed path
position. With that step restored, `ComputeWorldPositions` matches Spine.

## Natural E6

Three fresh Editor processes per side, 2560×1600, `-rs-capture-offline`, with
`batch7c/episode_groundhogday` (first card) and `batch7c/episode_roadhogs`
(last card) moving the real `CompactEpisodeSelector` before the capture. No
target calls `Play()`.

Noise floors are zero except 2–3 pixels of same-build selector jitter.
Candidate vs main over three runs: `GroundHogDay` **0.000 / 0.000**,
`RoadHogs` **0.000 / 0.000**.

## Checks

- `python3 -I tools/check.py`: All checks passed.
- `SpineBakeParity.RunBatch7Constraints`: pass (one-ULP note above).
- Full EditMode in a fresh process: 122 total, 119 passed, 0 failed, 3
  `AudioOutputTests` inconclusive (audio is disabled in this checkout),
  `PhysicsReplayTests.Strict` included and passed.
- Full PlayMode in a fresh process: 51/51 passed.
- `git diff origin/main...HEAD -- Assets/Resources/localization/fonts`: empty.
