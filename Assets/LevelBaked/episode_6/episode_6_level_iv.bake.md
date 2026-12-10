# Baked level episode_6_level_iv

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_6/episode_6_level_iv_loader.prefab`
- Level data: `Assets/BundledAssets/episode_6_levels.unity3d/episode_6_level_IV_data.bytes`
- Prefab: `Assets/LevelBaked/episode_6/episode_6_level_iv.prefab`
- Assets/LevelBaked/episode_6/episode_6_level_iv.prefab: 151 records (4 groups, 8 terrain, 16 with prefab overrides), 228 values set, 18 skipped as in the game, 68083 bytes of terrain data, 10395 serialized properties and 60 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| ActivatedHingeDoor | `m_activatedAngle` | field | 7 |
| ActivatedHingeDoor | `m_inverted` | field | 5 |
| ActivatedHingeDoor | `m_pressureID` | field | 3 |
| ActivatedHingeDoor | `m_torque` | field | 2 |
| BoxCollider | `m_Center` | engine | 1 |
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
| HingeJoint | `m_ConnectedAnchor` | skipped | 6 |
| LevelManager | `m_DessertsCount` | [LevelDataName] field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_currentContraptionIndex` | skipped | 1 |
| LevelManager | `m_darkLevel` | field | 1 |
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
| PressureButton | `m_oneTimer` | field | 1 |
| PressureButton | `m_pressureID` | field | 3 |
| Quaternion | `m_LocalRotation/w` | field | 3 |
| Quaternion | `m_LocalRotation/x` | field | 3 |
| Quaternion | `m_LocalRotation/y` | field | 3 |
| Quaternion | `m_LocalRotation/z` | field | 3 |
| Rigidbody | `isKinematic` | property | 1 |
| TimeChallenge | `m_targetTime` | [LevelDataName] field | 1 |
| Transform | `m_LocalPosition` | engine | 4 |
| Transform | `m_LocalRotation` | engine | 3 |
| Transform | `m_RootOrder` | skipped | 3 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `childLocalPositions/x` | field | 1 |
| Vector3 | `childLocalPositions/y` | field | 1 |
| Vector3 | `childLocalPositions/z` | field | 1 |
| Vector3 | `m_Center/y` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 4 |
| Vector3 | `m_LocalPosition/y` | field | 4 |
| Vector3 | `m_LocalPosition/z` | field | 3 |
| Vector3 | `m_Size/y` | field | 1 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

- Record 20 `ActivatedHingeDoorGreen`:

  ```
  Float x = 2.587694E-08
          Float y = 0.1953572
  ```
- Record 22 `ActivatedHingeDoorGreen`:

  ```
  Float x = -2.587694E-08
          Float y = 0.1953572
  ```
- Record 24 `ActivatedHingeDoorGreen`:

  ```
  Float x = -2.587694E-08
          Float y = 0.1953572
  ```
- Record 29 `ActivatedHingeDoorGreen`:

  ```
  Float x = 2.587694E-08
          Float y = 0.1953572
  ```
- Record 31 `ActivatedHingeDoorYellow`:

  ```
  Float x = 8.625648E-09
          Float y = 0.1953572
  ```
- Record 148 `ActivatedHingeDoorBlue`:

  ```
  Float x = -8.625648E-09
          Float y = 0.1953572
  ```

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

8 sections, 68083 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_6/episode_6_level_iv_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 151 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 5 | `DynamicBoxChallenge` | Assets/Prefab/DynamicBoxChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Rigidbody.isKinematic |
| 6 | `TimeChallenge` | Assets/Prefab/TimeChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), TimeChallenge.m_targetTime |
| 17 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_threeStarContraption, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_darkLevel, LevelManager.m_currentContraptionIndex (skipped), LevelManager.m_DessertsCount |
| 20 | `ActivatedHingeDoorGreen` | Assets/Prefab/ActivatedHingeDoorGreen.prefab | ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 21 | `ActivatedHingeDoorRed` | Assets/Prefab/ActivatedHingeDoorRed.prefab | ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle |
| 22 | `ActivatedHingeDoorGreen` | Assets/Prefab/ActivatedHingeDoorGreen.prefab | ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 23 | `PressureButtonBlue` | Assets/Prefab/PressureButtonBlue.prefab | PressureButton.m_pressureID, PressureButton.m_oneTimer |
| 24 | `ActivatedHingeDoorGreen` | Assets/Prefab/ActivatedHingeDoorGreen.prefab | ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 25 | `PressureButtonGreen` | Assets/Prefab/PressureButtonGreen.prefab |  |
| 26 | `PressureButtonYellow` | Assets/Prefab/PressureButtonYellow.prefab | PressureButton.m_pressureID |
| 29 | `ActivatedHingeDoorGreen` | Assets/Prefab/ActivatedHingeDoorGreen.prefab | ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 31 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, ActivatedHingeDoor.m_torque, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 146 | `PressureButtonRed` | Assets/Prefab/PressureButtonRed.prefab | PressureButton.m_pressureID |
| 148 | `ActivatedHingeDoorBlue` | Assets/Prefab/ActivatedHingeDoorBlue.prefab | ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_torque, Door BoxCollider.m_Size, Door BoxCollider.m_Center, Door HingeJoint.m_ConnectedAnchor (skipped) |
