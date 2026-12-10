# Agent Note: 烘焙关卡进 player：先随 loader 发货再按 episode 切换，bundle 留到定义资产那一步

Status: proposed

## Problem

I3（模组架构里程碑 4，见[关卡烘焙试点](../../implemented/architecture/2026-12-04-level-baker-pilot.md)）已经把 277 关全部烘焙进 `Assets/LevelBaked/`，#278 证明每一关从烘焙 prefab 加载与从 `.bytes` 加载在 Editor 里逐字节相同（加载后的场景快照、PhysX 快照、607 条严格回放和完整物理轨迹）。下面三件事曾是"删掉 `ObjectDeserializer` 和 `.bytes`"之前的障碍，后来都已解决，第 (d) 步也删掉了这两者（[删掉二进制关卡路径](../../implemented/architecture/2026-12-10-delete-binary-level-path.md)）；本节保留为当时的记录：

1. **player 加载不了烘焙关卡。** loader 的 `m_bakedLevel` 是 `BundleDataObject`，烘焙器写进去的是项目路径（`Assets/LevelBaked/episode_1/level_05.prefab`），只有 `BakedLevelLoader.LoadAsset` 的 Editor 分支能用 `AssetDatabase` 加载；player 走 `BundleDataObject.LoadValue`，在已加载的 bundle 里按名字找不到，记一条错误后改读 `.bytes`。所以今天把任何发货 loader 切到 `Baked`，player 里只是多一条错误。
2. **切换要在 player 里证明。** #278 的证据全部来自 Editor；player 的加载路径（Resources、bundle、IL2CPP）没有被比较过。
3. **暗关的灯池顺序没有定义。** `PointLightContainer.UpdateMeshes` 按 `FindObjectsByType<PointLightSource>()` 的顺序建灯池、合成蒙皮网格并逐个调 `PointLightSource.Init`。Unity 6.7 的这个查询不排序，返回顺序随进程此前分配过的对象变（与[恢复动态对象的原版顺序](../../implemented/bug-fix/2026-11-30-deterministic-dynamic-object-order.md)里 `DynamicObject` 的问题同源）。#278 实测两次二进制加载之间每轮约 15 个暗关的灯池顺序不同，烘焙运行也只差在这一类；快照只好把灯池当集合比。截图对比在暗关上因此多一类噪声，而原版（2017.4）的顺序是确定的。

今天的 bundle 与关卡资产（`main`，实测）：

- `CreateAssetBundles.Build` 用 `BuildPipeline.BuildAssetBundles`（LZ4，见[资源包改用 LZ4](../../implemented/architecture/2026-12-01-lz4-asset-bundles.md)）按 `.meta` 的 `assetBundleName` 建 11 个包；`ReleaseBuildSteps.StageAssetBundles` 把它们改名复制到 `StreamingAssets/AssetBundles/`，manifest 只交给 `BuildPlayerOptions.assetBundleManifestPath`，不进 player。
- 9 个关卡包只装 `*_data.bytes`，主线 6 个另有本 episode 的环境音、漫画和音乐（例如 `episode_1_levels`：45 关数据加 `ambient_jungle.ogg`、`AmbientJungle.prefab`、两张漫画）；竞速和两个沙盒包只有关卡数据。
- 运行时 `Bundle`（`Assets/Prefab/Bundle.prefab` 列出 11 个包 ID）不读 manifest、没有依赖加载：`Loader.LoadLevelAsync` 先 `GameManager.CurrentLevelLoader()`（`Resources.Load` loader prefab）拿到 `LevelLoader.AssetBundleName`，再 `LoadFromFileAsync` 这个包并等它加载完，然后加载 `LevelStub` 场景；回到主菜单或 episode 选择时，所有 `Episode*` 包 `Unload(true)`。
- 277 个 loader 在 `Assets/Resources/levels/<episode>/`。按资产 GUID 统计，`m_prefabs` 直接引用 376 个 prefab（模板）；`m_references` 引用 71 个 prefab（其中 68 个不在 `m_prefabs` 里，例如 E6 第 9 关的 `GridCell`，教程页 `Page*`，都是关卡数据设置的对象引用，烘焙产物原样保留这些引用）、34 张地形纹理和 608 个蓝图 `Assets/TextAsset/*_contraption.bytes`。两张表合起来 444 个 prefab（433 个在 `Assets/Prefab/`，11 个是 `Resources/environment/background/` 里的背景），连同它们的传递依赖都随 Resources 进 player 的 `resources.assets`。444 个里 72 个也被关卡以外的内容引用（`TutorialBook.prefab` 的 63 页教程、`GameData.asset` 的 8 个零件、`ConstructionUI` 的 `GridCell` 等）。下文说"模板"时指 `m_prefabs`，说到 bundle 的重复和终态时两张表都算。

## Proposal

### 一、放置：loader 直接引用烘焙关卡，烘焙产物随 loader 进 player

- `LevelLoader` 的 `m_bakedLevel` 从 `BundleDataObject` 换成对烘焙 prefab 上 `BakedLevel` 组件的直接引用（序列化字段，只由烘焙器写）。烘焙 prefab、它的地形段 `TextAsset` 和它引用的模板与资产都在 loader 的依赖里，`Resources.Load(loader)` 一并加载；这些模板和资产今天已经因为 `m_prefabs`、`m_references` 在这份依赖里，所以不多出任何副本。
- `BakedLevelLoader.LoadAsset` 的 Editor 分支（`AssetDatabase.LoadAssetAtPath`）删掉：Editor、Editor 回放和 player 走同一条引用，"Editor 里能加载、player 里回退"这一类差别不再存在。`BakedLevelLoader.Validate` 已经核对 `BakedLevel.SceneName` 等于 loader 的场景名，指错关卡的引用在建对象之前被拒。
- `Assets/LevelBaked/` 不设 `assetBundleName`。一条 EditMode 名字守护（`Assets/Tests/NameGuards/`，经 `AssetDatabase` 读资产，不跑游戏代码）检查：每个 loader 都引用了自己场景的烘焙关卡；`Assets/LevelBaked/` 下没有资产属于任何 bundle（属于 bundle 的话，bundle 构建会把模板复制进去，见"体积"）。
- 烘焙器 `SetBakedLevelReference` 写对象引用；`LevelBaker.BakeAll()` 重烘时照写，结果就是发货要的引用。[I2 资源 ID](2026-12-05-resource-ids.md) 里"I2-7 的全量重烘要排在把 `m_bakedLevel` 改成 bundle 名之前，否则会被写回项目路径"那条先后约束随之消失。
- 字段类型和名字变了（loader prefab 的 Unity YAML，名字是数据第 6 类）：不加 `[FormerlySerializedAs]`，旧值是项目路径，player 本来用不了；277 个 loader 由同一次 `BakeAll` 重写，全量重烘比对（`tools/ci/affected.py level-bake`）保证没有漏写。这一步按 `CLAUDE.md` 由主代理批准、另一家模型评审。
- `.bytes` 路径一个字节不变：`m_data` 仍指向 episode 包里的 `*_data.bytes`，`m_dataSource` 仍默认 `Bytes`。
- 实现（第 2 步，#367）：字段名仍是 `m_bakedLevel`，类型改为 `BakedLevel`，旧的 `BundleDataObject` 值读不进来就是空引用，由 `BakeAll` 全部重写，277 个 loader 的 diff 只有这一个字段。`LevelLoader.LoadBakedLevel` 直接用它，空引用记错误后回退 `.bytes`（与以前"加载不到"相同；第 (d) 步删掉 `.bytes` 之后改为记错误、什么都不加载，`LevelBakeTests.RejectedLevelLoadsNothing` 钉住）；`BakedLevelLoader.LoadAsset` 整个删掉，回放的 `Require` 也改查引用。名字守护是 `Assets/Tests/NameGuards/BakedLevelReferenceTests.cs`：每个 loader 引用 `Assets/LevelBaked/` 下某个 prefab 根上的 `BakedLevel`，其 `m_sceneName` 等于 loader 的；`Assets/LevelBaked/` 下没有资产设了 `assetBundleName`，任何 bundle 的资产及其传递依赖都不落在 `Assets/LevelBaked/`（构建会把被引用的资产隐式复制进包，所以光查 `assetBundleName` 不够）；另加一条：烘焙关卡在 `Assets/LevelBaked/` 以外的每个依赖（脚本除外）都已是 loader 的 `m_prefabs`/`m_references` 的传递依赖，即这条引用只给 player 带来本关自己的烘焙文件，不带新的模板或资产（`BakedLevelsReferOnlyToWhatTheirLoadersKeep`）。第 (d) 步删掉这两张表后它没有可比的对象，换成 `BakedLevelsReferToNothingABundleCarries`：烘焙关卡不引用别关的烘焙文件，也不引用任何 bundle 携带的资产（bundle 的资产及其传递依赖），否则同一份资产在 player 和 bundle 里各有一份、运行时是两个对象。换的时候按 GUID 离线走了一遍依赖：277 关与 bundle 内容零交集。
- 现有的 `BakedLevelChecks.CheckSerializedSwitchSelectsBaked`（`LevelBakeTests.SerializedSwitchSelectsBaked`）复制 `episode_6_level_24_loader.prefab`，并要求副本一开始是 `Bytes`；E6 切换之后这条前提不成立，测试会失败。引用迁移时一并改它：测试自己在临时副本上先写入 `Bytes` 作为起始值，再写 `Baked`、保存、重新导入，核对选源和新的对象引用能加载并通过 `Validate`，不依赖发货 loader 当前的值。

### 二、体积与内存

- 过渡期（`.bytes` 还在）player 同时带两份关卡数据。试点在 bundle 里实测过烘焙数据的大小：9 个关卡包不压缩时烘焙版 50.15 MB、`.bytes` 版 41.78 MB，两者都含约 17.7 MB 的漫画和音频，所以烘焙数据约 32.5 MB（序列化后的表与带覆盖对象约 12 MB，地形段 20.6 MB 与 `.bytes` 里的地形部分相同）。它进 `resources.assets`，发布构建没有 `BuildOptions.CompressWithLz4`，所以 `.app` 解压后约 +32 MB；ZIP 下载的增量按 LZ4 的比例估计在 +12 MB 上下。这两个数是估算，实现时以 macOS Release 和 Linux 每日构建（Windows、Android、Web）的产物大小为准写回本篇。
- 实测（#367，2026-12-08，同一个 `main` 提交 `fbe0b1b6c` 与本分支各构建一次，MB 为 10^6 字节）：asset bundle 不变（输入集合的 bundle key 与 `main` 相同，`NoBakedLevelIsInAnAssetBundle` 守着）；增量全在 `resources.assets`，macOS、Linux x64、Windows x64 都是 17.25 → 48.46 MB（+31.2 MB），`resources.assets.resS` 不变。解压后的 player：macOS `.app` 473.2 → 506.6 MB，Linux 533.7 → 567.1 MB，Windows 440.5 → 473.9 MB，都是 +33.4 MB。下载（CI 产物压缩包）：macOS 148.6 → 160.9 MB，Linux 163.5 → 175.9 MB，Windows 143.3 → 155.7 MB，Web 125.5 → 137.4 MB，都是 +12 MB 上下，与上面的估算一致。Android 的 CI 产物（zip 里只有 APK）：133.2 → 147.1 MB（+13.9 MB）。这次分支构建第一次在 Gradle 解析 `com.android.application` 插件时失败（CI 网络，与本改动无关），重跑后成功，数字取自重跑。
- 删掉 `.bytes` 之后（I3 的第 (d) 步），关卡包只剩漫画和音频，竞速和两个沙盒包变空；相对今天，player 多出烘焙数据减去 `.bytes`，安装体积约 +20 MB，下载接近不变。
- Web 上 Resources 属于首次下载的数据，关卡不再按 episode 延迟下载；漫画和音频仍在 episode 包里按需加载。
- 内存：`Resources.Load(loader)` 多加载这一关的烘焙 prefab 和地形段（最大的地形段 `episode_6_level_ii` 588 KB），离开关卡后随场景切换时 Unity 自己的 `UnloadUnusedAssets` 释放；模板的加载与今天相同。`.bytes` 路径读完 `TextAsset` 立刻 `Resources.UnloadAsset`，烘焙路径的地形段被 prefab 引用着，不单独卸。

### 三、player 里的证明（在 macOS CI runner 上，不在维护者的 Mac 上打开任何 player）

> 第 (d) 步之后（[删掉二进制关卡路径](../../implemented/architecture/2026-12-10-delete-binary-level-path.md)）：本节的两源检查整套删掉了，只剩一个数据源，没有第二条路径可比。`level_source_replay`、`compare_macos_players.py level-source`、`CompleteLevelSourceCheck`、`LevelSceneSnapshot` 都已删除；`LoadedDataSource`、`ActiveDataSource` 和 `m_dataSource` 随 `LevelLoader.DataSource` 一起删掉，回放和 SimHost 改为要求 `LevelLoader.Loaded`。下面记的是切换期间的做法和证据。

- `PhysicsTrace` 已在 `UNITY_EDITOR || RS_PLAYER_REPLAY` 下编译，但今天只在 `Attempt.Step` 的第一步写快照，而 attempt 只在关卡有蓝图时创建：没有蓝图的项记为 `missing`，player 里也拿不到借用蓝图（`PhysicsReplay` 用 `AssetDatabase` 读它，player 分支是 `null`）。所以两份报告可以完全相同、`LoadedDataSource` 也都对，而沙盒在两边都没有一份物理快照。改法：关卡加载完、进入蓝图分支之前，每个关卡都写一份加载后的 PhysX 快照（每个刚体、碰撞体、关节的全部参数），与第一步的快照分开存；比较时任何一边缺这份快照就算失败。暗沙盒（`episode_6_dark sandbox`）另外要有一份 player 能读的借用蓝图并跑进 `Running`，覆盖它的绳子和星星箱：Editor 导出批次计划（`PHYSICS_REPLAY_EXPORT_PLAN`）时把借用蓝图的文本写进计划，player 从文本建 `TextAsset` 交给 `WPFPrefs.LoadContraptionDataset`。`LevelSceneSnapshot` 依赖 `SerializedObject`，只能留在 Editor，player 里没有场景快照。今天的关卡来源检查整个只在 Editor：`RunBatch` 里的场景快照与 `LevelSourceComparison` 都在 `#if UNITY_EDITOR` 下，回放 player 遇到带 `levelSource` 的批次直接报错（2026-12-06，#278 让 player 编不过之后）；把检查搬进 player 时要连这些一起放开。
- `tools/physics-replay/compare_macos_players.py` 加一个两源模式：同一个 IL2CPP 回放 player 把选定关卡各跑两遍，每遍在新进程里，用 loader 副本上序列化的 `m_dataSource` 选 `Bytes` 或 `Baked`（与 Editor 测试的做法相同），记下每项的哈希、步数、结果、`LevelLoader.LoadedDataSource`、加载后的 PhysX 快照和第一步的快照。两遍逐项、逐字节相同，每个关卡两边都有加载后的快照，`LoadedDataSource` 等于要测的那个，player 日志里没有 "did not load its baked level" 或 "stopped loading" 才算通过。比的是同一个 player 里的两条路径，不拿 player 去比 Editor 的基线：player 与 Editor 的哈希是否相同是另一项测量，`compare_macos_players.py` 把它当结果而不是门槛。
- 每个 attempt 都断言 `LoadedDataSource` 等于 loader 序列化的数据源（Editor 的 `Strict` 和 player 回放都加），回退到 `.bytes` 不会被当成通过。第 (d) 步后没有回退，断言换成 `LevelLoader.Loaded`。
- 实现（第 3 步，`feat/player-level-source-check`，#388）：
  - 比较放在 C# 里，Python 只编排。Editor 测试和 player 用同一个 `PhysicsReplay.CompleteLevelSourceCheck`（原来在 `#if UNITY_EDITOR` 下，现在随 `RS_PLAYER_REPLAY` 编进回放 player），player 在计划的最后一批结束时调用它，Editor 测试在最后一批之后调用。这样两边的判据只有一份；`compare_macos_players.py level-source` 负责导出计划（`MacReplayBuild.ExportLevelSourcePlan`，只列 loader、排时钟，不回放）、逐批起新进程、扫 player 日志里的 "did not load its baked level" / "stopped loading its baked level"，再把表格写进作业摘要。
  - 加载后的快照：带 `levelSource` 的批次里，每关第一次加载后都写 `<level>.scene.txt`。Editor 里是 `LevelSceneSnapshot` 加 `PhysicsTrace` 快照，player 里只有后者，也就只覆盖 PhysX 看得到的状态：每个刚体、碰撞体的参数，关节的通用参数，以及铰链、弹簧（`SpringJoint` 的弹力、阻尼、距离区间、容差，GPT 审 #388 时补上）和可配置关节各自的参数；不进 PhysX 的组件状态（脚本字段、渲染、音频）player 看不到，只能靠 Editor 的场景快照。比较按计划里的 loader 列关卡，不按结果行列，所以没有蓝图的关卡（沙盒）也必须两边都有这份文件，缺一边就算失败。
  - `LoadedDataSource`：`InstantiateLoader` 对每次实例化 loader（包括 `Strict`、统计层和重载）都要求 `LoadedDataSource` 等于要测的来源，没指定来源时等于 loader 自己选的（`ActiveDataSource`）。另外每关每遍记一条 `LevelLoad`，表格里写出两遍各从哪里加载，少一条也算失败。
  - 借用蓝图：计划里每个没有自己蓝图的关卡（全部沙盒和 `episode_mm`，不只暗沙盒）都回放它。计划里存它的字节（Base64，`BorrowedBlueprintData`），Editor 和 player 都在第一次需要时用 `new TextAsset(bytes)` 建一个，批次结束销毁。Editor 不再走 `AssetDatabase`，两边回放的是同一份字节。
  - 计划的 `record` 为真，player 不和 Editor 基线比，"Baseline" 一列写 "not compared"。
  - 顺带修正：第二遍的键和文件前缀原来只在 `Baked` 时加 `baked:`，`BytesLevelsMatchBytes`（第二遍也是 `Bytes`）两遍的键会撞在一起、文件互相覆盖；现在按"是不是第二遍"加前缀。
  - 工作流：`macOS Release` 加了 `level_source_replay`（与另外两种回放互斥）和 `level_source_levels`（默认试点六关加 E1）。只建 IL2CPP 一个 player，作业超时 150 分钟。
  - 实测（2026-12-08，#388）：试点六关加 E1 共 51 关，IL2CPP 回放 player 跑 14 批，每批一个新进程（[48031948698](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/48031948698)）：51 关的加载快照、125 条蓝图（哈希、步数、结果、完整物理轨迹）两遍逐字节相同，另有 11 行两边都没有蓝图；暗沙盒的借用蓝图在两边都跑进了 `Running`、跑满 120 步；player 日志里没有烘焙关卡回退。反证：在临时分支上把 `episode_1/level_05` 烘焙 prefab 里一个 TNT 箱的 x 从 37.219105 改成 37.3（不提交、分支已删），只跑这一关（[48032090327](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/48032090327)）。第二批退出码 1，步骤失败，表格列出三处差别：加载快照、one-star 和 three-star 轨迹都在这个 TNT 箱上分开（`4214e05d` 对 `42153333`）。
  - GPT 审 #388 后补了弹簧和可配置关节的参数，同一检查在修正后的 head 上重跑仍通过（[48059568290](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/48059568290)，51 关、187 行全部相同）。第二个反证只改弹簧参数：临时分支在暗沙盒烘焙 prefab 里给 `FloatingStarBox01` 的 `SpringJoint` 加一条覆盖，`m_Spring` 从 100 改成 101（不提交、分支已删），只跑暗沙盒（[48059524645](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/48059524645)，第一次因为 GitHub 没有 macOS runner 被取消，第 2 次尝试）。第二批退出码 1：加载快照在这行 `SpringJoint` 上分开（`spring=42c80000` 对 101），借用蓝图的哈希也不同。

### 四、按 episode 切换

- 切换单位就是关卡包：E1（`episode_1` 与 `episode_1_cave`，45 关）、E2、E3、E4（各 45）、E5（30）、竞速（8）、E6（45，含 15 个暗关，排在灯池排序之后）、沙盒（14：四个 `*_sandbox` 与 `episode_mm`，排最后：没有自己的蓝图，证据是加载后的场景与 PhysX 快照，暗沙盒另有一份借用蓝图的回放，见第三节）。
- 一个 PR 切一个单位，只改那一组 loader 的 `m_dataSource: 1`，由烘焙器的 Editor 方法用 Unity 的序列化写，不手改 YAML。烘焙器只写 `m_bakedLevel`（`LevelBaker.SetBakedLevelReference`），不动 `m_dataSource`，所以 `BakeAll` 不会把切过去的 loader 改回 `Bytes`；换成对象引用时保持这一点，并用测试钉住。回退就是把这一组改回 `0`。
- 每个切换 PR 的证据：
  1. Editor `PhysicsReplayTests.Strict` 与 `osxeditor-arm64.strict.json` 完全一致，基线文件不改。切换之后 `Strict` 自己就从烘焙 prefab 加载这一组，基线来自二进制路径，所以"基线不变"就是"烘焙与二进制回放相同"。Linux 每日构建按各 CPU 的基线比较，同样不改。
  2. Editor `PhysicsReplayTests.BakedLevelsMatchBytes`（#278）过滤到这一组：场景快照、PhysX 快照、回放和物理轨迹逐字节相同。切换改了 loader prefab，`affected.py level-parity` 本来就会选中它。
  3. player 两源模式（上一节）跑这一组，通过。
  4. 截图：`tools/screenshots/capture.py --editor` 用 `LevelLoader.EditorDataSourceOverride` 各拍一遍二进制和烘焙，再拍至少四遍二进制作噪声；烘焙与二进制之间每个不同的像素都必须落在噪声掩码里（试点笔记的截图门槛），即 `compare.py --noise-runs`（第 4 步，见[截图对比](../../implemented/testing/2026-11-30-screenshot-comparison.md)）。只拍一遍噪声不够：实测噪声落在固定的一组位置上、每次随机取状态，一次噪声运行时章节选择最多 698 个像素留在掩码外，四次时 45 个；有像素落在掩码外就再加一次噪声运行重比，真实差别每次都在。暗关（E6 的 15 个和暗沙盒）的遮罩按真实时钟闪烁，掩码占画面 7–31%，超过 2% 的上限，有差别的一对要人看；E6 和沙盒切换之前最好先让截图工具固定这个时钟。Editor 和 player 现在走同一条加载路径，player 的证据由第 3 条给出，截图只在 Editor 里拍。
  5. Play 模式冒烟测试照常。
  6. 只在 E1：同一 Editor 里二进制与烘焙各跑一遍 1000 步的严格回放（`PHYSICS_REPLAY_STEPS=1000`），结果逐项相同；已知的例外只有[动态对象顺序](../../implemented/bug-fix/2026-11-30-deterministic-dynamic-object-order.md)里记的真实时钟音效（`AudioManager.CheckRepeatLimit` 按真实时间抑制重复音效，可能吵醒熟睡的鸟），出现时单独核对。
- 实现（第 6–10 步，E2、E3、E4、E5、竞速，`feat/baked-episode-2` 到 `feat/baked-race`，各一个 PR，依次叠在 E1 上）：每个 PR 往 `LevelBaker.BakedFolders` 加这一单位的文件夹，再提交 `ApplyDataSources()` 写出的 loader（E2、E3、E4 各 45 个，E5 30 个，竞速 8 个，共 173 个，每个只有 `m_dataSource: 0` → `1` 一行；Unity 一次写完全部 173 个，再按文件夹分进各 PR）。证据在叠到最上面的 `feat/baked-race` 上一次量完，覆盖五个单位（2026-12-09）：
  1. `PhysicsReplayTests.Strict` 在 E1 到竞速全部切换后的树上通过，基线一字不改。
  2. 全量 Editor 对比由合并队列跑。
  3. player 两源检查：[48138522080](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/48138522080)，173 关、20 批，613 行全部相同（384 条蓝图），日志没有回退。两源检查用 loader 副本显式设来源，与 loader 是否切换无关，所以也覆盖叠在下面的每个 PR。
  4. 截图：`^level/(Episode[2-5]LevelSelection/|race/)`，346 张，二进制基线 1 遍、噪声 8 遍、烘焙 1 遍，`compare.py --noise-runs ... --envelope '/run$'`（#429 的 `compare.py`，要在合了 #429 的 `main` 上跑）。
     - 173 张构造界面：8 遍噪声时 171 张过（6 遍时 170 张）。`E3-29` 的差别全在掩码里，但掩码占 14.8%（背景一条带子在两种状态间换，二进制运行之间也换），人看过。`E2-01` 掩码外 25 个像素，在一条背景接缝上差 1 到 2 个灰度级，8 遍二进制运行都没碰到这个状态；与排序并列的接缝同类，人看过。`E5-16` 6 遍噪声时掩码外 18 个像素（也是背景接缝），8 遍时进了掩码，所以不在 8 遍的 2 张里。
     - 173 张开跑画面：26 张不过，其中 25 张是运行包络不过，1 张（`E3-13`）是有一遍二进制噪声运行在截图时关卡已经完成、帧状态对不上，没有包络可比；E2–E5 的开跑画面比 E1 乱得多（平均差最高 41 个灰度级）。逐张门槛在这里分不开烘焙和二进制，所以按同样的轮换看总数（这是对照测量，不是正式门槛：五遍噪声少于门槛要求的六遍，脚本里把 `MIN_ENVELOPE_RUNS` 临时设成 5）：基线固定、每遍二进制噪声轮流当候选、其余五遍当噪声，二进制候选有 35 到 68 张开跑画面不过；烘焙候选在同样的六种五遍噪声下有 41 到 52 张不过，落在二进制的范围里。
  5. Play 模式冒烟由合并队列跑。
  6. 同一 Editor 里五个单位按 `PHYSICS_REPLAY_STEPS=1000` 各录一遍烘焙（切换后）和二进制（只切 E1 的树）：440 行，384 行跑了蓝图，哈希、步数、结果、起始时钟全部相同。
- 实现（第 11、12 步，E6 和 14 个沙盒，`feat/baked-episode-6`、`feat/baked-sandboxes`，叠在竞速上）：E6 加 `episode_6`（45 个 loader，含 15 个暗关），沙盒加 `episode_1_sandbox`、`episode_2_sandbox`、`episode_4_sandbox`、`episode_6_sandbox`、`episode_mm`（14 个）。Unity 一次写完 59 个 loader，按文件夹分进两个 PR，每个只有 `m_dataSource` 一行。这之后 277 关全部读烘焙关卡。证据在 `feat/baked-sandboxes` 上一次量完（2026-12-09）：
  1. `PhysicsReplayTests.Strict` 在 277 关全部切换的树上通过，基线一字不改。
  2. 全量 Editor 对比和 Play 模式冒烟由合并队列跑。
  3. player 两源检查（E6 加 14 个沙盒，暗沙盒和其它沙盒都回放借用蓝图）：[48221909276](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/48221909276)，59 关、12 批，209 行全部相同（122 条回放，含 14 个沙盒各自的借用蓝图，暗沙盒也在内），日志没有回退。
  4. 同一 Editor 里 1000 步，烘焙（切换后）对二进制（竞速为止的树）：136 行，108 行跑了蓝图（含 15 个暗关），哈希、步数、结果、起始时钟全部相同；沙盒没有自己的蓝图，这一条对它们只证明加载后能跑。
  5. 截图：`^level/(Episode6LevelSelection/|sandbox/)`，104 张，二进制基线 1 遍、噪声 8 遍、烘焙 1 遍，`--envelope '/run$'`。14 个沙盒和 44 张 E6 构造界面全部过（暗关在 #380 之后不再闪）；`E6-15` 掩码外 9 个像素，二进制轮换里 8 次有 6 次同样不过，是噪声。7 张开跑画面不过运行包络；按同样的轮换（每遍噪声轮流当候选，其余 7 遍当噪声）二进制候选有 6 到 11 张不过，烘焙候选在同样的 8 种噪声组合下有 5 到 10 张，落在二进制的范围里。
- 不做统计回放：同一引擎上的重构以逐位哈希为绊线，两条路径加载出逐字节相同的 PhysX 状态与随机数状态。
- 实现（第 5 步，E1，`feat/baked-episode-1`，叠在 #388 上）：
  - 切换写在一处：`LevelBaker.BakedFolders`（这次是 `episode_1`、`episode_1_cave`）列出读烘焙关卡的 loader 文件夹，`LevelBaker.ApplyDataSources()` 用 `SerializedObject` 把每个 loader 的 `m_dataSource` 写成它该有的值。45 个 loader 的 diff 只有 `m_dataSource: 0` → `1` 这一行，没有手改 YAML。`LevelBakeTests.LoadersSelectTheSwitchedUnits`（每次 Unity 检查都跑）调用 `LevelBaker.CheckDataSources()`，要求每个 loader 选的来源与列表一致；名单里写了不存在的文件夹也算失败。下一个单位切换时只改列表，再跑一次 `ApplyDataSources()`。烘焙器照旧只写 `m_bakedLevel`，全量重烘比对仍会拦住改了 `m_dataSource` 的重烘。
  - `tools/ci/unity_test_plan.py` 的 `COVERED_BY_PARITY` 注释补了一句：E1 切换后 `Strict` 从烘焙关卡加载 E1，全量对比要求烘焙运行与二进制运行逐字节相同、二进制运行等于基线，所以 `Strict` 的烘焙关卡也受基线约束，覆盖关系不变。
  - 证据（2026-12-08，集成 Editor 分段持锁，每段几分钟；player 在 macOS CI）：
    1. `PhysicsReplayTests.Strict` 在 E1 切换后的树上通过，`osxeditor-arm64.strict.json` 一字不改（E1 这时从烘焙 prefab 加载）。
    2. Editor 全量 `BakedLevelsMatchBytes` 由合并队列的本机 Unity 检查跑（loader prefab 改了，`affected.py level-parity` 选中它）；本分支按编排规则不单独跑本机检查。
    3. player 两源检查在切换后的分支上通过：[48068744613](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/48068744613)，试点六关加 E1 共 51 关，187 行全部相同，日志没有回退。
    4. 截图：`Episode1LevelSelection` 的 45 关，构造界面和 `/run` 帧共 90 张，1920x1080；二进制基线 1 遍、二进制噪声 6 遍、烘焙 2 遍。45 张构造界面全部过门槛（39 张完全相同，6 张差别都落在噪声掩码里）。`/run` 帧有 4 张不过：`41/run` 掩码外 157 个像素（4 遍噪声时 294 个），`45/run`、`28/run`、`33/run` 的掩码超过 2%。这个门槛在 `/run` 帧上连二进制对二进制都过不了：六遍噪声轮流当候选、其余五遍当噪声时，每遍有 5 到 8 张不过，几乎都是同一批 `/run` 帧（41、33、28、20、17、01、27；noise4 还有一张构造界面 `41` 掩码外 7 个像素），掩码外最多 6887 个像素；其中 noise5 在 `41/run` 掩码外 180 个像素，与烘焙的 157 个同一量级。这两组数不是严格的同一把尺子：烘焙候选用的是 6 遍噪声的掩码，留一法只用 5 遍，掩码更小；能依靠的是另一点：二进制对二进制在同一批 `/run` 帧上就过不了门槛。两遍烘焙彼此几乎相同（90 张 0 张不过，67 张完全相同）。人工看过 `41/run` 的差异图：掩码是整幅画面的轮廓一起抖（镜头跟着装置走，帧间有亚像素位移），掩码外的点零散分布在轮廓上，不是某个物体的位置或外观变了。结论：`/run` 帧的差别在噪声范围内，物理上的相同由第 1、3、6 条逐字节证明。`/run` 帧的噪声来源已查明并有了门槛（#429，2026-12-09）：装置零件和关节在引擎里的顺序随会话的分配历史变，第一步就差几个 ulp，截图框架改不了；`compare.py --envelope '/run$'` 按运行包络判这些镜头（候选与基线版本的又一次运行区分不开就过）。同一份数据重新判：两个烘焙候选 90 张全部通过（6 遍噪声和只用 4 遍都是），原来不过的 4 张 `/run` 帧都在包络内。后续切换的截图证据用 `--noise-runs` 加 `--envelope '/run$'`。
    5. Play 模式冒烟由合并队列的本机检查跑。
    6. 同一 Editor 里 E1 按 `PHYSICS_REPLAY_STEPS=1000` 各录一遍烘焙（切换后的 loader）和二进制（切换前的 loader）：122 行，115 行跑了蓝图，哈希、步数、结果、起始时钟全部相同；音效真实时钟的例外没有出现。

### 五、暗关灯池排成原版顺序

为什么烘焙运行与二进制运行的灯池顺序不同：顺序本来就不由关卡决定。Unity 6.7 的无排序查询按内部存储顺序返回，`EntityId` 的槽会复用；烘焙路径建对象的方式不同（staging 父对象、从烘焙 prefab 复制带覆盖的记录、未激活的地形根），分配过的对象个数和次序都不同，查询就给出另一个顺序。两次二进制加载之间也会不同，所以这不是烘焙的错，是烘焙暴露出原来就没定义的顺序。

原版的顺序：2017.4 的 `FindObjectsOfType` 按组件的有符号实例 ID 升序返回，运行时新建对象的 ID 递减，所以是创建顺序的倒序（[动态对象顺序研究](../../../../docs/research/dynamic-object-order.md)、[原版采样](../../../../docs/research/retail-trace.md)）。loader 按记录顺序复制模板，所以关卡加载时的灯在原版里按记录号降序。

- **A0（采样，#295 已合并）**：探针扩展到灯池（`tools/retail-light/`），在原版播放器里采了六个目标（`episode_6_level_30/8/32/II/17` 与暗沙盒；没有战役暗关同时给 TNT 和火箭，混合情形放在暗沙盒），每个目标冷启动后加载、首次 `Running`、关内重试、第二次 `Running`，再完整重载重来一遍，共 48 个池（[原版灯池采样](../../../../docs/research/retail-light-order.md)）。结果：每个池都是创建顺序的倒序，`Init` 按池的顺序运行。加载器的灯按记录号降序；`StartPointLight` 在 `LevelManager` 记录的 `OnDataLoaded` 里创建，落在这条记录的位置；进入 `Running` 时 `LightManager` 建的灯最新，批次倒序（火箭、`DynamicTNTBox`、TNT 箱、TNT 零件、金猪、猪），批内按所有者的创建顺序（原版的查询新→旧）；运行副本的灯零件在它们之前，后搭的在前；隐藏的搭建装置不在池里；TNT 箱上的灯留过重试、每次 `Running` 累加；完整重载时存档恢复的装置在 `StartPointLight` 之前、同一记录里，这是冷启动与重载唯一的差别。暗沙盒证实火箭的灯在 TNT 的灯之前，与层级位置无关，层级逆序因此被否。
- **A1（按采样排序，已实现）**：见[暗关灯池恢复原版的创建逆序](../../implemented/bug-fix/2026-12-06-light-pool-creation-order.md)。共享 `CreationKey` / `ICreationOrdered` 在构造组件时取创建时正在加载的记录号（加载之后为 `int.MaxValue`）与全局递增序号，`LevelLoader.MarkTemplate` 把记录号显式写给记录对象树里的 `PointLightSource` 与四个 `LightManager` 所有者（`TNT`、`TNTBox`、`DynamicTNTBox`、`Rocket`）；`LightManager.OnGameStateChanged(Running)` 按 `CreationKey.SortDescending` 排四个所有者查询（作为 `CLAUDE.md` `FindObjectsByType` 通用规则的明确例外，复现原版 2017.4 按有符号实例 ID 升序返回的最新所有者在前）；`PointLightContainer.UpdateMeshes` 按记录降序、序号降序排列全部灯，查询本身、候选集合、批间先后、TNT 箱每次 `Running` 加灯和 `Init` 顺序都不动。加载池与首发 `Running` 池由回放实测；后续跟进 PR（`#310`，`fix/light-batch-order`，在 `#305` 已合并基础上）补齐四类所有者的 `CreationKey` 与 `LightManager` 批内排序，并由 `DarkLevelBatchLightPoolsMatchRetail` 实测 `episode_6_level_30/32` 和暗沙盒的 `Running` 与重试池（含 `episode_6_level_32` 重载后重试）逐项等于原版。
- 排序改的是画面：合成网格的顶点和三角形顺序、`PointLightNN`/`BorderNN` 的编号。`Init` 按池的顺序给每盏灯建 `LightCollider`（触发器，`gameObject.isStatic` 时另加运动学刚体），所以触发器进 PhysX 的先后也跟着变。#278 的几轮里约 15 个暗关的池顺序各不相同，607 条 120 步回放的哈希仍全部等于基线，120 步对这个顺序不敏感；更长的影响用统计层看。
- 快照里的灯池已改回按顺序写（去掉按集合比较），以后顺序再漂移会被 `BytesLevelsMatchBytes` 和 `BakedLevelsMatchBytes` 看见；回放每次加载暗关后、每次第 1 步模拟前检查灯池按 A1 的键排好，加载后的池在六个采样目标上还要与原版逐项相同，像 `LevelManager.DynamicObjectTemplates` 那样不符就让回放失败。
- A1 是画面行为的改动，也改变光照触发器进 PhysX 的先后，按 `CLAUDE.md` 单独一个 PR、带自己的 bug-fix 笔记、另一家模型评审。A0 和 A1 排在 E6 切换之前；E1–E5、竞速没有暗关，不等它们。

### 六、PR 顺序

前提：#278 合并；仓库级命名空间迁移（H3f）先跑完，下面改 C# 的 PR 都在它之后开始。

| 顺序 | 分支 | 内容 | 依赖 |
|---|---|---|---|
| 0 | `docs/retail-light-pool-order` | A0：扩展原版探针，采样暗关的灯池与触发器顺序（加载、首次 `Running`、重试），结果写进 `docs/research/retail-light-order.md`（#295，已合并） | 无 |
| 1 | `fix/light-pool-order` | A1：灯的创建键、按采样结果排序、快照按序写灯池、回放检查；bug-fix 笔记（已实现） | 0、#278 |
| 2 | `feat/baked-level-reference` | 第一节：直接引用、烘焙器、删 Editor 分支、名字守护；全量重烘的产物单独一个提交；macOS 与 Linux 产物的体积写回本篇（已实现，#367） | #278 |
| 3 | `feat/player-level-source-check` | 第三节：每关加载后的 PhysX 快照、暗沙盒的 player 借用蓝图、两源模式、`LoadedDataSource` 断言；先跑试点六关和 E1（已实现，#388） | 2 |
| 4 | `feat/screenshot-noise-mask` | `compare.py` 的逐像素噪声掩码 `--noise-runs`（只动 `tools/screenshots/`，已实现） | 无，可与 1–3 并行 |
| 5 | `feat/baked-episode-1` | E1 切换，第四节全部证据（已实现，见第四节） | 2、3、4 |
| 6–10 | `feat/baked-episode-<n>`，竞速是 `feat/baked-race` | E2、E3、E4、E5、竞速，各一个 PR；本机 Unity 检查可以把几个 PR 合成一批跑（已实现，见第四节） | 5 |
| 11 | `feat/baked-episode-6` | E6，含 15 个暗关（已实现，见第四节） | 1、5 |
| 12 | `feat/baked-sandboxes` | 14 个沙盒（已实现，见第四节） | 5 |

之后是 I3 的第 (d) 步（已完成，[删掉二进制关卡路径](../../implemented/architecture/2026-12-10-delete-binary-level-path.md)）：全部切到 `Baked` 之后删除 `ObjectDeserializer`、`IBakeSession`、读覆盖文本的代码、`[LevelDataName]`、`*_data.bytes`、烘焙器和 loader 的 `m_data`/`m_dataSource`，空掉的竞速与沙盒包随之删掉（`EpisodeButton` 不需要包时算可用）。原定还等 I2-7 合并，实际先于 I2-7b，理由见那篇。

### 七、终态：关卡与模板进 bundle（留给 `LevelDefinition`/`EpisodeDefinition`）

`docs/architecture/modding.md` 的目标布局是"每个 episode 一个包（定义、关卡 prefab、漫画）"，模组也用自己的包发关卡。烘焙 prefab 直接引用模板，所以关卡进包的前提是模板进一个共享包，而模板能离开 player 的前提是 Resources 里不再有东西引用它们。第 (d) 步已经删掉了 loader 的 `m_prefabs`/`m_references`，但 loader 仍在 Resources 里直接引用烘焙关卡，烘焙关卡引用模板，所以要等 loader 被 `LevelDefinition` 取代、烘焙关卡离开 Resources 才成立。那一步另写笔记，这里只记下已经查到的约束和运行时依赖加载的做法：

- 包的划分：`level_templates`（只被关卡引用的 prefab 与资产及其依赖：`m_prefabs` 的模板和 `m_references` 里的 prefab、纹理、蓝图两张表都算，终态的重复检查也要两张表一起查），各 episode 包放定义、烘焙 prefab、地形段、漫画和音频。72 个也被关卡以外内容引用的 prefab（教程页、`GameData` 的零件、`GridCell`、Resources 里的背景）要么连同引用它们的内容一起进包，要么留在 player、由关卡按 ID 引用；留在 player 又被包直接引用，构建会把它们复制进包，运行时变成两份不同的对象。
- 依赖从哪来：`StageAssetBundles` 把 `BuildAssetBundles` 生成的 manifest 包也复制进 `StreamingAssets/AssetBundles/`，`Bundle` 启动时加载它，用 `AssetBundleManifest.GetAllDependencies` 得到每个包的完整依赖（构建名是小写的 `episode_1_levels.unity3d`，运行时 ID 是 `Episode_1_Levels`，映射沿用 `CreateAssetBundles.GetFileName`）。一个 EditMode 测试核对每个依赖都在 `Bundle.prefab` 的列表里。
- 加载顺序：`Bundle.LoadBundleAsync(episode)` 先加载全部依赖，再加载 episode 包；`IsBundleLoaded(episode)` 在依赖都就位后才为真，`Loader.LoadLevelAsync` 的等待不变。Web 上依赖同样经 `UnityWebRequestAssetBundle`。
- 卸载与内存：episode 包照旧在回到菜单时 `Unload(true)`；共享包按引用计数，最后一个依赖它的 episode 包卸掉、关卡场景已经卸载之后才 `Unload(true)`，不能早于场景（否则关卡对象的模板与材质被抽走）。LZ4 包打开时只常驻索引与读过的块，模板按需加载，与今天 Resources 里按需加载相同；实测用 `docs/research/runtime-memory.md` 的方法。
- 先有"谁来决定加载哪个包"：今天包名是从 Resources 里的 loader 读出来的，loader 进包以后就要由 `EpisodeDefinition` 或一张放在 player 里的表给出，这也是那一步的工作。[关卡与章节定义](../../implemented/architecture/2026-12-09-level-and-episode-definitions.md)定为章节定义的默认包 `DefaultBundle`，关卡定义可以用 `Bundle` 另指（原来四个沙盒在另一个包里；第 (d) 步删掉了只装 `.bytes` 的竞速和两个沙盒包，现在没有关卡另指包，竞速和沙盒关卡不需要包），章节与关卡的元数据留在 player 里，关卡内容由定义延迟引用。

## Alternatives considered

- **现在就把烘焙 prefab 放进 episode 包、模板放进共享包，配上依赖加载（任务起初的设想，也是第七节的终态）。** 最强的理由：一步到位符合 `modding.md` 的布局，模组的关卡包可以依赖原版的模板包，Web 上关卡仍按 episode 下载，关卡包只比 `.bytes` 多 2.5 MB（LZ4，试点实测）。现在不做：只要还有 loader 读 `.bytes`（切换是逐个 episode 的，切过去的关卡在建对象之前失败也要回退到 `.bytes`），Resources 里的 loader 就靠 `m_prefabs` 和 `m_references` 把这些模板和资产留在 player 里，共享包再装一份就是两份：试点实测的共享包装的是模板、loader 引用的全部资产和它们的传递依赖，共 67.3 MB（LZ4）、243.5 MB（不压缩），运行时烘焙路径用包里的模板、二进制路径用 Resources 里的模板，是两份不同的对象。72 个 prefab 还被关卡以外的内容引用；loader 若一起进包，`Loader.LoadLevelAsync` 就得在加载 loader 之前知道包名。这些都要等 `.bytes` 和 `m_prefabs` 删掉之后才好解，而把加载架构的改动和数据源的切换绑在同一批 PR 里，出了差别也分不清是哪一个造成的。
- **2026-12-08 复议（第 2 步开工时，编排代理再次提出"烘焙 prefab 进包、写依赖加载"）。** 前提没变：所有 loader 仍在 Resources 里、仍默认读 `.bytes`、仍经 `m_prefabs`/`m_references` 把模板留在 player；共享包会是第二份模板，按"不接受重复、改依赖布局"的要求，正确的布局就是本节第一条：烘焙关卡跟 loader 走 Resources、bundle 一个字节不变。依赖加载仍留给第七节。
- **烘焙 prefab 进 episode 包，不设共享包。** 改动最小，依赖加载也不用写；但 bundle 构建把模板和它们的纹理复制进每个引用它们的包，试点实测每个包 63–84 MB，合计约 665 MB（LZ4），是今天关卡包的 27 倍。
- **烘焙 prefab 进 episode 包，记录表按下标指向 loader 的 `m_prefabs`，不直接引用模板。** 包里就没有模板副本，关卡包只多约 2.5 MB，也不用依赖加载。否掉：带覆盖的记录里，关卡数据设置的对象引用（`LevelManager` 的 `m_oneStarContraption` 等指向 `Assets/TextAsset/*_contraption.bytes`，地形纹理）是嵌套实例上的 prefab override，下标表达不了，包照样会复制它们；试点也已经因为可读性和模板列表变动后会错位而否掉了按下标指模板。
- **把烘焙 prefab 挪进 `Assets/Resources/`，按路径 `Resources.Load`。** 与本方案同样不进包、不复制模板；但又多一个按字符串查的名字（名字是数据），而 loader 本来就在 Resources 里，直接引用不需要任何字符串。
- **Addressables。** 依赖加载、引用计数和目录都是现成的；但 `modding.md` 定了继续用 AssetBundle、不引入新框架，Addressables 一样不能让包引用 player 里的内容，过渡期的两份模板问题照旧，还多一份内容目录要随构建维护。
- **只在已切换的 loader 上写对象引用，其余 loader 保留项目路径。** 过渡期 player 只带已切换 episode 的烘焙数据，少约 30 MB；但 loader 上要同时存在两种引用，烘焙器要知道哪些 loader 已切换，`BakeAll` 与切换 PR 互相改同一个字段，名字守护也要分两种情况。这份体积只在过渡期存在，删掉 `.bytes` 后两种做法一样。
- **一次把 277 关全部切到 `Baked`。** 证据（Editor 两源对比）已经覆盖全部关卡；但 player 两源模式和截图是新的，出了问题按 episode 能二分，回退也只动一组 loader。
- **灯池按记录号升序（数据顺序）或按 `EntityId` 排序。** 升序最符合直觉，`EntityId` 写法最短；但原版是创建顺序的倒序，`EntityId` 可复用、带版本，排序依据会变成另一个分配器的实现细节，这两条在动态对象顺序那篇里已经否过。
- **灯池不排序，快照继续按集合比。** 不改画面行为；但暗关每次加载的合成网格不同，截图对比在暗关上多一类噪声，而原版的顺序是确定的。
- **拿 player 的回放去比 Editor 的严格基线。** 不用新模式，现成的比较脚本就能出数；但 player 与 Editor 的哈希是否一致本身尚无定论，以它为门槛会把后端差别算到切换头上。同一个 player 里比两条路径，差别只可能来自数据源。

## Acceptance criteria

- player 能加载烘焙关卡：回放 player 的两源模式在试点六关和每个已切换的单位上逐项、逐字节相同，每个关卡（包括沙盒）两边都有加载后的 PhysX 快照，暗沙盒的借用蓝图在 player 里跑进了 `Running`，`LoadedDataSource` 等于要测的那个，日志里没有烘焙关卡的回退或中止。
- `BakedLevelLoader.LoadAsset` 没有 Editor 专用分支；名字守护证明每个 loader 都引用了自己场景的烘焙关卡，`Assets/LevelBaked/` 不属于任何 bundle。
- 体积：macOS、Linux、Windows、Android、Web 的产物大小相对 `main` 的变化写回本篇，过渡期增量与"体积"一节的估算同一量级（`.app` 约 +32 MB）。
- 每个切换 PR 满足第四节全部证据，`osxeditor-arm64.strict.json` 与 Linux 各 CPU 基线一字不改。
- 灯池：A0 的采样写进 `docs/research/retail-light-order.md`，A1 的规则逐条对得上采样（加载时、首次 `Running`、重试）；A1 之后，`BytesLevelsMatchBytes` 在按顺序写灯池的快照下没有任何差别；`Strict` 基线不变；15 个暗关加暗沙盒的统计层与基线比较全部在容差内；暗关的二进制对二进制截图噪声比 A1 之前少（剩下的是按真实时钟闪烁的遮罩和灯笼）。
- 全部单位切换后，`LevelLoader.DataSource` 的默认值仍是 `Bytes`，但没有任何发货 loader 用它；第 (d) 步已把它删掉。

## Risks

- **过渡期体积。** player 同时带 `.bytes` 和烘焙数据，直到第 (d) 步（已删 `.bytes`）；`.bytes` 版本的关卡也随 loader 加载自己的烘焙 prefab（每关最多约 1 MB 内存，离开关卡即释放）。
- **改 loader 的序列化字段。** 属于名字是数据的第 6 类：名字一改，旧 YAML 的值就读不进来，loader 的烘焙关卡成空引用，`LoadBakedLevel` 记错误、什么都不加载（第 (d) 步之后没有 `.bytes` 可回退）。名字守护 `BakedLevelReferenceTests`（每个 loader 都指向自己场景的烘焙关卡）会拦住 `m_bakedLevel`/`m_sceneName` 的改名；烘焙器和全量重烘比对已随第 (d) 步删掉，其余字段按第 6 类规则加 `[FormerlySerializedAs]`。仍按规则由主代理批准、另一家模型评审。
- **player 证据只有 macOS IL2CPP。** iOS、Android、Web、Windows、Linux player 的两源一致没有直接测；它们与 macOS 走同一份 C# 和同一个序列化引用，差别只可能来自各平台的资源加载，Linux 每日构建的 Play 模式与回放能看到一部分。
- **沙盒证据最弱。** 沙盒没有自己的蓝图，切换靠加载后的场景与 PhysX 快照（player 里只有后者），加上一份借用蓝图的回放：计划里每个没有自己蓝图的关卡都回放它，所以选中的沙盒在 player 里都会跑借用蓝图；它们排在最后。#278 里借用蓝图的回放在两次二进制加载之间会分开，切换前要确认 #280（回放不用 job worker）之后不再分开；仍会分开，借用回放就只用来证明"跑进了 `Running`"，不比哈希。
- **灯池排序改变画面，也改变光照触发器进 PhysX 的先后。** 120 步回放对池顺序不敏感已有实测；更长的影响由统计层看，超出容差就停下来查，不改基线了事。`fix/light-pool-order`（`#305`）与跟进 PR `fix/light-batch-order` 按 `CreationKey` 覆盖全部加载池、批间先后与 `LightManager` 批内顺序，A0 采样的六个目标（含多灯批次与暗沙盒）均与原版逐项一致。
- **烘焙关卡运行时不查值的漂移。** 过期的 player 数据或改了值的模组仍会让关卡带着错值加载（试点笔记"未做与后续"），本方案不改变这一点；仓库里的改动由全量重烘拦住。
- **终态仍要重做一次放置。** 第七节进 bundle 时，loader 的直接引用会变成 `LevelDefinition` 的引用、模板要离开 Resources；那一步的成本没有因为本方案减少，只是推迟到它不再需要两份模板的时候。
- **与命名空间迁移（H3f）的先后。** `LevelLoader`、`BakedLevelLoader`、`PointLightContainer` 都在迁移范围里（[文件夹与命名空间](../../implemented/architecture/2026-12-04-folders-and-namespaces.md)），本篇说的是类名而非路径；上面改 C# 的 PR 在迁移合并后开分支。
