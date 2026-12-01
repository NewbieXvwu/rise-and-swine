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
slot. `LittlePigAdventure` currently reports **1.96 px worst** on `Ear_R` at
`LittlePigAdventure_Idle` once `t=1.1083`; the other three are being sampled
behind it. The residual is a small ear matrix difference (about 0.0098 world
units), not a slot/draw-order mismatch, and is **not accepted** as final.

## E6

Natural captures use the existing `ui/episode_selection` and
`ui/level_selection/SandboxLevelSelection` targets; no explicit `Play()`.
