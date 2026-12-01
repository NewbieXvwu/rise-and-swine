# Spine bake batch 1

Batch 1 converts the four zero-inheritance, region-only rigs from the
[bulk plan](spine-bake-batch-plan.md) and moves the compact player onto a
port of the Spine 3.4 animation state, which every later batch inherits.

| Rig | Source clips | Compact bytes | Source JSON | Ratio | Consumers converted |
|---|---:|---:|---:|---:|---|
| `CakeBar` | 4 | 12,384 | 14,278 | 0.87× | `InGameFlightMenu` (`CakeRaceHUD`) |
| `EpicWow` | 4 | 16,402 | 15,931 | 1.03× | `LootCratePopup`, `Wow`, `InGameLevelCompleteMenu`, `Slot`, `CakeRaceMenu`, `KingPigFeed` |
| `JackPotStar` | 1 | 1,406 | 1,803 | 0.78× | `MainMenu` (the wheel's prize stars) |
| `Loot_Box_Scrap` | 4 | 22,783 | 22,810 | 1.00× | five `LootReward*` prefabs |

All are under the 2× data cap. The pilot files were rewritten to format 2
with nothing else changed: `ElPorkado_Idle_Compact.bytes` 16,513 → 16,577
bytes (colour keys now floats from the Spine timeline), `Wheel_Parent_Compact.bytes`
1,316 → 1,324.

## The player is Spine's AnimationState

`SpineCompactPlayback` is shaped like `SkeletonAnimation`:

- `State` is `SpineCompactAnimationState`, a line-by-line port of
  `Spine/AnimationState.cs` with `SpineCompactTrackEntry` (`TrackEntry`) and
  `SpineCompactAnimationStateData` (`AnimationStateData`). Tracks, the queued
  chain, delays (`<= 0` means the previous entry's end minus the pair's mix),
  per-pair mixes with the default as fallback and an explicit 0 honoured, the
  previous-entry rule when a mix is replaced (`mixTime / mixDuration < 0.5`),
  `mixTime / mixDuration * mix` as weight, the time-scale chain (component ×
  state × entry), `lastTime` starting at −1, the loop test
  `lastTime % endTime > time % endTime`, `Complete` in `Update` before
  promotion and clearing, events collected per track and dispatched afterwards
  to the entry that was applied, `End` on replacement, `ClearTrack`,
  `ClearTracks` and on the `Update` after a non-looping entry's last applied
  time reached its end, `AddAnimation` on an empty track taking the entry
  without `Start`, unknown names throwing `ArgumentException`, and
  `ToString()` listing the current entries.
- Only `Animation.Apply/Mix` is replaced: `SpineCompactSkeleton.Apply` runs the
  baked timelines with the runtime's interval search, curve table and float
  order. It writes only what a timeline keys, so `SetAnimation` never resets
  anything; `SetToSetupPose` exists for tools, as on `Skeleton`.
- Phases: `Awake` → `Initialize` builds the skeleton in setup pose and, when
  an initial animation is configured, `SetAnimation(0, name, loop)` and
  `Update(0)`. `Update` advances by `Time.deltaTime` (or `GameTime.RealTimeDelta`
  for a former `RealtimeSkeletonAnimation`) times the component time scale,
  then `State.Update`, `State.Apply` and the follower bones. `LateUpdate` is
  the `SkeletonRenderer.LateUpdate` part.
- Per-pair mixes come from the data asset; none of the 34 rigs sets any, and
  the cutover refuses a rig that does. Spine shares one `AnimationStateData`
  per data asset, so a `SetMix` reached every instance; the baked data is per
  player. No game code calls `SetMix`, so this cannot differ.

## Slots and rendering

- **Attachments.** The baker resolves every attachment key through the baked
  skin and the default skin (`Skeleton.GetAttachment`), so a clip names the
  attachment the renderer was built for; null is an empty slot. `Loot_Box`
  (batch 8) has skin entries whose attachment is named differently from the
  key; the parity probe keys each of them.
- **Visibility has two owners.** A renderer's `enabled` belongs to consumers,
  who toggle it as they toggled the skeleton's single `MeshRenderer`
  (`CakeRaceHUD`, `TextDialog`, `Hide`/`Show`); `SetVisible` sets it for the
  whole skeleton. The slot's current attachment is `forceRenderingOff`. A
  hidden skeleton therefore keeps animating its attachments, and `Show` cannot
  bring back a stale one.
- **Colours.** Colour timelines store the slot's own RGBA keys as floats and
  are evaluated and mixed as floats (`ColorTimeline`). `LateUpdate` multiplies
  the slot colour with the attachment colour and premultiplies exactly as
  `ArraysMeshGenerator.FillVerts` does with `pmaVertexColors` (every source
  renderer used it); additive slots are refused by the baker (none exists).
  A renderer owns a colour mesh only when its colour can differ from white.
- **Draw order.** Draw-order timelines are baked (`Orders` per key, null for
  the setup order) and applied like `DrawOrderTimeline`. Batches 3–8 need
  them; no batch 1 rig has one, so a synthetic timeline on `CakeBar` is
  checked against Spine.
- **Sorting.** Every slot renderer keeps the source `MeshRenderer`'s sorting
  layer, order and enabled state, so other objects still compare against one
  sorting order per skeleton. Inside it, the draw order is depth: draw
  position `i` of `n` sits `(n − 1 − i) × 0.0001` local units behind the root,
  Spine's own `zSpacing` mechanism. The frontmost slot is at the root's depth,
  where the single source mesh was, so anything in front of the source stays
  in front. A `SortingGroup` was rejected because each of these skeletons has
  non-skeleton children (texts, icons, sparks) that would be pulled into the
  group; per-slot sorting orders were rejected because they reorder the
  skeleton against its neighbours. The cutover refuses a scene or prefab where
  another renderer with the same layer and order sits inside the band; it
  found one in `MainMenu` (`CollectedIndicator_Scrap 1`, 3e-7 in front of a
  prize star's root), which is why the band lies behind the root.
- **Events** keep the timeline's order (same-time events fire in source
  order) and a null string when neither key nor event data sets one, as
  `SkeletonJson` reads them.

Format 2 (`SBC2`) carries the slot count, float colours, nullable strings and
the draw-order timeline; a format 1 file logs an error and is not played.

## Cutover

`SpineBatchCutover` copies the serialized source configuration, nothing
sampled: `_animationName` and `loop` (an empty animation stays empty), the
component `timeScale`, the real-time clock of a `RealtimeSkeletonAnimation`,
the data asset's default mix, and the source renderer's sorting layer, order
and enabled state. The bones keep the setup pose and each `SkeletonUtility`
follower becomes its bone, so socket children follow. A rerun after a rebake
finds the players it made by their clip and refreshes them by path. Result:
`Wow` autoplays `Idle` (looping, real time) as before; `LootRewardRare`,
`JackPot` stars and `CakeBar` no longer get an autoplay they did not have.
Consumer code uses `State` exactly as it used `SkeletonAnimation.state`
(`LootRewardElement` again compares `state.ToString()` with `"Outro"`;
`LootCrateSlot` again calls `State.Update(Time.deltaTime)` only).

The pilots were moved to the same fields: the tile loops `ElPorkado_Idle`
from `Awake`, the wheel has no initial animation, both with the 0.2 s default
mix; `TextDialog` and `LootWheel` call `State` like their Spine branches.

## Parity against the Spine runtime

`SpineBakeParityTests.PilotBakesMatchTheSpineReference`:

- **Sampling.** Every clip of the four rigs and `ElPorkado` is sampled
  non-looping to 0.25 s past its end and looping over two cycles, each against
  `Animation.Apply` with the same loop flag. Every slot is checked, including
  the ones Spine leaves empty: attachment, which renderer draws (`enabled` and
  `forceRenderingOff`), vertices (0.5 px worst / 0.1 px RMS), vertex colour
  (exact bytes), draw order and renderer depth.
- **CakeBar endpoint.** The `seppele_1` discrepancy at `Intro`/`Intro2`
  1.4333 s came from the old tool sampling Spine with `loop = true`, which
  wraps the exact end to frame zero. Sampled with the flag the clip is played
  with, Spine keeps the leaf, and so does the baked player.
- **Callbacks.** `SpineBakeCallbackParity` drives a live `SkeletonAnimation`
  and the baked player with the same commands and frame steps: every clip
  once, looping, from `Awake` (both loop flags) and in steps longer than a
  loop; a three-entry queue with a negative delay; `AddAnimation` on empty
  tracks and with delays; replacement during a mix; same-name replay;
  `ClearTrack`, `ClearTracks` and two tracks; component, state and entry time
  scales including 0; an explicit zero pair mix; and callbacks that replace or
  queue entries from `Complete`, `End` and `Event`. After every frame the
  state- and entry-level `Start`/`End`/`Complete`/`Event` logs, every track's
  entries (time, last time, delay, mix and the queued chain, bit for bit) and
  the pose must match: 97 scenarios, 647 callbacks, 38 of them events.
- **Wheel.** The follower bones stay bit-exact against a live
  `SkeletonUtility`, including the `PopUp` → `Shake` queue with the asset's
  0.2 s mix at seven start frames.
- **Draw order and skins.** A synthetic draw-order timeline and every renamed
  `Loot_Box` skin key match Spine.

## Loot crates end to end

`Batch1CrateTests` boots SplashScreen → MainMenu with every part unlocked (so
part rewards are duplicates), opens a `Gold` crate (its slots guarantee a rare
and an epic part), taps the crate through `GuiManager`'s raycast until it
opens, and waits for the close button's `Intro1` to play and end and for every
duplicate rare/epic element to jump and scrap. The popup is closed with its
button and with Esc; the in-level crate is opened on level 1-1's running
contraption with time stopped, as `LootCrate` does, and closing it returns the
level to `Running`. The jump is queued one real second after the opening
starts and the scraps from the crate's open `End`, so in the original as here
an element can scrap before its jump is queued; the test requires every
duplicate to scrap, at least one to jump first, and a jump that came first to
end before its scrap.

The PlayMode tests share one Play session and `GameProgress` is a
`DontDestroyOnLoad` singleton that loaded the first test's profile; each test
support now rebinds it to its own profile (`TestProfile.Use`).

## Strict replay

`PhysicsReplayTests.Strict` passes in a resident batch Editor's full EditMode
run twice (212 s, and 200 s right after a full PlayMode run in the same
Editor) and in a fresh `unity test` process (197 s). The earlier varying hashes on
`episode_6_level_32` (once `level_8`) did not come back. Checks of the
suggested causes on level 32, run in a resident Editor: reversing the order in
which `LightManager` lights the TNT boxes, 0/37/74/111 throwaway objects before
the levels (which reorder `FindObjectsByType`), and forcing
`AudioManager.CheckRepeatLimit` to always allow or always block all left the
four level 32 hashes at the baseline (`88b38b8f5dc992c6` for three-star). So
level 32 is not sensitive to the light order, and main's code is not shown to
be order-sensitive there; the earlier failures belonged to the replaced player
and test code and were not reproduced.

## Natural E6

Nine shots at 2560×1600 through the normal loaders with no explicit `Play()`:
`ui/main_menu`, `ui/episode_selection`, `ui/cake_race_menu`,
`ui/king_pig_feed`, `level/race/R-1/run`, `text/menus/LootWheel` and the
settled `batch1/*` menus (`-rs-capture-batch1`). Online, the cake race menu
dims while it waits for the PlayFab week, and whether that fetch lands before
the shot varies between runs, so the comparison uses `-rs-capture-offline`:
three runs of main (`18d2ea40` plus only the capture targets) and three of
the candidate. All 27 candidate-vs-main images pass; the worst mean is 0.146
(`level/race/R-1/run`, 0.172 % over), the same as main against main, and every
other image is at most 0.137.

## Checks

- `python3 -I tools/check.py`: All checks passed.
- Resident full EditMode: 94 passed, 3 `AudioOutputTests` inconclusive
  (Unity audio is disabled in this checkout).
- Resident full PlayMode: 39/39.
- Fresh `unity test` EditMode: 94 passed, 0 failed, the same 3 inconclusive,
  1 explicit skipped; strict 197 s. Unity exits with code 2 for the
  inconclusive tests.
- Fresh `unity test` PlayMode: 39/39.

## Deferred

`CakeBar`'s live stacked timer semantics are re-qualified with `Bomb` in batch
7, as planned. In the Scene view a baked slot shows its setup attachment
(`SpineBakedRenderer` sets `forceRenderingOff` in Edit mode), not the
animated one.
