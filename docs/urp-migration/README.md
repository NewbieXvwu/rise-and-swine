# Move to URP: screenshot evidence

Images for the pull request that moved the project from the Built-in Render
Pipeline to URP. They come from the E6 screenshot comparison
(`tools/screenshots/`): the Built-in baseline (`baselines/birp.json`) against
the first URP run (`baselines/urp.json`), both taken offscreen in the Editor.

- `birp-vs-urp.jpg`: main menu, settings panel (UI Toolkit), a construction
  screen and a night level, Built-in / URP / difference x8. All four are
  bit-identical or within a few pixel levels.
- `equal-depth-tie-6-22.jpg`: the one rendering difference that is not noise.
  Two translucent background fills of the dark cave set sit at exactly the same
  depth; which one draws last is a tie that URP breaks by material, and in one
  URP run of five it went the other way. Under the threshold (mean 0.53/255).
- `run-frame-hud-state.jpg`: why `/run` frames are judged against the noise
  floor. Whether the gadget buttons are on screen 0.5 s after the start differs
  between runs of the same build, and the camera follows a slightly different
  path with them.
