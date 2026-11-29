# Move to URP: screenshot evidence

Images for the pull request that moved the project from the Built-in Render
Pipeline to URP. They come from the E6 screenshot comparison
(`tools/screenshots/`): the Built-in baseline (`baselines/birp.json`) against
URP (`baselines/urp.json`), both taken offscreen in the Editor on the same base
commit, each in a fresh Editor session.

- `birp-vs-urp.jpg`: main menu, settings panel (UI Toolkit), a construction
  screen and a night level, Built-in / URP / difference x8. All four are
  bit-identical or within a few pixel levels.
- `equal-depth-tie-6-22.jpg`: the only construction screens over the threshold
  (6-22, 6-25 and the dark sandbox S-D) all use the dark cave background, whose
  translucent fill layers overlap at exactly the same depth. Which one draws
  last depends on what was loaded before, in both pipelines: two runs of the
  Built-in build differ the same way.
- `run-frame-hud-state.jpg`: why `/run` frames are judged against the noise
  floor. Whether the gadget buttons are on screen 0.5 s after the start changes
  from run to run of the same Built-in build (top row). It follows from a game
  bug: when a level is torn down, `LevelManager.OnDestroy` sends a game-state
  event to handlers whose objects Unity may already have destroyed, the first
  exception stops the rest of that event's handlers, and the leftover state
  carries into later levels. Unity's destroy order differs between sessions, so
  each run hits it at different levels (bottom row: Built-in and URP runs that
  hit it at different points).
