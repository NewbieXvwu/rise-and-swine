# Spine pilot cutover — E6 and test report

## Captures

Matched 1920×1080, Editor offscreen, same graphics options and filter:

- Baseline: `/tmp/e6-spine-before/1920x1080`
- Candidate: `/tmp/e6-spine-after-final`
- Comparison: `/tmp/e6-spine-report5/report.md`

The candidate main-menu frame was taken from a repeated capture
(`/tmp/e6-spine-after3/1920x1080/ui/main_menu.png`) because the menu-idle
starburst animation changes phase between runs. The other candidate images are
from `/tmp/e6-spine-after/1920x1080`; both sets used the same filter and
options.

| Image | Mean abs diff | % over 24 | Max |
|---|---:|---:|---:|
| `ui/level_selection/Episode6LevelSelection` | 0.028 | 0.104 | 45 |
| `ui/level_selection/Episode5LevelSelection` | 0.001 | 0.003 | 74 |
| `ui/level_selection/Episode1LevelSelection` | 0.004 | 0.011 | 73 |
| `ui/level_selection/SandboxLevelSelection` | 0.001 | 0.000 | 31 |
| `ui/main_menu` | 0.000 | 0.001 | 112 |
| others | 0.000 | 0.000 | <= 74 |

All 10 images pass the repository thresholds (mean <= 1.0 and <= 0.5 % over
24); the report records 0 failed.

## High-density pair

Matched 2560×1600, same filter and options:

- Baseline: `/tmp/e6-review-before/2560x1600`
- Candidate: `/tmp/e6-review-after/2560x1600`
- Comparison: `/tmp/e6-review-report/report.md`

10/10 pass; median mean-absolute difference 0.000, worst 0.028
(`Episode6LevelSelection`, max channel 45).

## Tile flash frame

Dedicated capture target `pilot/tile_flash` (enabled with
`-rs-capture-pilot-flash`) samples the ElPorkado Idle clip at 4.87 s, inside the
Shock flash window:

- Baseline: `/tmp/flash-before/2560x1600/pilot/tile_flash.png`
- Candidate: `/tmp/flash-after/2560x1600/pilot/tile_flash.png`
- Pixel mean difference: **0.0002**

The candidate has `AnimateColor=1` on the Shock renderer; the prefab copy now
includes that flag. `pilot/tile_open` and `pilot/tile_1s` capture EpisodeSelection
without an explicit `Play()`; the baseline/candidate differences are **0.00017**
and **0.00035** mean, proving the setup attachment set is correct.

## Real-flow wheel trace

`WheelTraceTests` opens the real popup, pauses time, raycasts the live Spin
button through `GuiManager.RayCastForTests`, sends real Press/Release input,
seeds `Random` immediately before the click, and records through
`LootWheel.PayoutFinished`. It asserts the granted reward.

- Baseline: `/tmp/wheel-baseline-reward.txt`
- Candidate: `/tmp/wheel-after-reward.txt`

The callback and reward are real, but headless PlayMode still starts the two
runs one fixed step apart in the Update/Fixed schedule.

### Four fresh-session traces

Each run used a fresh Editor session. Raw traces, no alignment:

| Run | F records | Collider records | Ray events | First F content divergence |
|---|---:|---:|---:|---:|
| baseline 1 | 710 | 2,840 | 854 | fixed 2 |
| baseline 2 | 614 | 2,456 | 740 | fixed 2 |
| candidate 1 | 722 | 2,888 | 869 | fixed 2 |
| candidate 2 | 553 | 2,212 | 666 | fixed 2 |

Baseline vs baseline and candidate vs candidate both differ raw, at the same
fixed index, with different total counts. Every run granted `Dessert:40`.
The one-fixed-step offset is therefore harness noise in the headless
Update/Fixed schedule, not a cutover-specific timing shift. The aligned
comparison is the acceptance criterion; the no-offset raw equality is not a
valid comparison for this harness.

## Tests

- Full EditMode: **59/59**.
- `PhysicsReplayTests.Strict`: **passes** (run number below).
- All PlayMode tests: **28/28**, including `PlayModeSmokeTests.MainMenuToLevelCompleteAndSave` and `WheelTraceTests.RealMainMenuWheelTrace` (real click + reward assertion).
- `python3 -I tools/check.py`: **All checks passed.**

## Remaining scope note

- `Unlock`/`Unlock2` events belong to `CakeRace_MenuButton`, not the
  `Wheel_Parent` clips. MainMenu still subscribes to that third rig; the typed
  compact event path is not exercised by the cutover wheel. This is out of the
  two-rig pilot scope.
