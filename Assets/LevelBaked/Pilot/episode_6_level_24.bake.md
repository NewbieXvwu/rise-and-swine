# Baked level episode_6_level_24

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakePilot()`.

- Loader: `Assets/Resources/levels/episode_6/episode_6_level_24_loader.prefab`
- Level data: `Assets/BundledAssets/episode_6_levels.unity3d/episode_6_level_24_data.bytes`
- Prefab: `Assets/LevelBaked/Pilot/episode_6_level_24.prefab`
- Assets/LevelBaked/Pilot/episode_6_level_24.prefab: 229 records (4 groups, 17 terrain, 22 with overrides), 252 values set, 19 skipped as in the game, 17 terrain assets, 92045 serialized properties and 70 members compared after saving, 0 failures

## Result

Every record and every value the reader built is in the prefab and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).
- Note: Record 177 (GoldenPigNest): its template rotation (00000000,00000000,3ec3ef17,3f6c8360) changes in the last bit when Unity sets it, so its copy wakes turned by that bit; it has no rigidbody, collider or joint.
- Note: Record 194 (GoldenPigNest): its template rotation (00000000,00000000,3ec3ef17,3f6c8360) changes in the last bit when Unity sets it, so its copy wakes turned by that bit; it has no rigidbody, collider or joint.

## Names the level data sets

Grouped by type: where each value went, how many records set it. A value written through a property or into a component the data adds ran code in the bake; BakedLevelLoader's Awake-time caveat applies to every value here.

| Type | Name | Applied as | Records |
|---|---|---|---|
| ActivatedHingeDoor | `m_activatedAngle` | field | 4 |
| ActivatedHingeDoor | `m_inverted` | field | 3 |
| ActivatedHingeDoor | `m_pressureID` | field | 2 |
| ActivatedHingeDoor | `m_torque` | field | 1 |
| BoxCollider | `m_Center` | engine | 2 |
| BoxCollider | `m_Size` | engine | 2 |
| Bridge | `stepBreakForces` | field | 3 |
| Bridge | `stepRopes` | field | 3 |
| Bridge | `steps` | field | 3 |
| Camera | `m_BackGroundColor` | engine | 1 |
| Camera | `orthographic size` | engine | 1 |
| CameraControlPoint | `m_controlPoints/easing` | field | 1 |
| CameraControlPoint | `m_controlPoints/position` | field | 1 |
| CameraControlPoint | `m_controlPoints/zoom` | field | 1 |
| CameraLimits | `m_cameraLimits/size` | field | 1 |
| CameraLimits | `m_cameraLimits/topLeft` | field | 1 |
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
| Collectable | `m_extraTargetPart` | field | 1 |
| Color | `m_BackGroundColor/b` | field | 1 |
| Color | `m_BackGroundColor/g` | field | 1 |
| Color | `m_BackGroundColor/r` | field | 1 |
| Fan | `targetForce` | field | 2 |
| HingeJoint | `m_ConnectedAnchor` | skipped | 5 |
| HingeJoint | `m_ConnectedBody` | skipped | 3 |
| LevelManager | `m_DessertsCount` | field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_TurboChargeAllowed` | field | 1 |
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
| PartCount | `m_partTypeCounts/count` | field | 1 |
| PartCount | `m_partTypeCounts/type` | field | 1 |
| PositionSerializer | `childLocalPositions` | field | 1 |
| PositionSerializer | `prefab` | field | 1 |
| PositionSerializer | `prefabCache` | field | 1 |
| PressureButton | `m_pressureID` | field | 1 |
| Quaternion | `m_LocalRotation/w` | field | 5 |
| Quaternion | `m_LocalRotation/x` | field | 2 |
| Quaternion | `m_LocalRotation/y` | field | 2 |
| Quaternion | `m_LocalRotation/z` | field | 5 |
| Rigidbody | `isKinematic` | property | 1 |
| Transform | `m_LocalPosition` | engine | 6 |
| Transform | `m_LocalRotation` | engine | 5 |
| Transform | `m_RootOrder` | skipped | 2 |
| UnmanagedSprite | `m_textureHeight` | field | 1 |
| UnmanagedSprite | `m_textureWidth` | field | 1 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `childLocalPositions/x` | field | 1 |
| Vector3 | `childLocalPositions/y` | field | 1 |
| Vector3 | `childLocalPositions/z` | field | 1 |
| Vector3 | `m_Center/x` | field | 2 |
| Vector3 | `m_Center/y` | field | 2 |
| Vector3 | `m_LocalPosition/x` | field | 6 |
| Vector3 | `m_LocalPosition/y` | field | 6 |
| Vector3 | `m_LocalPosition/z` | field | 2 |
| Vector3 | `m_Size/y` | field | 2 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

- Record 22 `Bridge`:

  ```
  Float x = 0.6021214
          Float y = -0.01151851
  ```
- Record 23 `Bridge`:

  ```
  Float x = 0.6020203
          Float y = 0.01992678
  ```
- Record 212 `Bridge`:

  ```
  Float x = 0.6008863
          Float y = -0.0001356905
  ```
- Record 215 `ActivatedHingeDoorYellow`:

  ```
  Float x = -2.18302E-06
          Float y = 0.1953567
  ```
- Record 225 `ActivatedHingeDoorYellow`:

  ```
  Float x = 1.18278E-06
          Float y = 0.195357
  ```

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain assets

- Record 25: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_025.asset`: Mesh (166 vertices), Mesh (166 vertices), Mesh (83 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 200: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_200.asset`: Mesh (152 vertices), Mesh (152 vertices), Mesh (76 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 201: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_201.asset`: Mesh (116 vertices), Mesh (116 vertices), Mesh (58 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 202: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_202.asset`: Mesh (94 vertices), Mesh (90 vertices), Mesh (47 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 203: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_203.asset`: Mesh (802 vertices), Mesh (802 vertices), Mesh (401 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 512x1 ARGB32
- Record 204: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_204.asset`: Mesh (256 vertices), Mesh (252 vertices), Mesh (128 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 205: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_205.asset`: Mesh (266 vertices), Mesh (266 vertices), Mesh (133 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 206: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_206.asset`: Mesh (554 vertices), Mesh (279 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 512x1 ARGB32
- Record 207: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_207.asset`: Mesh (104 vertices), Mesh (104 vertices), Mesh (52 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 208: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_208.asset`: Mesh (350 vertices), Mesh (350 vertices), Mesh (175 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 209: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_209.asset`: Mesh (120 vertices), Mesh (120 vertices), Mesh (60 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 210: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_210.asset`: Mesh (396 vertices), Mesh (200 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 211: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_211.asset`: Mesh (294 vertices), Mesh (290 vertices), Mesh (147 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 218: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_218.asset`: Mesh (408 vertices), Mesh (205 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 220: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_220.asset`: Mesh (152 vertices), Mesh (148 vertices), Mesh (76 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 224: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_224.asset`: Mesh (22 vertices), Mesh (22 vertices), Mesh (11 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 16x1 ARGB32
- Record 228: `Assets/LevelBaked/Pilot/episode_6_level_24/terrain_228.asset`: Mesh (338 vertices), Mesh (169 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32

## Records

In the order the binary loader creates them; `#` is `DynamicObject.LoaderRecord`.

| # | Name | Template | Data | Children | OnDataLoaded | Late colliders | Values set |
|---|---|---|---|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | PrefabOverrides | - | yes | - | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PrefabOverrides | - | yes | - | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 2 | `LevelStart` | Assets/Prefab/LevelStart.prefab | None | - | - | - |  |
| 3 | `GoalArea_MM` | Assets/Prefab/GoalArea_MM.prefab | None | - | - | - |  |
| 4 | `Challenges` | (group) | - | 2 | - | - |  |
| 5 | `BoxChallenge` | Assets/Prefab/BoxChallenge.prefab | PrefabOverrides | - | yes | - | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Collectable.m_extraTargetPart, Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight |
| 6 | `DynamicBoxChallenge` | Assets/Prefab/DynamicBoxChallenge.prefab | PrefabOverrides | - | yes | - | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Rigidbody.isKinematic |
| 7 | `DessertPlaces` | (group) | - | 12 | - | - |  |
| 8 | `DessertPlace01` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 9 | `DessertPlace02` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 10 | `DessertPlace03` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 11 | `DessertPlace04` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 12 | `DessertPlace05` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 13 | `DessertPlace06` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 14 | `DessertPlace07` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 15 | `DessertPlace11` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 16 | `DessertPlace12` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 17 | `DessertPlace13` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 18 | `DessertPlace14` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 19 | `DessertPlace15` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 20 | `LevelManager` | Assets/Prefab/LevelManager.prefab | PrefabOverrides | - | yes | - | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_TurboChargeAllowed, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_threeStarContraption, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_darkLevel, LevelManager.m_currentContraptionIndex (skipped), LevelManager.m_DessertsCount |
| 21 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | PrefabOverrides | - | yes | - |  |
| 22 | `Bridge` | Assets/Prefab/Bridge.prefab | PrefabOverrides | - | yes | - | Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 23 | `Bridge` | Assets/Prefab/Bridge.prefab | PrefabOverrides | - | yes | - | Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 24 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | PrefabOverrides | - | yes | - |  |
| 25 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 26 | `Decoration - props` | (group) | - | 172 | - | - |  |
| 27 | `Bush` | Assets/Prefab/Bush.prefab | None | - | - | - |  |
| 28 | `WindowBgLarge` | Assets/Prefab/WindowBgLarge.prefab | None | - | - | - |  |
| 29 | `WindowBgSmall` | Assets/Prefab/WindowBgSmall.prefab | None | - | - | - |  |
| 30 | `FGMayanThing01` | Assets/Prefab/FGMayanThing01.prefab | None | - | - | - |  |
| 31 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 32 | `FGStones01` | Assets/Prefab/FGStones01.prefab | None | - | - | - |  |
| 33 | `FGMayanThing02` | Assets/Prefab/FGMayanThing02.prefab | None | - | - | - |  |
| 34 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 35 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 36 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 37 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 38 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 39 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 40 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 41 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 42 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 43 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 44 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 45 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 46 | `FGStones01` | Assets/Prefab/FGStones01.prefab | None | - | - | - |  |
| 47 | `FGStones01` | Assets/Prefab/FGStones01.prefab | None | - | - | - |  |
| 48 | `FGStones01` | Assets/Prefab/FGStones01.prefab | None | - | - | - |  |
| 49 | `FGStones01` | Assets/Prefab/FGStones01.prefab | None | - | - | - |  |
| 50 | `FGStones01` | Assets/Prefab/FGStones01.prefab | None | - | - | - |  |
| 51 | `FGStones01` | Assets/Prefab/FGStones01.prefab | None | - | - | - |  |
| 52 | `FGRuby01` | Assets/Prefab/FGRuby01.prefab | None | - | - | - |  |
| 53 | `Tree03` | Assets/Prefab/Tree03.prefab | None | - | - | - |  |
| 54 | `MayanChest01` | Assets/Prefab/MayanChest01.prefab | None | - | - | - |  |
| 55 | `Flower10` | Assets/Prefab/Flower10.prefab | None | - | - | - |  |
| 56 | `Flower9` | Assets/Prefab/Flower9.prefab | None | - | - | - |  |
| 57 | `Flower10` | Assets/Prefab/Flower10.prefab | None | - | - | - |  |
| 58 | `Flower8` | Assets/Prefab/Flower8.prefab | None | - | - | - |  |
| 59 | `Flower8` | Assets/Prefab/Flower8.prefab | None | - | - | - |  |
| 60 | `Flower10` | Assets/Prefab/Flower10.prefab | None | - | - | - |  |
| 61 | `Flower9` | Assets/Prefab/Flower9.prefab | None | - | - | - |  |
| 62 | `Flower8` | Assets/Prefab/Flower8.prefab | None | - | - | - |  |
| 63 | `Flower10` | Assets/Prefab/Flower10.prefab | None | - | - | - |  |
| 64 | `Flower10` | Assets/Prefab/Flower10.prefab | None | - | - | - |  |
| 65 | `Flower9` | Assets/Prefab/Flower9.prefab | None | - | - | - |  |
| 66 | `Flower10` | Assets/Prefab/Flower10.prefab | None | - | - | - |  |
| 67 | `Flower8` | Assets/Prefab/Flower8.prefab | None | - | - | - |  |
| 68 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 69 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 70 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 71 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 72 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 73 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 74 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 75 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 76 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 77 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 78 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 79 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 80 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 81 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 82 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 83 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 84 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 85 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 86 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 87 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 88 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 89 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 90 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 91 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 92 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 93 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 94 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 95 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 96 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 97 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 98 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 99 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 100 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 101 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 102 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 103 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 104 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 105 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 106 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 107 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 108 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 109 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 110 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 111 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 112 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 113 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 114 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 115 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 116 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 117 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 118 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 119 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 120 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 121 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 122 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 123 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 124 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 125 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 126 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 127 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 128 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 129 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 130 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 131 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 132 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 133 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 134 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 135 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 136 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 137 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 138 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 139 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 140 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 141 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 142 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 143 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 144 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 145 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 146 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 147 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 148 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 149 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 150 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 151 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 152 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 153 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 154 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 155 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 156 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 157 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 158 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 159 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 160 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 161 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 162 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 163 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 164 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 165 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 166 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 167 | `Stone12` | Assets/Prefab/Stone12.prefab | None | - | - | - |  |
| 168 | `Stone7` | Assets/Prefab/Stone7.prefab | None | - | - | - |  |
| 169 | `Spear2` | Assets/Prefab/Spear2.prefab | None | - | - | - |  |
| 170 | `MayanPot01` | Assets/Prefab/MayanPot01.prefab | None | - | - | - |  |
| 171 | `MayanPot02` | Assets/Prefab/MayanPot02.prefab | None | - | - | - |  |
| 172 | `MayanChest01` | Assets/Prefab/MayanChest01.prefab | None | - | - | - |  |
| 173 | `Spear` | Assets/Prefab/Spear.prefab | None | - | - | - |  |
| 174 | `FGStones02` | Assets/Prefab/FGStones02.prefab | None | - | - | - |  |
| 175 | `Flower10` | Assets/Prefab/Flower10.prefab | None | - | - | - |  |
| 176 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 177 | `GoldenPigNest` | Assets/Prefab/GoldenPigNest.prefab | None | - | - | - |  |
| 178 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 179 | `Spear2` | Assets/Prefab/Spear2.prefab | None | - | - | - |  |
| 180 | `Grass21` | Assets/Prefab/Grass21.prefab | None | - | - | - |  |
| 181 | `Grass22` | Assets/Prefab/Grass22.prefab | None | - | - | - |  |
| 182 | `Grass20` | Assets/Prefab/Grass20.prefab | None | - | - | - |  |
| 183 | `Grass23` | Assets/Prefab/Grass23.prefab | None | - | - | - |  |
| 184 | `Grass24` | Assets/Prefab/Grass24.prefab | None | - | - | - |  |
| 185 | `Spear` | Assets/Prefab/Spear.prefab | None | - | - | - |  |
| 186 | `Spear3` | Assets/Prefab/Spear3.prefab | None | - | - | - |  |
| 187 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 188 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 189 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 190 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 191 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 192 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 193 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 194 | `GoldenPigNest` | Assets/Prefab/GoldenPigNest.prefab | None | - | - | - |  |
| 195 | `Grass20` | Assets/Prefab/Grass20.prefab | None | - | - | - |  |
| 196 | `Grass23` | Assets/Prefab/Grass23.prefab | None | - | - | - |  |
| 197 | `Grass24` | Assets/Prefab/Grass24.prefab | None | - | - | - |  |
| 198 | `Grass24` | Assets/Prefab/Grass24.prefab | None | - | - | - |  |
| 199 | `Terrain` | (group) | - | 11 | - | - |  |
| 200 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 201 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 202 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 203 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 204 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 205 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 206 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 207 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 208 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 209 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 210 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 211 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 212 | `Bridge` | Assets/Prefab/Bridge.prefab | PrefabOverrides | - | yes | - | Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
| 213 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | PrefabOverrides | - | yes | - |  |
| 214 | `Fan` | Assets/Prefab/Fan.prefab | PrefabOverrides | - | yes | - | Fan.targetForce, BoxCollider.m_Size, BoxCollider.m_Center |
| 215 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | PrefabOverrides | - | yes | - | ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 216 | `ActivatedHingeDoorBlue` | Assets/Prefab/ActivatedHingeDoorBlue.prefab | PrefabOverrides | - | yes | - | ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted |
| 217 | `Fan` | Assets/Prefab/Fan.prefab | PrefabOverrides | - | yes | - | Fan.targetForce, BoxCollider.m_Size, BoxCollider.m_Center |
| 218 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 219 | `ActivatedHingeDoorBlue` | Assets/Prefab/ActivatedHingeDoorBlue.prefab | PrefabOverrides | - | yes | - | ActivatedHingeDoor.m_activatedAngle |
| 220 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 221 | `PressureButtonYellow` | Assets/Prefab/PressureButtonYellow.prefab | PrefabOverrides | - | yes | - | PressureButton.m_pressureID |
| 222 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | PrefabOverrides | - | yes | - |  |
| 223 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | PrefabOverrides | - | yes | - |  |
| 224 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 225 | `ActivatedHingeDoorYellow` | Assets/Prefab/ActivatedHingeDoorYellow.prefab | PrefabOverrides | - | yes | - | ActivatedHingeDoor.m_pressureID, ActivatedHingeDoor.m_activatedAngle, ActivatedHingeDoor.m_inverted, ActivatedHingeDoor.m_torque, Door HingeJoint.m_ConnectedAnchor (skipped) |
| 226 | `BreakableWall` | Assets/Prefab/BreakableWall.prefab | PrefabOverrides | - | yes | - |  |
| 227 | `PressureButtonBlue` | Assets/Prefab/PressureButtonBlue.prefab | PrefabOverrides | - | yes | - |  |
| 228 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
