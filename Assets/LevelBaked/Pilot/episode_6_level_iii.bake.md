# Baked level episode_6_level_iii

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakePilot()`.

- Loader: `Assets/Resources/levels/episode_6/episode_6_level_iii_loader.prefab`
- Level data: `Assets/BundledAssets/episode_6_levels.unity3d/episode_6_level_III_data.bytes`
- Prefab: `Assets/LevelBaked/Pilot/episode_6_level_iii.prefab`
- Assets/LevelBaked/Pilot/episode_6_level_iii.prefab: 241 records (8 groups, 51 terrain, 11 with overrides), 312 values set, 14 skipped as in the game, 51 terrain assets, 95509 serialized properties and 71 members compared after saving, 0 failures

## Result

Every record and every value the reader built is in the prefab and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).
- Note: Record 77 (Flower6): its template rotation (00000000,00000000,bf3504f5,3f3504f4) changes in the last bit when Unity sets it, so its copy wakes turned by that bit; it has no rigidbody, collider or joint.
- Note: Record 121 (GoldLid01): its template rotation (00000000,00000000,3f3504f5,3f3504f4) changes in the last bit when Unity sets it, so its copy wakes turned by that bit; it has no rigidbody, collider or joint.

## Names the level data sets

Grouped by type: where each value went, how many records set it. A value written through a property or into a component the data adds ran code in the bake; BakedLevelLoader's Awake-time caveat applies to every value here.

| Type | Name | Applied as | Records |
|---|---|---|---|
| BoxCollider | `m_Center` | engine | 5 |
| BoxCollider | `m_Size` | engine | 5 |
| Bridge | `forceEnd` | field | 1 |
| Bridge | `stepBreakForces` | field | 1 |
| Bridge | `stepRopes` | field | 1 |
| Bridge | `steps` | field | 1 |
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
| Color | `m_BackGroundColor/b` | field | 1 |
| Color | `m_BackGroundColor/g` | field | 1 |
| Color | `m_BackGroundColor/r` | field | 1 |
| Fan | `alwaysOn` | field | 1 |
| Fan | `horizontalRamp` | field | 5 |
| Fan | `onTime` | field | 1 |
| Fan | `targetForce` | field | 5 |
| Fan | `verticalRamp` | field | 5 |
| HingeJoint | `m_AutoConfigureConnectedAnchor` | skipped | 1 |
| HingeJoint | `m_ConnectedAnchor` | skipped | 1 |
| HingeJoint | `m_ConnectedBody` | skipped | 1 |
| Keyframe | `horizontalRamp/inSlope` | field | 5 |
| Keyframe | `horizontalRamp/outSlope` | field | 5 |
| Keyframe | `horizontalRamp/tangentMode` | property | 5 |
| Keyframe | `verticalRamp/inSlope` | field | 5 |
| Keyframe | `verticalRamp/outSlope` | field | 5 |
| Keyframe | `verticalRamp/tangentMode` | property | 5 |
| LevelManager | `m_DessertsCount` | field | 1 |
| LevelManager | `m_Enabled` | engine | 1 |
| LevelManager | `m_TurboChargeAllowed` | field | 1 |
| LevelManager | `m_cameraLimits` | field | 1 |
| LevelManager | `m_cameraOffset` | field | 1 |
| LevelManager | `m_constructionGridRows` | field | 1 |
| LevelManager | `m_constructionOffset` | field | 1 |
| LevelManager | `m_currentContraptionIndex` | skipped | 1 |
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
| Quaternion | `m_LocalRotation/w` | field | 3 |
| Quaternion | `m_LocalRotation/x` | field | 2 |
| Quaternion | `m_LocalRotation/y` | field | 2 |
| Quaternion | `m_LocalRotation/z` | field | 3 |
| Transform | `m_LocalPosition` | engine | 4 |
| Transform | `m_LocalRotation` | engine | 3 |
| Transform | `m_LocalScale` | engine | 1 |
| Transform | `m_RootOrder` | skipped | 2 |
| UnmanagedSprite | `m_textureHeight` | field | 2 |
| UnmanagedSprite | `m_textureWidth` | field | 2 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `childLocalPositions/x` | field | 1 |
| Vector3 | `childLocalPositions/y` | field | 1 |
| Vector3 | `childLocalPositions/z` | field | 1 |
| Vector3 | `m_Center/x` | field | 5 |
| Vector3 | `m_Center/y` | field | 5 |
| Vector3 | `m_LocalPosition/x` | field | 4 |
| Vector3 | `m_LocalPosition/y` | field | 4 |
| Vector3 | `m_LocalPosition/z` | field | 2 |
| Vector3 | `m_LocalScale/y` | field | 1 |
| Vector3 | `m_Size/y` | field | 5 |
| Vector3 | `m_cameraOffset/z` | field | 1 |
| Vector3 | `m_constructionOffset/x` | field | 1 |
| Vector3 | `m_constructionOffset/y` | field | 1 |
| Vector3 | `m_constructionOffset/z` | field | 1 |
| Vector3 | `m_previewOffset/y` | field | 1 |
| Vector3 | `m_previewOffset/z` | field | 1 |

## Override text the game never reads

ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.

- Record 240 `Bridge`:

  ```
  Float x = 0.78
          Float y = 0
  ```

## Components the level data adds

- Record 0 `CameraSystem`: CameraPreview on `GameCamera`

## Terrain assets

- Record 35: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_035.asset`: Mesh (198 vertices), Mesh (194 vertices), Mesh (99 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 36: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_036.asset`: Mesh (180 vertices), Mesh (176 vertices), Mesh (90 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 37: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_037.asset`: Mesh (202 vertices), Mesh (200 vertices), Mesh (101 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 38: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_038.asset`: Mesh (528 vertices), Mesh (524 vertices), Mesh (264 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 512x1 ARGB32
- Record 39: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_039.asset`: Mesh (262 vertices), Mesh (258 vertices), Mesh (131 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 40: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_040.asset`: Mesh (1194 vertices), Mesh (1192 vertices), Mesh (597 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 1024x1 ARGB32
- Record 41: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_041.asset`: Mesh (168 vertices), Mesh (164 vertices), Mesh (84 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 42: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_042.asset`: Mesh (364 vertices), Mesh (360 vertices), Mesh (182 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 43: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_043.asset`: Mesh (290 vertices), Mesh (290 vertices), Mesh (145 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 44: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_044.asset`: Mesh (758 vertices), Mesh (754 vertices), Mesh (379 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 512x1 ARGB32
- Record 45: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_045.asset`: Mesh (210 vertices), Mesh (208 vertices), Mesh (105 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 46: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_046.asset`: Mesh (148 vertices), Mesh (144 vertices), Mesh (74 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 48: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_048.asset`: Mesh (180 vertices), Mesh (92 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 49: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_049.asset`: Mesh (296 vertices), Mesh (150 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 50: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_050.asset`: Mesh (366 vertices), Mesh (185 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 51: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_051.asset`: Mesh (272 vertices), Mesh (138 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 52: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_052.asset`: Mesh (580 vertices), Mesh (291 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 512x1 ARGB32
- Record 53: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_053.asset`: Mesh (66 vertices), Mesh (35 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 200: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_200.asset`: Mesh (214 vertices), Mesh (108 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 201: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_201.asset`: Mesh (1168 vertices), Mesh (585 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 1024x1 ARGB32
- Record 202: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_202.asset`: Mesh (556 vertices), Mesh (280 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 512x1 ARGB32
- Record 203: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_203.asset`: Mesh (40 vertices), Mesh (22 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 32x1 ARGB32
- Record 204: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_204.asset`: Mesh (726 vertices), Mesh (365 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 512x1 ARGB32
- Record 205: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_205.asset`: Mesh (12 vertices), Mesh (8 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 8x1 ARGB32
- Record 207: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_207.asset`: Mesh (128 vertices), Mesh (124 vertices), Mesh (64 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 208: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_208.asset`: Mesh (56 vertices), Mesh (54 vertices), Mesh (28 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 32x1 ARGB32
- Record 209: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_209.asset`: Mesh (134 vertices), Mesh (130 vertices), Mesh (67 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 210: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_210.asset`: Mesh (110 vertices), Mesh (106 vertices), Mesh (55 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 211: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_211.asset`: Mesh (64 vertices), Mesh (62 vertices), Mesh (32 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 32x1 ARGB32
- Record 212: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_212.asset`: Mesh (110 vertices), Mesh (106 vertices), Mesh (55 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 213: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_213.asset`: Mesh (228 vertices), Mesh (224 vertices), Mesh (114 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 214: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_214.asset`: Mesh (96 vertices), Mesh (92 vertices), Mesh (48 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 215: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_215.asset`: Mesh (106 vertices), Mesh (104 vertices), Mesh (53 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 216: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_216.asset`: Mesh (110 vertices), Mesh (106 vertices), Mesh (55 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 217: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_217.asset`: Mesh (186 vertices), Mesh (182 vertices), Mesh (93 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 218: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_218.asset`: Mesh (64 vertices), Mesh (60 vertices), Mesh (32 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 32x1 ARGB32
- Record 219: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_219.asset`: Mesh (216 vertices), Mesh (212 vertices), Mesh (108 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 220: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_220.asset`: Mesh (46 vertices), Mesh (42 vertices), Mesh (23 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 32x1 ARGB32
- Record 221: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_221.asset`: Mesh (284 vertices), Mesh (280 vertices), Mesh (142 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 222: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_222.asset`: Mesh (186 vertices), Mesh (182 vertices), Mesh (93 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 223: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_223.asset`: Mesh (272 vertices), Mesh (268 vertices), Mesh (136 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 224: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_224.asset`: Mesh (158 vertices), Mesh (154 vertices), Mesh (79 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 225: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_225.asset`: Mesh (142 vertices), Mesh (142 vertices), Mesh (71 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 231: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_231.asset`: Mesh (112 vertices), Mesh (110 vertices), Mesh (56 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 64x1 ARGB32
- Record 232: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_232.asset`: Mesh (392 vertices), Mesh (390 vertices), Mesh (196 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 233: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_233.asset`: Mesh (292 vertices), Mesh (290 vertices), Mesh (146 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 234: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_234.asset`: Mesh (140 vertices), Mesh (136 vertices), Mesh (70 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 235: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_235.asset`: Mesh (394 vertices), Mesh (392 vertices), Mesh (197 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 236: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_236.asset`: Mesh (216 vertices), Mesh (214 vertices), Mesh (108 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 237: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_237.asset`: Mesh (356 vertices), Mesh (354 vertices), Mesh (178 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 238: `Assets/LevelBaked/Pilot/episode_6_level_iii/terrain_238.asset`: Mesh (64 vertices), Mesh (62 vertices), Mesh (32 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 32x1 ARGB32

## Records

In the order the binary loader creates them; `#` is `DynamicObject.LoaderRecord`.

| # | Name | Template | Data | Children | OnDataLoaded | Late colliders | Values set |
|---|---|---|---|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | PrefabOverrides | - | yes | - | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `BackgroundObject` | Assets/Resources/environment/background/backgroundobject.prefab | PrefabOverrides | - | yes | - | PositionSerializer.prefab, PositionSerializer.prefabCache, PositionSerializer.childLocalPositions |
| 2 | `LevelStart` | Assets/Prefab/LevelStart.prefab | None | - | - | - |  |
| 3 | `GoalArea_MM_Gold` | Assets/Prefab/GoalArea_MM_Gold.prefab | None | - | - | - |  |
| 4 | `Challenges` | (group) | - | 2 | - | - |  |
| 5 | `BoxChallenge1` | Assets/Prefab/BoxChallenge.prefab | PrefabOverrides | - | yes | - | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight |
| 6 | `BoxChallenge2` | Assets/Prefab/BoxChallenge.prefab | PrefabOverrides | - | yes | - | Transform.m_LocalRotation, Transform.m_LocalPosition, Transform.m_LocalScale, Transform.m_RootOrder (skipped), Glow UnmanagedSprite.m_textureWidth, Glow UnmanagedSprite.m_textureHeight |
| 7 | `DessertPlaces` | (group) | - | 25 | - | - |  |
| 8 | `DessertPlace10` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 9 | `DessertPlace01` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 10 | `DessertPlace02` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 11 | `DessertPlace03` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 12 | `DessertPlace04` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 13 | `DessertPlace05` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 14 | `DessertPlace06` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 15 | `DessertPlace07` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 16 | `DessertPlace08` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 17 | `DessertPlace09` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 18 | `DessertPlace11` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 19 | `DessertPlace12` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 20 | `DessertPlace13` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 21 | `DessertPlace14` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 22 | `DessertPlace15` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 23 | `DessertPlace16` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 24 | `DessertPlace17` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 25 | `DessertPlace18` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 26 | `DessertPlace19` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 27 | `DessertPlace20` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 28 | `DessertPlace21` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 29 | `DessertPlace22` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 30 | `DessertPlace23` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 31 | `DessertPlace24` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 32 | `DessertPlace25` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 33 | `LevelManager` | Assets/Prefab/LevelManager.prefab | PrefabOverrides | - | yes | - | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_TurboChargeAllowed, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_threeStarContraption, LevelManager.m_partsToUnlockOnCompletion, LevelManager.m_sandbox, LevelManager.m_currentContraptionIndex (skipped), LevelManager.m_DessertsCount |
| 34 | `Terrain Sand` | (group) | - | 12 | - | - |  |
| 35 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 36 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 37 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 38 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 39 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 40 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 41 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 42 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 43 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 44 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 45 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 46 | `e2dTerrainBase_MM_sand` | Assets/Prefab/e2dTerrainBase_MM_sand.prefab | Terrain | - | - | 0 |  |
| 47 | `TerrainDarkRock` | (group) | - | 6 | - | - |  |
| 48 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 49 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 50 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 51 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 52 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 53 | `e2dTerrainDark_MM_rock` | Assets/Prefab/e2dTerrainDark_MM_rock.prefab | Terrain | - | - | - |  |
| 54 | `Decoration - props` | (group) | - | 144 | - | - |  |
| 55 | `Grass10` | Assets/Prefab/Grass10.prefab | None | - | - | - |  |
| 56 | `Grass17` | Assets/Prefab/Grass17.prefab | None | - | - | - |  |
| 57 | `Grass14` | Assets/Prefab/Grass14.prefab | None | - | - | - |  |
| 58 | `Grass15` | Assets/Prefab/Grass15.prefab | None | - | - | - |  |
| 59 | `Grass08` | Assets/Prefab/Grass08.prefab | None | - | - | - |  |
| 60 | `Grass07` | Assets/Prefab/Grass07.prefab | None | - | - | - |  |
| 61 | `Grass18` | Assets/Prefab/Grass18.prefab | None | - | - | - |  |
| 62 | `Grass16` | Assets/Prefab/Grass16.prefab | None | - | - | - |  |
| 63 | `Grass11` | Assets/Prefab/Grass11.prefab | None | - | - | - |  |
| 64 | `Grass06` | Assets/Prefab/Grass06.prefab | None | - | - | - |  |
| 65 | `Grass19` | Assets/Prefab/Grass19.prefab | None | - | - | - |  |
| 66 | `Grass13` | Assets/Prefab/Grass13.prefab | None | - | - | - |  |
| 67 | `Grass12` | Assets/Prefab/Grass12.prefab | None | - | - | - |  |
| 68 | `Grass18` | Assets/Prefab/Grass18.prefab | None | - | - | - |  |
| 69 | `Grass14` | Assets/Prefab/Grass14.prefab | None | - | - | - |  |
| 70 | `Grass18` | Assets/Prefab/Grass18.prefab | None | - | - | - |  |
| 71 | `Bush` | Assets/Prefab/Bush.prefab | None | - | - | - |  |
| 72 | `Tree01` | Assets/Prefab/Tree01.prefab | None | - | - | - |  |
| 73 | `Tree04` | Assets/Prefab/Tree04.prefab | None | - | - | - |  |
| 74 | `Tree03` | Assets/Prefab/Tree03.prefab | None | - | - | - |  |
| 75 | `Grass18` | Assets/Prefab/Grass18.prefab | None | - | - | - |  |
| 76 | `Bush` | Assets/Prefab/Bush.prefab | None | - | - | - |  |
| 77 | `Flower6` | Assets/Prefab/Flower6.prefab | None | - | - | - |  |
| 78 | `MayanPot01` | Assets/Prefab/MayanPot01.prefab | None | - | - | - |  |
| 79 | `MayanPot02` | Assets/Prefab/MayanPot02.prefab | None | - | - | - |  |
| 80 | `MayanChest01` | Assets/Prefab/MayanChest01.prefab | None | - | - | - |  |
| 81 | `Grass12` | Assets/Prefab/Grass12.prefab | None | - | - | - |  |
| 82 | `Tree02` | Assets/Prefab/Tree02.prefab | None | - | - | - |  |
| 83 | `Grass09` | Assets/Prefab/Grass09.prefab | None | - | - | - |  |
| 84 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 85 | `Stone7` | Assets/Prefab/Stone7.prefab | None | - | - | - |  |
| 86 | `Stone10` | Assets/Prefab/Stone10.prefab | None | - | - | - |  |
| 87 | `Stone6` | Assets/Prefab/Stone6.prefab | None | - | - | - |  |
| 88 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 89 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 90 | `Stone9` | Assets/Prefab/Stone9.prefab | None | - | - | - |  |
| 91 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 92 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 93 | `Stone7` | Assets/Prefab/Stone7.prefab | None | - | - | - |  |
| 94 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 95 | `Stone9` | Assets/Prefab/Stone9.prefab | None | - | - | - |  |
| 96 | `MayanArt17` | Assets/Prefab/MayanArt17.prefab | None | - | - | - |  |
| 97 | `Flower7` | Assets/Prefab/Flower7.prefab | None | - | - | - |  |
| 98 | `Flower5` | Assets/Prefab/Flower5.prefab | None | - | - | - |  |
| 99 | `Flower4` | Assets/Prefab/Flower4.prefab | None | - | - | - |  |
| 100 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 101 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 102 | `Stone9` | Assets/Prefab/Stone9.prefab | None | - | - | - |  |
| 103 | `Stone6` | Assets/Prefab/Stone6.prefab | None | - | - | - |  |
| 104 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 105 | `Stone10` | Assets/Prefab/Stone10.prefab | None | - | - | - |  |
| 106 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 107 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 108 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 109 | `Stone9` | Assets/Prefab/Stone9.prefab | None | - | - | - |  |
| 110 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 111 | `Stone7` | Assets/Prefab/Stone7.prefab | None | - | - | - |  |
| 112 | `Grass15` | Assets/Prefab/Grass15.prefab | None | - | - | - |  |
| 113 | `Rock4` | Assets/Prefab/Rock4.prefab | None | - | - | - |  |
| 114 | `Rock1` | Assets/Prefab/Rock1.prefab | None | - | - | - |  |
| 115 | `Rock3` | Assets/Prefab/Rock3.prefab | None | - | - | - |  |
| 116 | `Rock2` | Assets/Prefab/Rock2.prefab | None | - | - | - |  |
| 117 | `Rock3` | Assets/Prefab/Rock3.prefab | None | - | - | - |  |
| 118 | `Rock4` | Assets/Prefab/Rock4.prefab | None | - | - | - |  |
| 119 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 120 | `MayanChest01` | Assets/Prefab/MayanChest01.prefab | None | - | - | - |  |
| 121 | `GoldLid01` | Assets/Prefab/GoldLid01.prefab | None | - | - | - |  |
| 122 | `MayanPot01` | Assets/Prefab/MayanPot01.prefab | None | - | - | - |  |
| 123 | `MayanPot02` | Assets/Prefab/MayanPot02.prefab | None | - | - | - |  |
| 124 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 125 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 126 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 127 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 128 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 129 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 130 | `MayanChest01` | Assets/Prefab/MayanChest01.prefab | None | - | - | - |  |
| 131 | `Spear2` | Assets/Prefab/Spear2.prefab | None | - | - | - |  |
| 132 | `Spear` | Assets/Prefab/Spear.prefab | None | - | - | - |  |
| 133 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 134 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 135 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 136 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 137 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 138 | `GoldPile01` | Assets/Prefab/GoldPile01.prefab | None | - | - | - |  |
| 139 | `Stone9` | Assets/Prefab/Stone9.prefab | None | - | - | - |  |
| 140 | `Stone7` | Assets/Prefab/Stone7.prefab | None | - | - | - |  |
| 141 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 142 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 143 | `Stone8` | Assets/Prefab/Stone8.prefab | None | - | - | - |  |
| 144 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 145 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 146 | `Pole` | Assets/Prefab/Pole.prefab | None | - | - | - |  |
| 147 | `Grass09` | Assets/Prefab/Grass09.prefab | None | - | - | - |  |
| 148 | `Tree04` | Assets/Prefab/Tree04.prefab | None | - | - | - |  |
| 149 | `Mushroom2` | Assets/Prefab/Mushroom2.prefab | None | - | - | - |  |
| 150 | `Mushroom1` | Assets/Prefab/Mushroom1.prefab | None | - | - | - |  |
| 151 | `Mushroom3` | Assets/Prefab/Mushroom3.prefab | None | - | - | - |  |
| 152 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 153 | `MayanArt10` | Assets/Prefab/MayanArt10.prefab | None | - | - | - |  |
| 154 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 155 | `MayanArt9` | Assets/Prefab/MayanArt9.prefab | None | - | - | - |  |
| 156 | `MayanArt3` | Assets/Prefab/MayanArt3.prefab | None | - | - | - |  |
| 157 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 158 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 159 | `MayanArt1` | Assets/Prefab/MayanArt1.prefab | None | - | - | - |  |
| 160 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 161 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 162 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 163 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 164 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 165 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 166 | `MayanArt2` | Assets/Prefab/MayanArt2.prefab | None | - | - | - |  |
| 167 | `MayanArt9` | Assets/Prefab/MayanArt9.prefab | None | - | - | - |  |
| 168 | `MayanArt9` | Assets/Prefab/MayanArt9.prefab | None | - | - | - |  |
| 169 | `MayanArt9` | Assets/Prefab/MayanArt9.prefab | None | - | - | - |  |
| 170 | `MayanArt9` | Assets/Prefab/MayanArt9.prefab | None | - | - | - |  |
| 171 | `MayanArt10` | Assets/Prefab/MayanArt10.prefab | None | - | - | - |  |
| 172 | `MayanArt10` | Assets/Prefab/MayanArt10.prefab | None | - | - | - |  |
| 173 | `MayanArt10` | Assets/Prefab/MayanArt10.prefab | None | - | - | - |  |
| 174 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 175 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 176 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 177 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 178 | `MayanArt6` | Assets/Prefab/MayanArt6.prefab | None | - | - | - |  |
| 179 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 180 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 181 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 182 | `MayanArt7` | Assets/Prefab/MayanArt7.prefab | None | - | - | - |  |
| 183 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 184 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 185 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 186 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 187 | `MayanArt8` | Assets/Prefab/MayanArt8.prefab | None | - | - | - |  |
| 188 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 189 | `MayanArt4` | Assets/Prefab/MayanArt4.prefab | None | - | - | - |  |
| 190 | `WindowBgSmall` | Assets/Prefab/WindowBgSmall.prefab | None | - | - | - |  |
| 191 | `WindowLarge` | Assets/Prefab/WindowLarge.prefab | None | - | - | - |  |
| 192 | `Grass17` | Assets/Prefab/Grass17.prefab | None | - | - | - |  |
| 193 | `Grass08` | Assets/Prefab/Grass08.prefab | None | - | - | - |  |
| 194 | `Bush` | Assets/Prefab/Bush.prefab | None | - | - | - |  |
| 195 | `Bush` | Assets/Prefab/Bush.prefab | None | - | - | - |  |
| 196 | `Flower7` | Assets/Prefab/Flower7.prefab | None | - | - | - |  |
| 197 | `Flower7` | Assets/Prefab/Flower7.prefab | None | - | - | - |  |
| 198 | `WindowBgSmall` | Assets/Prefab/WindowBgSmall.prefab | None | - | - | - |  |
| 199 | `Terrain DarkSand` | (group) | - | 6 | - | - |  |
| 200 | `e2dTerrainDark_MM` | Assets/Prefab/e2dTerrainDark_MM.prefab | Terrain | - | - | - |  |
| 201 | `e2dTerrainDark_MM` | Assets/Prefab/e2dTerrainDark_MM.prefab | Terrain | - | - | - |  |
| 202 | `e2dTerrainDark_MM` | Assets/Prefab/e2dTerrainDark_MM.prefab | Terrain | - | - | - |  |
| 203 | `e2dTerrainDark_MM` | Assets/Prefab/e2dTerrainDark_MM.prefab | Terrain | - | - | - |  |
| 204 | `e2dTerrainDark_MM` | Assets/Prefab/e2dTerrainDark_MM.prefab | Terrain | - | - | - |  |
| 205 | `e2dTerrainDark_MM` | Assets/Prefab/e2dTerrainDark_MM.prefab | Terrain | - | - | - |  |
| 206 | `Terrain Rock` | (group) | - | 19 | - | - |  |
| 207 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 208 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 209 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 210 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 211 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 212 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 213 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 214 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 215 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 216 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 217 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 218 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 219 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 220 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 221 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 222 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 223 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 224 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 225 | `e2dTerrainBase_MM_rock` | Assets/Prefab/e2dTerrainBase_MM_rock.prefab | Terrain | - | - | 0 |  |
| 226 | `Fan` | Assets/Prefab/Fan.prefab | PrefabOverrides | - | yes | - | Fan.targetForce, Fan.verticalRamp, Fan.horizontalRamp, BoxCollider.m_Size, BoxCollider.m_Center |
| 227 | `Fan` | Assets/Prefab/Fan.prefab | PrefabOverrides | - | yes | - | Fan.targetForce, Fan.verticalRamp, Fan.horizontalRamp, BoxCollider.m_Size, BoxCollider.m_Center |
| 228 | `Fan` | Assets/Prefab/Fan.prefab | PrefabOverrides | - | yes | - | Fan.targetForce, Fan.verticalRamp, Fan.horizontalRamp, BoxCollider.m_Size, BoxCollider.m_Center |
| 229 | `Fan` | Assets/Prefab/Fan.prefab | PrefabOverrides | - | yes | - | Fan.targetForce, Fan.verticalRamp, Fan.horizontalRamp, Fan.alwaysOn, Fan.onTime, BoxCollider.m_Size, BoxCollider.m_Center |
| 230 | `Terrain Ice` | (group) | - | 8 | - | - |  |
| 231 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 232 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 233 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 234 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 235 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 236 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 237 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 238 | `e2dTerrainBase_MM_Ice` | Assets/Prefab/e2dTerrainBase_MM_Ice.prefab | Terrain | - | - | 0 |  |
| 239 | `Fan` | Assets/Prefab/Fan.prefab | PrefabOverrides | - | yes | - | Fan.targetForce, Fan.verticalRamp, Fan.horizontalRamp, BoxCollider.m_Size, BoxCollider.m_Center |
| 240 | `Bridge` | Assets/Prefab/Bridge.prefab | PrefabOverrides | - | yes | - | Bridge.forceEnd, Bridge.steps, Bridge.stepRopes, Bridge.stepBreakForces, StepParent Transform.m_LocalRotation, EndPoint Transform.m_LocalPosition, EndPoint HingeJoint.m_ConnectedBody (skipped), EndPoint HingeJoint.m_AutoConfigureConnectedAnchor (skipped), EndPoint HingeJoint.m_ConnectedAnchor (skipped) |
