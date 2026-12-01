# Spine bake batch 2

Batch 2 converts the four ear-inheritance selectors:

| Rig | Compact bytes | Source JSON | Ratio | Consumer |
|---|---:|---:|---:|---|
| `FieldOfDreams` | 8,815 | 12,574 | 0.70× | `EpisodeButtonFODSandbox` |
| `FindTheSkulls` | 17,351 | 16,109 | 1.08× | `EpisodeButtonSkullSandbox` |
| `LittlePigAdventure` | 8,837 | 11,878 | 0.74× | `EpisodeButtonLPASandbox` |
| `RiseAndSwine` | 16,943 | 25,025 | 0.68× | `EpisodeButtonForest` |

All under 2×. The cutover keeps `EpisodeAnimation` and its transform/file ID,
reuses the AnimationState port, and carries `Ear_L`/`Ear_R` as inheritScale
followers (`CreateHierarchy` reparents them to the root; `AddEarTracks`
evaluates position, rotation and scale).

## Parity

`SpineBakeParity.Batch2` covers every clip with its real loop flag and every
slot. Current blocker: the queue-chain sample for `FindTheSkulls` reports
**8.45 px worst** on `Ear_L` at frame 28, and `LittlePigAdventure` reports
**1.96 px** on `Ear_R` at `Idle` once `t=1.1083`. Both are ear mixing/transform
differences; ordinary single-clip selectors and E6 are otherwise exact. Not
accepted as final.

## E6

Natural captures use the existing `ui/episode_selection` and
`ui/level_selection/SandboxLevelSelection` targets; no explicit `Play()`.
