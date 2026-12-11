# Baked level episode_6_level_19

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.

- Loader: `Assets/Resources/levels/episode_6/episode_6_level_19_loader.prefab`
- Level data: `Assets/BundledAssets/episode_6_levels.unity3d/episode_6_level_19_data.bytes`
- Prefab: `Assets/LevelBaked/episode_6/episode_6_level_19.prefab`
- Assets/LevelBaked/episode_6/episode_6_level_19.prefab: 91 records (4 groups, 6 terrain, 18 with prefab overrides), 429 values set, 15 skipped as in the game, 49534 bytes of terrain data, 25172 serialized properties and 65 members compared after saving, 0 failures

## Result

Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.

| Type | Name | Applied as | Records |
|---|---|---|---|
| ActivatedHingeDoor | `m_activatedAngle` | field | 2 |
| ActivatedHingeDoor | `m_inverted` | field | 1 |
| ActivatedHingeDoor | `m_pressureID` | field | 1 |
| ActivatedHingeDoor | `m_torque` | field | 1 |
| AncestorPig | `childObject` | [LevelDataName] field | 1 |
| AncestorPig | `childPrefab` | [LevelDataName] field | 3 |
| Bezier | `bezierCurve/nodes` | field | 1 |
| BezierCurve | `bezierCurve` | field | 1 |
| BezierCurve | `bezierPointCount` | field | 1 |
| BezierMesh | `borderPolygon` | field | 1 |
| BezierMesh | `borderWidth` | field | 1 |
| BezierMesh | `polygon` | field | 1 |
| BezierNode | `bezierCurve/position` | field | 1 |
| BezierNode | `bezierCurve/tangent0` | field | 1 |
| BezierNode | `bezierCurve/tangent1` | field | 1 |
| BezierNode | `bezierCurve/tangetType0` | field | 1 |
| BezierNode | `bezierCurve/tangetType1` | field | 1 |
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
| DontUsePartChallenge | `m_partType` | field | 1 |
| LevelManager | `m_DessertsCount` | [LevelDataName] field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_currentContraptionIndex` | skipped | 1 |
| LevelManager | `m_darkLevel` | field | 1 |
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
| PointLightSource | `size` | [LevelDataName] field | 2 |
| PositionSerializer | `childLocalPositions` | field | 1 |
| PositionSerializer | `prefab` | field | 1 |
| PositionSerializer | `prefabCache` | field | 1 |
| PressureButton | `m_pressureID` | field | 1 |
| Quaternion | `m_LocalRotation/w` | field | 6 |
| Quaternion | `m_LocalRotation/x` | field | 6 |
| Quaternion | `m_LocalRotation/y` | field | 6 |
| Quaternion | `m_LocalRotation/z` | field | 6 |
| Rigidbody | `isKinematic` | property | 1 |
| Transform | `m_LocalPosition` | engine | 7 |
| Transform | `m_LocalRotation` | engine | 6 |
| Transform | `m_RootOrder` | skipped | 6 |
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
| Vector3 | `m_Center/x` | field | 1 |
| Vector3 | `m_Center/y` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 7 |
| Vector3 | `m_LocalPosition/y` | field | 7 |
| Vector3 | `m_LocalPosition/z` | field | 6 |
| Vector3 | `m_Size/x` | field | 1 |
| Vector3 | `m_Size/y` | field | 1 |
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

6 sections, 49534 bytes, copied unchanged from the level data into `Assets/LevelBaked/episode_6/episode_6_level_19_terrain.bytes`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.

## Records with prefab overrides

The prefab's table has all 91 records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.

| # | Name | Template | Values set |
|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 3 | `GoalArea_MM_Grey_Light` | Assets/Prefab/GoalArea_MM_Grey_Light.prefab |  |
| 5 | `DontUsePartChallenge` | Assets/Prefab/DontUsePartChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), DontUsePartChallenge.m_partType |
| 6 | `DynamicBoxChallenge` | Assets/Prefab/DynamicBoxChallenge.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Rigidbody.isKinematic |
| 18 | `LevelManager` | Assets/Prefab/LevelManager.prefab | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_gridCellPrefab, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_threeStarContraption, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_darkLevel, LevelManager.m_currentContraptionIndex (skipped), LevelManager.m_DessertsCount |
| 21 | `PressureButtonYellow` | Assets/Prefab/PressureButtonYellow.prefab | PressureButton.m_pressureID |
| 22 | `LitArea` | Assets/Prefab/LitArea.prefab | BezierCurve.bezierPointCount, BezierCurve.bezierCurve, BezierMesh.borderWidth, BezierMesh.polygon, BezierMesh.borderPolygon |
| 23 | `PressureButtonRed` | Assets/Prefab/PressureButtonRed.prefab |  |
| 25 | `Fan` | Assets/Prefab/Fan.prefab | BoxCollider.m_Size, BoxCollider.m_Center |
| 79 | `ActivatedHingeDoorRed` | Assets/Prefab/ActivatedHingeDoorRed.prefab | ActivatedHingeDoor.m_activatedAngle |
| 82 | `LitMushroom_03` | Assets/Prefab/LitMushroom_03.prefab | PointLightSource.size |
| 84 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, ActivatedHingeDoor.m_torque |
| 85 | `AncestorPig` | Assets/Prefab/AncestorPig.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), AncestorPig.childPrefab |
| 86 | `AncestorPig` | Assets/Prefab/AncestorPig.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), AncestorPig.childPrefab, Graphics Transform.m_LocalRotation, Graphics Transform.m_LocalPosition |
| 87 | `AncestorPig` | Assets/Prefab/AncestorPig.prefab | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), AncestorPig.childPrefab, AncestorPig.childObject |
| 88 | `SecretStatue` | Assets/Prefab/SecretStatue.prefab |  |
| 89 | `LitMushroom_03` | Assets/Prefab/LitMushroom_03.prefab | PointLightSource.size |
