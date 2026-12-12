# Agent Note: 删掉二进制关卡路径（I3 第 (d) 步）

Status: implemented

## Problem

277 关已全部切到烘焙关卡（#459–#463、#485、#486，每个 loader prefab 都是 `m_dataSource: 1`），D2（#498）之后包名和 loader 路径也都从关卡定义取（[关卡与章节定义](2026-12-09-level-and-episode-definitions.md)）。二进制路径不再加载任何一关，却仍要维护：

- Rovio 的二进制关卡数据：277 个 `*_data.bytes`（约 23 MB，连 `.meta` 约 24 MB），以及读它的 `ObjectDeserializer`、`LevelLoader` 的二进制读取器、`LevelLoader.DataSource` 开关和失败时回退二进制的分支。
- 只能从 `.bytes` 工作的烘焙器（`LevelBaker`、`LevelBakeReport`、`StableFileIds`）和它写的 277 份 `.bake.md` 报告。
- 两源对比：Editor 的 `PhysicsReplayTests.BakedLevelsMatchBytes`/`BakedPilotLevelsMatchBytes`/`BytesLevelsMatchBytes`、`LevelSceneSnapshot`、macOS player 的 `level_source_replay`、Linux 的 `level_parity`，以及本机检查里的全量重烘（约 3 分钟）和 parity（8–20 分钟）阶段、选中它们的 `affected.py level-bake`/`level-parity` 规则和输入清单 `level-bake-inputs.txt`。
- "名字是数据"第 1 条：`[LevelDataName]`、namecheck 的关卡数据名字检查（`ObjectDataCheck`、`LevelDataNames`）和 `LevelDataNameTests`。
- 竞速和两个沙盒包（`Episode_Race_Levels`、`Episode_Sandbox_Levels`、`Episode_Sandbox_Levels_2`）只装 `.bytes`，删掉数据后就是空包，可进关前仍要等它们。

## Decision

### 删掉的

- 数据：277 个 `*_data.bytes` 及 `.meta`，竞速和沙盒三个只剩空文件夹的包文件夹，277 份 `.bake.md`。
- 代码：`ObjectDeserializer`、`LevelDataNameAttribute`（和 22 处 `[LevelDataName]`）、只给它用的 `ComponentHelper`、`LevelLoader` 的 `ReadLevel`/`ReadObject`/`ReadPrefabInstance`/`ReadParentObject`/`ReadPrefabOverrides`、`IBakeSession`、`ReadForBake`、`DataSource`、`EditorDataSourceOverride`、`LoadedDataSource`（换成 `Loaded`）、`m_prefabs`/`m_references`/`m_data`/`m_dataSource` 字段；`BakedLevelLoader` 只给烘焙器用的 `TryGetMember`/`Read`/`Encode`；`AudioOutput.TookOverPlayOnAwake`（只给 `LevelSceneSnapshot` 用）。
- 烘焙器与检查：`LevelBaker`、`LevelBakeReport`、`StableFileIds`、`LevelBakeTests` 的重烘与开关用例、`BakedLevelReferenceTests.BakedLevelsReferOnlyToWhatTheirLoadersKeep`（loader 不再引用模板，换成下面的 `BakedLevelsReferToNothingABundleCarries`）、`LevelDataNameTests`、`ComponentLookupTests`、`LevelSceneSnapshot`、`PhysicsReplay` 的整套关卡来源检查（计划、借用蓝图、比较、`CompleteLevelSourceCheck`）、`MacReplayBuild.ExportLevelSourcePlan`、`compare_macos_players.py level-source`、两个工作流的手动入口、`ScreenshotCapture -rs-capture-level-source`；#516 的 ambient 判据 `LevelAmbientData` 和 `LevelAmbientTests` 也读 `.bytes`，随数据一起删，定义值由 namecheck 的 `level-definitions.txt` 快照守着。
- CI：`affected.py` 的 `level-bake`、`level-parity`、`unity-inputs-key`，`level-bake-inputs.txt`，`local-unity-check.sh` 的重烘与 parity 阶段和 `passed-level-inputs.txt` 账本，`unity_test_plan.py --parity` 和 `PhysicsReplayCoveredByParity` 类别（`Strict` 回到 `PhysicsReplay` 类别，每次照跑）。旧版检查脚本问合并树要 `level-bake` 时得到错误，按"不需要"处理（`test_affected.py` 钉住）。
- namecheck：`ObjectData.cs`、`LevelDataNames.cs`、`unity-members.txt`、`CodeModel` 里为 `[LevelDataName]` 和反射可见性建的模型、`known-unresolved.txt` 里只属于 `ObjectDeserializer` 的五行、`baked-level-enums` 快照里 `data-source` 两行。`DataSource` 删除后没有任何资产再存它的数字，快照规则管的是"存了数字就不许改号"，整类删掉不违反它。

### 留下的

- loader prefab 留在 Resources，只剩 `m_sceneName`、`m_singletonSpawner`、`m_bakedLevel`：烘焙关卡不在 Resources 也不在包里，只靠 loader 的直接引用进 player（[烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md) 第一节）。277 个 loader 的旧键（`m_prefabs`、`m_references`、`m_data`、`m_dataSource`）用脚本删掉，是单独的机械提交。
- `LevelLoader` 里烘焙关卡逐条重放要用的部分：`LoadPrefabInstance`（复制、放置、地形段读取）、`MarkTemplate`、`SendDataLoaded`、地形读取器与 `ScanTerrain`、加载标志。`LevelLoader.DataType` 留着：烘焙关卡的记录表存它的数字。
- 烘焙关卡校验失败时不再回退二进制：在建任何对象之前失败就记错误、什么都不加载；建到一半失败照旧销毁已建对象并停下。回放和 SimHost 要求 `LevelLoader.Loaded`。
- 改名工具：`RenameMembers` 不再生成 `[LevelDataName]`（`list` 不填 `levelDataName`，`apply` 拒绝要它的映射，插入和 using 的代码删掉）；`SourceProof` 仍认这个标志和特性，因为 `tools/format/renames/` 里的映射文件（`h3-cameras*.json`、`h3-level-data-names.json` 等）是各次改名提交的证明输入，要能在那些提交上重跑。同理 `h2-gameplay-core.json` 里 `ObjectDeserializer` 的条目和 `tools/format/namespaces/layout.json` 里已删文件的条目（按迁移前的路径写，此前已有九个已删文件留在里面）都不动。
- `Assets/link.xml` 的三个 `preserve="all"` 全部保留：`Assembly-CSharp` 的理由（包里的组件、按名反射，`reflection-sites.txt`）仍在；`E2d`、`MentalTools` 的原理由（二进制数据按类名加组件、按名设字段）没了，但烘焙关卡把它们当序列化组件带着，去掉后 IL2CPP 裁剪是否仍保住所需成员没有验证，所以不动，只改注释。

### 包

- 删掉 `Episode_Race_Levels`、`Episode_Sandbox_Levels`、`Episode_Sandbox_Levels_2`：资产文件夹（只有 `.bytes`）、`Bundle.prefab` 的三条、`race.asset`/`sandbox.asset` 的 `m_defaultBundle`、四个沙盒关卡定义的 `m_bundle`、四个沙盒章节按钮的 `m_episodeBundleName`、`SandboxSelector` 两个没人读的常量。`CreateAssetBundles` 按资产上的包名建包，没有包名清单；`ReleaseBuildSteps.StageAssetBundles` 只复制 manifest 里的包；其它代码和资产不再提这三个名字。
- `Loader` 遇到空包名本来就不等（D2）；`LevelComplete.LoadRaceLevel` 原来写死等竞速包，包不在 `Bundle.prefab` 里就会一直等下去，改成直接进关。
- `EpisodeButton.IsAvailable(bundle)`：不需要包就可用，否则看 `Bundle.HasBundle`。`LevelRegistryTestSupport` 检查主线关卡的有效包名等于原表、`Bundle.prefab` 列着它，竞速和沙盒没有包名且按钮可用。这个检查从它建在内存里的定义取有效包名（关卡自己的，空则它所在章节的 `DefaultBundle`），不调 `LevelRegistry.BundleOf`：后者读 `GameManager.Initialize` 填的静态表，EditMode 检查不初始化游戏状态。

### 检查改向

- **初始化读取（`LevelInitReads`）**：烘焙关卡的组件醒来时已有关卡值，原版二进制加载器的副本醒来时还是模板值，这个差别仍在，审计仍防回归。模板改从烘焙关卡的 `m_records` 读；"数据设了哪些成员"冻结成 `tools/namecheck/level-set-members.txt`：删除前用旧检查从 `.bytes` 导出（86 个字段、24 个组件类型，没有属性，所以去掉了"设属性跑 setter"那一段）。清单里的类型或字段在代码里找不到、清单为空，都报错，所以改名要连清单一起改。改向后 `--level-init-report` 的表与改向前逐行相同，快照不变。
- **烘焙关卡的覆盖值（新增 `BakedLevelOverrides`）**：删掉之前，关卡字段改名由 `.bytes` 名字检查和全量重烘挡住；YAML 检查（第 6 项）只看 MonoBehaviour 文档的键，不看嵌套实例的 `m_Modifications`，删掉之后改名会让烘焙关卡的值静默丢失。现在 namecheck 用 `FormerNames` 把 `Assets/LevelBaked` 里每条覆盖解析到它覆盖的对象，按字段名或 `[FormerlySerializedAs]` 旧名走完路径，解析不了就报错（现有约 41,000 条全部解析）。
- **烘焙关卡自身**：`LevelBakeTests.BrokenTablesAreRejected` 保留，新增 `EveryBakedLevelValidates`：277 个 loader 的烘焙关卡都要过 `BakedLevelLoader.Validate`，手改坏了表格在测试里失败而不是在关卡里。新增 `RejectedLevelLoadsNothing`：唤醒一个指向别关烘焙关卡的 loader 副本和一个不指向任何烘焙关卡的副本，各记一条错误，`Loaded` 为假、没有建出任何对象、加载标志已清。
- **烘焙关卡不带 bundle 里的东西（新增 `BakedLevelReferenceTests.BakedLevelsReferToNothingABundleCarries`）**：原来的 `BakedLevelsReferOnlyToWhatTheirLoadersKeep` 比的是 loader 的 `m_prefabs`/`m_references`，删掉后烘焙关卡就是 player 里关卡资产的唯一来源。它要防的真问题是同一份资产在 player 和 bundle 里各一份：新检查要求烘焙关卡的传递依赖里没有别关的烘焙文件，也没有任何 bundle 携带的资产（bundle 的资产及其传递依赖）。提交前用 GUID 离线走依赖核过：277 关与 bundle 内容零交集。
- **两条新守卫**：`BakedLevelOverrides` 现在按 Unity 的数组路径文法解析 `propertyPath`（`Array.size` 或 `Array.data[非负整数]`，`data[N]` 之后继续按元素类型的字段解析），写坏或解析不了的段直接失败；`BakedLevelReferenceTests.BakedLevelsReferToNothingABundleCarries` 还要求烘焙关卡的 `m_terrain` 正是本关目录下同名的 `_terrain.bytes`，指向别关地形即失败并报出两关的名字。

### I2-7b 与删除的先后翻转

[资源 ID](../../proposed/architecture/2026-12-05-resource-ids.md) 原定 I2-7（含关卡字段换成 `ResourceId` 的 I2-7b）在删 `.bytes` 之前合并，理由是 I2-7b 要让 `ObjectDeserializer` 临时把整数转成 ID、再从 `.bytes` 全量重烘。I2-7b 还没开工，本步先删。删掉之后烘焙 prefab 就是关卡数据本身：零件字段是嵌套实例上的普通 prefab 覆盖，`PartFields.txt` 样本（#453）本来就把烘焙关卡算在内；I2-7b 的迁移脚本像改写其它 prefab 的覆盖一样改写它们，`BakedLevelOverrides` 保证改名后每条覆盖仍能解析，样本保证数值逐项等于 `LegacyPartIds.ToId(旧值)`。

资源 ID 笔记当时否掉"删 `.bytes` 之后用脚本改写烘焙 prefab"有两条理由，逐条回应：

- "烘焙产物只由烘焙器生成、从不手改，改写后无法再从源头重烘"：这条规矩只在 `.bytes` 是源头时成立。删掉之后烘焙 prefab 本身就是源头，没有可重烘的东西，规矩随之撤销（`AGENTS.md` 改成在 Unity 里像普通 prefab 一样编辑，`Validate` 必须仍接受）。
- "删掉 `.bytes` 之后没有独立的第二条路径证明改写正确"：第二条路径是 `PartFields.txt`。它用旧代码录下每个序列化零件值（烘焙关卡里的也在内，按旧整数写出），迁移后经 `LegacyPartIds.ToInteger` 写回旧整数，文件必须逐字节相同；录样本时烘焙关卡已与 `.bytes` 加载逐字节相同（各单位切换时的两源对比），所以样本就是 `.bytes` 的值。

### #278 的灯池跟进

"把暗关灯池排成原版顺序"已由 #305 和 #310 完成（[灯池恢复原版的创建逆序](../bug-fix/2026-12-06-light-pool-creation-order.md)），不再是未结事项。

## Alternatives considered

- **等 I2-7b 先合并（原定顺序）** — 最强理由：迁移可以从数据重烘，烘焙产物只由烘焙器写，不用脚本改写烘焙 prefab。没选：I2-7b 尚未开工；它的迁移脚本本来就要改写非烘焙 prefab 的覆盖，烘焙关卡的零件字段同样是覆盖，样本和 `BakedLevelOverrides` 足以证明改对；而多留一天 `.bytes`，每个改到烘焙输入的 PR 就多跑一次全量重烘和 parity。
- **留下烘焙器，从烘焙 prefab 往返重烘做确定性检查** — 能保住"只由工具写"的纪律。没选：没有数据源，往返只证明烘焙器能读回自己写的东西，挡不住真正的问题（改名丢值），后者由 `BakedLevelOverrides` 直接查。
- **`LevelInitReads` 动态地从烘焙 prefab 的覆盖推"数据设了什么"** — 不用冻结清单，跟着关卡编辑走。没选：审计比的是原版二进制加载器的行为，原版设了什么是固定事实；新加的覆盖没有原版可比。动态推还要处理嵌套 prefab 的 fileID 和新增组件，冻结清单与旧报告逐行相同更好证明。
- **删掉 `LevelInitReads`** — 二进制加载器不在了，看似没有"两个加载器的差别"可查。没选：对照对象是原版行为，烘焙关卡与原版在初始化时机上的差别依旧存在。
- **保留 `LevelLoader.DataSource`，只是不再读** — 改动更小，枚举数字快照不用动。没选：没有任何资产再存它，留着就是死代码（删掉成员才需要守住数字，整类删掉没有旧数字可错读）。
- **不剥离 loader prefab 里的旧键** — Unity 读时会忽略，下次保存自然去掉。没选：`m_prefabs`、`m_references` 里的 GUID 仍算资产依赖、仍被工具读到，`m_data` 里还留着已删的包名；用脚本删掉、单独一个机械提交，容易审。
- **把 `link.xml` 里 `E2d`、`MentalTools` 的 `preserve="all"` 一起删** — 原理由已经没了。没选：烘焙关卡是否在裁剪后仍完整没有在 player 上验证过，删了出问题只在 IL2CPP player 里看得见。

## Consequences

- **收益**：仓库少约 25 MB（`.bytes` 约 24 MB、报告约 2 MB）；episode 包和安装体积少了 `.bytes`，竞速和沙盒少了三个空包和进关前的等待；本机 Unity 检查不再有全量重烘和 parity 阶段；"名字是数据"少了一整类按字符串反射赋值的数据，关卡值只剩 Unity 的序列化规则一种。
- **代价与已知上限**：关卡不能再从原始数据重建（`.bytes` 和烘焙器只在 git 历史里）；烘焙 prefab 改为手工维护，改动要过 `Validate` 和 `BakedLevelOverrides`；两源对比没了，以后改加载路径只能靠严格回放基线、统计层和截图。`level-set-members.txt` 冻结的是原版数据，新加的关卡值不在里面，这正是它的用意，但新内容的初始化读取不受审计。
- 行为：加载路径不变（所有关卡此前已走烘焙关卡）。改动只有两处：从关卡完成界面进竞速关不再先等竞速包（原来等几帧）；烘焙关卡在建对象之前校验失败时不再回退二进制，而是不加载。

## Verification

- `python3 -I tools/ci/compile-check.py`：Editor、player、`RS_PLAYER_REPLAY`、`RS_CAPTURE` 四种配置的全部程序集无错误。
- `python3 -I tools/check.py`、namecheck `--self-test`（含 `level-set-members.txt`、`BakedLevelOverrides` 的新用例）、`RenameMembers --self-test`（新用例：要 `[LevelDataName]` 的映射被拒）、`tools/ci` 和 `tools/physics-replay` 的单测。
- 改向的 `LevelInitReads` 报告：删除前后 `--level-init-report` 的表逐行相同。
- `Assets/LevelBaked` 里烘焙 prefab 和地形段一个字节都没改（只删了 `.bake.md`），所以不需要也无法再跑全量重烘；Unity 侧由合并队列的本机检查跑 EditMode（`EveryBakedLevelValidates`、`RejectedLevelLoadsNothing`、`BakedLevelReferenceTests`、`LevelRegistryTests`）、PlayMode 冒烟和严格回放。
