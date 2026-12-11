# Agent Note: 关卡与章节定义：ID、冻结的旧名表、延迟引用的内容

Status: implemented

## Problem

I3（`docs/architecture/modding.md` 的 I3 节）要用 `LevelDefinition`/`EpisodeDefinition` 取代今天散在各处的关卡与章节数据，I2 的 `ResourceId` 与 I4 的公开 API 都在等它：[资源 ID](../../proposed/architecture/2026-12-05-resource-ids.md) 说关卡、章节的 ID（`rs:episode_1/level_05`）和旧存档名"随 I3 的 `LevelDefinition`/`EpisodeDefinition` 落地，规则同零件"；[模组公开 API](../../proposed/architecture/2026-12-06-modding-public-api.md) 的 `LevelLoaded` 事件要带关卡 ID，排在这一步之后；[模组加载器](../../proposed/architecture/2026-12-05-mod-loader.md) 的数据模组要从资源包里注册关卡和章节，并用 `Registry.Override` 覆盖原版关卡。277 关已经全部烘焙（[烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md)），但"关卡是什么、属于哪一章、怎么找到、怎么存档"仍是下面这堆数据（`origin/main`，2026-12-09 实测）：

- **章节是三种不同的类。** 主线 6 章各是一个 `Episode` 组件（`Assets/Prefab/Episode1Levels.prefab` 到 `Episode6Levels.prefab`，`Game/Levels/Episode.cs`）：`m_name`（等于这一章关卡选择场景名，如 `Episode1LevelSelection`）、`m_label`（`1`）、`m_flurryID`、三个成就名、两段可覆盖的音乐（`BundleDataObject`）、`totalLevelCount`（"敬请期待"页用）、`m_showStarLevelTransition`、`m_starLimits`（每个星级关的解锁星数，按星级关序号排），以及按关卡顺序的 `m_levelInfos`（`EpisodeLevelInfo`：`sceneName`、`levelLoaderGUID`、`levelLoaderPath` 三个字符串）。沙盒是一个 `SandboxLevels`（`EpisodeSandboxLevels.prefab`，14 项：标识符 `S-1`…、`m_starBoxCount`、loader 路径），竞速是一个 `RaceLevels`（`EpisodeRaceLevels.prefab`，8 项：`R-1`…、排行榜 ID、可解锁零件、loader 路径）。`GameData` 用 `m_episodeLevels`（列表）、`m_sandboxLevels`、`m_raceLevels` 三个字段引用它们（`Game/Core/GameData.cs:267-271`）。`GameManager.EpisodeType`（`Undefined/Normal/Sandbox/Race`）在三者之间分支。
- **关卡靠字符串和下标找。** `GameManager.CurrentLevelLoader()`（`Game/Core/GameManager.cs:474`）把三类数据里的 `levelLoaderPath` 去掉 `Assets/Resources/` 和扩展名后 `Resources.Load`；路径大小写与磁盘不一致（数据里是 `Levels/Episode_1/Level_21_loader.prefab`，磁盘是 `levels/episode_1/level_21_loader.prefab`），能用只因为 macOS 文件系统和 Resources 不分大小写。主线关卡按 `m_levelInfos` 的下标加载（`LoadLevel(int)`），关卡号标签由下标算出：每第 5 关是星级关，标罗马数字，其余是 `n - n/5`（`LevelSelector.DifferentiatedLevelLabel`），所以 `1-I`、`1-5` 这些标签只是位置的函数；"特殊关"判断也是 `index % 5 == 4`（`GameManager.cs:762`）。沙盒标签是标识符去掉 `S-`，竞速去掉 `R-`。
- **包按关卡选，不按章节选。** 进关时 `Loader` 从 loader 的 `m_data.AssetBundle` 读包名（`Loader.cs:43`），是每关自己的：主线一章一个包，但 14 个沙盒分在两个包里（10 个在 `Episode_Sandbox_Levels`，如 `level_sandbox_04_loader.prefab:231`；4 个在 `Episode_Sandbox_Levels_2`，第 1、4、6 章的沙盒各一个（第 6 章的是暗沙盒，`episode_6_dark sandbox_loader.prefab:705`）和 `episode_mm`）。另有 `Bundle.GetAssetBundleID(int episodeIndex)`（`Game/Core/Bundle.cs:187`）给主线章节一个手写的下标到包序号映射，供章节按钮判断"内容不可用"和截图工具用。第 (d) 步删掉 `m_data` 以后，每关的包名就没有来源了。
- **章节下标是存档数据。** `GameData.m_episodeLevels` 的顺序是第 1、3、4、2、5、6 章（`GameData.asset:496-502`），下标 0 到 5 按这个顺序，不是按章节号。它进了存档键（`MinimumLockedLevel<下标>`、`RowUnlockStarEffect(下标, 行)`），也作为值存进存档（每日挑战的 `DailyChallenge_<n>_EpisodeIndex` 和 `_LevelIndex`），还拼进蛋糕赛道的标识（`CakeRaceInfo.UniqueIdentifier`，`"{章节下标}-{关卡下标}_{赛道}"`，离线对手的基线和随机种子由它决定）。关卡选择场景里的 `LevelSelector` 也只存一个章节下标，打开时从 `GameData.m_episodeLevels[下标]` 读关卡列表（`LevelSelector.cs:198`）。
- **场景直接引用旧数据。** `RaceLevelSelection.unity` 引用 `EpisodeRaceLevels.prefab`，`SandboxLevelSelection.unity` 和 `EpisodeSelection.unity` 引用 `EpisodeSandboxLevels.prefab`（序列化字段 `m_raceLevels`、`m_sandboxLevels`）。
- **"当前关卡"是几个字段，写在九处。** `m_currentLevel`（下标）、`m_currentLevelName`、`m_currentSandboxIdentifier`、`m_currentRaceLevelIdentifier`、`m_currentEpisodeType` 由 `GameManager` 的 `LoadLevel(int)`（下一关、重玩都走它）、`LoadSandboxLevel`、`LoadRaceLevel`、`LoadRaceLevelFromLevelCompleteMenu`、`LoadUnlockedLevelFromLevelCompleteMenu`、`LoadStarLevelTransition`（先进星级关过场，再由 `LoadStarLevelAfterTransition` 进 `LevelStub`）、`LoadLevelAfterCutScene`、`OpenEpisode` 系列和 `InitializeTestLevelState`（从关卡场景直接开 Play）分别写，各写一部分；有几处直接调 `Loader.LoadLevel`，不经 `LoadLevel(int)`（`GameManager.cs:553-575、595-614`）。`Loader.LoadLevelAsync` 在进 `LevelStub` 和每次进过场（`Cutscene`、`StarLevelCutscene`，`DailyChallenge` 与 `CakeRaceIntro` 除外）之前都调 `CurrentLevelLoader()` 取包名（`Loader.cs:40`），读到的是这些字段此刻的值；章节的开场、中场、结尾过场并不设当前关卡：`CurrentLevelLoader()` 用上一次留下的下标去取**刚打开的这一章**的关卡，靠它把这一章漫画所在的包加载回来（见"运行时"）。
- **章节按钮有自己的包名。** `EpisodeButton` 先用序列化的 `m_episodeBundleName`，空了才按章节种类取默认（沙盒 `Episode_Sandbox_Levels`、竞速 `Episode_Race_Levels`、主线 `Bundle.GetAssetBundleID`）；四个沙盒按钮序列化的是 `Episode_Sandbox_Levels_2`（Skull `:3567`、FOD `:1104`、Statue `:671`、LPA `:411`）。这个名字决定"内容不可用"；它也拼进 `<包名>_new_content` 键，但所有 16 个 `EpisodeButton*.prefab` 的 `m_newContent` 都是空的，这个键从来不读不写，是死数据。
- **存档键是旧名拼出来的**（`Game/Saves/ProgressKeys.cs`）：关卡用场景名（`<场景名>_stars`、`_completed`、`_challenge_<n>`、`<场景名>_part_unlocked_<零件>`），章节用关卡选择场景名（`<章节名>_3starred`）和**章节下标**（见上条），沙盒用标识符（`sandbox_unlocked_S-1`，旧格式还有按数字的 `S-<n>`），竞速用标识符（`race_level_unlocked_R-1`、`race_level_part_unlocked_<R-n>_<零件>`），`<包名>_new_content` 是死键（见上条）。277 个场景名大小写不敏感地唯一，loader 文件名等于场景名的小写；其中 3 个沙盒的场景名带空格（`Episode_6_Dark Sandbox` 等）。
- **关卡内容不在这些数据里。** 一星、三星蓝图、时间目标、零件数这些都是 `LevelManager` 等组件上的关卡数据字段，已经烘焙进关卡 prefab；`GameData` 一启动就加载，章节数据里只存 loader 路径字符串，所以加载章节列表不会把 277 关和它们的模板拉进内存。

约束：

- 行为不变：存档键一个字节不变；关卡顺序、标签、解锁规则（主线按 `MinimumLockedLevel`、星级关按 `m_starLimits`、沙盒和竞速按各自的键）不变；`UnityEngine.Random` 和实例化顺序不受影响。
- 章节和关卡的元数据要在进关之前就可用（章节选择、关卡选择、星数统计都读它），关卡内容要按需加载；终态里关卡内容进章节包（[烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md) 第七节），元数据不能因此被锁进包里。
- 与 I2 的规则一致：`ResourceId` 的语法（`[a-z0-9_]+:[a-z0-9_]+(/[a-z0-9_]+)*`）、原版 ID 合并后永不改名、旧值只经过冻结表、注册表的枚举顺序由已有的来源顺序定、查不到就记错误。

## Decision

### 一、ID

- 章节：`rs:episode_1` 到 `rs:episode_6`（按章节号，也就是 `m_label`，不按 `m_episodeLevels` 的下标；下标只在旧名表里）、`rs:race`、`rs:sandbox`。洞穴关不是一章，它们是主线章节里的星级关（数据上已经是：`Episode1Levels` 的 45 项里混着 `Episode_1_Cave` 的 9 个 loader）。
- 关卡：`<章节 ID>/<场景名小写，空格换成下划线>`，例如 `rs:episode_1/level_05`、`rs:episode_1/level_23`（洞穴关，loader 在 `episode_1_cave` 文件夹，但属于第 1 章）、`rs:episode_1/test28`、`rs:race/level_race_02`、`rs:sandbox/level_sandbox_04`、`rs:sandbox/episode_6_dark_sandbox`。场景名已经是存档键、全局唯一、不随关卡顺序变，是最稳的来源；嵌在章节下是 I2 给出的写法，也让模组关卡天然分组。
- 和零件一样，原版 ID 写死在表里，不在运行时由场景名推导；推导规则只用来生成这张表一次，之后只能加，不能改。

### 二、冻结的旧名表（Game 程序集，不进公开 API）

- `LegacyLevelIds`：277 行 `(关卡 ID, 场景名, 沙盒或竞速标识符, 旧章内下标)`。存档键全部经它拼：`ProgressKeys.LevelStars(LegacyLevelIds.SceneName(id))` 得到的仍是 `Level_05_stars`；每日挑战存的关卡下标和蛋糕赛道标识里的关卡下标也经它得到。
- `LegacyEpisodeIds`：8 行 `(章节 ID, 章节名即关卡选择场景名, 旧章节下标)`。旧章节下标就是今天 `m_episodeLevels` 的下标，按第 1、3、4、2、5、6 章的顺序是 0 到 5（`rs:episode_2` 的下标是 3，`rs:episode_3` 是 1），竞速和沙盒没有。凡是今天用章节下标的地方（`MinimumLockedLevel<下标>`、`RowUnlockStarEffect`、每日挑战存的下标、蛋糕赛道标识、`LevelSelector`）都经这张表取下标，不用注册顺序或章节号；`<章节名>_3starred` 也经它拼。`<包名>_new_content` 是死数据（见 Problem），D2 连同 `m_newContent` 一起删掉，不进表。
- 两张表与 `LegacyPartIds` 同法：是旧拼写唯一的真相，`LevelDefinition`/`EpisodeDefinition` 不带 `legacyName` 字段；模组关卡和章节没有旧名，它们的存档键由 I5 在模组档案里定。资源 ID 笔记说"`LegacySaveName` 随 `LevelDefinition` 落地"，本篇把它落成表而不是字段，理由同零件（一处真相、公开 API 不暴露原版兼容细节）。
- `tools/namecheck` 给两张表各存一份快照（像 `save-enum-names.txt`），行只能追加；EditMode 测试核对每个场景名、标识符都对得上一个 loader。

### 三、类型（`RiseAndSwine.Modding`，都是 `ContentDefinition`）

`EpisodeDefinition`：

- `Kind`：`Normal`、`Sandbox`、`Race`，对应 `GameManager.EpisodeType` 的三个有效值；三类章节合成一个类型，种类决定标签和解锁规则走哪条代码路径，规则本身留在游戏代码里不动。
- `Levels`：按顺序的**关卡 ID 列表**（`ResourceId`），不是对 `LevelDefinition` 的直接引用。顺序就是今天 `m_levelInfos`/`Levels` 的顺序，关卡下标、星级关位置和标签都由它推出，标签不存。每次用到时经 `Levels` 注册表解析成定义，所以模组用 `Registry.Override` 换掉的关卡定义，章节自动用新的；章节里一个解析不出的 ID 记错误（注册表的规矩）。
- `Label`（`1`）、`DefaultBundle`（这一章关卡默认的资源包，也是章节按钮判断"内容不可用"的包，取代 `Bundle.GetAssetBundleID`）、`TotalLevelCount`、`ShowStarLevelTransition`、两段音乐覆盖（照旧延迟引用）。成就名和 Flurry ID 是死数据，不搬，随旧组件一起删：成就名除了这三个类自己的属性没人读（项目里没有成就系统），Flurry ID 只被 `GameManager.ScreenFlurryIdentifier` 读，而它没有调用方。

`LevelDefinition`：

- `Content`：关卡内容的**延迟引用**，不是对 prefab 的直接引用。今天指向 Resources 里的 loader（路径由生成器从真实资产路径写入，大小写与磁盘一致），第 (d) 步之后指向烘焙关卡，第七节之后指向包里的烘焙关卡（包名来自关卡的 `Bundle`，空则章节的 `DefaultBundle`）。直接引用会让 `GameData` 一加载就把全部关卡和它们的模板拉进内存，今天的字符串路径正是为了避开这一点。延迟引用是字符串，所以有检查：EditMode 测试解析每个定义的 `Content`，必须正好找到一个对应的资产。
- `Bundle`：这一关进关前要加载的资源包，空就用章节的 `DefaultBundle`。今天每关的包名来自 loader 的 `m_data.AssetBundle`，生成器照抄：主线和竞速与章节默认相同，留空；10 个沙盒是默认的 `Episode_Sandbox_Levels`，另外 4 个（含暗沙盒和 `episode_mm`）填 `Episode_Sandbox_Levels_2`。这样第 (d) 步删掉 `m_data` 之后包名仍有来源，第七节换包布局时也只改这两个字段。
- 只在某类章节里有意义的数据：`StarsToUnlock`（主线星级关，来自今天 `m_starLimits` 的对应项，非星级关为 0）、`StarBoxCount`（沙盒）、`LeaderboardId` 与可解锁零件（竞速，零件用 I2 的 `ResourceId`）。
- `Ambient`：这一关循环播放的环境音（`LevelAmbient`，`None` 为没有）。原版在 `LevelManager.OnDataLoaded` 里按背景对象名探测场景得出，H5 第 2b 步把每关的结果写进定义，见[关卡环境音](../../implemented/architecture/2026-12-10-level-ambient-data.md)。
- 关卡内容不搬：蓝图、时间目标、零件数、关卡物件都留在关卡 prefab 里（今天就在，已烘焙）。`modding.md` 列的"bundled contraptions"不进定义：它们是关卡数据设置的 `LevelManager` 字段，进关时随关卡加载；放进定义就有两份，还会让元数据引用蓝图资产。

### 四、注册表

- `Episodes`：原版按今天的顺序注册：`m_episodeLevels` 的 6 章（这个顺序就是旧章节下标），然后竞速、沙盒；模组章节在原版之后按模组加载顺序。
- `Levels`：按章节顺序、章内按关卡顺序注册。
- 和 `Parts` 一样：注册完冻结，枚举只走 `All`，查不到记错误；建表不调 `UnityEngine.Random`、不实例化、不触发组件回调。

### 五、运行时

**当前关卡只有一处写入（D1）。** `GameManager` 加一组私有的写入方法，是写当前关卡的唯一地方：每个字段一个写入方法（`SetCurrentLevelIndex`、`SetCurrentLevelName`、`SetCurrentSandboxIdentifier`、`SetCurrentRaceLevelIdentifier`），ID 跟着场景名走，由 `SetCurrentLevelName` 经 `LegacyLevelIds` 一并写下（`GameManager.CurrentLevelId`）；每个入口**只调它今天写的那几个字段的写入方法**，其余字段保留上一次的值，因为今天有代码读这些旧值（见下）。各入口今天写的字段，D1 原样保留：

- `LoadLevel(int)`：下标和场景名（不写章节种类和标识符）；下一关、重玩都走它。`LoadNextLevel` 在调它之前多写一次下标（`GameManager.cs:454`），与 `LoadLevel(int)` 写的值相同，D1 删掉这一句。
- `LoadSandboxLevel`：沙盒标识符、场景名，没有沙盒选择器时还有章节种类；**不写下标**。
- `LoadRaceLevel`、`LoadRaceLevelFromLevelCompleteMenu`：竞速标识符、场景名、章节种类（后者还写章节名）；**不写下标**。
- `LoadStarLevelTransition`、`LoadLevelAfterCutScene`：下标和场景名。
- `InitializeTestLevelState`（从关卡场景直接开 Play）：场景名取活动场景名或场景里 loader 的名字，可能不对应任何注册的关卡；这时 ID 为空（`ResourceId.None`），记一条错误，其余照旧。
- `LoadUnlockedLevelFromLevelCompleteMenu` 在代码和数据里都没有调用方（`Assets/`、`tools/` 都查过），D1 删掉，不迁移。
- `OpenEpisode` 系列只写章节层面的状态（种类、章节名、章节下标、关卡列表），不算写当前关卡，照旧。

读旧值的地方照旧：沙盒和竞速关卡里下标是上一次的值，`DailyChallengeDialog.cs:131` 和章节过场（下一条）都会读到它。D1 由 `tools/namecheck`（Roslyn，按字段找赋值）守着：除这组写入方法外，没有代码写下标、场景名、沙盒和竞速标识符这四个字段和 ID。存档键检查（`SaveKeys`）原来从字段的赋值读出键的拼法，现在跟着私有写入方法的调用处读参数，所以 `UndefinedSandboxFile_stars` 这类键仍在快照里。D2 再把"每个入口调哪几个写入方法"存成 namecheck 快照（`expected/current-level-writers.txt`）：哪个沙盒或竞速入口多写了下标，`DailyChallengeDialog` 和章节过场读到的旧值就变了，快照一变就要对照本节评审。`SetCurrentLevelName` 查不到关卡一律记错误，只有调用方传入"来源已记过错"的占位名（`SandboxSelector.FindLevelFile` 的 `UndefinedSandboxFile`）时不再重复记；从关卡场景直接开 Play 时撞上这个名字也照样记错误。

**章节过场仍按"打开的章节 + 旧下标"找包。** 章节的开场、中场、结尾过场（`LoadOpeningCutscene`/`LoadMidCutscene`/`LoadEndingCutscene`）不设当前关卡。`Loader` 进过场前调 `CurrentLevelLoader()`，它返回 `m_levels[m_currentLevel]`：`m_levels` 是**刚打开的这一章**的关卡列表（`OpenEpisode` 换掉了它），`m_currentLevel` 是上一次留下的下标；下标越界就返回空，不加载包。所以加载的是这一章的包，而过场的漫画页（`BundleTexture`，例如 `Episode2a_Start.unity:902` 的 `Episode_2_Levels`，14 个章节过场都有）正是从这个包里取的；回到章节选择时所有章节包都被卸掉（`Bundle.cs:279-288`），正常路线上只有这一次查找会把漫画的包加载回来。设计照此分开：
- 章节过场：照旧用打开的章节的关卡 ID 列表在旧下标处的那一关，取它的包；越界不加载。不用当前关卡 ID（那会是另一章、沙盒或竞速的关卡，新档上则没有）。
- `LevelStub`、星级关过场（`StarLevelTransition`）、`LoadLevelAfterCutScene`：用当前关卡 ID。对原版这与今天的查找结果相同，因为这三条路都刚写过下标。

进关的路径，今天和每一步之后：

1. 今天：`GameManager.CurrentLevelLoader()` 拼出 Resources 路径加载 loader prefab；`Loader.LoadLevelAsync` 加载 loader 的 `m_data.AssetBundle`，等它就位，再加载 `LevelStub` 场景；`LevelStub` 实例化 loader，`LevelLoader.Awake` 按 `m_dataSource` 读 `.bytes`，或把烘焙关卡（`m_bakedLevel`）交给 `BakedLevelLoader.TryLoad`。
2. D1、D2 之后：同一条路，只是 loader 路径和包名改从当前关卡定义取（`Content`、`Bundle`）。loader prefab 和它对烘焙关卡的直接引用都不变，所以 D1、D2 不动加载本身。
3. 第 (d) 步之后（已完成）：`.bytes`、`ObjectDeserializer` 和 loader 的二进制读取器删掉，loader prefab **留下**，只剩 `m_sceneName`、`m_singletonSpawner` 和对烘焙关卡的直接引用 `m_bakedLevel`；`Content` 仍是它在 Resources 里的路径，`LevelStub` 照旧实例化它，它照旧把烘焙关卡交给 `BakedLevelLoader`，加载过程本身（逐条记录、同一个加载标志、同样的 `OnDataLoaded`）不变。留下 loader 是为了发货：烘焙关卡不在 Resources、也不在任何包里（`BakedLevelReferenceTests` 要求它们不进包），今天只因为 Resources 里的 loader 直接引用它们才进 player；定义对内容是延迟引用，删掉 loader 就没有东西把烘焙关卡带进 player 了。`ReleaseBuildSteps.StageAssetBundles`（`ReleaseBuildSteps.cs:23`）只复制 manifest 里的包，与此无关。`BakedLevelReferenceTests` 继续要求每个 loader 引用自己的烘焙关卡，D2 的测试要求每个定义的 `Content` 解析到一个 loader。
4. 第七节之后：`Content` 改指包内的烘焙关卡，先加载依赖（共享的模板包），再加载关卡的包，从包里取烘焙关卡。


- `CurrentLevelLoader()` 在 D2 改成解析定义的 `Content`（按上面两种情形取关卡）；下标、场景名、标识符仍可从定义和旧名表得到，读它们的代码一处一处换，不改行为。D2 里游戏只经 `LevelRegistry` 读章节和关卡：主线章节按旧下标（`MainEpisodes`，经 `LegacyEpisodeIds`），竞速和沙盒是 `rs:race`、`rs:sandbox` 两个章节，每章的关卡在注册表冻结后解析一次（`LevelsOf`）；场景名和标识符经旧名表（`level.SceneName()`、`level.Identifier()`），存档键的拼法逐字节不变（namecheck 的存档键快照不变）。
- `Loader.LoadLevelAsync` 加载当前关卡定义的包（`Bundle`，空则第一个列出它的章节的 `DefaultBundle`，`GameManager.CurrentLevelBundle()`），不再为读包名先加载 loader prefab；loader 只在 `LevelStub` 实例化它时加载，只差加载时机，不碰物理和随机数。`EpisodeButton` 保留序列化的 `m_episodeBundleName`（四个沙盒按钮的 `Episode_Sandbox_Levels_2` 照旧），只有它为空时才取章节的 `DefaultBundle`（今天取 `Bundle.GetAssetBundleID` 和两个写死的包名）。
- 选择器不引用定义资产：`RaceLevelSelector`、`SandboxSelector` 经注册表按 ID 取竞速和沙盒章节，`LevelSelector` 保留序列化的旧章节下标，经 `LegacyEpisodeIds` 取章节（与 `EpisodeButton` 的下标同理）。场景里序列化一个定义资产的引用，会绕过注册表，`Registry.Override` 换掉的章节对它不起作用，理由与"章节直接引用 `LevelDefinition`"相同（见 Alternatives）。所以三个场景只删掉过时的 `m_raceLevels`、`m_sandboxLevels` 一行。
- `GameProgress.Awake` 也调一次 `LevelRegistry.Initialize`（同一份 `GameData` 只建一次）：存档升级和星数统计读关卡，而它可能比 `GameManager` 先醒来。
- 搬数据时核实过的两处原版数据：第 5 章 `m_starLimits` 有 9 项，但它只有 30 关、6 个星级关，后 3 项从来读不到（`CurrentStarLevelUnlocked` 和 `GetStarLevelStars` 在越界读它们之前，先越界读了关卡列表），不搬；竞速奖励显示的 `m_levelNumber` 全部等于标识符去掉 `R-`，与关卡标签同一规则，不存，由标识符推出。两处都由 D2 的 EditMode 检查在旧 prefab 删掉之前核对过。
- 第 (d) 步删掉 `.bytes` 以后，竞速包和两个沙盒包就空了，随之删掉：这些关卡和章节的 `Bundle`/`DefaultBundle` 已清空，`Loader` 不再等任何包；`EpisodeButton` 的"内容不可用"判断是"不需要包就可用"（`EpisodeButton.IsAvailable`），竞速、沙盒不会因为包没了被标成不可用；沙盒按钮序列化的包名一并清空。
- I4 的 `LevelLoaded` 用当前关卡 ID 填 `Level`。

### 六、模组（I5 的事，这里只定接口）

- 数据模组在资源包的目录资产里列出自己的 `EpisodeDefinition`/`LevelDefinition`，关卡内容在同一个包里；`Content` 的延迟引用指向模组自己的包。
- 覆盖原版关卡就是 `Registry.Override(rs:episode_1/level_05, 新定义)`：换的是整个定义（元数据、`Content` 和 `Bundle`），ID 不变。被覆盖的关卡从**新定义的包**加载，也就是模组自己的包，不加载原版章节的包；原版旧名表仍把这个 ID 映射到 `Level_05` 的键，但模组玩法用自己的存档档案（I5），原版存档不会见到被覆盖的关卡。
- 第一版里模组关卡的包自带它用到的模板和资产（与[模组加载器](../../proposed/architecture/2026-12-05-mod-loader.md)一致），不依赖原版包的布局；原版章节的包可以共用一个原版模板包（[烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md) 第七节）。两条不冲突：复制进模组包的模板是那个模组自己的一份对象，只被它的关卡用，不会和原版关卡的模板混用。以后若让模组包依赖原版模板包，要在第七节的笔记里另定依赖加载和版本规则。

### 七、PR 顺序

| 顺序 | 分支 | 内容 | 依赖 |
|---|---|---|---|
| D1 | `refactor/i3-level-registries` | 两种类型进 Modding；`LegacyLevelIds`/`LegacyEpisodeIds` 与快照；`Episodes`/`Levels` 注册表在内存里从今天的三类数据建（像 I2-4 的 `PartRegistry`），章节存关卡 ID 列表，`Content` 先取今天的 loader 路径；`GameManager` 的一组写入方法成为写当前关卡的唯一地方，每个入口只写今天写的字段；删 `LoadNextLevel` 里多余的一次写和没有调用方的 `LoadUnlockedLevelFromLevelCompleteMenu`；`CurrentLevelLoader()` 和 `Loader` 的找包方式不动。不改任何资产和落盘格式 | 无 |
| D2 | `refactor/i3-definition-assets` | 按提交分步：定义补上旧 prefab 的字段（公开 API 只增）；注册表先在内存里从旧 prefab 建全，导航、包名、解锁和星数统计改读注册表，存档键经旧名表；一次性迁移脚本 `LevelDefinitionMigration`（带 dry-run）从内存注册表和 loader 写出 8 个章节、277 个关卡定义资产，`GameData` 改列这些资产；注册表改登记资产，`Loader`、`EpisodeButton` 改读定义的包名；最后删 `Episode*Levels.prefab`、`Episode`、`SandboxLevels`、`RaceLevels`、`EpisodeLevelInfo`、`Bundle.GetAssetBundleID`、`EpisodeButton.m_newContent` 和迁移脚本，三个场景、`GameData.asset` 和 16 个章节按钮 prefab 里的过时字段手改 YAML 删掉（每处一个字段）。选择器和 `LevelSelector` 不引用定义资产（见运行时）。资产要 Unity 写：迁移在"注册表仍读旧 prefab"的那个提交上跑，生成的资产作为一个提交插在"注册表登记资产"之前（名字是数据第 6、7 类：prefab 序列化字段和脚本 GUID，按规则由主代理批准、另一家模型评审） | D1 |
| (d) | 烘焙笔记的第 (d) 步（已完成，[删掉二进制关卡路径](2026-12-10-delete-binary-level-path.md)） | 删 `ObjectDeserializer`、`.bytes` 和 loader 的读取器，loader prefab 留作 Resources 里对烘焙关卡的引用；删掉变空的竞速和沙盒包，清空它们的包名，去掉进关前对它们的等待，`EpisodeButton` 不需要包时算可用 | 全部单位切到 `Baked`（#459–#463、#485、#486）、D2；原定也等 I2-7，实际先于 I2-7b 合并，理由见那篇 |
| 七 | 另写笔记 | 烘焙关卡与模板进包；`Content` 改指包内资产；依赖加载 | (d) |

D1、D2 不依赖第 (d) 步，可以先做；第 (d) 步因此只删旧路径，不再同时改"关卡怎么被找到"。

## Alternatives considered

- **关卡 ID 不分章节（`rs:level_05`）。** 最短，场景名本来就全局唯一；但模组关卡没有自然的分组，`rs:` 下的 277 个名字里 `test28` 这类来自原版的内部名也看不出属于哪一章，I2 已经用 `rs:episode_1/level_05` 作为例子。
- **按 loader 文件夹拼 ID（`rs:episode_1_cave/level_23`）。** 机械地从磁盘路径来，不用决定洞穴关归哪一章；但文件夹是资产组织，不是游戏结构：洞穴关在第 1 章的关卡列表里、用第 1 章的解锁和星数，按文件夹拼会让一个章节的关卡散在两个 ID 前缀下，而且第 (d) 步之后 loader 文件夹本身要消失。
- **按标签拼 ID（`rs:episode_1/1_5`）。** 玩家看得懂；但标签是关卡位置的函数，调整一章的顺序（或模组往原版章节插关）就会改掉别的关卡的 ID，违反"原版 ID 永不改名"；`1-I` 这样的标签也要另行转写。
- **旧名做成定义上的字段（`LevelDefinition.LegacySaveName`，资源 ID 笔记和 `modding.md` 的写法）。** 读的地方离数据近，省一张表；但零件已经定了"旧值只在一张冻结表里"的规矩，理由同样成立：两处真相会漂移，模组定义也会有一个对它无意义的字段，而且这个字段会进公开 API。
- **保留三个类（`Episode`、`SandboxLevels`、`RaceLevels`），只给它们加 ID。** 改动最小；但模组要分别理解三种章节，注册表也得是三个，覆盖规则要写三遍；三者的差别（标签、解锁）本来就是代码里按 `EpisodeType` 分支的规则，种类字段足以表达。
- **场景和 `LevelSelector` 序列化引用章节定义资产（本篇上一版 D2 的写法）。** 在 Inspector 里点得过去，选择器不用知道 ID；但序列化引用绕过注册表，模组用 `Registry.Override` 换掉的章节对它不起作用，三个场景还得由 Unity 改写。经注册表按 ID 取，场景只删一行过时字段。
- **`Loader` 照旧加载 loader prefab 读 `m_data.AssetBundle`。** 不用改 `Loader`；但第 (d) 步要删 `m_data`，包名本来就要改从定义取，D2 一起改，第 (d) 步只删旧路径。
- **章节直接引用 `LevelDefinition`。** 少一次查表，资产里点得过去；但模组覆盖换的是注册表里的定义，章节若直接引用原来的定义，覆盖对关卡列表不起作用，还得把每个引用它的章节一起覆盖。
- **第 (d) 步删掉 loader，`LevelStub` 里用一个通用组件按路径加载烘焙关卡（本篇上一版的写法）。** 少 277 个 prefab；但烘焙关卡今天只靠 Resources 里的 loader 引用才进 player，删掉 loader 就得把烘焙关卡挪进 Resources（多一套按字符串找的路径，烘焙笔记否过）或者进包（第七节的事）。留下 loader 当引用最省事。
- **定义直接引用关卡 prefab。** 类型安全、不需要路径检查；但定义随 `GameData` 一启动就加载，直接引用会把 277 关连同模板全部拉进内存（今天的章节数据只存路径就是为此），终态里关卡还要进包，player 里的定义不能直接引用包里的资产。
- **标签存在关卡定义上。** 模组可以自定标签；但原版标签完全由位置算出，存一份就会和顺序漂移；模组章节需要自定标签时再给 `EpisodeDefinition` 加一种标签规则，不在每关上存。
- **蓝图与时间目标也搬进定义（`modding.md` 的设想）。** 关卡选择界面可以不进关就显示它们；但它们是关卡数据字段、已经烘焙进关卡 prefab，搬出来就是两份；今天的关卡选择也不显示它们。
- **一章一个包，包名只放在章节定义上（本篇初稿的写法）。** 字段最少，章节按钮和进关读同一个值；但沙盒分在两个包里（GPT 审 #493 指出），一章一个包会让 4 个沙盒进关时加载错包、找不到数据。按关卡存包名、章节给默认值，原版数据照抄就对。
- **现在就把定义放进章节包。** 一步到终态；但章节选择和关卡选择在进关之前就要读全部元数据，定义进包就得在启动时加载所有章节包；而且第七节的包布局（共享模板包、依赖加载）还没定。

## Verification

- D1：每个关卡和章节都有 ID；除那组写入方法外没有代码写当前关卡的四个字段（namecheck），每个入口只写今天写的字段、写进同样的值；注册表的顺序与今天的列表逐项相同；两张旧名表的快照覆盖 277 关和 8 章，由旧名拼出的每个存档键与今天逐字节相同，旧章节下标与 `GameData.m_episodeLevels` 的顺序（第 1、3、4、2、5、6 章）逐项相同（测试直接读 `GameData.asset`）（对维护者存档的存档操作追踪 `PartSampleTests` 不变）；`Strict` 基线一字不改。
- D2：一条 Play 模式测试：玩一关 A 章的关卡，回章节选择，打开 B 章的开场过场，断言加载的是 B 章的包（截图工具在过场前会把六个章节包都加载好，抓不到这一类问题）；这条排在 D2，因为 D1 不改 `CurrentLevelLoader()` 和 `Loader` 的找包方式，D2 才改（`PlayModeSmokeTests.EpisodeCutsceneLoadsItsEpisodesBundle`：第 1 章 1-1 之后打开第 2 章的开场过场，断言 `CurrentLevelBundle()` 是 `Episode_2_Levels`，包在场时也已加载）。所有关卡定义的 `Content` 都能解析到唯一资产（路径与磁盘大小写一致），每关的有效包名（`Bundle` 或章节默认）与它 loader 的 `m_data.AssetBundle` 相同，每个章节按钮的有效包名与今天相同（EditMode 测试 `LevelRegistryTests`）；旧 prefab 删掉之前，内存注册表与旧 prefab、资产与内存注册表逐字段相同（同一组测试在中间提交上，迁移脚本写完也逐行回读对照 dry-run）；三个场景不再引用旧 prefab；章节选择、关卡选择、解锁、星数统计、进关、下一关、重玩在 Play 模式冒烟和截图对比里与改动前相同；`Episode*Levels.prefab` 与三个旧类删除后没有残留引用（名字守护）。旧 prefab 删掉之后，定义资产是这些数据唯一的来源：namecheck 把每个定义资产的数据（星级关解锁星数、星星箱数、竞速排行榜与可解锁零件、包名、关卡顺序）存成快照 `expected/level-definitions.txt`，改了就要评审。I2-7 的零件字段样本 `Assets/Tests/Samples/Expected/PartFields.txt`（#453）随 `EpisodeRaceLevels.prefab` 少了 108 个 `UnlockableTier.m_part`：这些零件已作为 `ResourceId` 存进 8 个竞速关卡定义，经 `LegacyPartIds` 换算后与样本里的旧整数逐项相同（合并 main 时比对过），I2-7 不再迁移它们。样本跳过 `LevelDefinition` 和 `EpisodeDefinition` 资产：样本把每个 `ResourceId` 当零件，而定义里的 `m_id` 和章节的关卡列表是关卡、章节 ID，交给 `LegacyPartIds` 会报错；这两类资产的数据（含竞速可解锁零件）由 `level-definitions.txt` 快照守着。
- 公开 API 快照（`tools/namecheck/expected/modding-api.txt`）只增不改，`ModdingApi.Version` 补丁号加一。

- 第 (d) 步：每个关卡定义的 `Content` 解析到 Resources 里一个引用烘焙关卡的 loader，主线关卡的有效包名是原表的章节包且 `Bundle.prefab` 列着它，竞速和沙盒没有包名，竞速和沙盒按钮在包删掉后仍可用（EditMode 测试 `LevelRegistryTests`）；每个烘焙关卡都过 `BakedLevelLoader.Validate`（`LevelBakeTests.EveryBakedLevelValidates`）；严格回放和 SimHost 要求每关都加载了烘焙关卡（`LevelLoader.Loaded`）。player 两源检查随二进制数据删掉。

## Consequences

- **删旧 prefab 和类属于名字是数据。** `Episode` 等组件的脚本 GUID 和序列化字段被 `GameData.asset` 和三个场景引用（见 Problem）；D2 先迁移这些引用再删，名字守护测试兜住残留。
- **章节下标是存档数据。** 它按 `m_episodeLevels` 的顺序（第 1、3、4、2、5、6 章），进了存档键、每日挑战存的值和蛋糕赛道标识；任何地方改用章节号或注册顺序代替它，玩家的解锁、每日挑战和离线对手就会读错。旧名表的快照、读 `GameData.asset` 的测试和存档追踪测试守着它。
- **路径大小写。** 今天能用靠的是不分大小写；生成器写真实路径以后，任何区分大小写的平台（Linux player、未来的 Android 文件系统）反而更安全，但写错一次就是关卡加载失败，由解析测试兜住。
- **与在途 PR 的先后。** D1 改 `GameManager` 的关卡导航，与 I2-5d 到 I2-7、H3 的命名空间与字段改名可能冲突；按惯例排在它们之后开分支，冲突时以它们为准。
