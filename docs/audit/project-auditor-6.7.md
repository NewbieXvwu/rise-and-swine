# Project Auditor baseline (Unity 6000.7.0b11)

Run on 2026-11-29 on `main` after the one-time migration (commit `96eb2d51`), platform StandaloneOSX, with the built-in Project Auditor and `com.unity.project-auditor-rules` 3.2.0 (installed only for the run). 11,255 issues in total; most are performance hints (StringBuilder/`string.Concat`/boxing allocations: about 4,500) that do not matter for this game.

How to reproduce: open the project in the Editor, install `com.unity.project-auditor-rules`, run `new Unity.ProjectAuditor.Editor.ProjectAuditor().Audit(new AnalysisParams { Platform = BuildTarget.StandaloneOSX }, null)` and save the report.

## Obsolete APIs in game code

Compiler warnings CS0618, outside the PlayFab SDK and Ionic (both are being removed):

| API | Uses | Files | Replacement |
|---|---|---|---|
| `LineRenderer.SetVertexCount/SetWidth/SetColors` | 21 | 8 (`Rope`, `Slingshot`, `RopeVisualization`, `Sandbag`, `HelperArrow` (dead), 3 × `*CompassIndicator`) | `positionCount`, `startWidth/endWidth`, `startColor/endColor` |
| `UnityEngine.Social`, `ILeaderboard`, `IAchievement`, `IAchievementDescription`, `IScore`, `ILocalUser` | about 20 | `GameCenterManager` (never created, see D2) | delete |
| `ParticleSystem.startLifetime/playOnAwake/startSpeed/startDelay/duration` | 9 | `LootWheelRewardingRoutine`, `ObjectDeserializer`, `PartListing`, `BasePart` | `main.*` |
| `AnimatorStateInfo.nameHash` | 2 | `Spine/Unity/SkeletonAnimator` | `fullPathHash` (third-party: replace with upstream Spine) |
| `Rigidbody2D.isKinematic` | 1 | `Spine/Unity/Modules/SkeletonRagdoll2D` (dead) | delete |
| `TextField.selectionColor/cursorColor` | 2 | `CheatsUtility` | USS `--unity-selection-color`, `--unity-cursor-color` |
| `Camera.useOcclusionCulling` | 1 | `Desktop/DesktopGraphicsPipeline` | drop the setting (BiRP-only; goes with URP) |
| `WWW` | 5 | PlayFab only | removed with PlayFab |

Other API findings that match GOAL.md: `Collision.contacts` 18 uses in 10 files (`PAC0103`; `BasePart`, `Balloon`, `Bird`, `CartWheel`, `Effector`, `Hook`, `LevelRigidbody`, `MotorWheel`, `PlayParticlesOnCollision`, `StickyWheel`), `SendMessage` 11, `Thread.Abort` 2 (`NetworkManager`), `MonoBehaviour.OnRenderImage` 1.

Not in GOAL.md before: the `TextField` color properties, `Camera.useOcclusionCulling`, and `AnimatorStateInfo.nameHash`.

## Static state (domain reload)

Project Auditor lists 233 static fields and 90 types with static state in game code (`UAL0013`/`UAL0010`, outside third-party code). They are only a problem with "Enter Play Mode Options: no domain reload"; the project keeps the domain reload on because of them (e.g. `SingletonSpawner.spawnDone`). Hotspots: `Desktop/GraphicsOptions` 18, `AdvertisementHandler` 18, `Desktop/TrackpadInput` 12, `BackgroundMask` 11, `GameTime` 10, `HatchManager` 9, `WPFMonoBehaviour` 8, `IapManager` 8, `GameProgress` 8.

## Shaders

- 8 shaders warn "use of potentially uninitialized variable (RS_SampleMagnified)": a false positive from the early `return` inside `UNITY_BRANCH` in `Assets/Shader/RSBicubic.cginc`. Restructure to a single return when the shaders move to URP.
- `Photoshot Effect.shader` is an empty shell (removed in phase D).

## Project settings flagged

Domain reload on, Forward rendering path, `Auto Sync Transforms` on (3D and 2D), Physics 2D collision matrix all ticked, Graphics Jobs off, mipmap stripping off, Prebake Collision Meshes off, default async upload settings, mipmap streaming off. Only `Auto Sync Transforms` is on the plan (GOAL.md B4: evaluate once the physics tests exist); the rest are intentional or irrelevant for a 2D sprite game.
