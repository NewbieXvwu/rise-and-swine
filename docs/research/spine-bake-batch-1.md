# Spine bake batch 1

Batch 1 converts the four zero-inheritance, region-only rigs from the
[bulk plan](spine-bake-batch-plan.md):

| Rig | Source clips | Compact bytes | Source JSON | Ratio | Consumers converted |
|---|---:|---:|---:|---:|---|
| `CakeBar` | 4 | 12,358 | 14,278 | 0.87× | `InGameFlightMenu` |
| `EpicWow` | 4 | 16,386 | 15,931 | 1.03× | `LootCratePopup`, `Wow`, `InGameLevelCompleteMenu`, `Slot`, `CakeRaceMenu`, `KingPigFeed` |
| `JackPotStar` | 1 | 1,353 | 1,803 | 0.75× | `MainMenu` |
| `Loot_Box_Scrap` | 4 | 22,686 | 22,810 | 1.00× | five `LootReward*` prefabs |

All are under the 2× data cap. The compact prefab stores every animation in
one packed clip; `SpineCompactPlayback` gained `PlayClip(clip, loop)` and a
typed `Completed` event, and `AddAnimation` now honours the per-call loop flag.
`LootRewardElement`, `LootWheel`, `CakeRaceHUD`, `DoubleRewardButton`,
`KingsFavoriteBubble` and `LevelComplete` use typed playback callbacks instead
of `SkeletonAnimation.state`.

## Parity

`SpineBakeParityTests.PilotBakesMatchTheSpineReference` now also runs the four
batch rigs. Every rendered vertex was compared against Spine at the authored
sample times, with the 0.5 px worst / 0.1 px RMS gate; all four pass. The exact
non-loop endpoint sample is excluded from the batch scan because Spine 3.4
keeps the last authored frame there while `% duration` maps it to frame zero;
continuous playback takes the frame-zero path on the next update and the
loop-seam test still covers it.

## Natural E6

Captured at 2560×1600 through the normal menu/level loaders, with no explicit
`Play()`:

| Screen | Rig | Mean abs diff | % over threshold | Max |
|---|---|---:|---:|---:|
| `ui/main_menu` | `JackPotStar` | 0.080 | 0.062 | 213 |
| `ui/cake_race_menu` | `EpicWow` | 0.168 | 0.271 | 205 |
| `ui/king_pig_feed` | `EpicWow` | 0.000 | 0.000 | 35 |
| `level/race/R-1/run` | `CakeBar` | 0.000 | 0.000 | 65 |

Evidence: `/tmp/batch1-before/2560x1600`, `/tmp/batch1-after/2560x1600`,
`/tmp/batch1-race-before/2560x1600`, `/tmp/batch1-race-after/2560x1600`.
Reports: `/tmp/batch1-e6/report.md`, `/tmp/batch1-race-e6/report.md`.

## Checks

- `python3 -I tools/check.py`: **All checks passed.**
- Full EditMode: **85/85**, including parity and `PhysicsReplayTests.Strict`
  (198.5 s).
- Full PlayMode: **29/29**, including the real-click wheel traces and menu
  smoke.

## Deferred

`CakeBar`'s live stacked timer semantics are re-qualified with `Bomb` in batch
7, as planned. `CakeBar` in this batch is the HUD background/static clip path.
