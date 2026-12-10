# Baked level scenario_15

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_4_cave/scenario_15_loader.prefab`
- Level data: `Assets/BundledAssets/episode_4_levels.unity3d/scenario_15_data.bytes`
- Prefab: `Assets/LevelBaked/episode_4_cave/scenario_15.prefab`
- Assets/LevelBaked/episode_4_cave/scenario_15.prefab: 58 records (3 groups, 5 terrain, 6 with prefab overrides), 242 values set, 14 skipped as in the game, 69125 bytes of terrain data, 24014 serialized properties and 65 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| BoxCollider | `m_Size` | engine | 1 |
| Camera | `m_BackGroundColor` | engine | 1 |
| Camera | `orthographic size` | engine | 1 |
| CameraControlPoint | `m_controlPoints/easing` | [LevelDataName] field | 1 |
| CameraControlPoint | `m_controlPoints/position` | [LevelDataName] field | 1 |
| CameraControlPoint | `m_controlPoints/zoom` | [LevelDataName] field | 1 |
| CameraLimits | `m_cameraLimits/size` | [LevelDataName] field | 1 |
| CameraLimits | `m_cameraLimits/topLeft` | [LevelDataName] field | 1 |
| CameraPreview | `m_EditorClassIdentifier` | skipped | 1 |
| CameraPreview | `m_EditorHideFlags` | skipped | 1 |
| CameraPreview | `m_Enabled` | engine | 1 |
| CameraPreview | `m_GameObject` | skipped | 1 |
| CameraPreview | `m_Name` | skipped | 1 |
| CameraPreview | `m_ObjectHideFlags` | skipped | 1 |
| CameraPreview | `m_PrefabInternal` | skipped | 1 |
| CameraPreview | `m_PrefabParentObject` | skipped | 1 |
| CameraPreview | `m_Script` | skipped | 1 |
| CameraPreview | `m_animationTime` | field | 1 |
| CameraPreview | `m_controlPoints` | field | 1 |
| CameraPreview | `m_easing` | field | 1 |
| Color | `m_BackGroundColor/b` | field | 1 |
| Color | `m_BackGroundColor/g` | field | 1 |
| Color | `m_BackGroundColor/r` | field | 1 |
| LevelManager | `m_DessertsCount` | [LevelDataName] field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_gridCellPrefab` | field | 1 |
| LevelManager | `m_oneStarContraption` | field | 1 |
| LevelManager | `m_partTypeCounts` | field | 1 |
| LevelManager | `m_partsToUnlockOnCompletion` | field | 1 |
| LevelManager | `m_previewMoveTime` | field | 1 |
| LevelManager | `m_previewOffset` | field | 1 |
| LevelManager | `m_previewWaitTime` | field | 1 |
| LevelManager | `m_previewZoomOut` | field | 1 |
| LevelManager | `m_threeStarContraption` | field | 1 |
| LevelManager | `m_tutorialBookPagePrefab` | field | 1 |
| PartCount | `m_partTypeCounts/count` | [LevelDataName] field | 1 |
| PartCount | `m_partTypeCounts/type` | [LevelDataName] field | 1 |
| PartCount | `m_partsToUnlockOnCompletion/count` | [LevelDataName] field | 1 |
| PartCount | `m_partsToUnlockOnCompletion/type` | [LevelDataName] field | 1 |
| ParticleSystem | `EmissionModule.rate` | skipped | 1 |
| ParticleSystem | `InitialModule.startLifetime` | engine | 1 |
| ParticleSystem | `InitialModule.startSpeed` | engine | 1 |
| ParticleSystem | `prewarm` | skipped | 1 |
| Quaternion | `m_LocalRotation/w` | field | 3 |
| Quaternion | `m_LocalRotation/x` | field | 3 |
| Quaternion | `m_LocalRotation/y` | field | 3 |
| Quaternion | `m_LocalRotation/z` | field | 3 |
| Transform | `m_LocalPosition` | engine | 5 |
| Transform | `m_LocalRotation` | engine | 3 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 5 |
| Vector3 | `m_LocalPosition/y` | field | 5 |
| Vector3 | `m_LocalPosition/z` | field | 3 |
| Vector3 | `m_Size/x` | field | 1 |
| Vector3 | `m_Size/y` | field | 1 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |
| Vector3 | `windDirectionHandle/x` | field | 1 |
| Vector3 | `windDirectionHandle/y` | field | 1 |
| Vector3 | `windDirectionHandle/z` | field | 1 |
| WindArea | `m_calculateParticleValues` | field | 1 |
| WindArea | `m_windPowerFactor` | field | 1 |
| WindArea | `windDirectionHandle` | [LevelDataName] field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

None.

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

5 sections, 69125 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_4_cave/scenario_15_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 58 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `Background_Cave_01_SET 1` | Assets/Resources/environment/background/background_cave_01_set 1.prefab | FGLayer/Fill1 Transform.m_LocalPosition, FGLayer/Pillars10 Transform.m_LocalPosition, FGLayer/Pillars11 Transform.m_LocalPosition, FGLayer/Pillars12 Transform.m_LocalPosition, FGLayer/Pillars13 Transform.m_LocalPosition, FGLayer/Pillars14 Transform.m_LocalPosition, FGLayer/Pillars15 Transform.m_LocalPosition, FGLayer/Pillars16 Transform.m_LocalPosition, FGLayer/Pillars17 Transform.m_LocalPosition, FGLayer/Pillars18 Transform.m_LocalPosition, FGLayer/Fill1_2 Transform.m_LocalPosition, FGLayer/Pillars10_2 Transform.m_LocalPosition, FGLayer/Pillars11_2 Transform.m_LocalPosition, FGLayer/Pillars12_2 Transform.m_LocalPosition, FGLayer/Pillars13_2 Transform.m_LocalPosition, FGLayer/Pillars14_2 Transform.m_LocalPosition, FGLayer/Pillars15_2 Transform.m_LocalPosition, FGLayer/Pillars16_2 Transform.m_LocalPosition, FGLayer/Pillars17_2 Transform.m_LocalPosition, FGLayer/Pillars18_2 Transform.m_LocalPosition |
| 6 | `PerfectFlightChallenge` | Assets/Prefab/PerfectFlightChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition |
| 7 | `BoxChallenge` | Assets/Prefab/BoxChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition |
| 15 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_gridCellPrefab, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_threeStarContraption, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_DessertsCount |
| 17 | `WindArea_main` | Assets/Prefab/WindArea.prefab | BoxCollider.m_Size, WindArea.windDirectionHandle, WindArea.m_windPowerFactor, WindArea.m_calculateParticleValues, WindEffect1 Transform.m_LocalRotation, WindEffect1 Transform.m_LocalPosition, WindEffect1 ParticleSystem.prewarm (skipped), WindEffect1 ParticleSystem.InitialModule.startLifetime, WindEffect1 ParticleSystem.InitialModule.startSpeed, WindEffect1 ParticleSystem.EmissionModule.rate (skipped), WindEffect2 Transform.m_LocalRotation, WindEffect2 Transform.m_LocalPosition, WindEffect2 ParticleSystem.prewarm (skipped), WindEffect2 ParticleSystem.InitialModule.startLifetime, WindEffect2 ParticleSystem.InitialModule.startSpeed, WindEffect2 ParticleSystem.EmissionModule.rate (skipped), WindEffect3 Transform.m_LocalRotation, WindEffect3 Transform.m_LocalPosition, WindEffect3 ParticleSystem.prewarm (skipped), WindEffect3 ParticleSystem.InitialModule.startLifetime, WindEffect3 ParticleSystem.InitialModule.startSpeed, WindEffect3 ParticleSystem.EmissionModule.rate (skipped) |
