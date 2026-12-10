# Baked level episode_6_level_4

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_6/episode_6_level_4_loader.prefab`
- Level data: `Assets/BundledAssets/episode_6_levels.unity3d/episode_6_level_4_data.bytes`
- Prefab: `Assets/LevelBaked/episode_6/episode_6_level_4.prefab`
- Assets/LevelBaked/episode_6/episode_6_level_4.prefab: 210 records (3 groups, 18 terrain, 7 with prefab overrides), 209 values set, 15 skipped as in the game, 221936 bytes of terrain data, 5826 serialized properties and 44 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| Bridge | `stepBreakForces` | field | 2 |
| Bridge | `stepRopes` | field | 2 |
| Bridge | `steps` | field | 2 |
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
| HingeJoint | `m_ConnectedAnchor` | skipped | 2 |
| HingeJoint | `m_ConnectedBody` | skipped | 2 |
| LevelManager | `m_DessertsCount` | [LevelDataName] field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_currentContraptionIndex` | skipped | 1 |
| LevelManager | `m_gridCellPrefab` | field | 1 |
| LevelManager | `m_oneStarContraption` | field | 1 |
| LevelManager | `m_partTypeCounts` | field | 1 |
| LevelManager | `m_partsToUnlockOnCompletion` | field | 1 |
| LevelManager | `m_previewMoveTime` | field | 1 |
| LevelManager | `m_previewOffset` | field | 1 |
| LevelManager | `m_previewWaitTime` | field | 1 |
| LevelManager | `m_previewZoomOut` | field | 1 |
| LevelManager | `m_sandbox` | field | 1 |
| LevelManager | `m_threeStarContraption` | field | 1 |
| LevelManager | `m_tutorialBookPagePrefab` | field | 1 |
| PartCount | `m_partTypeCounts/count` | [LevelDataName] field | 1 |
| PartCount | `m_partTypeCounts/type` | [LevelDataName] field | 1 |
| PositionSerializer | `childLocalPositions` | field | 1 |
| PositionSerializer | `prefab` | field | 1 |
| PositionSerializer | `prefabCache` | field | 1 |
| Quaternion | `m_LocalRotation/w` | field | 4 |
| Quaternion | `m_LocalRotation/x` | field | 2 |
| Quaternion | `m_LocalRotation/y` | field | 2 |
| Quaternion | `m_LocalRotation/z` | field | 4 |
| TimeChallenge | `m_targetTime` | [LevelDataName] field | 1 |
| Transform | `m_LocalPosition` | engine | 5 |
| Transform | `m_LocalRotation` | engine | 4 |
| Transform | `m_RootOrder` | skipped | 2 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `childLocalPositions/x` | field | 1 |
| Vector3 | `childLocalPositions/y` | field | 1 |
| Vector3 | `childLocalPositions/z` | field | 1 |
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

- Record 198 `Bridge`:

  ```
  Float x = 0.6996784
          Float y = 0.08862305
  ```
- Record 208 `Bridge`:

  ```
  Float x = 0.6896639
          Float y = 0.4745266
  ```

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

18 sections, 221936 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_6/episode_6_level_4_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 210 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 5 | `TimeChallenge` | Assets/Prefab/TimeChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), TimeChallenge.m_targetTime |
| 6 | `BoxChallenge` | Assets/Prefab/BoxChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 22 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_gridCellPrefab, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_threeStarContraption, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_currentContraptionIndex (skipped), LevelManager.m_DessertsCount |
| 198 | `Bridge` | Assets/Prefab/Bridge.prefab | Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 208 | `Bridge` | Assets/Prefab/Bridge.prefab | Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
