# Baked level scenario_28

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_4/scenario_28_loader.prefab`
- Level data: `Assets/BundledAssets/episode_4_levels.unity3d/scenario_28_data.bytes`
- Prefab: `Assets/LevelBaked/episode_4/scenario_28.prefab`
- Assets/LevelBaked/episode_4/scenario_28.prefab: 82 records (3 groups, 4 terrain, 6 with prefab overrides), 220 values set, 27 skipped as in the game, 71290 bytes of terrain data, 21967 serialized properties and 57 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| BoxCollider | `m_Size` | engine | 2 |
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
| LevelManager | `m_SuperGlueAllowed` | [LevelDataName] field | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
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
| LevelManager | `m_tutorialBookPagePrefab` | field | 1 |
| PartCount | `m_partTypeCounts/count` | [LevelDataName] field | 1 |
| PartCount | `m_partTypeCounts/type` | [LevelDataName] field | 1 |
| PartCount | `m_partsToUnlockOnCompletion/count` | [LevelDataName] field | 1 |
| PartCount | `m_partsToUnlockOnCompletion/type` | [LevelDataName] field | 1 |
| ParticleSystem | `EmissionModule.rate` | skipped | 2 |
| ParticleSystem | `InitialModule.startLifetime` | engine | 2 |
| ParticleSystem | `InitialModule.startSpeed` | engine | 2 |
| ParticleSystem | `ShapeModule.enabled` | skipped | 1 |
| ParticleSystem | `lengthInSec` | skipped | 2 |
| ParticleSystem | `prewarm` | skipped | 2 |
| Quaternion | `m_LocalRotation/w` | field | 4 |
| Quaternion | `m_LocalRotation/x` | field | 4 |
| Quaternion | `m_LocalRotation/y` | field | 4 |
| Quaternion | `m_LocalRotation/z` | field | 4 |
| Transform | `m_LocalPosition` | engine | 4 |
| Transform | `m_LocalRotation` | engine | 4 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 4 |
| Vector3 | `m_LocalPosition/y` | field | 4 |
| Vector3 | `m_LocalPosition/z` | field | 4 |
| Vector3 | `m_Size/x` | field | 2 |
| Vector3 | `m_Size/y` | field | 2 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |
| Vector3 | `windDirectionHandle/x` | field | 2 |
| Vector3 | `windDirectionHandle/y` | field | 2 |
| Vector3 | `windDirectionHandle/z` | field | 2 |
| WindArea | `m_calculateParticleValues` | field | 2 |
| WindArea | `m_windPowerFactor` | field | 2 |
| WindArea | `windDirectionHandle` | [LevelDataName] field | 2 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

None.

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

4 sections, 71290 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_4/scenario_28_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 82 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime |
| 8 | `BoxChallenge1` | Assets/Prefab/BoxChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition |
| 9 | `BoxChallenge` | Assets/Prefab/BoxChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition |
| 16 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_gridCellPrefab, LevelManager.m_SuperGlueAllowed, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_DessertsCount |
| 21 | `WindArea` | Assets/Prefab/WindArea.prefab | BoxCollider.m_Size, WindArea.windDirectionHandle, WindArea.m_windPowerFactor, WindArea.m_calculateParticleValues, WindEffect1 Transform.m_LocalRotation, WindEffect1 Transform.m_LocalPosition, WindEffect1 ParticleSystem.lengthInSec (skipped), WindEffect1 ParticleSystem.prewarm (skipped), WindEffect1 ParticleSystem.InitialModule.startLifetime, WindEffect1 ParticleSystem.InitialModule.startSpeed, WindEffect1 ParticleSystem.EmissionModule.rate (skipped), WindEffect2 Transform.m_LocalRotation, WindEffect2 Transform.m_LocalPosition, WindEffect2 ParticleSystem.lengthInSec (skipped), WindEffect2 ParticleSystem.prewarm (skipped), WindEffect2 ParticleSystem.InitialModule.startLifetime, WindEffect2 ParticleSystem.InitialModule.startSpeed, WindEffect2 ParticleSystem.EmissionModule.rate (skipped), WindEffect3 Transform.m_LocalRotation, WindEffect3 Transform.m_LocalPosition, WindEffect3 ParticleSystem.lengthInSec (skipped), WindEffect3 ParticleSystem.prewarm (skipped), WindEffect3 ParticleSystem.InitialModule.startLifetime, WindEffect3 ParticleSystem.InitialModule.startSpeed, WindEffect3 ParticleSystem.EmissionModule.rate (skipped) |
| 22 | `WindArea` | Assets/Prefab/WindArea.prefab | BoxCollider.m_Size, WindArea.windDirectionHandle, WindArea.m_windPowerFactor, WindArea.m_calculateParticleValues, WindEffect1 Transform.m_LocalRotation, WindEffect1 Transform.m_LocalPosition, WindEffect1 ParticleSystem.lengthInSec (skipped), WindEffect1 ParticleSystem.prewarm (skipped), WindEffect1 ParticleSystem.InitialModule.startLifetime, WindEffect1 ParticleSystem.InitialModule.startSpeed, WindEffect1 ParticleSystem.EmissionModule.rate (skipped), WindEffect2 Transform.m_LocalRotation, WindEffect2 Transform.m_LocalPosition, WindEffect2 ParticleSystem.lengthInSec (skipped), WindEffect2 ParticleSystem.prewarm (skipped), WindEffect2 ParticleSystem.InitialModule.startLifetime, WindEffect2 ParticleSystem.InitialModule.startSpeed, WindEffect2 ParticleSystem.EmissionModule.rate (skipped), WindEffect3 Transform.m_LocalRotation, WindEffect3 Transform.m_LocalPosition, WindEffect3 ParticleSystem.lengthInSec (skipped), WindEffect3 ParticleSystem.prewarm (skipped), WindEffect3 ParticleSystem.InitialModule.startLifetime, WindEffect3 ParticleSystem.InitialModule.startSpeed, WindEffect3 ParticleSystem.ShapeModule.enabled (skipped), WindEffect3 ParticleSystem.EmissionModule.rate (skipped) |
