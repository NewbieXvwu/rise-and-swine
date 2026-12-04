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
| `ui/splash` | the splash screen, as early as it is up (a failure if the game has already left it) |
| `ui/main_menu`, `ui/settings_panel` | the main menu, then the settings panel (UI Toolkit) over it |
| `ui/episode_selection`, `ui/level_selection/<scene>` | episode selection and every level selection page, sandbox and race included |
| `ui/cake_race_menu`, `ui/cheats_panel` | the cake race menu and the cheats panel (UI Toolkit) |
| `ui/credits` | the top of the credits list, after the menu opens it |
| `level/<episode scene>/<NN>` | every episode level's construction screen, once the preview has finished |
| `level/sandbox/<id>`, `level/race/<id>` | the same for sandbox and race levels |
| `<level id>/run` | 25 frames (0.5 s) after starting the level's own one-star blueprint, built by the auto-build (episode and race levels; sandbox levels have no blueprint) |
| `cutscene/<scene>` | every episode cutscene, 2 s in (drawn by a single Base camera), with the episode bundles loaded first as the game has them when the player comes from the episode |
| `text/tooltip`, `text/main_menu_relocalized`, `text/part_buttons`, `text/king_pig_desserts`, `text/leaderboard`, `text/leaderboard_player` | the world texts converted to TextMeshPro: a locked sandbox episode's tooltip, the main menu after a language change, the part counters with a star-limited part, King Pig's dessert counters, the cake race leaderboard (every row refilled with fixed names, scores and ranks) and the player page with the coins won (`[snout]` icon) |
| `cutscene/CakeRaceIntro`, `cutscene/DailyChallenge`, `ui/loot_wheel` | the cake race and daily challenge intros, the same way, and the loot wheel popup over the main menu |
| `text/menus/<dialog>` | the main menu's dialogs, opened the way their buttons open them (settings, both confirmations, the about page, the get-more-scrap offer, last the loot wheel, which then comes back with every main menu) |
| `text/credits/<page>` | all 18 pages of the credits list, one viewport height apart |

Two window sizes by default: 1920x1080 and 1440x1080 (4:3).

Every run also writes `text-samples.json`: the screen rectangle (renderer
bounds) of every world text, TextMesh or TextMeshPro, in every capture.

`capture.json` lists the shots the run was asked for (`expected`), the shots
it could not take with the stage it stopped at and why (`failed`), and for
each image the scene and level state of the captured frame and whether a wait
timed out. Sound is muted and VSync is off while capturing.

## Determinism

The harness, never the game, pins what varies between runs (details in
`ScreenshotCapture.cs`): one 0.02 s physics step per frame
(`Time.captureDeltaTime`); a scene or level load (except the main menu and
Cake Race menu, which load with `Time.timeScale = 0`) advancing game time by
one clock tick per frame, then set to exactly one step past the start of the
load in whole ticks, so every shot after the first thaw happens at the same
`Time.time` in every run; the global `UnityEngine.Random` seeded before the
first scene loads (the main menu shuffles its decorative contraptions and
picks their part skins as it loads) and reseeded before each target; a fixed
seed for every particle system before its first player-loop particle update
(one that already simulated in `Update` is reset, so that frame is redone) and
a restart of all of them when a target is ready, which pins the dust, debris
and smoke a run spawns; the development FPS counter hidden; the daily
challenge set up before the first target and its loot crates removed from
levels; and its own save data, wiped before each run.

`ui/splash` is the one shot taken before the first thaw, so its `Time.time`
still depends on how many frames startup took.

Measured in a batch Editor (2026-12-04), with each level captured as the first
one its Play session loads, in a freshly started Editor, again in the same
Editor and in another fresh one: 6-15 came out bit-identical every time,
construction screen and `/run` frame; 1-33, 1-41, 1-45, 6-29 and R-5 differed
in up to about 900 pixels (the foam at 1-41's shore, for example). Before the
seed and particle fixes, the first level of a filtered run depended on which
contraption the unseeded main menu had built (the 6-15 bridge swung
differently, 1,341 pixels) and the particles of its run scattered differently.
A full run is less stable, before these fixes and after: two runs in freshly
started Editors agree exactly on about 210 of 277 construction screens, all 16
cutscenes, and only a few dozen of 263 `/run` frames. What still varies:

- Physics engine state carries over from level to level in a Play session.
  Every rigidbody, joint, mass property and the clock can be equal at the first
  physics step after Play and the step's results still differ: PhysX keeps
  internal state from what the session created and destroyed before (most
  likely the order of its bodies and constraints), and the harness cannot
  reset it. Once one level's run diverges, the runs after it differ too, and
  so do construction screens where something moves during the preview (the
  6-15 bridge rebuilds its joints then).
- In dark levels the darkness mask and the lanterns flicker with
  `Time.realtimeSinceStartup`, which the harness does not pin (6-22, 6-25, the
  dark sandbox).
- Coplanar translucent sprites that tie in the pipeline's sort (overlapping
  ground pieces and props) do not always draw in the same order: a few pixel
  levels at their seams, more of them later in a run. The menus below pin
  these ties in hierarchy order, but neither that order nor sibling order is
  the game's elsewhere: applied to every scene, both hide the episode cards'
  pictures on the episode selection.
- `ui/credits` frames the list from its text bounds and differs by a few
  hundred faint pixels between Editor processes, so the credits entry of
  `baselines/menus.json` does not reproduce.

So no capture gives an empty difference for every target yet; compare
against the noise floor of two runs of the same build (below).

For the main menu and Cake Race menu, both clocks stop until the contraption
exists or the loading overlay clears. The main menu, its dialogs and credits
hold the decorative contraption at its spawn pose so its physics cannot move
the backdrop camera. The credits settle from the scroller's first active frame.
The offscreen renderer breaks coplanar transparent draw ties in hierarchy
order for these menus. Compare consecutive Play sessions on the same compiled
Editor build with a zero pixel threshold. Credits can differ by a few hundred
faint pixels across separate Editor processes.
The Editor's offline option skips login and live network checks so the free
crate badge cannot appear when a connectivity probe finishes mid-capture.
Cake Race must initialize its lock state before a cleared loading indicator
counts as ready. A season reward that is still waiting for another popup or
for input blocks both Cake Race menu targets and is reported immediately.
When the menu is otherwise ready and the game's own season-end dialog is
already on screen, the season-end target captures it as it is, with the save's
real season, rank and reward; without one it opens a fixture with fixed data
(season 42, a Wood crate, rank 3, 100 coins). `capture.py` always passes
`-rs-capture-fresh`, so an automated run starts from a fresh save and always
captures the fixture. The save-dependent dialog only appears in a manual run
on a save that has one on screen.
Startup stops with a manifest failure if the settings, initial main menu, or
daily challenge do not load.

Judge the `/run` frames against the noise floor (two runs of the same build,
compare.py's `--noise`) and by eye, not against the plain threshold: when a
contraption crashes or explodes, PhysX contact order amplifies the smallest
difference, including the state carried over from earlier levels, within the
0.5 s, and with it HUD state such as the gadget buttons.

Captures taken before the level teardown fix
(`.agents/notes/implemented/bug-fix/2026-11-30-level-teardown-events.md`),
including both checked-in baselines, carry a game bug into every level after
1-11: the dead game mode of that level answered `UIEvent.Play` first, so the
HUD went through an extra running state (gadget buttons differ between
sessions), and in most runs (three of the four baseline sizes) the night
levels 6-06 to 6-10, 6-21 to 6-25 and 6-36 to 6-40 failed their `/run` shots
at the "start" stage with a `NullReferenceException`. Compare `/run` frames from such a run with a newer
one by eye.

Captures taken before these seed, clock and particle fixes reach the first
level of a filtered run through a randomly built main menu and seed run
particles at random; compare such captures with newer ones against the noise
floor.

Captures taken before the cutscene targets loaded the episode bundles drew
the comic pages kept in those bundles blank (the chapter 6 cutscenes, for
example), so compare such cutscene shots only with captures of the same age.

## Running it

Two ways to take a frame:

- **Editor** (`--editor`): Play mode in a running Editor, which may be in
  batch mode, with the screen locked. The harness renders the screen cameras
  again into one render texture in depth order and draws the UI Toolkit
  panels over it ("offscreen"). It does not see IMGUI or the final copy to
  the screen.
- **Player** (`--app`): a development build made by `CaptureBuild.Build()`.
  It opens a window, so agents run it on a macOS CI runner, never on the
  maintainer's Mac (AGENTS.md, "Unity").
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
# World text in one language, TextSharpener off (the vanilla TextMesh layout):
# --filter '^(ui/main_menu|text/)' --extra "-rs-capture-locale zh-CN -rs-capture-sharp-text 0"
# --front: bring the player window to the front once; macOS stops drawing a covered window.
```

A full run (about 600 images per size) takes about 5 minutes per size in the
Editor on an M-series Mac. The Editor capture and the capture player keep
separate save data, so they can run at the same time. capture.py clears the
output directory of an earlier run first and fails if the player exits with an
error or without writing a new capture.json. Runs with different filters start from different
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

Both runs must have been taken the same way (capture mode, window size,
graphics device and options); otherwise compare.py stops with exit code 2
unless `--allow-settings-mismatch` is given (for example to compare RCAS on
and off on purpose). A shot that either run was asked for but lacks fails,
also when both lack it, with the stage each run stopped at. A pair is not
comparable, and fails, when a wait timed out in either run or the scene or
level state differs. A recorded failure also rejects the pair when a PNG
exists. `capture.py` exits nonzero if a shot fails or a wait times out.
A noise report must have been computed with the same
`--pixel-threshold`.

Per image: mean absolute difference (0-255, over all pixels and RGB channels),
the share of pixels whose largest channel difference exceeds
`--pixel-threshold` (24), and the largest difference. Defaults fail an image
above a mean of 1.0 or above 0.5 % of pixels. `report.md` lists every image,
worst first; `report.html` shows baseline, candidate and an amplified diff
side by side.

### World text pairs

```sh
python3 -I tools/screenshots/text_pairs.py <before>/1920x1080 <after>/1920x1080 /tmp/text-pairs-1920
```

Cuts every converted text out of both runs (the union of its two
rectangles plus a margin) and reports the mean and largest difference, the
share of pixels over the threshold, the share that differ on flat pixels
(not near an edge: a tint, clipping or missing-glyph difference), the shift
that best aligns the two crops (a layout difference) and how far the
renderer bounds moved; `report.md` lists them with before, after and the
difference amplified 4x side by side. Compare two runs of the same build
the same way for the noise floor. The locale and the TextSharpener setting
are run options, so `compare.py` refuses to compare runs that differ in
them.

## Baselines

```sh
python3 -I tools/screenshots/manifest.py write ~/rs-screenshots/birp-a tools/screenshots/baselines/birp.json --note "..."
python3 -I tools/screenshots/manifest.py check ~/rs-screenshots/birp-a tools/screenshots/baselines/birp.json
```

`baselines/birp.json` is the Built-in pipeline baseline, taken in the Editor
from commit noted in the file, before the move to URP. To rebuild it, check
out that commit, run the Editor capture with the same sizes and no filter,
and check it against the manifest. The check compares exact pixels, so a
second run passes only for the bit-identical construction screens; the
menus that follow real time and the `/run` frames show up as "different
pixels" and are judged with compare.py instead.

Needs Python 3 with Pillow and numpy.

`baselines/urp.json` and `baselines/birp.json` are historical full runs from
before the `ui/credits` target. `baselines/menus.json` records the exact URP
menu shots, including `ui/credits`.
Use the filter and offline options in its note to rebuild it in the batch Editor.
