# Baked level episode_6_tower sandbox

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_6_sandbox/episode_6_tower sandbox_loader.prefab`
- Level data: `Assets/BundledAssets/episode_sandbox_levels.unity3d/Episode_6_Tower Sandbox_data.bytes`
- Prefab: `Assets/LevelBaked/episode_6_sandbox/episode_6_tower sandbox.prefab`
- Assets/LevelBaked/episode_6_sandbox/episode_6_tower sandbox.prefab: 642 records (8 groups, 66 terrain, 41 with prefab overrides), 698 values set, 69 skipped as in the game, 446673 bytes of terrain data, 45352 serialized properties and 214 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| ActivatedHingeDoor | `m_activatedAngle` | field | 10 |
| ActivatedHingeDoor | `m_inverted` | field | 6 |
| ActivatedHingeDoor | `m_pressureID` | field | 4 |
| BoxCollider | `m_Center` | engine | 4 |
| BoxCollider | `m_Size` | engine | 4 |
| Bridge | `stepBreakForces` | field | 7 |
| Bridge | `stepRopes` | field | 7 |
| Bridge | `steps` | field | 7 |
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
| Fan | `alwaysOn` | field | 4 |
| Fan | `delayedStart` | field | 4 |
| Fan | `offTime` | field | 4 |
| Fan | `onTime` | field | 4 |
| Fan | `startTime` | field | 4 |
| Fan | `targetForce` | field | 4 |
| HingeJoint | `m_ConnectedAnchor` | skipped | 15 |
| HingeJoint | `m_ConnectedBody` | skipped | 7 |
| LevelBalloon | `useTargetAltitude` | [LevelDataName] field | 8 |
| LevelManager | `m_DessertsCount` | [LevelDataName] field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_currentContraptionIndex` | skipped | 1 |
| LevelManager | `m_darkLevel` | field | 1 |
| LevelManager | `m_partTypeCounts` | field | 1 |
| LevelManager | `m_partsToUnlockOnCompletion` | field | 1 |
| LevelManager | `m_previewMoveTime` | field | 1 |
| LevelManager | `m_previewOffset` | field | 1 |
| LevelManager | `m_previewWaitTime` | field | 1 |
| LevelManager | `m_previewZoomOut` | field | 1 |
| LevelManager | `m_sandbox` | field | 1 |
| PartCount | `m_partTypeCounts/count` | [LevelDataName] field | 1 |
| PartCount | `m_partTypeCounts/type` | [LevelDataName] field | 1 |
| PositionSerializer | `childLocalPositions` | field | 1 |
| PositionSerializer | `prefab` | field | 1 |
| PositionSerializer | `prefabCache` | field | 1 |
| PressureButton | `m_pressureID` | field | 3 |
| Quaternion | `m_LocalRotation/w` | field | 38 |
| Quaternion | `m_LocalRotation/x` | field | 38 |
| Quaternion | `m_LocalRotation/y` | field | 38 |
| Quaternion | `m_LocalRotation/z` | field | 38 |
| Transform | `m_LocalPosition` | engine | 39 |
| Transform | `m_LocalRotation` | engine | 38 |
| Transform | `m_LocalScale` | engine | 2 |
| Transform | `m_RootOrder` | skipped | 38 |
| UnmanagedSprite | `m_textureHeight` | field | 6 |
| UnmanagedSprite | `m_textureWidth` | field | 6 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `childLocalPositions/y` | field | 1 |
| Vector3 | `childLocalPositions/z` | field | 1 |
| Vector3 | `m_Center/x` | field | 4 |
| Vector3 | `m_Center/y` | field | 4 |
| Vector3 | `m_LocalPosition/x` | field | 39 |
| Vector3 | `m_LocalPosition/y` | field | 39 |
| Vector3 | `m_LocalPosition/z` | field | 38 |
| Vector3 | `m_LocalScale/x` | field | 2 |
| Vector3 | `m_LocalScale/y` | field | 2 |
| Vector3 | `m_LocalScale/z` | field | 1 |
| Vector3 | `m_Size/x` | field | 4 |
| Vector3 | `m_Size/y` | field | 4 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

- Record 57 `Bridge`:

  ```
  Float x = 0.6999693
          Float y = -0.02002335
  ```
- Record 58 `Bridge`:

  ```
  Float x = 0.6191192
          Float y = 0.990097
  ```
- Record 59 `Bridge`:

  ```
  Float x = 0.6999969
          Float y = 0.009000778
  ```
- Record 60 `Bridge`:

  ```
  Float x = 0.6998353
          Float y = -0.04972649
  ```
- Record 61 `Bridge`:

  ```
  Float x = 0.699759
          Float y = 0.0585537
  ```
- Record 62 `Bridge`:

  ```
  Float x = 0.6330628
          Float y = 0.9863243
  ```
- Record 67 `Bridge`:

  ```
  Float x = 0.599185
          Float y = 1.305214
  ```
- Record 133 `ActivatedHingeDoorYellow`:

  ```
  Float x = -8.625648E-09
          Float y = 0.1953572
  ```
- Record 134 `ActivatedHingeDoorYellow`:

  ```
  Float x = -1.203571E-06
          Float y = 0.1953534
  ```
- Record 135 `ActivatedHingeDoorYellow`:

  ```
  Float x = 8.625648E-09
          Float y = 0.1953572
  ```
- Record 136 `ActivatedHingeDoorYellow`:

  ```
  Float x = 8.625648E-09
          Float y = 0.1953572
  ```
- Record 137 `ActivatedHingeDoorYellow`:

  ```
  Float x = -8.625648E-09
          Float y = 0.1953572
  ```
- Record 138 `ActivatedHingeDoorGreen`:

  ```
  Float x = 3.417023E-06
          Float y = 0.1953543
  ```
- Record 139 `ActivatedHingeDoorGreen`:

  ```
  Float x = 3.426801E-06
          Float y = 0.1953543
  ```
- Record 141 `ActivatedHingeDoorRed`:

  ```
  Float x = -6.325332E-09
          Float y = 0.1953534
  ```

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

66 sections, 446673 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_6_sandbox/episode_6_tower sandbox_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 642 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 15 | `FloatingStarBox01` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Balloons LevelBalloon.useTargetAltitude |
| 16 | `FloatingStarBox02` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 17 | `FloatingStarBox03` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 18 | `FloatingStarBox04` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 19 | `FloatingStarBox05` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 20 | `FloatingStarBox06` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 21 | `FloatingStarBox07` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 22 | `FloatingStarBox08` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Balloons LevelBalloon.useTargetAltitude |
| 23 | `DynamicStarBox` | Assets/Prefab/DynamicStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow Transform.m_LocalScale |
| 55 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_darkLevel, LevelManager.m_currentContraptionIndex (skipped), LevelManager.m_DessertsCount |
| 57 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 58 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 59 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 60 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 61 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 62 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 63 | `DynamicTNTBox` | Assets/Prefab/DynamicTNTBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 64 | `DynamicTNTBox` | Assets/Prefab/DynamicTNTBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 65 | `DynamicTNTBox` | Assets/Prefab/DynamicTNTBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 66 | `DynamicTNTBox` | Assets/Prefab/DynamicTNTBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 67 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 132 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted |
| 133 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 134 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 135 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 136 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 137 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 138 | `ActivatedHingeDoorGreen` | Assets/Prefab/ActivatedHingeDoorGreen.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 139 | `ActivatedHingeDoorGreen` | Assets/Prefab/ActivatedHingeDoorGreen.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 140 | `ActivatedHingeDoorBlue` | Assets/Prefab/ActivatedHingeDoorBlue.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle |
| 141 | `ActivatedHingeDoorRed` | Assets/Prefab/ActivatedHingeDoorRed.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 142 | `PressureButtonRed` | Assets/Prefab/PressureButtonRed.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PressureButton.m_pressureID |
| 143 | `PressureButtonBlue` | Assets/Prefab/PressureButtonBlue.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PressureButton.m_pressureID |
| 144 | `PressureButtonYellow` | Assets/Prefab/PressureButtonYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 145 | `PressureButtonGreen` | Assets/Prefab/PressureButtonGreen.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PressureButton.m_pressureID |
| 146 | `Fan` | Assets/Prefab/Fan.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Fan.targetForce, Fan.alwaysOn, Fan.delayedStart, Fan.startTime, Fan.offTime, Fan.onTime, BoxCollider.m_Size, BoxCollider.m_Center |
| 147 | `Fan` | Assets/Prefab/Fan.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Fan.targetForce, Fan.alwaysOn, Fan.delayedStart, Fan.startTime, Fan.offTime, Fan.onTime, BoxCollider.m_Size, BoxCollider.m_Center |
| 148 | `Fan` | Assets/Prefab/Fan.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Fan.targetForce, Fan.alwaysOn, Fan.delayedStart, Fan.startTime, Fan.offTime, Fan.onTime, BoxCollider.m_Size, BoxCollider.m_Center |
| 149 | `Fan` | Assets/Prefab/Fan.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Fan.targetForce, Fan.alwaysOn, Fan.delayedStart, Fan.startTime, Fan.offTime, Fan.onTime, BoxCollider.m_Size, BoxCollider.m_Center |
