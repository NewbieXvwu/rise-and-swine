# Spine bake batch 5

Batch 5 converts the two weighted-mesh rigs and the two end-screen rigs from
the [bulk plan](spine-bake-batch-plan.md), and adds the consumer-side
`SkeletonUtilityBone` Override path.

| Rig | Clips | Compact bytes | Source JSON | Ratio | Consumers |
|---|---:|---:|---:|---:|---|
| `CakeRace_MenuButton` | 5 | 72,649 | 61,041 | 1.19× | `CakeRaceLocked`, `MainMenu` |
| `Judge_Pig` | 8 | 201,576 | 175,100 | 1.15× | `InGameCakeRaceCompleteMenu` |
| `FindTheStatues` | 1 | 22,023 | 34,080 | 0.65× | `EpisodeButtonStatueSandbox` |
| `EndScreen_Score` | 5 | 34,098 | 30,706 | 1.11× | `InGameCakeRaceCompleteMenu` |

All under the 2× data cap. Format `SBC4` adds triangles, UVs and per-vertex
bone paths/weights/offsets; `SBC2`/`SBC3` still read. Weighted and unweighted
`MeshAttachment` vertices come from the same Spine-style bone matrices
(`a, b, c, d, worldX, worldY`) as regions, so shear, non-uniform parents and
inherited scales are the same. `SpineCompactBoneOverride` stores the driver
Transform a `SkeletonUtilityBone` in Override mode read; the compact skeleton
reads it before its world-transform pass, exactly as `SkeletonUtility` does in
`UpdateLocal`.

## Multi-skeleton cutover

`InGameCakeRaceCompleteMenu` hosts the end-screen banner (batch 4), the judge
and the score. The cutover used to end with one player because it found a
player with a children search and bound one consumer field per type. It now
cuts each source `SkeletonAnimation` on its own GameObject, finds a rerun's
player by that rig's clip, and binds every serialized reference that pointed at
a skeleton component on that GameObject. `CakeRaceComplete`'s per-rig fields
(`judgeAnimation`, `scoreAnimation`, `bannerAnimation`) are also matched to
the player's clip. A player of another rig is never a target, and the `CakeRaceComplete`
banner player is left unchanged. `CakeRaceComplete` now types its judge and
score consumers as `SpineCompactPlayback` and uses `State`.

The judge and score are cut over on the real menu. Parity instantiates that
prefab and picks each player by its GameObject (`JudgePig`, `ScoreBar`,
`CompletedBanner`), never by a children search. `EndScreen_Score` has a live
Override follower, so its clips are sampled against a live `SkeletonUtility`,
not against a raw `Skeleton`; callback parity attaches the same follower
hierarchy to its live side.

## Override follower

`SpineBakeParity.CheckBatch5OverrideFollower` drives `BN_MeterFill_Center` the
way the score meter does — the game moves the Override follower's Transform,
not the bone. For 241 frames it sweeps that Transform across the meter and
compares the bone values (position, rotation, scale) and every slot's vertices
and colour against the live `SkeletonUtilityBone`. Both sides apply the
Override on every `Update`, as `SkeletonUtility.UpdateLocal` resets
`transformLerpComplete` each frame before the followers run.

## Parity

`SpineBakeParity.RunAll` passes: every clip with its real loop flag, every
slot, exact endpoints and just-past endpoints, vertices at **0.5 px worst /
0.1 px RMS**, exact `FillVerts` colours, the `CakeRace_MenuButton` typed
`Unlock`/`Unlock2` callbacks, the real-menu `JudgePig`/`ScoreBar` sampling,
and the Override follower. `CheckBatch5Consumers` also requires three distinct
players on `JudgePig`, `ScoreBar` and `CompletedBanner`, each clip and
`CakeRaceComplete` field matching its player, and no legacy judge/score/banner
`SkeletonAnimation`.

## Natural E6

Three fresh Editor processes per side, 2560×1600, `-rs-capture-offline`, the
targets `ui/main_menu` and `ui/episode_selection`, with no explicit `Play()`.
Each run keeps the normal Editor capture profile. Two crops are compared:

- `ui/main_menu` `(880, 720)`–`(1080, 1000)`: the cake-race button's stable
  right side and lock. The menu's one-time unlock celebration fills the rest
  of the screen and differs between runs of the **same** build; the imported
  `CakeRace_MenuButton` clips themselves have no attachments (five bone-only
  clips), so the celebration is not the rig.
- `ui/episode_selection` `(180, 250)`–`(800, 850)`: the statue sandbox button.

Main-vs-main noise floors (three pairs, `compare.py`): `ui/main_menu` mean
0.802–0.930, 1.334–1.629 % of pixels over 24; `ui/episode_selection` 0.000 /
0.000. Candidate vs main across all three runs: `ui/main_menu` mean 0.491,
0.816 % over (below every main-vs-main pair, reported `ok (noise)`), and
`ui/episode_selection` 0.000 / 0.000 (`ok`). The three candidate runs agree
with each other to 0.000 mean.

The cake-race end screen (banner, judge, score) is **waived**: the
race-complete flow cannot be reached in the capture harness (PR #174). The
real-consumer parity above covers all three players on that prefab, and the
Override follower is checked only there.

## Checks

- `python3 -I tools/check.py`: All checks passed.
- Fresh-process full EditMode: 121 total, 118 passed, 0 failed, 3
  `AudioOutputTests` inconclusive (Unity audio is disabled in this checkout);
  `PhysicsReplayTests.Strict` passed (144 s).
- Fresh-process full PlayMode: 51/51 passed.
- `git diff origin/main...HEAD -- Assets/Resources/localization/fonts`: empty.
