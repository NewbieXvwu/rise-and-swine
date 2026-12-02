# Spine bake batch 6: Cake, FlightInTheNight, Hidden_Loot

This batch converts the cake-race meters, the night episode selector and the
episode-selection daily card ("Hidden Loot"). It adds no new compact-format
feature; it exercises shear, draw order, colour and the existing attach/slot
tracks on real screens, and the baker now refuses an unknown timeline instead
of dropping it silently.

## Rig map

| Rig | Source clips | Real consumer |
|---|---|---|
| `Cake` | `Eat`, `Eat2`, `Idle`, `Idle2`, `Idle3`, `Idle4`, `Intro` | `InGameFlightMenu.prefab`: ten cake meters, `Cakes/Cake0..4` under the player and opponent meters, driven by `CakeRaceMeter` |
| `FlightInTheNight` | `FlightInTheNight_Idle`, `FlightInTheNight_Idle2` (draw order) | `EpisodeButtonNight.prefab`: `EpisodeAnimation` |
| `Hidden_Loot` | `LootFound`, `Search` | `EpisodeLootCrate.prefab` and `InGamePauseMenu.prefab`: `PigAnimation`, driven by `DailyChallengeButton` |

The three source datasets contain `AttachmentTimeline`, `TranslateTimeline`,
`RotateTimeline`, `ScaleTimeline`, `ShearTimeline`, `ColorTimeline` and (for
the night selector) `DrawOrderTimeline`. None contains a `DeformTimeline`, so
this batch has no unweighted deform to exercise; the baker's new unsupported-
timeline guard makes that explicit rather than silently ignoring one.

`CakeRaceMeter` now holds `SpineCompactPlayback` and reads `State`;
`DailyChallengeButton.anim` is a `SpineCompactPlayback` and the cutover wires
it to `PigAnimation`. The flight menu keeps the unrelated legacy `TimeBomb`
`SkeletonAnimation`.

## Payload

| Rig | Source JSON | Compact payload | Ratio |
|---|---:|---:|---:|
| `Cake` | 13,273 | 18,004 | 1.36× |
| `FlightInTheNight` | 46,279 | 31,904 | 0.69× |
| `Hidden_Loot` | 37,628 | 28,285 | 0.75× |

All are under the 2× limit.

## Parity

`SpineBakeParity.RunBatch6` samples every clip once and looping, at exact
endpoints and just past them, against the Spine 3.4 runtime. It samples the
standalone `Cake` bake and the first real cake meter in `InGameFlightMenu`;
both report the same numbers.

| Rig | Vertices sampled | Worst | RMS |
|---|---:|---:|---:|
| `Cake` | 31,980 | 1.33e-5 px | 4.86e-6 px |
| `Cake` (flight menu) | 31,980 | 1.33e-5 px | 4.86e-6 px |
| `FlightInTheNight` | 307,560 | 2.67e-5 px | 5.58e-6 px |
| `Hidden_Loot` | 214,420 | 1.07e-4 px | 3.77e-5 px |

The callback parity runs every clip and every consumer-shaped scenario
(set from Awake, `AddAnimation` queue, replace during a mix, time scales,
clear/multi-track, callback re-entrancy) for all three rigs. Draw order is
compared at every sampled frame. `CheckBatch6Consumers` requires ten cake
players in the flight menu, the night player on `EpisodeAnimation`, one
`Hidden_Loot` player in each daily-card prefab and `DailyChallengeButton.anim`
pointing at `PigAnimation`; it also rejects any legacy player of these three
rigs in those prefabs.

## Natural E6

Three fresh Editor processes per side, 2560×1600, `-rs-capture-offline`:

- `ui/episode_selection` (the daily card is the left "Hidden Loot" card);
- `batch6/episode_night`, which loads episode selection and moves the selector
  to the fourth (night) card, the real screen for `FlightInTheNight`;
- `batch6/cake_race_meters`, which starts R-1 as a cake race and captures the
  running race HUD, the real screen for `Cake`.

No target calls `Play()`; animation state comes from the game's own Start /
race flow. Main-vs-main and branch-vs-branch noise floors are zero for the
three crops; `hidden_loot` differs by at most 2 pixels (max channel 2) and
`cake_race_meters` by at most 3 pixels (max channel 3), both already present
between runs of the same build. Candidate vs main across all three runs:

| Crop | Mean | % over 24 |
|---|---:|---:|
| `batch6/hidden_loot` (left daily card) | 0.000 | 0.000 |
| `batch6/episode_night` (night card) | 0.000 | 0.000 |
| `batch6/cake_race_meters` (top meter row) | 0.000–0.001 | 0.000 |

All are exact within the run-to-run noise.

## Checks

- `python3 -I tools/check.py`: All checks passed.
- `SpineBakeParity.RunAll`: pass, including callback parity and
  `CheckBatch6Consumers`.
- Full EditMode in a fresh process: 122 total, 119 passed, 0 failed, 3
  `AudioOutputTests` inconclusive (audio is disabled in this checkout),
  `PhysicsReplayTests.Strict` included and passed.
- Full PlayMode in a fresh process: 51/51 passed.
- `git diff origin/main...HEAD -- Assets/Resources/localization/fonts`: empty.
