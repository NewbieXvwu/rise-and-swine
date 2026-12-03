# Agent Note: 恢复地形 MeshCollider 的 BVH33 烘焙选项（m_CookingOptions = 14）

Status: implemented

## Problem

PR #15（`5454342e` 用 Unity 6.7 重新序列化全部资源）把 17 个 `Assets/Prefab/e2dTerrain*.prefab`、`Assets/Prefab/ConstructionGrid.prefab` 与 `Assets/Scene/Scenes/UI/MainMenu.unity` 里的 21 个 `MeshCollider` 组件的 `m_CookingOptions` 从 `14` 改成了 `30`（多出了第 4 位 `UseFastMidphase = 16`；907 个 `Assets/Mesh/*.asset` 也顺带写了 `m_CookingOptions: 30`，但它们的 prebake 标志全是 0）。

对照原版和社区移植源码确认了两件事：
- **原版行为与历史工程配置**：已测 Android 原版 2.3.6（`libunity.so` 为 Unity 2017.4.26f1 / PhysX 3.3.3）只支持 BVH33 R-Tree；原版 iOS 二进制的原生 PhysX 版本与两平台原包准确的序列化烘焙标志位未直接实测。社区 2020 移植版及本项目原初导入 `3e40d923`（Unity 2018.4 / PhysX 3.4）的 `MeshColliderCookingOptions` 枚举仅包含 `InflateConvexMesh(1) | CookForFasterSimulation(2) | EnableMeshCleaning(4) | WeldColocatedVertices(8)`，默认即 `14`。`UseFastMidphase(16)`（PhysX 4.1 的 `eBVH34`）直到 Unity 2019.3 才引入。
- **实测回归**：用同一份代码分别在 `30` 与 `14` 下跑全量 `Strict`（120 步）和 26 份蓝图的 50 种子 1000 步统计：
  - `Strict` 607 份有效蓝图里有 **239** 份哈希改变；隔离测试证明 239 份变化 **100%** 来自 17 个 `e2dTerrain*.prefab`，`ConstructionGrid.prefab` / `MainMenu.unity` / `Assets/Mesh/*.asset` 为 0 差异。
  - 26 份统计蓝图里有 **7** 份超出容差，出现剧烈翻转：`episode_6/episode_6_level_34/one-star` 从 `0/50` 变成 `50/50`，`three-star` 从 `45/50` 变成 `0/50`，`episode_3/level_39/one-star` 从 `45/50` 变成 `0/50`，`episode_1/test26/three-star` 从 `0/50` 变成 `15/50`，`episode_6/episode_6_level_33/three-star` 从 `0/50` 变成 `16/50`，`episode_6/episode_6_level_36/one-star` 从 `33/50` 变成 `19/50`，`episode_6/episode_6_level_30/one-star` 从 `1/50` 变成 `20/50`（后者含 Rocket 计时依赖）。

直接把预制体改回 `14` 在 Unity 6000.7 上会暴露一个隐藏问题：`e2dTerrainBase.prefab` 等 17 个预制体的 `_collider/MeshCollider` 序列化的是 `m_Mesh: {fileID: 0}`。`LevelLoader.ReadPrefabInstance` 直接 `Instantiate` 激活的预制体时，`e2dTerrain.OnEnable()` 先调用 `RebuildAllMaterials()` → `e2dTerrainMesh.EnsureMeshColliderExists`，给 `_collider` 赋上一个 0 顶点的 `new Mesh()`；紧接着一行后的 `RebuildAllMeshes()` 和稍后的 `LevelLoader.ReadTerrain()` 会替换或销毁它。开启 `UseFastMidphase`（30）时 PhysX 4 静默吞掉了这个 0 顶点网格；切回 BVH33（14）后 Unity 在整个 `Strict` 期间打印了 **4,926** 条 `[Error] This Mesh Collider is attached to GameObject at path '.../_collider' ... but the mesh doesn't have any vertices.`，直接触发 `LogAssert` 失败。

同轮还核实了 `TimeManager.asset` 的固定步长：当前序列化为有理数 `2822399 / 141120000`，运行时 `PhysicsReplay` 读出的 `Time.fixedDeltaTime` 是 `0.019999992102384567`（IEEE 754 `0x3CA3D706`），比原版 `0.02f`（`0x3CA3D70A`）少 4 个 ulp（约 7.451 ns/步），已在 [精确固定步长提案](../../proposed/bug-fix/2026-11-30-exact-fixed-timestep.md) 中单独跟踪，本 PR 不混改步长。

## Decision

- **恢复 `m_CookingOptions: 14`**：将 17 个 `Assets/Prefab/e2dTerrain*.prefab`、`Assets/Prefab/ConstructionGrid.prefab` 和 `Assets/Scene/Scenes/UI/MainMenu.unity` 中全部 21 个 `MeshCollider` 的 `m_CookingOptions` 从 `30` 改回 `14`。`Assets/Mesh/*.asset`（907 个网格资源的 `m_CookingOptions: 30` 与 `PreBake*CollisionMesh: 0`）仅是 Unity 6 网格资产默认字段且不影响 `MeshCollider`，不无谓改动 907 个文件。
- **不改第三方 `e2dTerrain*.cs`，激活前禁用空碰撞体、并在运行时与场景加载后清除 `UseFastMidphase`**：
  - 按仓库规则不修改 `e2dTerrain` 第三方代码。在 `LevelLoader.ReadPrefabInstance` 实例化带 `e2dTerrain` 的预制体时，先放到临时失活父物体 `LevelLoaderInactiveRoot` 下，清掉所有现有 `MeshCollider` 的 `UseFastMidphase` 并将 `sharedMesh == null` 的启用碰撞体先设为 `enabled = false`（保持 `sharedMesh == null`，不分配任何占位 `Mesh`，也不向 PhysX 注册临时形状或包围盒）；再 `SetParent(null, false)` 到场景根触发完整的 `OnEnable()`（`RebuildAllMaterials` → `RebuildAllMeshes`），紧接着调用 `TerrainColliderCooking.Apply` 清除激活期间由 `e2dTerrainMesh.AddComponent<MeshCollider>()` 动态创建碰撞体的 `UseFastMidphase`。待父子、变换、材质及 `ReadData`/`CreateCollider` 全部赋值完成后，再次执行 `TerrainColliderCooking.Apply`，仅对依然存活且 `sharedMesh.vertexCount > 0` 的碰撞体恢复 `enabled = true`。
  - 另通过 `TerrainColliderCooking`（含 `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]` 挂载 `SceneManager.sceneLoaded`）覆盖主菜单等直接从场景加载的 `e2dTerrain` 与未经过 `CreateCollider` 的运行时生成碰撞体。
- **加多层防回退守卫**：
  - `tools/namecheck/YamlChecks.cs`（及 `SelfTest.cs`）通过 YAML 解析检查所有 `.prefab` 与 `.unity` 中的 `MeshCollider` 以及 `PrefabInstance.m_Modification.m_Modifications` 里对 `m_CookingOptions` 的覆盖，要求为 `14`。
  - `Assets/Tests/NameGuards/MeshColliderCookingOptionsTests.cs` 在 EditMode 中检查全部预制体资产；`Assets/Tests/LevelData/TerrainColliderCookingTests.cs` 覆盖无序列化 `MeshCollider` 的动态路径（`e2dTerrainDark_02.prefab`）与先禁用后激活的零报错行为。
- **重录基线与记录说明**：合入 #209（暗关光照触发器初始化）并变基至 `origin/main` 后重录 `osxeditor-arm64.strict.json`（相对 `origin/main` 共 239 条哈希改变，仅 `episode_6_level_5/three-star` 与 `episode_6_level_30/*` 4 条相比变基前变化，且去占位网格与占位方案逐条一致）；`osxeditor-arm64.statistical.json` 保留相对 `origin/main` 的 `episode_6/episode_6_level_34/{one-star,three-star}` 与 `episode_6/episode_6_level_36/{one-star,three-star}` 更新，`episode_6/episode_6_level_5/three-star`（`47/50`，实测 `43/50～49/50` 均在容差内）与 `episode_6/episode_6_level_30/one-star`（沿用 #209 的 `28/50`；因 #220 尚无 #223 的 `Time.timeScale=0` 加载与音频墙钟隔离，该含 Rocket 计时关卡在未分批下于 `0/50～35/50` 之间波动，留待栈上的 #223 固定时钟后重录确定性基线）。Linux AMD EPYC 7763 与 Intel Xeon 6975P-C 严格基线需在变基提交上从 `linux-unity.yml` 产物重录。`.github/scripts/unity-linux.sh` 已加强失败提示（明确写出可由上传的 `physics-replay-linuxeditor-x64` 产物 re-record）；同时更新 `docs/research/physics-vs-original.md`。

## Alternatives considered

- **放置临时占位网格在物理场景中提前注册形状** — 之前在失活期先赋一个 1 三角形临时网格再激活，虽无报错，但会在 `OnEnable` 瞬时向默认场景或激活路径生成临时几何与 bounds 并多一次网格对象创建。改为激活期间仅置 `enabled = false`、`sharedMesh` 保持 `null`（实际网格与变换就位后再启用），完全避免多余形状与分配。
- **直接改 `e2dTerrainMesh.EnsureMeshColliderExists`** — 改动只有几行，但 `e2dTerrain*.cs` 是第三方代码，仓库规则禁止编辑第三方脚本。
- **保留 `m_CookingOptions: 30`** — 省去 239 个严格基线与 `LevelLoader` 改动，但会让 7 个以上关卡在统计测试容差外大幅偏离原版地形碰撞体验。
- **把一个虚拟网格资产序列化进 17 个预制体的 `_collider.m_Mesh`** — 能阻止 `sharedMesh == null` 分支，但 `e2dTerrainColliderMesh.DestroyMesh` 在曲线点数 `< 2` 或自交时会对 `sharedMesh` 调用 `DestroyImmediate`，若引向持久化资产会报销毁资产错误；且会污染预制体引用。
- **在 `PhysicsReplay` 测试里用 `LogAssert.ignoreFailingMessages` 忽略该报错** — 掩盖真实播放器日志里的 4,926 条红字错误，玩家与冒烟测试同样会报错。

## Consequences

- `Strict` 全部 698 条用例和 `PlayMode` 零空网格报错，地形烘焙选项与 Unity 2018.4 / PhysX 3.4 及已实测的 Android 原版 PhysX 3.3.3 BVH33 对齐。
- `tools/namecheck`（含 `.prefab`、`.unity` 与 `PrefabInstance` 覆盖检查）、`MeshColliderCookingOptionsTests` 与 `TerrainColliderCookingTests` 覆盖资产和运行时动态创建路径，阻止再把 `UseFastMidphase` 带回地形碰撞体。
- `Assets/Prefab/*.prefab`（18 个）与 `Assets/Scene/Scenes/UI/MainMenu.unity` 的 `m_CookingOptions` 采用了最小化定点 YAML 修改（并在 PR 中明确说明）。

## Verification

- `python3 -I tools/check.py --base origin/main`
- `~/.dotnet/dotnet tools/namecheck/bin/Release/net8.0/NameCheck.dll --root . --self-test`
- `unity test "$PWD" --mode EditMode`（覆盖 `MeshColliderCookingOptionsTests` 与更新基线后的 `PhysicsReplayTests.Strict`）
- `unity test "$PWD" --mode EditMode --filter 'PhysicsReplayTests\.Statistical'`
- `unity test "$PWD" --mode PlayMode`
