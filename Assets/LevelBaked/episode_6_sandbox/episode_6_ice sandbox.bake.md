# Baked level episode_6_ice sandbox

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_6_sandbox/episode_6_ice sandbox_loader.prefab`
- Level data: `Assets/BundledAssets/episode_sandbox_levels.unity3d/Episode_6_Ice Sandbox_data.bytes`
- Prefab: `Assets/LevelBaked/episode_6_sandbox/episode_6_ice sandbox.prefab`
- Assets/LevelBaked/episode_6_sandbox/episode_6_ice sandbox.prefab: 254 records (8 groups, 77 terrain, 31 with prefab overrides), 542 values set, 54 skipped as in the game, 339603 bytes of terrain data, 24084 serialized properties and 165 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| ActivatedHingeDoor | `m_activatedAngle` | field | 16 |
| ActivatedHingeDoor | `m_pressureID` | field | 12 |
| BoxCollider | `m_Size` | engine | 16 |
| Bridge | `stepBreakForces` | field | 1 |
| Bridge | `stepRopes` | field | 1 |
| Bridge | `steps` | field | 1 |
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
| HingeJoint | `m_Axis` | skipped | 1 |
| HingeJoint | `m_ConnectedAnchor` | skipped | 16 |
| HingeJoint | `m_ConnectedBody` | skipped | 1 |
| LevelBalloon | `useTargetAltitude` | [LevelDataName] field | 7 |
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
| LevelManager | `m_tutorialBookPagePrefab` | field | 1 |
| PartCount | `m_partTypeCounts/count` | [LevelDataName] field | 1 |
| PartCount | `m_partTypeCounts/type` | [LevelDataName] field | 1 |
| PositionSerializer | `childLocalPositions` | field | 1 |
| PositionSerializer | `prefab` | field | 1 |
| PositionSerializer | `prefabCache` | field | 1 |
| PressureButton | `m_pressureID` | field | 3 |
| Quaternion | `m_LocalRotation/w` | field | 28 |
| Quaternion | `m_LocalRotation/x` | field | 27 |
| Quaternion | `m_LocalRotation/y` | field | 27 |
| Quaternion | `m_LocalRotation/z` | field | 28 |
| StarBox | `collected` | field | 6 |
| Transform | `m_LocalPosition` | engine | 29 |
| Transform | `m_LocalRotation` | engine | 28 |
| Transform | `m_LocalScale` | engine | 8 |
| Transform | `m_RootOrder` | skipped | 27 |
| UnmanagedSprite | `m_textureHeight` | field | 6 |
| UnmanagedSprite | `m_textureWidth` | field | 6 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `childLocalPositions/x` | field | 1 |
| Vector3 | `childLocalPositions/y` | field | 1 |
| Vector3 | `childLocalPositions/z` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 29 |
| Vector3 | `m_LocalPosition/y` | field | 29 |
| Vector3 | `m_LocalPosition/z` | field | 27 |
| Vector3 | `m_LocalScale/x` | field | 6 |
| Vector3 | `m_LocalScale/y` | field | 8 |
| Vector3 | `m_Size/z` | field | 16 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

- Record 202 `Bridge`:

  ```
  Float x = 0.6999989
          Float y = 0
  ```
- Record 204 `ActivatedHingeDoorBlue_Ice`:

  ```
  Float z = 1
        Vector3 m_ConnectedAnchor
          Float x = 2.129003E-06
          Float y = 0.1953576
  ```
- Record 205 `ActivatedHingeDoorBlue_Ice`:

  ```
  Float x = 0
          Float y = 0.1953572
  ```
- Record 206 `ActivatedHingeDoorBlue_Ice`:

  ```
  Float x = -6.325665E-09
          Float y = 0.1953572
  ```
- Record 207 `ActivatedHingeDoorGreen_Ice`:

  ```
  Float x = -1.117587E-08
          Float y = 0.195355
  ```
- Record 208 `ActivatedHingeDoorGreen_Ice`:

  ```
  Float x = 3.46452E-07
          Float y = 0.1953553
  ```
- Record 209 `ActivatedHingeDoorGreen_Ice`:

  ```
  Float x = 8.625648E-09
          Float y = 0.1953572
  ```
- Record 210 `ActivatedHingeDoorGreen_Ice`:

  ```
  Float x = 8.625648E-09
          Float y = 0.1953572
  ```
- Record 211 `ActivatedHingeDoorGreen_Ice`:

  ```
  Float x = 8.973293E-06
          Float y = 0.1953555
  ```
- Record 212 `ActivatedHingeDoorGreen_Ice`:

  ```
  Float x = -8.625648E-09
          Float y = 0.1953572
  ```
- Record 213 `ActivatedHingeDoorRed_Ice`:

  ```
  Float x = -3.701814E-06
          Float y = 0.1953556
  ```
- Record 214 `ActivatedHingeDoorRed_Ice`:

  ```
  Float x = -3.814697E-06
          Float y = 0.1953534
  ```
- Record 215 `ActivatedHingeDoorRed_Ice`:

  ```
  Float x = 1.907349E-06
          Float y = 0.1953534
  ```
- Record 216 `ActivatedHingeDoorYellow_Ice`:

  ```
  Float x = -1.460314E-06
          Float y = 0.1953546
  ```
- Record 217 `ActivatedHingeDoorYellow_Ice`:

  ```
  Float x = -1.451001E-06
          Float y = 0.1953542
  ```
- Record 218 `ActivatedHingeDoorYellow_Ice`:

  ```
  Float x = 1.464039E-06
          Float y = 0.1953542
  ```
- Record 219 `ActivatedHingeDoorBlue_Ice`:

  ```
  Float x = 8.625193E-09
          Float y = 0.1953534
  ```

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

77 sections, 339603 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_6_sandbox/episode_6_ice sandbox_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 254 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 4 | `FloatingStarBox01` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Balloons LevelBalloon.useTargetAltitude |
| 5 | `FloatingStarBox02` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), StarBox.collected, Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 6 | `FloatingStarBox03` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), StarBox.collected, Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 7 | `FloatingStarBox04` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), StarBox.collected, Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 8 | `FloatingStarBox05` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), StarBox.collected, Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 9 | `FloatingStarBox06` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), StarBox.collected, Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 10 | `FloatingStarBox07` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), StarBox.collected, Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 61 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_darkLevel, LevelManager.m_currentContraptionIndex (skipped) |
| 73 | `PressureButtonBlue` | Assets/Prefab/PressureButtonBlue.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 74 | `PressureButtonYellow` | Assets/Prefab/PressureButtonYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PressureButton.m_pressureID |
| 75 | `PressureButtonRed` | Assets/Prefab/PressureButtonRed.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PressureButton.m_pressureID |
| 76 | `PressureButtonGreen` | Assets/Prefab/PressureButtonGreen.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PressureButton.m_pressureID |
| 202 | `Bridge` | Assets/Prefab/Bridge.prefab | Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 204 | `ActivatedHingeDoorBlue_Ice` | Assets/Prefab/ActivatedHingeDoorBlue_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_Axis (skipped) |
| 205 | `ActivatedHingeDoorBlue_Ice` | Assets/Prefab/ActivatedHingeDoorBlue_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 206 | `ActivatedHingeDoorBlue_Ice` | Assets/Prefab/ActivatedHingeDoorBlue_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 207 | `ActivatedHingeDoorGreen_Ice` | Assets/Prefab/ActivatedHingeDoorGreen_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 208 | `ActivatedHingeDoorGreen_Ice` | Assets/Prefab/ActivatedHingeDoorGreen_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 209 | `ActivatedHingeDoorGreen_Ice` | Assets/Prefab/ActivatedHingeDoorGreen_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 210 | `ActivatedHingeDoorGreen_Ice` | Assets/Prefab/ActivatedHingeDoorGreen_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 211 | `ActivatedHingeDoorGreen_Ice` | Assets/Prefab/ActivatedHingeDoorGreen_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 212 | `ActivatedHingeDoorGreen_Ice` | Assets/Prefab/ActivatedHingeDoorGreen_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 213 | `ActivatedHingeDoorRed_Ice` | Assets/Prefab/ActivatedHingeDoorRed_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 214 | `ActivatedHingeDoorRed_Ice` | Assets/Prefab/ActivatedHingeDoorRed_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 215 | `ActivatedHingeDoorRed_Ice` | Assets/Prefab/ActivatedHingeDoorRed_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 216 | `ActivatedHingeDoorYellow_Ice` | Assets/Prefab/ActivatedHingeDoorYellow_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 217 | `ActivatedHingeDoorYellow_Ice` | Assets/Prefab/ActivatedHingeDoorYellow_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 218 | `ActivatedHingeDoorYellow_Ice` | Assets/Prefab/ActivatedHingeDoorYellow_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 219 | `ActivatedHingeDoorBlue_Ice` | Assets/Prefab/ActivatedHingeDoorBlue_Ice.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, Door BoxCollider.m_Size, Door HingeJoint.m_ConnectedAnchor (skipped) |
