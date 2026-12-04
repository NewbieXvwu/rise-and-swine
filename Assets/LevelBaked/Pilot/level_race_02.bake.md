# Baked level level_race_02

Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakePilot()`.

- Loader: `Assets/Resources/levels/episode_race/level_race_02_loader.prefab`
- Level data: `Assets/BundledAssets/episode_race_levels.unity3d/Level_Race_02_data.bytes`
- Prefab: `Assets/LevelBaked/Pilot/level_race_02.prefab`
- Assets/LevelBaked/Pilot/level_race_02.prefab: 159 records (3 groups, 7 terrain, 5 with overrides), 195 values set, 8 skipped as in the game, 7 terrain assets, 51155 serialized properties and 50 members compared after saving, 0 failures

## Result

Every record and every value the reader built is in the prefab and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).

## Names the level data sets

Grouped by type: where each value went, how many records set it. A value written through a property or into a component the data adds ran code in the bake; BakedLevelLoader's Awake-time caveat applies to every value here.

| Type | Name | Applied as | Records |
|---|---|---|---|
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
| Color | `m_BackGroundColor/a` | field | 1 |
| Color | `m_BackGroundColor/b` | field | 1 |
| Color | `m_BackGroundColor/g` | field | 1 |
| Color | `m_BackGroundColor/r` | field | 1 |
| LevelManager | `m_DessertsCount` | field | 1 |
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
| LevelManager | `m_raceLevel` | field | 1 |
| LevelManager | `m_tutorialBookPagePrefab` | field | 1 |
| PartCount | `m_partTypeCounts/count` | field | 1 |
| PartCount | `m_partTypeCounts/type` | field | 1 |
| Quaternion | `m_LocalRotation/w` | field | 2 |
| Quaternion | `m_LocalRotation/x` | field | 2 |
| Quaternion | `m_LocalRotation/y` | field | 2 |
| Quaternion | `m_LocalRotation/z` | field | 2 |
| TimeChallenge | `m_targetTime` | [LevelDataName] field | 2 |
| Transform | `m_LocalPosition` | engine | 4 |
| Transform | `m_LocalRotation` | engine | 2 |
| Vector2 | `m_cameraLimits/x` | field | 1 |
| Vector2 | `m_cameraLimits/y` | field | 1 |
| Vector2 | `m_controlPoints/x` | field | 1 |
| Vector2 | `m_controlPoints/y` | field | 1 |
| Vector3 | `m_LocalPosition/x` | field | 4 |
| Vector3 | `m_LocalPosition/y` | field | 4 |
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

## Terrain assets

- Record 152: `Assets/LevelBaked/Pilot/level_race_02/terrain_152.asset`: Mesh (2228 vertices), Mesh (1116 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 2048x1 ARGB32
- Record 153: `Assets/LevelBaked/Pilot/level_race_02/terrain_153.asset`: Mesh (2054 vertices), Mesh (2050 vertices), Mesh (1027 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 2048x1 ARGB32
- Record 154: `Assets/LevelBaked/Pilot/level_race_02/terrain_154.asset`: Mesh (200 vertices), Mesh (198 vertices), Mesh (100 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 128x1 ARGB32
- Record 155: `Assets/LevelBaked/Pilot/level_race_02/terrain_155.asset`: Mesh (1186 vertices), Mesh (1184 vertices), Mesh (593 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 1024x1 ARGB32
- Record 156: `Assets/LevelBaked/Pilot/level_race_02/terrain_156.asset`: Mesh (274 vertices), Mesh (270 vertices), Mesh (137 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 157: `Assets/LevelBaked/Pilot/level_race_02/terrain_157.asset`: Mesh (296 vertices), Mesh (294 vertices), Mesh (148 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 256x1 ARGB32
- Record 158: `Assets/LevelBaked/Pilot/level_race_02/terrain_158.asset`: Mesh (1522 vertices), Mesh (1520 vertices), Mesh (761 vertices), Material 'e2d/Curve', Material '_Custom/Unlit_Color_Geometry', Texture2D 1024x1 ARGB32

## Records

In the order the binary loader creates them; `#` is `DynamicObject.LoaderRecord`.

| # | Name | Template | Data | Children | OnDataLoaded | Late colliders | Values set |
|---|---|---|---|---|---|---|---|
| 0 | `CameraSystem` | Assets/Prefab/CameraSystem.prefab | PrefabOverrides | - | yes | - | GameCamera Transform.m_LocalPosition, GameCamera Camera.m_BackGroundColor, GameCamera Camera.orthographic size, GameCamera CameraPreview.m_ObjectHideFlags (skipped), GameCamera CameraPreview.m_PrefabParentObject (skipped), GameCamera CameraPreview.m_PrefabInternal (skipped), GameCamera CameraPreview.m_GameObject (skipped), GameCamera CameraPreview.m_Enabled, GameCamera CameraPreview.m_EditorHideFlags (skipped), GameCamera CameraPreview.m_Script (skipped), GameCamera CameraPreview.m_Name (skipped), GameCamera CameraPreview.m_EditorClassIdentifier (skipped), GameCamera CameraPreview.m_easing, GameCamera CameraPreview.m_controlPoints, GameCamera CameraPreview.m_animationTime, HUDCamera Transform.m_LocalPosition, HUDCamera Camera.orthographic size |
| 1 | `Background_Cave_01_SET 1` | Assets/Resources/environment/background/background_cave_01_set 1.prefab | PrefabOverrides | - | yes | - | FGLayer/Fill1 Transform.m_LocalPosition, FGLayer/Pillars10 Transform.m_LocalPosition, FGLayer/Pillars11 Transform.m_LocalPosition, FGLayer/Pillars12 Transform.m_LocalPosition, FGLayer/Pillars13 Transform.m_LocalPosition, FGLayer/Pillars14 Transform.m_LocalPosition, FGLayer/Pillars15 Transform.m_LocalPosition, FGLayer/Pillars16 Transform.m_LocalPosition, FGLayer/Pillars17 Transform.m_LocalPosition, FGLayer/Pillars18 Transform.m_LocalPosition, FGLayer/Fill1_2 Transform.m_LocalPosition, FGLayer/Pillars10_2 Transform.m_LocalPosition, FGLayer/Pillars11_2 Transform.m_LocalPosition, FGLayer/Pillars12_2 Transform.m_LocalPosition, FGLayer/Pillars13_2 Transform.m_LocalPosition, FGLayer/Pillars14_2 Transform.m_LocalPosition, FGLayer/Pillars15_2 Transform.m_LocalPosition, FGLayer/Pillars16_2 Transform.m_LocalPosition, FGLayer/Pillars17_2 Transform.m_LocalPosition, FGLayer/Pillars18_2 Transform.m_LocalPosition |
| 2 | `LevelStart` | Assets/Prefab/LevelStart.prefab | None | - | - | - |  |
| 3 | `GoalArea_Night` | Assets/Prefab/GoalArea_Night.prefab | None | - | - | - |  |
| 4 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 5 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 6 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 7 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 8 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 9 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 10 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 11 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 12 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 13 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 14 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 15 | `TNT_Box` | Assets/Prefab/TNT_Box.prefab | None | - | - | - |  |
| 16 | `Challenges` | (group) | - | 2 | - | - |  |
| 17 | `TimeChallenge2` | Assets/Prefab/TimeChallenge.prefab | PrefabOverrides | - | yes | - | Transform.m_LocalRotation, Transform.m_LocalPosition, TimeChallenge.m_targetTime |
| 18 | `TimeChallenge` | Assets/Prefab/TimeChallenge.prefab | PrefabOverrides | - | yes | - | Transform.m_LocalRotation, Transform.m_LocalPosition, TimeChallenge.m_targetTime |
| 19 | `DessertPlaces` | (group) | - | 54 | - | - |  |
| 20 | `DessertPlace11` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 21 | `DessertPlace31` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 22 | `DessertPlace21` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 23 | `DessertPlace24` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 24 | `DessertPlace28` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 25 | `DessertPlace03` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 26 | `DessertPlace04` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 27 | `DessertPlace25` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 28 | `DessertPlace06` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 29 | `DessertPlace44` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 30 | `DessertPlace23` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 31 | `DessertPlace33` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 32 | `DessertPlace36` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 33 | `DessertPlace14` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 34 | `DessertPlace27` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 35 | `DessertPlace46` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 36 | `DessertPlace34` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 37 | `DessertPlace10` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 38 | `DessertPlace19` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 39 | `DessertPlace30` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 40 | `DessertPlace48` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 41 | `DessertPlace17` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 42 | `DessertPlace07` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 43 | `DessertPlace16` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 44 | `DessertPlace43` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 45 | `DessertPlace51` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 46 | `DessertPlace26` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 47 | `DessertPlace32` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 48 | `DessertPlace52` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 49 | `DessertPlace13` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 50 | `DessertPlace42` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 51 | `DessertPlace01` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 52 | `DessertPlace09` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 53 | `DessertPlace50` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 54 | `DessertPlace49` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 55 | `DessertPlace47` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 56 | `DessertPlace18` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 57 | `DessertPlace40` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 58 | `DessertPlace54` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 59 | `DessertPlace08` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 60 | `DessertPlace37` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 61 | `DessertPlace05` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 62 | `DessertPlace29` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 63 | `DessertPlace53` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 64 | `DessertPlace35` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 65 | `DessertPlace12` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 66 | `DessertPlace45` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 67 | `DessertPlace41` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 68 | `DessertPlace15` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 69 | `DessertPlace39` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 70 | `DessertPlace38` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 71 | `DessertPlace22` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 72 | `DessertPlace20` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 73 | `DessertPlace02` | Assets/Prefab/DessertPlace.prefab | None | - | - | - |  |
| 74 | `LevelManager` | Assets/Prefab/LevelManager.prefab | PrefabOverrides | - | yes | - | LevelManager.m_Enabled, LevelManager.m_constructionGridRows, LevelManager.m_partTypeCounts, LevelManager.m_cameraOffset, LevelManager.m_cameraLimits, LevelManager.m_constructionOffset, LevelManager.m_previewOffset, LevelManager.m_previewZoomOut, LevelManager.m_previewMoveTime, LevelManager.m_previewWaitTime, LevelManager.m_gridCellPrefab, LevelManager.m_tutorialBookPagePrefab, LevelManager.m_oneStarContraption, LevelManager.m_raceLevel, LevelManager.m_DessertsCount |
| 75 | `Decoration - props - CAVE` | (group) | - | 76 | - | - |  |
| 76 | `Crystal_03` | Assets/Prefab/Crystal_03.prefab | None | - | - | - |  |
| 77 | `Gravel_02` | Assets/Prefab/Gravel_02.prefab | None | - | - | - |  |
| 78 | `Crystal_01` | Assets/Prefab/Crystal_01.prefab | None | - | - | - |  |
| 79 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 80 | `Cave_Mushroom_03` | Assets/Prefab/Cave_Mushroom_03.prefab | None | - | - | - |  |
| 81 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 82 | `Glow_01` | Assets/Prefab/Glow_01.prefab | None | - | - | - |  |
| 83 | `Mushroom_01` | Assets/Prefab/Mushroom_01.prefab | None | - | - | - |  |
| 84 | `Mushroom_03` | Assets/Prefab/Mushroom_03.prefab | None | - | - | - |  |
| 85 | `Cave_Mushroom_02` | Assets/Prefab/Cave_Mushroom_02.prefab | None | - | - | - |  |
| 86 | `Mushroom_01` | Assets/Prefab/Mushroom_01.prefab | None | - | - | - |  |
| 87 | `Rock_02` | Assets/Prefab/Rock_02.prefab | None | - | - | - |  |
| 88 | `Mushroom_01` | Assets/Prefab/Mushroom_01.prefab | None | - | - | - |  |
| 89 | `Mushroom_01` | Assets/Prefab/Mushroom_01.prefab | None | - | - | - |  |
| 90 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 91 | `Cave_Mushroom_02` | Assets/Prefab/Cave_Mushroom_02.prefab | None | - | - | - |  |
| 92 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 93 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 94 | `Cave_Mushroom_03` | Assets/Prefab/Cave_Mushroom_03.prefab | None | - | - | - |  |
| 95 | `Mushroom_03` | Assets/Prefab/Mushroom_03.prefab | None | - | - | - |  |
| 96 | `Rock_02` | Assets/Prefab/Rock_02.prefab | None | - | - | - |  |
| 97 | `Crystal_02` | Assets/Prefab/Crystal_02.prefab | None | - | - | - |  |
| 98 | `Crystal_01` | Assets/Prefab/Crystal_01.prefab | None | - | - | - |  |
| 99 | `Gravel_02` | Assets/Prefab/Gravel_02.prefab | None | - | - | - |  |
| 100 | `Mushroom_01` | Assets/Prefab/Mushroom_01.prefab | None | - | - | - |  |
| 101 | `Cave_Mushroom_01` | Assets/Prefab/Cave_Mushroom_01.prefab | None | - | - | - |  |
| 102 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 103 | `Rock_02` | Assets/Prefab/Rock_02.prefab | None | - | - | - |  |
| 104 | `Cave_Mushroom_02` | Assets/Prefab/Cave_Mushroom_02.prefab | None | - | - | - |  |
| 105 | `Rock_03` | Assets/Prefab/Rock_03.prefab | None | - | - | - |  |
| 106 | `Mushroom_03` | Assets/Prefab/Mushroom_03.prefab | None | - | - | - |  |
| 107 | `Mushroom_03` | Assets/Prefab/Mushroom_03.prefab | None | - | - | - |  |
| 108 | `Cave_Mushroom_02` | Assets/Prefab/Cave_Mushroom_02.prefab | None | - | - | - |  |
| 109 | `Glow_01` | Assets/Prefab/Glow_01.prefab | None | - | - | - |  |
| 110 | `Glow_01` | Assets/Prefab/Glow_01.prefab | None | - | - | - |  |
| 111 | `Crystal_03` | Assets/Prefab/Crystal_03.prefab | None | - | - | - |  |
| 112 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 113 | `Crystal_02` | Assets/Prefab/Crystal_02.prefab | None | - | - | - |  |
| 114 | `Mushroom_03` | Assets/Prefab/Mushroom_03.prefab | None | - | - | - |  |
| 115 | `Gravel_01` | Assets/Prefab/Gravel_01.prefab | None | - | - | - |  |
| 116 | `Rock_02` | Assets/Prefab/Rock_02.prefab | None | - | - | - |  |
| 117 | `Crystal_03` | Assets/Prefab/Crystal_03.prefab | None | - | - | - |  |
| 118 | `Cave_Mushroom_01` | Assets/Prefab/Cave_Mushroom_01.prefab | None | - | - | - |  |
| 119 | `Rock_03` | Assets/Prefab/Rock_03.prefab | None | - | - | - |  |
| 120 | `Glow_01` | Assets/Prefab/Glow_01.prefab | None | - | - | - |  |
| 121 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 122 | `Mushroom_03` | Assets/Prefab/Mushroom_03.prefab | None | - | - | - |  |
| 123 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 124 | `Glow_01` | Assets/Prefab/Glow_01.prefab | None | - | - | - |  |
| 125 | `Crystal_02` | Assets/Prefab/Crystal_02.prefab | None | - | - | - |  |
| 126 | `Mushroom_01` | Assets/Prefab/Mushroom_01.prefab | None | - | - | - |  |
| 127 | `Cave_Mushroom_01` | Assets/Prefab/Cave_Mushroom_01.prefab | None | - | - | - |  |
| 128 | `Rock_03` | Assets/Prefab/Rock_03.prefab | None | - | - | - |  |
| 129 | `Crystal_02` | Assets/Prefab/Crystal_02.prefab | None | - | - | - |  |
| 130 | `Cave_Mushroom_02` | Assets/Prefab/Cave_Mushroom_02.prefab | None | - | - | - |  |
| 131 | `Crystal_02` | Assets/Prefab/Crystal_02.prefab | None | - | - | - |  |
| 132 | `Cave_Mushroom_01` | Assets/Prefab/Cave_Mushroom_01.prefab | None | - | - | - |  |
| 133 | `Crystal_01` | Assets/Prefab/Crystal_01.prefab | None | - | - | - |  |
| 134 | `Crystal_02` | Assets/Prefab/Crystal_02.prefab | None | - | - | - |  |
| 135 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 136 | `Crystal_03` | Assets/Prefab/Crystal_03.prefab | None | - | - | - |  |
| 137 | `Gravel_01` | Assets/Prefab/Gravel_01.prefab | None | - | - | - |  |
| 138 | `Cave_Mushroom_03` | Assets/Prefab/Cave_Mushroom_03.prefab | None | - | - | - |  |
| 139 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 140 | `Glow_01` | Assets/Prefab/Glow_01.prefab | None | - | - | - |  |
| 141 | `Mushroom_03` | Assets/Prefab/Mushroom_03.prefab | None | - | - | - |  |
| 142 | `Rock_03` | Assets/Prefab/Rock_03.prefab | None | - | - | - |  |
| 143 | `Gravel_01` | Assets/Prefab/Gravel_01.prefab | None | - | - | - |  |
| 144 | `Mushroom_02` | Assets/Prefab/Mushroom_02.prefab | None | - | - | - |  |
| 145 | `Gravel_03` | Assets/Prefab/Gravel_03.prefab | None | - | - | - |  |
| 146 | `Rock_02` | Assets/Prefab/Rock_02.prefab | None | - | - | - |  |
| 147 | `Crystal_03` | Assets/Prefab/Crystal_03.prefab | None | - | - | - |  |
| 148 | `Mushroom_01` | Assets/Prefab/Mushroom_01.prefab | None | - | - | - |  |
| 149 | `Cave_Mushroom_03` | Assets/Prefab/Cave_Mushroom_03.prefab | None | - | - | - |  |
| 150 | `Rock_02` | Assets/Prefab/Rock_02.prefab | None | - | - | - |  |
| 151 | `Crystal_03` | Assets/Prefab/Crystal_03.prefab | None | - | - | - |  |
| 152 | `e2dTerrainDark` | Assets/Prefab/e2dTerrainDark.prefab | Terrain | - | - | - |  |
| 153 | `e2dTerrainBase_04` | Assets/Prefab/e2dTerrainBase_04.prefab | Terrain | - | - | 0 |  |
| 154 | `e2dTerrainBase_04` | Assets/Prefab/e2dTerrainBase_04.prefab | Terrain | - | - | 0 |  |
| 155 | `e2dTerrainBase_04` | Assets/Prefab/e2dTerrainBase_04.prefab | Terrain | - | - | 0 |  |
| 156 | `e2dTerrainBase_04` | Assets/Prefab/e2dTerrainBase_04.prefab | Terrain | - | - | 0 |  |
| 157 | `e2dTerrainBase_04` | Assets/Prefab/e2dTerrainBase_04.prefab | Terrain | - | - | 0 |  |
| 158 | `e2dTerrainBase_04` | Assets/Prefab/e2dTerrainBase_04.prefab | Terrain | - | - | 0 |  |
