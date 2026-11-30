# Move to URP: screenshot evidence

Images for the pull request that moved the project from the Built-in Render
Pipeline to URP. They come from the E6 screenshot comparison
(`tools/screenshots/`): the Built-in baseline (`baselines/birp.json`) against
URP (`baselines/urp.json`), taken offscreen in the Editor with the same
capture harness, each in a fresh Editor session, and from the capture player
reading the real back buffer.

`birp-vs-urp.jpg` is from the runs recorded in the baselines; the other
images are from earlier runs of the same comparison and show behaviour that
has not changed since.

- `birp-vs-urp.jpg`: splash screen, settings panel (UI Toolkit), a
  construction screen, a night level and a cutscene, Built-in / URP /
  difference x8. All are bit-identical or within a few pixel levels.
- `birp-player-rcas-upside-down.jpg`: the windowed Built-in player with RCAS
  off is upright, but with RCAS on, the desktop default, its game world is
  upside down while IMGUI drawn afterwards is not, so the window shows it that
  way. The Built-in RCAS path (presenter camera and command buffer) still
  flips the frame on macOS with 4x MSAA; the URP renderer feature does not.
- `equal-depth-tie-6-22.jpg`: the construction screens over the threshold
  (6-22, 6-25 and the dark sandbox S-D) all use the dark cave background, whose
  translucent fill layers overlap at exactly the same depth. Which one draws
  last depends on what was loaded before, in both pipelines: two runs of the
  Built-in build differ the same way.
- `cake-race-network-overlay.jpg`: the cake race menu shows a loading or
  "needs an internet connection" overlay depending on how the online requests
  went, in runs of the same build of either pipeline.
- `run-frame-hud-state.jpg`: why `/run` frames are judged against the noise
  floor. Whether the gadget buttons are on screen 0.5 s after the start changes
  from run to run of the same Built-in build (top row). It follows from a game
  bug: when a level is torn down, `LevelManager.OnDestroy` sends a game-state
  event to handlers whose objects Unity may already have destroyed, the first
  exception stops the rest of that event's handlers, and the leftover state
  carries into later levels. Unity's destroy order differs between sessions, so
  each run hits it at different levels (bottom row).
