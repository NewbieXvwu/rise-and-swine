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
| `ui/level_selection/Episode6LevelSelection` | 0.026 | 0.094 | 47 |
| `ui/level_selection/Episode5LevelSelection` | 0.011 | 0.012 | 254 |
| `ui/level_selection/Episode1LevelSelection` | 0.004 | 0.011 | 73 |
| `ui/level_selection/SandboxLevelSelection` | 0.001 | 0.000 | 31 |
| `ui/main_menu` | 0.000 | 0.001 | 112 |
| others | 0.000 | 0.000 | <= 74 |

All 10 images pass the repository thresholds (mean <= 1.0 and <= 0.5 % over
24); the report records 0 failed.

## High-density pair

Matched 2560×1600, same filter and options:

- Baseline: `/tmp/e6-hi-baseline`
- Candidate: `/tmp/e6-hi-after/2560x1600`
- Comparison: `/tmp/e6-hi-report2/report.md`

10/10 pass; median mean-absolute difference 0.000, worst 0.031
(`Episode6LevelSelection`, max channel 80). The menu's asynchronous
cross-promotion cart is absent from both matched frames; a baseline retry was
used for `ui/main_menu`.

## Real-flow wheel trace

`WheelTraceTests` drives the real MainMenu popup and `LootWheel.Spin()` with
seed 1234567, records every FixedUpdate for the wheel root/rootBone/BN_Shake,
the Wheel Rigidbody transform and state, every root collider, and every
`GuiManager.RayCast` result.

- Baseline: `/tmp/wheel-baseline-finaltrace.txt`
- Candidate: `/tmp/wheel-after-finaltrace.txt`

After aligning the first wheel rotation step, the F and collider records have
0 differences across 330 fixed steps and 1,404 collider records; the 396 ray
events have the same order and values. The raw traces differ only in frame
numbers and the one-step scheduling offset.

## Tests

- Full EditMode: **59/59**.
- `PhysicsReplayTests.Strict`: **passes** (92.7 s).
- All PlayMode tests: **28/28**, including `PlayModeSmokeTests.MainMenuToLevelCompleteAndSave` (12.4 s) and `WheelTraceTests.RealMainMenuWheelTrace`.
- `python3 -I tools/check.py`: **All checks passed.**

## Remaining scope note

- `Unlock`/`Unlock2` events belong to `CakeRace_MenuButton`, not the
  `Wheel_Parent` clips. MainMenu still subscribes to that third rig; the typed
  compact event path is not exercised by the cutover wheel. This is out of the
  two-rig pilot scope.
