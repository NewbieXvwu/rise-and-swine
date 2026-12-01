# Spine bake bulk-conversion plan

The runtime stays until the last rig is converted. `ElPorkado` and
`Wheel_Parent` are live on `main`; 32 rigs remain. Each batch is one PR of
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
| 3 | `TuskTilDawn`, `BarrelPig`, `PiggieBankPig`, `TV_Balloon` | Shear, draw order, inheritRotation and ear variants | Halloween/Plateau selectors, season-end barrel, coin shop, ad balloon |
| 4 | `EndScreen_Banner`, `ShowerPig`, `CoinPillarPig`, `Level_Up_Wheel_Prize` | Events, shear, colour and rotation on region-only rigs | Cake Race banner and wheel horns, coin shop ultimate pack, wheel reward stars |
| 5 | `CakeRace_MenuButton`, `Judge_Pig`, `FindTheStatues`, `EndScreen_Score` | Weighted meshes and typed `Unlock`/`Unlock2` callbacks | MainMenu unlock icon, Cake Race judge/score, statue selector |
| 6 | `Cake`, `FlightInTheNight`, `Hidden_Loot`, `SafePig` | Shear/draw order, daily-card events, single unweighted deform | Cake Race meters, night selector, daily card, coin shop huge pack |
| 7 | `Bomb`, `CakeBar` timer replay, `RoadHogs`, `GroundHogDay` | Stacked Cake Race track semantics, five-influence skin, transform/path constraints | Cake Race timer, Road Hogs selector, GroundHog Day selector |
| 8 | `Craft_Machine`, `Crafting_Curtain`, `Loot_Box`, `EndScreen_Horn`, `WhenPigsFly` | Two IK constraints, weighted curtain, seven crate skins, weighted FFD and horn deform | Workshop, crate opening, season rewards, ending screen, Plateau selector |
| 9 | Final deletion PR | None | Delete Spine runtime, SharpJson, skeleton JSON, atlas-asset import path; update `THIRD-PARTY-NOTICES` and the bake note |

`CakeBar` appears in batch 1 only for the static/background clips; its live
stacked timer semantics are re-qualified with `Bomb` in batch 7 before the
runtime can go. The union of batches 1–8 is the remaining 32 rigs, with
`CakeBar` counted twice for those two distinct jobs.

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

The implementation is a separate PR from this plan, as are batches 2–9.

## Cutover rules learned in batch 1

- Never null a serialized consumer field. Use a typed playback field, keep the
  YAML name, and assign it in the cutover; add a field-nonnull check.
- Preserve the source bone GameObjects and file IDs; reparent them rather than
  creating duplicate bones, so socket/reward children follow.
- Carry `RealtimeSkeletonAnimation` into the serialized playback time source.
- Stop owner walks at nested `SpineCompactPlayback` players.
- Keep loop and mix state per entry; do not mutate shared clip data.
- Separate `Complete` from `End`; use the callback the original consumer used.
- Keep per-slot sorting and whole-player visibility semantics.
- Re-run non-loop endpoint, callback-order, nested-player and `timeScale = 0`
  tests in every batch.
