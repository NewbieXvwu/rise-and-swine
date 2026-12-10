# Baked level test59

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_4_cave/test59_loader.prefab`
- Level data: `Assets/BundledAssets/episode_4_levels.unity3d/test59_data.bytes`
- Prefab: `Assets/LevelBaked/episode_4_cave/test59.prefab`
- Assets/LevelBaked/episode_4_cave/test59.prefab: 116 records (3 groups, 4 terrain, 6 with prefab overrides), 263 values set, 8 skipped as in the game, 84725 bytes of terrain data, 27457 serialized properties and 79 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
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
| Color | `m_BackGroundColor/a` | field | 1 |
| Color | `m_BackGroundColor/b` | field | 1 |
| Color | `m_BackGroundColor/g` | field | 1 |
| Color | `m_BackGroundColor/r` | field | 1 |
| DontUsePartChallenge | `m_partType` | field | 1 |
| LevelManager | `m_DessertsCount` | [LevelDataName] field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_gridCellPrefab` | field | 1 |
| LevelManager | `m_oneStarContraption` | field | 1 |
| LevelManager | `m_partTypeCounts` | field | 1 |
| LevelManager | `m_previewMoveTime` | field | 1 |
| LevelManager | `m_previewOffset` | field | 1 |
| LevelManager | `m_previewWaitTime` | field | 1 |
| LevelManager | `m_previewZoomOut` | field | 1 |
| LevelManager | `m_threeStarContraption` | field | 1 |
| LevelManager | `m_tutorialBookPagePrefab` | field | 1 |
| PartCount | `m_partTypeCounts/count` | [LevelDataName] field | 1 |
| PartCount | `m_partTypeCounts/type` | [LevelDataName] field | 1 |
| Quaternion | `m_LocalRotation/w` | field | 2 |
| Quaternion | `m_LocalRotation/x` | field | 2 |
| Quaternion | `m_LocalRotation/y` | field | 2 |
| Quaternion | `m_LocalRotation/z` | field | 2 |
| TimeChallenge | `m_targetTime` | [LevelDataName] field | 1 |
| Transform | `m_LocalPosition` | engine | 5 |
| Transform | `m_LocalRotation` | engine | 2 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 5 |
| Vector3 | `m_LocalPosition/y` | field | 5 |
| Vector3 | `m_LocalPosition/z` | field | 2 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

None.

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

4 sections, 84725 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_4_cave/test59_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 116 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `Background_Cave_01_SET 1` | Assets/Resources/environment/background/background_cave_01_set 1.prefab | FGLayer/Fill1 Transform.m_LocalPosition, FGLayer/Pillars01 Transform.m_LocalPosition, FGLayer/Pillars02 Transform.m_LocalPosition, FGLayer/Pillars03 Transform.m_LocalPosition, FGLayer/Pillars04 Transform.m_LocalPosition, FGLayer/Pillars05 Transform.m_LocalPosition, FGLayer/Pillars06 Transform.m_LocalPosition, FGLayer/Pillars07 Transform.m_LocalPosition, FGLayer/Pillars08 Transform.m_LocalPosition, FGLayer/Pillars09 Transform.m_LocalPosition, FGLayer/Pillars10 Transform.m_LocalPosition, FGLayer/Pillars11 Transform.m_LocalPosition, FGLayer/Pillars12 Transform.m_LocalPosition, FGLayer/Pillars13 Transform.m_LocalPosition, FGLayer/Pillars14 Transform.m_LocalPosition, FGLayer/Pillars15 Transform.m_LocalPosition, FGLayer/Pillars16 Transform.m_LocalPosition, FGLayer/Pillars17 Transform.m_LocalPosition, FGLayer/Pillars18 Transform.m_LocalPosition, FGLayer/Fill1_2 Transform.m_LocalPosition, FGLayer/Pillars10_2 Transform.m_LocalPosition, FGLayer/Pillars11_2 Transform.m_LocalPosition, FGLayer/Pillars12_2 Transform.m_LocalPosition, FGLayer/Pillars13_2 Transform.m_LocalPosition, FGLayer/Pillars14_2 Transform.m_LocalPosition, FGLayer/Pillars15_2 Transform.m_LocalPosition, FGLayer/Pillars16_2 Transform.m_LocalPosition, FGLayer/Pillars17_2 Transform.m_LocalPosition, FGLayer/Pillars18_2 Transform.m_LocalPosition |
| 2 | `Background_Cave_01_SET 1` | Assets/Resources/environment/background/background_cave_01_set 1.prefab | FGLayer/Fill1 Transform.m_LocalPosition, FGLayer/Pillars10 Transform.m_LocalPosition, FGLayer/Pillars11 Transform.m_LocalPosition, FGLayer/Pillars12 Transform.m_LocalPosition, FGLayer/Pillars13 Transform.m_LocalPosition, FGLayer/Pillars14 Transform.m_LocalPosition, FGLayer/Pillars15 Transform.m_LocalPosition, FGLayer/Pillars16 Transform.m_LocalPosition, FGLayer/Pillars17 Transform.m_LocalPosition, FGLayer/Pillars18 Transform.m_LocalPosition, FGLayer/Fill1_2 Transform.m_LocalPosition, FGLayer/Pillars10_2 Transform.m_LocalPosition, FGLayer/Pillars11_2 Transform.m_LocalPosition, FGLayer/Pillars12_2 Transform.m_LocalPosition, FGLayer/Pillars13_2 Transform.m_LocalPosition, FGLayer/Pillars14_2 Transform.m_LocalPosition, FGLayer/Pillars15_2 Transform.m_LocalPosition, FGLayer/Pillars16_2 Transform.m_LocalPosition, FGLayer/Pillars17_2 Transform.m_LocalPosition, FGLayer/Pillars18_2 Transform.m_LocalPosition |
| 9 | `DontUsePartChallenge` | Assets/Prefab/DontUsePartChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, DontUsePartChallenge.m_partType |
| 10 | `TimeChallenge` | Assets/Prefab/TimeChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, TimeChallenge.m_targetTime |
| 42 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_gridCellPrefab, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_threeStarContraption, LevelManager.m_DessertsCount |
