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

## Tests

- Full EditMode: **59/59**.
- `PhysicsReplayTests.Strict`: **passes** (105.2 s).
- `PlayModeSmokeTests.MainMenuToLevelCompleteAndSave`: **passes** (12.6 s).
- `python3 -I tools/check.py`: **All checks passed.**

## Known residuals

- One follower X component differs by **1 float ULP** on one frame of the real
  0.2 s PopUp -> Shake transition; all independent frames and the other
  components are bit-equal. The compact mixer is not claimed bit-exact for the
  cross-fade.
- `Unlock`/`Unlock2` events belong to `CakeRace_MenuButton`, not the
  `Wheel_Parent` clips. MainMenu still subscribes to that third rig; the typed
  compact event path is not exercised by the cutover wheel.
- High-density E6 captures were not repeated for this cutover; the real menu
  and episode selection sets above are 1920×1080.
