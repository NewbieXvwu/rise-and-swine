# Baked level episode_6_dark sandbox

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_6_sandbox/episode_6_dark sandbox_loader.prefab`
- Level data: `Assets/BundledAssets/episode_sandbox_levels_2.unity3d/Episode_6_Dark Sandbox_data.bytes`
- Prefab: `Assets/LevelBaked/episode_6_sandbox/episode_6_dark sandbox.prefab`
- Assets/LevelBaked/episode_6_sandbox/episode_6_dark sandbox.prefab: 451 records (9 groups, 62 terrain, 23 with prefab overrides), 1297 values set, 30 skipped as in the game, 558994 bytes of terrain data, 26676 serialized properties and 96 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| ActivatedHingeDoor | `m_activatedAngle` | field | 2 |
| ActivatedHingeDoor | `m_inverted` | field | 2 |
| ActivatedHingeDoor | `m_pressureID` | field | 1 |
| Bezier | `bezierCurve/nodes` | field | 1 |
| BezierCurve | `bezierCurve` | field | 1 |
| BezierCurve | `bezierPointCount` | field | 1 |
| BezierMesh | `borderPolygon` | field | 1 |
| BezierMesh | `polygon` | field | 1 |
| BezierNode | `bezierCurve/position` | field | 1 |
| BezierNode | `bezierCurve/tangent0` | field | 1 |
| BezierNode | `bezierCurve/tangent1` | field | 1 |
| BezierNode | `bezierCurve/tangetType0` | field | 1 |
| BezierNode | `bezierCurve/tangetType1` | field | 1 |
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
| HingeJoint | `m_ConnectedAnchor` | skipped | 2 |
| HingeJoint | `m_ConnectedBody` | skipped | 1 |
| LevelBalloon | `useTargetAltitude` | [LevelDataName] field | 2 |
| LevelManager | `m_DessertsCount` | [LevelDataName] field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_darkLevel` | field | 1 |
| LevelManager | `m_gridCellPrefab` | field | 1 |
| LevelManager | `m_partTypeCounts` | field | 1 |
| LevelManager | `m_partsToUnlockOnCompletion` | field | 1 |
| LevelManager | `m_previewMoveTime` | field | 1 |
| LevelManager | `m_previewOffset` | field | 1 |
| LevelManager | `m_previewWaitTime` | field | 1 |
| LevelManager | `m_previewZoomOut` | field | 1 |
| LevelManager | `m_sandbox` | field | 1 |
| PartCount | `m_partTypeCounts/count` | [LevelDataName] field | 1 |
| PartCount | `m_partTypeCounts/type` | [LevelDataName] field | 1 |
| PointLightSource | `size` | [LevelDataName] field | 7 |
| PositionSerializer | `childLocalPositions` | field | 1 |
| PositionSerializer | `prefab` | field | 1 |
| PositionSerializer | `prefabCache` | field | 1 |
| PressureButton | `m_pressureID` | field | 1 |
| Quaternion | `m_LocalRotation/w` | field | 19 |
| Quaternion | `m_LocalRotation/x` | field | 19 |
| Quaternion | `m_LocalRotation/y` | field | 19 |
| Quaternion | `m_LocalRotation/z` | field | 19 |
| Rigidbody | `isKinematic` | property | 1 |
| Transform | `m_LocalPosition` | engine | 20 |
| Transform | `m_LocalRotation` | engine | 19 |
| Transform | `m_LocalScale` | engine | 4 |
| Transform | `m_RootOrder` | skipped | 19 |
| UnmanagedSprite | `m_textureHeight` | field | 1 |
| UnmanagedSprite | `m_textureWidth` | field | 1 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `bezierCurve/x` | field | 1 |
| Vector3 | `bezierCurve/y` | field | 1 |
| Vector3 | `bezierCurve/z` | field | 1 |
| Vector3 | `childLocalPositions/x` | field | 1 |
| Vector3 | `childLocalPositions/y` | field | 1 |
| Vector3 | `childLocalPositions/z` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 20 |
| Vector3 | `m_LocalPosition/y` | field | 20 |
| Vector3 | `m_LocalPosition/z` | field | 19 |
| Vector3 | `m_LocalScale/x` | field | 4 |
| Vector3 | `m_LocalScale/y` | field | 3 |
| Vector3 | `m_LocalScale/z` | field | 2 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

- Record 73 `Bridge`:

  ```
  Float x = 0.6998854
          Float y = -0.04654694
  ```
- Record 86 `ActivatedHingeDoorRed`:

  ```
  Float x = 7.450581E-09
          Float y = 0.1953572
  ```

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain

62 sections, 558994 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_6_sandbox/episode_6_dark sandbox_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 451 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 22 | `FloatingStarBox01` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Rigidbody.isKinematic, Balloons LevelBalloon.useTargetAltitude |
| 23 | `FloatingStarBox02` | Assets/Prefab/FloatingStarBox.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight, Balloons LevelBalloon.useTargetAltitude |
| 54 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_cameraLimits, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_gridCellPrefab, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_darkLevel, LevelManager.m_DessertsCount |
| 70 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 71 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 72 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped) |
| 73 | `Bridge` | Assets/Prefab/Bridge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 74 | `LitCrystal_01` | Assets/Prefab/LitCrystal_01.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 75 | `LitCrystal_02` | Assets/Prefab/LitCrystal_02.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 76 | `LitMushroom_03` | Assets/Prefab/LitMushroom_03.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PointLightSource.size |
| 77 | `LitCrystal_02` | Assets/Prefab/LitCrystal_02.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PointLightSource.size |
| 78 | `LitMushroom_03` | Assets/Prefab/LitMushroom_03.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), PointLightSource.size |
| 79 | `LitCrystal_01` | Assets/Prefab/LitCrystal_01.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PointLightSource.size |
| 80 | `LitCrystal_02` | Assets/Prefab/LitCrystal_02.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PointLightSource.size |
| 81 | `LitMushroom_03` | Assets/Prefab/LitMushroom_03.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), PointLightSource.size |
| 82 | `LitMushroom_03` | Assets/Prefab/LitMushroom_03.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), PointLightSource.size |
| 83 | `ActivatedHingeDoorBlue` | Assets/Prefab/ActivatedHingeDoorBlue.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted |
| 84 | `PressureButtonRed` | Assets/Prefab/PressureButtonRed.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped) |
| 85 | `PressureButtonBlue` | Assets/Prefab/PressureButtonBlue.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), PressureButton.m_pressureID |
| 86 | `ActivatedHingeDoorRed` | Assets/Prefab/ActivatedHingeDoorRed.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 137 | `LitArea` | Assets/Prefab/LitArea.prefab | BezierCurve.bezierPointCount, BezierCurve.bezierCurve, BezierMesh.polygon, BezierMesh.borderPolygon |
