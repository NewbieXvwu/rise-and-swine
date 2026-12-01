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

`SpineBakeParity.Batch2` covers every clip with its real loop flag, every
slot, exact endpoints and just-past endpoints. All four rigs pass at
**0.5 px / 0.1 px RMS**, including the `FindTheSkulls` queue/mix chain and the
`Ear_R` inheritScale=false case. The earlier 7.8 px failure was a bad baked
setup (`Ear_R` scale 1.003009 instead of BoneData's 0.846); the baker now
copies x, y, rotation, scale and inherit flags from `BoneData`, and the parity
suite compares every bone's setup pose with `BoneData`.

## E6

Natural captures use the existing `ui/episode_selection` and
`ui/level_selection/SandboxLevelSelection` targets; no explicit `Play()`.
Main vs branch at 2560×1600: **2/2 exact**, mean 0.000.
