# Screenshot comparison (E6)

Takes a screenshot of every main UI screen and of every level, and compares
two sets. It is the acceptance test for rendering changes such as the move to
URP: run it before and after, and every difference over the threshold must be
fixed or explained.

The images are not committed (the repository has no LFS). A baseline lives
in a local folder; `baselines/*.json` records the hash of every image and how
it was taken, so a baseline can be rebuilt and checked.

## What is captured

`ScreenshotCapture.cs` (development builds and the Editor only) walks these
targets in order; `-rs-capture-list` writes their ids to `targets.txt`:

| Id | What |
|---|---|
| `ui/splash` | the splash screen, 3 frames after start-up |
| `ui/main_menu`, `ui/settings_panel` | the main menu, then the settings panel (UI Toolkit) over it |
| `ui/episode_selection`, `ui/level_selection/<scene>` | episode selection and every level selection page, sandbox and race included |
| `ui/cake_race_menu`, `ui/cheats_panel` | the cake race menu and the cheats panel (UI Toolkit) |
| `level/<episode scene>/<NN>` | every episode level's construction screen, once the preview has finished |
| `level/sandbox/<id>`, `level/race/<id>` | the same for sandbox and race levels |
| `<level id>/run` | 25 frames (0.5 s) after starting the level's own one-star blueprint, built by the auto-build |

Two window sizes by default: 1920x1080 and 1440x1080 (4:3).

## Determinism

The harness, never the game, pins what varies between runs (details in
`ScreenshotCapture.cs`): one 0.02 s physics step per frame
(`Time.captureDeltaTime`), game time held still while a scene loads, the global
`UnityEngine.Random` reseeded and particle systems restarted with a fixed seed
before each target, the development FPS counter hidden, the daily challenge set
up before the first target and its loot crates removed from levels, and its own
save data, wiped before each run. Construction screens and menus come out
bit-identical, or within a few pixel levels, from run to run.

The `/run` frames are not that stable: when a contraption crashes or explodes,
PhysX contact order amplifies tiny differences within the 0.5 s, and some HUD
state (the gadget buttons, for example) follows real time or the network.
Those frames still show rendering of moving parts and particles, but judge
them against the noise floor (two runs of the same build, compare.py's
`--noise`) and by eye, not against the plain threshold.

## Running it

Two ways to take a frame:

- **Editor** (`--editor`): Play mode in a running Editor, which may be in
  batch mode, with the screen locked. The harness renders the screen cameras
  again into one render texture in depth order and draws the UI Toolkit
  panels over it ("offscreen"). It does not see IMGUI or the final copy to
  the screen.
- **Player** (`--app`): a development build made by `CaptureBuild.Build()`.
  It reads the real back buffer at the end of the frame, exactly what the
  window shows. The macOS player stops drawing while the screen is locked, so
  this needs a logged-in, unlocked desktop.

```sh
# Editor: start one for this checkout first (see AGENTS.md, "Unity").
python3 -I tools/screenshots/capture.py --editor --project-path . --out ~/rs-screenshots/urp-a

# Player:
unity command script eval 'return CaptureBuild.BuildTo(System.IO.Path.GetFullPath("Builds/capture"));' --project-path "$PWD" --timeout 3600
python3 -I tools/screenshots/capture.py --app "Builds/capture/Rise and Swine Capture.app" --out ~/rs-screenshots/player

# Options: --sizes 1920x1080 --filter '^level/Episode1' --extra "-rs-capture-msaa 0 -rs-capture-rcas 0"
```

A full run (about 600 images per size) takes about 5 minutes per size in the
Editor on an M-series Mac. Runs with different filters start from different
save states, so compare runs that used the same filter.

## Comparing

```sh
# Noise floor: two runs of the same build, for each build.
python3 -I tools/screenshots/compare.py ~/rs-screenshots/birp-a/1920x1080 ~/rs-screenshots/birp-b/1920x1080 /tmp/noise-birp-1920
python3 -I tools/screenshots/compare.py ~/rs-screenshots/urp-a/1920x1080 ~/rs-screenshots/urp-b/1920x1080 /tmp/noise-urp-1920
# The comparison itself.
python3 -I tools/screenshots/compare.py ~/rs-screenshots/birp-a/1920x1080 ~/rs-screenshots/urp-a/1920x1080 /tmp/report-1920 \
    --noise /tmp/noise-birp-1920/metrics.json /tmp/noise-urp-1920/metrics.json
open /tmp/report-1920/report.html
```

Per image: mean absolute difference (0-255, over all pixels and RGB channels),
the share of pixels whose largest channel difference exceeds
`--pixel-threshold` (24), and the largest difference. Defaults fail an image
above a mean of 1.0 or above 0.5 % of pixels. `report.md` lists every image,
worst first; `report.html` shows baseline, candidate and an amplified diff
side by side.

## Baselines

```sh
python3 -I tools/screenshots/manifest.py write ~/rs-screenshots/birp-a tools/screenshots/baselines/birp.json --note "..."
python3 -I tools/screenshots/manifest.py check ~/rs-screenshots/birp-a tools/screenshots/baselines/birp.json
```

`baselines/birp.json` is the Built-in pipeline baseline, taken in the Editor
from commit noted in the file, before the move to URP. To rebuild it, check
out that commit, run the Editor capture with the same sizes and no filter,
and check it against the manifest.

Needs Python 3 with Pillow and numpy.
