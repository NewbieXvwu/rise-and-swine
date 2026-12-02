# Spine bake bulk-conversion plan

The runtime stays until the last rig is converted. `ElPorkado` and
`Wheel_Parent` are live on `main`; after deleting the four orphaned coin-shop rigs, 28 remain. Each batch is one PR of
four to six rigs and lands only after its own parity, natural E6, size, strict
replay and PlayMode evidence.

## Ordering rule

1. Region-only rigs with no inheritance exception, event, draw-order, shear,
   weighted mesh, FFD or constraint.
2. Region-only rigs that need one existing feature at a time: inheritScale
   ears, inheritRotation, typed events, shear.
3. Rigs with weighted meshes or skins.
4. Rigs with FFD/deform, draw-order or stacked tracks.
5. Constraint rigs: IK (`Craft_Machine`), transform (`RoadHogs`) and path
   (`GroundHogDay`).
6. Runtime removal.

The two already converted rigs (`ElPorkado`, `Wheel_Parent`) are excluded.

## Batch order

| Batch | Rigs | New feature | Main consumers / evidence |
|---|---|---|---|
| 1 | `CakeBar`, `EpicWow`, `JackPotStar`, `Loot_Box_Scrap` | Zero inheritance/weighted/FFD; typed events on `Loot_Box_Scrap` | Cake Race HUD, reward bursts, MainMenu wheel prize, crate reward backface |
| 2 | `FieldOfDreams`, `FindTheSkulls`, `LittlePigAdventure`, `RiseAndSwine` | Generalise the existing `Ear_L`/`Ear_R` inheritScale follower beyond ElPorkado | Four episode/sandbox selectors |
| 3 | `TuskTilDawn`, `BarrelPig`, `TV_Balloon` | Shear, draw order, inheritRotation and ear variants | Halloween/Plateau selectors, season-end barrel, coin shop, ad balloon |
| 4 | `EndScreen_Banner`, `Level_Up_Wheel_Prize` | Events, shear, colour and rotation on region-only rigs | Cake Race banner and wheel horns, coin shop ultimate pack, wheel reward stars |
| 5 | `CakeRace_MenuButton`, `Judge_Pig`, `FindTheStatues`, `EndScreen_Score` | Weighted meshes and typed `Unlock`/`Unlock2` callbacks | MainMenu unlock icon, Cake Race judge/score, statue selector |
| 6 | `Cake`, `FlightInTheNight`, `Hidden_Loot` | Shear/draw order, daily-card events, single unweighted deform | Cake Race meters, night selector, daily card, coin shop huge pack |
| 7 | `Bomb`, `CakeBar` timer replay, `RoadHogs`, `GroundHogDay` | Stacked Cake Race track semantics, five-influence skin, transform/path constraints | Cake Race timer, Road Hogs selector, GroundHog Day selector |
| 8 | `Craft_Machine`, `Crafting_Curtain`, `Loot_Box`, `EndScreen_Horn`, `WhenPigsFly` | Two IK constraints, weighted curtain, seven crate skins, weighted FFD and horn deform | Workshop, crate opening, season rewards, ending screen, Plateau selector |
| 9 | `Wheel_Parent` remaining popup/settings assets (19 consumers, including MainMenu `SettingsPopup` and the pilot-copy prefab) | Typed fields, original bone transforms, realtime source, End/Complete semantics; strip the copy's legacy root/JackPot/EndHorn/LevelUp components |
| 10 | Final deletion PR | None | Delete Spine runtime, SharpJson, skeleton JSON, atlas-asset import path; update `THIRD-PARTY-NOTICES` and the bake note |

`CakeBar` appears in batch 1 only for the static/background clips; its live
stacked timer semantics are re-qualified with `Bomb` in batch 7 before the
runtime can go. The union of batches 1–9 is the remaining 28 rigs, with `CakeBar` counted
twice for its static and timer jobs. The four deleted coin-shop rigs are no
longer in any batch.

## Batch acceptance

For every rig in a batch:

- Preserve the source object, path, layer, sorting, colliders, Rigidbody and
  serialized references. Convert in place; the cutover tool must update an
  existing baked node by path on rebake.
- Extend the baker/playback only for the batch's feature and add a
  Spine-reference parity test for it. Gameplay/input transforms are bit-exact;
  visual vertices use the 0.5 px worst / 0.1 px RMS / 1/255 colour limits.
- Natural E6 captures with no explicit `Play()` for every real screen where the
  rig appears, including first frame, mid-clip and event/transition boundaries.
- Compact payload per rig <= 2x the source skeleton JSON, measured like the
  pilot's data-only rows.
- Strict replay and PlayMode smoke pass; any event consumer uses typed
  callbacks, not `Spine.Event`.
- Delete screenshots, traces and temporary captures after merge.

## First batch shape

Batch 1 is intentionally small: `JackPotStar` and `EpicWow` are one-region /
no-timeline one-shots; `Loot_Box_Scrap` and `CakeBar` are region-only
multi-clip playback. None has inheritance flags, weighted meshes, FFD, draw
order or constraints. The only new machinery is the existing compact clip
array plus typed event callbacks for `Loot_Box_Scrap`; the batch must prove
that a multi-clip packed file plays the same clips as the source
`SkeletonAnimation`.

The implementation is a separate PR from this plan, as are batches 2–10.

## Rules from batch 1 (every later batch inherits them)

- The player is `SpineCompactPlayback`, whose `State` is a line-by-line port
  of the repository's Spine 3.4 `AnimationState`/`TrackEntry`/
  `AnimationStateData`. Port consumers by replacing `skeletonAnimation.state`
  with `playback.State` and keep their logic as it is (`ToString()`, `End`
  for natural ends, `Complete`, `Update` alone). Do not add playback helpers
  outside the state; extend `SpineCompactSkeleton.Apply` only for a new
  timeline kind, with a parity check against Spine.
- The cutover copies `_animationName`, `loop`, `timeScale`, the real-time
  clock and the data asset's default mix, and the source renderer's sorting
  layer, order and enabled state. It never samples. An empty initial
  animation stays empty.
- The skeleton draws as one mesh on the source `MeshRenderer`, as
  `SkeletonRenderer` did. Vertices come from Spine's bone world matrices
  (`a,b,c,d,worldX,worldY`), ported from `Bone.UpdateWorldTransform`, so
  non-uniform parents, shear and `inheritRotation`/`inheritScale = false` are
  represented exactly. Draw order is quad/submesh order inside that mesh;
  never add per-slot renderers or a `SortingGroup` around a consumer skeleton.
- Unity bone Transforms are only for followers/icons/socket children and
  match `SkeletonUtilityBone` Follow decomposition, including its inability to
  represent shear; never use them for mesh vertices.
- `MeshRenderer.enabled` is the consumers' whole-skeleton visibility; the
  current attachment is internal skeleton state.
- Colour keys are the slot's float RGBA; attachment colour and premultiply
  happen at render time. Attachment keys resolve through the skin at bake
  time. Draw-order timelines are supported.
- Never null a serialized consumer field; type it `SpineCompactPlayback` and
  let the cutover assign it. Preserve the source bone GameObjects (each
  `SkeletonUtilityBone` follower becomes its bone) so socket children follow.
- Every batch extends `SpineBakeParity`: sampling with each clip's real loop
  flag, every slot (including empty ones) and renderer state, and the
  callback harness (`SpineBakeCallbackParity`) for every converted clip plus
  any consumer pattern the batch adds (stacked tracks, `SetMix`, events).
- PlayMode tests that boot the game call `TestProfile.Use` for their profile.
- E6 for screens with online state runs with `-rs-capture-offline` and three
  runs a side.
