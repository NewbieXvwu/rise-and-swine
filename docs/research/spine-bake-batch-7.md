# Spine bake batch 7: Bomb and the cake-race timer

The first half of batch 7 converts the cake-race clock. `CakeBar` was already
the batch 1 live bar; this PR adds `Bomb` and proves the stacked timer tracks
that `CakeRaceHUD.SetTimeBombMode` builds.

## Rig map

| Rig | Source clips | Real consumer |
|---|---|---|
| `Bomb` | `Idle_Critical`, `Idle_Critical2`, `Idle_Intermediate`, `Idle_Intermediate2`, `Idle_Normal`, `Idle_Normal2`, `Idle_Normal3`, `Intro`, `TimesUp`, `TimesUp2` | `InGameFlightMenu.prefab`: `CakeRaceHUD/CakeRaceTimeCounter/TimeBomb`, held by `CakeRaceHUD.timeBombAnimation` |
| `CakeBar` | `EatCake_Opponent`, `EatCake_Player`, `Intro`, `Intro2` | batch 1; `CakeRaceHUD.cakeBarAnimation` |

`CakeRaceHUD.timeBombAnimation` is now a `SpineCompactPlayback`; the cutover
wires it to the Bomb player. `CakeRaceHUD.SetTimeBombMode` still clears the
tracks and sets each mode on `State.Tracks.Count`, so `Intro` lives on track 0
and the later modes stack above it on tracks 1–4. The compact `State` already
ports the track chain; the new parity scenario proves the real stack.

## Payload

| Rig | Source JSON | Compact payload | Ratio |
|---|---:|---:|---:|
| `Bomb` | 89,861 | 62,966 | 0.70× |

`CakeBar` is unchanged from batch 1. The new payload is under 2×.

## Parity

`SpineBakeParity.RunBatch7` samples the Bomb player in `InGameFlightMenu`
against the Spine 3.4 runtime: 558,648 vertices, worst **1.91e-4 px**, RMS
**1.19e-5 px**.

`SpineBakeCallbackParity.Run` adds `CakeRaceHUD stacked timer`: clear, set
`Intro` on track 0, then layer `Idle_Normal`, `Idle_Intermediate`,
`Idle_Critical` and `TimesUp2` on tracks 1–4 over 180 frames. It compares every
callback, track entry and pose frame with the live state. Worst pose error in
that scenario is **9.61e-5 px** (RMS 1.95e-5). `CheckBatch7Consumers` requires
the Bomb player, `CakeRaceHUD.timeBombAnimation` pointing at it, the intact
CakeBar player and no legacy Bomb skeleton.

## Natural E6

Three fresh Editor processes per side, 2560×1600, `-rs-capture-offline`:

- `batch7/cake_race_timer`: starts R-1 as a cake race, gives the clock a
  12-second budget, sends the real `CakeRaceTimerStarted` event and captures
  the critical countdown at 1.7 s;
- `batch7/cake_race_timesup`: the same race after the meter reaches zero,
  captured in `CakeRaceExploding` when `CakeRaceHUD` switches to `TimesUp`.

No target calls `Play()`; the timer label and Bomb state come from
`CakeRaceMode` and `CakeRaceHUD`. The top cake bar is captured alongside the
Bomb. Main-vs-main and branch-vs-branch noise floors are zero except a 2–3
pixel same-build difference on the cake bar. Candidate vs main over three
runs: Bomb/timer crop at critical **0.000 / 0.000**, at times-up
**0.000 / 0.000**, cake bar **0.001 / 0.000** (max 3 px). All exact within the
same-build noise.

## Checks

- `python3 -I tools/check.py`: All checks passed.
- `SpineBakeParity.RunAll`: pass, including the stacked timer scenario.
- Full EditMode in a fresh process: 122 total, 119 passed, 0 failed, 3
  `AudioOutputTests` inconclusive (audio is disabled in this checkout),
  `PhysicsReplayTests.Strict` included and passed.
- Full PlayMode in a fresh process: 51/51 passed.
- `git diff origin/main...HEAD -- Assets/Resources/localization/fonts`: empty.
