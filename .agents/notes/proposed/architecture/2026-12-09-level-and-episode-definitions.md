# Agent Note: 关卡与章节定义：ID、冻结的旧名表、延迟引用的内容

Status: proposed

## Problem

I3（`docs/architecture/modding.md` 的 I3 节）要用 `LevelDefinition`/`EpisodeDefinition` 取代今天散在各处的关卡与章节数据，I2 的 `ResourceId` 与 I4 的公开 API 都在等它：[资源 ID](2026-12-05-resource-ids.md) 说关卡、章节的 ID（`rs:episode_1/level_05`）和旧存档名"随 I3 的 `LevelDefinition`/`EpisodeDefinition` 落地，规则同零件"；[模组公开 API](2026-12-06-modding-public-api.md) 的 `LevelLoaded` 事件要带关卡 ID，排在这一步之后；[模组加载器](2026-12-05-mod-loader.md) 的数据模组要从资源包里注册关卡和章节，并用 `Registry.Override` 覆盖原版关卡。277 关已经全部烘焙（[烘焙关卡进 player](2026-12-05-baked-levels-in-bundles.md)），但"关卡是什么、属于哪一章、怎么找到、怎么存档"仍是下面这堆数据（`origin/main`，2026-12-09 实测）：

- **章节是三种不同的类。** 主线 6 章各是一个 `Episode` 组件（`Assets/Prefab/Episode1Levels.prefab` 到 `Episode6Levels.prefab`，`Game/Levels/Episode.cs`）：`m_name`（等于这一章关卡选择场景名，如 `Episode1LevelSelection`）、`m_label`（`1`）、`m_flurryID`、三个成就名、两段可覆盖的音乐（`BundleDataObject`）、`totalLevelCount`（"敬请期待"页用）、`m_showStarLevelTransition`、`m_starLimits`（每个星级关的解锁星数，按星级关序号排），以及按关卡顺序的 `m_levelInfos`（`EpisodeLevelInfo`：`sceneName`、`levelLoaderGUID`、`levelLoaderPath` 三个字符串）。沙盒是一个 `SandboxLevels`（`EpisodeSandboxLevels.prefab`，14 项：标识符 `S-1`…、`m_starBoxCount`、loader 路径），竞速是一个 `RaceLevels`（`EpisodeRaceLevels.prefab`，8 项：`R-1`…、排行榜 ID、可解锁零件、loader 路径）。`GameData` 用 `m_episodeLevels`（列表）、`m_sandboxLevels`、`m_raceLevels` 三个字段引用它们（`Game/Core/GameData.cs:267-271`）。`GameManager.EpisodeType`（`Undefined/Normal/Sandbox/Race`）在三者之间分支。
- **关卡靠字符串和下标找。** `GameManager.CurrentLevelLoader()`（`Game/Core/GameManager.cs:474`）把三类数据里的 `levelLoaderPath` 去掉 `Assets/Resources/` 和扩展名后 `Resources.Load`；路径大小写与磁盘不一致（数据里是 `Levels/Episode_1/Level_21_loader.prefab`，磁盘是 `levels/episode_1/level_21_loader.prefab`），能用只因为 macOS 文件系统和 Resources 不分大小写。主线关卡按 `m_levelInfos` 的下标加载（`LoadLevel(int)`），关卡号标签由下标算出：每第 5 关是星级关，标罗马数字，其余是 `n - n/5`（`LevelSelector.DifferentiatedLevelLabel`），所以 `1-I`、`1-5` 这些标签只是位置的函数；"特殊关"判断也是 `index % 5 == 4`（`GameManager.cs:762`）。沙盒标签是标识符去掉 `S-`，竞速去掉 `R-`。
- **章节的包和下标硬连。** `Bundle.GetAssetBundleID(int episodeIndex)`（`Game/Core/Bundle.cs:187`）是手写的下标到包序号映射（第 0 章用 0 号包，第 1 章用 2 号包……）；进关时 `Loader` 却从 loader 的 `m_data.AssetBundle` 读包名（`Loader.cs:43`）。第 (d) 步删掉 `m_data` 以后，这个包名就没有来源了。
- **存档键是旧名拼出来的**（`Game/Saves/ProgressKeys.cs`）：关卡用场景名（`<场景名>_stars`、`_completed`、`_challenge_<n>`、`<场景名>_part_unlocked_<零件>`），章节用关卡选择场景名（`<章节名>_3starred`）和**章节下标**（`MinimumLockedLevel<下标>`），沙盒用标识符（`sandbox_unlocked_S-1`，旧格式还有按数字的 `S-<n>`），竞速用标识符（`race_level_unlocked_R-1`、`race_level_part_unlocked_<R-n>_<零件>`），包名还拼出 `<包名>_new_content`。277 个场景名大小写不敏感地唯一，loader 文件名等于场景名的小写；其中 3 个沙盒的场景名带空格（`Episode_6_Dark Sandbox` 等）。
- **关卡内容不在这些数据里。** 一星、三星蓝图、时间目标、零件数这些都是 `LevelManager` 等组件上的关卡数据字段，已经烘焙进关卡 prefab；`GameData` 一启动就加载，章节数据里只存 loader 路径字符串，所以加载章节列表不会把 277 关和它们的模板拉进内存。

约束：

- 行为不变：存档键一个字节不变；关卡顺序、标签、解锁规则（主线按 `MinimumLockedLevel`、星级关按 `m_starLimits`、沙盒和竞速按各自的键）不变；`UnityEngine.Random` 和实例化顺序不受影响。
- 章节和关卡的元数据要在进关之前就可用（章节选择、关卡选择、星数统计都读它），关卡内容要按需加载；终态里关卡内容进章节包（[烘焙关卡进 player](2026-12-05-baked-levels-in-bundles.md) 第七节），元数据不能因此被锁进包里。
- 与 I2 的规则一致：`ResourceId` 的语法（`[a-z0-9_]+:[a-z0-9_]+(/[a-z0-9_]+)*`）、原版 ID 合并后永不改名、旧值只经过冻结表、注册表的枚举顺序由已有的来源顺序定、查不到就记错误。

## Proposal

### 一、ID

- 章节：`rs:episode_1` 到 `rs:episode_6`、`rs:race`、`rs:sandbox`。洞穴关不是一章，它们是主线章节里的星级关（数据上已经是：`Episode1Levels` 的 45 项里混着 `Episode_1_Cave` 的 9 个 loader）。
- 关卡：`<章节 ID>/<场景名小写，空格换成下划线>`，例如 `rs:episode_1/level_05`、`rs:episode_1/level_23`（洞穴关，loader 在 `episode_1_cave` 文件夹，但属于第 1 章）、`rs:episode_1/test28`、`rs:race/level_race_02`、`rs:sandbox/level_sandbox_04`、`rs:sandbox/episode_6_dark_sandbox`。场景名已经是存档键、全局唯一、不随关卡顺序变，是最稳的来源；嵌在章节下是 I2 给出的写法，也让模组关卡天然分组。
- 和零件一样，原版 ID 写死在表里，不在运行时由场景名推导；推导规则只用来生成这张表一次，之后只能加，不能改。

### 二、冻结的旧名表（Game 程序集，不进公开 API）

- `LegacyLevelIds`：277 行 `(关卡 ID, 场景名, 沙盒或竞速标识符)`。存档键全部经它拼：`ProgressKeys.LevelStars(LegacyLevelIds.SceneName(id))` 得到的仍是 `Level_05_stars`。
- `LegacyEpisodeIds`：8 行 `(章节 ID, 章节名即关卡选择场景名, 旧章节下标, 旧包名)`。`MinimumLockedLevel<下标>`、`<章节名>_3starred`、`<包名>_new_content` 经它拼。
- 两张表与 `LegacyPartIds` 同法：是旧拼写唯一的真相，`LevelDefinition`/`EpisodeDefinition` 不带 `legacyName` 字段；模组关卡和章节没有旧名，它们的存档键由 I5 在模组档案里定。资源 ID 笔记说"`LegacySaveName` 随 `LevelDefinition` 落地"，本篇把它落成表而不是字段，理由同零件（一处真相、公开 API 不暴露原版兼容细节）。
- `tools/namecheck` 给两张表各存一份快照（像 `save-enum-names.txt`），行只能追加；EditMode 测试核对每个场景名、标识符都对得上一个 loader。

### 三、类型（`RiseAndSwine.Modding`，都是 `ContentDefinition`）

`EpisodeDefinition`：

- `Kind`：`Normal`、`Sandbox`、`Race`，对应 `GameManager.EpisodeType` 的三个有效值；三类章节合成一个类型，种类决定标签和解锁规则走哪条代码路径，规则本身留在游戏代码里不动。
- `Levels`：按顺序的 `LevelDefinition` 列表。顺序就是今天 `m_levelInfos`/`Levels` 的顺序，关卡下标、星级关位置和标签都由它推出，标签不存。
- `Label`（`1`）、`ContentBundle`（这一章的资源包名，取代 `Bundle.GetAssetBundleID` 的下标映射和 loader 的 `m_data.AssetBundle`）、`TotalLevelCount`、`ShowStarLevelTransition`、两段音乐覆盖（照旧延迟引用）。成就名和 Flurry ID 是死数据，不搬，随旧组件一起删：成就名除了这三个类自己的属性没人读（项目里没有成就系统），Flurry ID 只被 `GameManager.ScreenFlurryIdentifier` 读，而它没有调用方。

`LevelDefinition`：

- `Content`：关卡内容的**延迟引用**，不是对 prefab 的直接引用。今天指向 Resources 里的 loader（路径由生成器从真实资产路径写入，大小写与磁盘一致），第 (d) 步之后指向烘焙关卡，第七节之后指向章节包里的烘焙关卡（包名来自章节的 `ContentBundle`）。直接引用会让 `GameData` 一加载就把全部关卡和它们的模板拉进内存，今天的字符串路径正是为了避开这一点。延迟引用是字符串，所以有检查：EditMode 测试解析每个定义的 `Content`，必须正好找到一个对应的资产。
- 只在某类章节里有意义的数据：`StarsToUnlock`（主线星级关，来自今天 `m_starLimits` 的对应项，非星级关为 0）、`StarBoxCount`（沙盒）、`LeaderboardId` 与可解锁零件（竞速，零件用 I2 的 `ResourceId`）。
- 关卡内容不搬：蓝图、时间目标、零件数、关卡物件都留在关卡 prefab 里（今天就在，已烘焙）。`modding.md` 列的"bundled contraptions"不进定义：它们是关卡数据设置的 `LevelManager` 字段，进关时随关卡加载；放进定义就有两份，还会让元数据引用蓝图资产。

### 四、注册表

- `Episodes`：原版按今天的顺序注册：`m_episodeLevels` 的 6 章（这个顺序就是旧章节下标），然后竞速、沙盒；模组章节在原版之后按模组加载顺序。
- `Levels`：按章节顺序、章内按关卡顺序注册。
- 和 `Parts` 一样：注册完冻结，枚举只走 `All`，查不到记错误；建表不调 `UnityEngine.Random`、不实例化、不触发组件回调。

### 五、运行时

- `GameManager` 记当前关卡的 `ResourceId`（在 `LoadLevel`/`LoadSandboxLevel`/`LoadRaceLevel` 设定），`CurrentLevelLoader()` 改成解析当前定义的 `Content`；下标、场景名、标识符仍可从定义和旧名表得到，调用它们的代码一处一处换，不改行为。
- `Loader.LoadLevelAsync` 从当前章节定义的 `ContentBundle` 取包名；`EpisodeButton` 的"内容不可用"判断也改读它（今天读 `Bundle.GetAssetBundleID`）。
- I4 的 `LevelLoaded` 用当前关卡 ID 填 `Level`。

### 六、模组（I5 的事，这里只定接口）

- 数据模组在资源包的目录资产里列出自己的 `EpisodeDefinition`/`LevelDefinition`，关卡内容在同一个包里；`Content` 的延迟引用指向模组自己的包。
- 覆盖原版关卡就是 `Registry.Override(rs:episode_1/level_05, 新定义)`：换的是整个定义（元数据和内容引用），ID 不变，所以原版旧名表仍把它映射到 `Level_05` 的键；但模组玩法用自己的存档档案（I5），原版存档不会见到被覆盖的关卡。
- 模组关卡能否引用原版模板包，留给第七节的笔记：[模组加载器](2026-12-05-mod-loader.md) 说模组包自带它用到的原版资产，[烘焙关卡进 player](2026-12-05-baked-levels-in-bundles.md) 第七节说复制进包的资产会变成两份对象，两篇的说法要在那里统一。

### 七、PR 顺序

| 顺序 | 分支 | 内容 | 依赖 |
|---|---|---|---|
| D1 | `refactor/i3-level-registries` | 两种类型进 Modding；`LegacyLevelIds`/`LegacyEpisodeIds` 与快照；`Episodes`/`Levels` 注册表在内存里从今天的三类数据建（像 I2-4 的 `PartRegistry`），`Content` 先取今天的 loader 路径；`GameManager` 记当前关卡 ID。不改任何资产和落盘格式 | 无 |
| D2 | `refactor/i3-definition-assets` | 生成器写出 8 个章节、277 个关卡定义资产；`GameData` 改引用章节定义；导航、包名、解锁和星数统计改读定义，存档键经旧名表；删 `Episode*Levels.prefab`、`Episode`、`SandboxLevels`、`RaceLevels`、`EpisodeLevelInfo` 和 `Bundle.GetAssetBundleID`（名字是数据第 6、7 类：prefab 序列化字段和脚本 GUID，按规则由主代理批准、另一家模型评审） | D1 |
| (d) | 烘焙笔记的第 (d) 步 | 删 `ObjectDeserializer`、`.bytes` 和 loader 的读取器；`Content` 改指烘焙关卡；loader prefab 由 `LevelStub` 里一个通用的加载组件取代 | 全部单位切到 `Baked`（#459–#463、#485、#486）、I2-7、D2 |
| 七 | 另写笔记 | 烘焙关卡与模板进包；`Content` 改指包内资产；依赖加载 | (d) |

D1、D2 不依赖第 (d) 步，可以先做；第 (d) 步因此只删旧路径，不再同时改"关卡怎么被找到"。

## Alternatives considered

- **关卡 ID 不分章节（`rs:level_05`）。** 最短，场景名本来就全局唯一；但模组关卡没有自然的分组，`rs:` 下的 277 个名字里 `test28` 这类来自原版的内部名也看不出属于哪一章，I2 已经用 `rs:episode_1/level_05` 作为例子。
- **按 loader 文件夹拼 ID（`rs:episode_1_cave/level_23`）。** 机械地从磁盘路径来，不用决定洞穴关归哪一章；但文件夹是资产组织，不是游戏结构：洞穴关在第 1 章的关卡列表里、用第 1 章的解锁和星数，按文件夹拼会让一个章节的关卡散在两个 ID 前缀下，而且第 (d) 步之后 loader 文件夹本身要消失。
- **按标签拼 ID（`rs:episode_1/1_5`）。** 玩家看得懂；但标签是关卡位置的函数，调整一章的顺序（或模组往原版章节插关）就会改掉别的关卡的 ID，违反"原版 ID 永不改名"；`1-I` 这样的标签也要另行转写。
- **旧名做成定义上的字段（`LevelDefinition.LegacySaveName`，资源 ID 笔记和 `modding.md` 的写法）。** 读的地方离数据近，省一张表；但零件已经定了"旧值只在一张冻结表里"的规矩，理由同样成立：两处真相会漂移，模组定义也会有一个对它无意义的字段，而且这个字段会进公开 API。
- **保留三个类（`Episode`、`SandboxLevels`、`RaceLevels`），只给它们加 ID。** 改动最小；但模组要分别理解三种章节，注册表也得是三个，覆盖规则要写三遍；三者的差别（标签、解锁）本来就是代码里按 `EpisodeType` 分支的规则，种类字段足以表达。
- **定义直接引用关卡 prefab。** 类型安全、不需要路径检查；但定义随 `GameData` 一启动就加载，直接引用会把 277 关连同模板全部拉进内存（今天的章节数据只存路径就是为此），终态里关卡还要进包，player 里的定义不能直接引用包里的资产。
- **标签存在关卡定义上。** 模组可以自定标签；但原版标签完全由位置算出，存一份就会和顺序漂移；模组章节需要自定标签时再给 `EpisodeDefinition` 加一种标签规则，不在每关上存。
- **蓝图与时间目标也搬进定义（`modding.md` 的设想）。** 关卡选择界面可以不进关就显示它们；但它们是关卡数据字段、已经烘焙进关卡 prefab，搬出来就是两份；今天的关卡选择也不显示它们。
- **现在就把定义放进章节包。** 一步到终态；但章节选择和关卡选择在进关之前就要读全部元数据，定义进包就得在启动时加载所有章节包；而且第七节的包布局（共享模板包、依赖加载）还没定。

## Acceptance criteria

- D1：每个关卡和章节都有 ID，注册表的顺序与今天的列表逐项相同；两张旧名表的快照覆盖 277 关和 8 章，由旧名拼出的每个存档键与今天逐字节相同（对维护者存档的存档操作追踪 `PartSampleTests` 不变）；`Strict` 基线一字不改。
- D2：所有关卡定义的 `Content` 都能解析到唯一资产（EditMode 测试）；章节选择、关卡选择、解锁、星数统计、进关、下一关、重玩在 Play 模式冒烟和截图对比里与改动前相同；`Episode*Levels.prefab` 与三个旧类删除后没有残留引用（名字守护）。
- 公开 API 快照（`tools/namecheck/expected/modding-api.txt`）只增不改，`ModdingApi.Version` 补丁号加一。

## Risks

- **删旧 prefab 和类属于名字是数据。** `Episode` 等组件的脚本 GUID 和序列化字段被场景、prefab 引用；D2 要先确认没有场景直接引用它们（`GameData` 之外），由名字守护测试兜住。
- **章节下标是存档键的一部分。** `MinimumLockedLevel<下标>` 用 `m_episodeLevels` 的下标；章节注册顺序或旧名表里的下标一变，玩家的解锁进度就读错。快照和存档追踪测试守着它。
- **路径大小写。** 今天能用靠的是不分大小写；生成器写真实路径以后，任何区分大小写的平台（Linux player、未来的 Android 文件系统）反而更安全，但写错一次就是关卡加载失败，由解析测试兜住。
- **与在途 PR 的先后。** D1 改 `GameManager` 的关卡导航，与 I2-5d 到 I2-7、H3 的命名空间与字段改名可能冲突；按惯例排在它们之后开分支，冲突时以它们为准。
