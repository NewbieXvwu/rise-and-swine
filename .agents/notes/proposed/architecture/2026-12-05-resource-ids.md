# Agent Note: I2 字符串资源 ID 与冻结的旧整数兼容表

Status: proposed

## Problem

零件的身份是封闭枚举 `BasePart.PartType`（`BasePart.cs:1017`，`Unknown = 0` … `TimeBomb = 48`，`MAX = 49`，数值是隐式的）。模组要加零件，就得往这个枚举里插值，而它的**整数值**写在关卡数据、prefab、装置存档里，**成员名**拼进了 `Progress.dat` 和 `Settings.xml` 的键。插一个值会让所有存档悄悄换零件；改一个成员名会让存档里的零件数清零。[可模组化架构](2026-11-29-modding-architecture.md)（`docs/architecture/modding.md` 的 I2 节）已经定下方向：内容用 `namespace:path` 字符串 ID，旧整数只留在一张冻结的兼容表里，原版存档键不变。那里只有方向和举例，没有盘点，也没有能逐个合并、逐个证明行为不变的步骤。

约束：

- 物理手感是第一原则。按 ID 查找不能改变实例化顺序、`UnityEngine.Random` 的调用次数和顺序、执行顺序。
- 存档只有维护者一个人在用（[改名与存档目录](../../implemented/feature/2026-11-30-product-name-and-save-folder.md)否掉了为假想玩家写的自动迁移），但他自己的存档必须照常读写。
- 关卡正在从 `.bytes` 烘焙成 prefab（I3，[关卡烘焙试点](../../implemented/architecture/2026-12-04-level-baker-pilot.md)），`.bytes` 仍随 player 发货；`ObjectDeserializer` 把数据里的枚举当整数赋给字段。
- 目录与 namespace 的串行机械提交（#275 准备、[目录与 namespace](../../implemented/architecture/2026-12-04-folders-and-namespaces.md)）要在没有别的 C# PR 时单独跑。

## Proposal

### 结论

- 内存里的零件身份改成 `ResourceId`（原版命名空间 `rs`），比较、查表、事件都用它。
- I2 期间**不改任何落盘格式**：装置 XML 的 `partType` 整数、存档键里的成员名、关卡 `.bytes`、prefab/资产/烘焙关卡 YAML 里的整数、配置和文本资产里的名字，一个字节都不变。旧值只经过 `LegacyPartIds` 这一张冻结表进出。
- `Registry<T>` 的枚举顺序就是今天 `GameData.m_parts` 的顺序；今天按枚举数值顺序遍历的三处继续按旧数值顺序遍历。两种顺序不能互相替代。
- 零件实例的身份是**运行时可改写**的：`Balloons2/3`、`Sandbag2/3` 在 `Initialize` 里把自己改成 `Balloon`/`Sandbag`，平衡关节和按类型触发随后按改写后的身份匹配。`BasePart.Id` 读实例的当前身份，不读 prefab 的定义；改写的时点和结果原样保留。
- Unity 序列化字段（`PartCount.type`、`BasePart.m_partType` 等）在 I2-1 到 I2-6 保持整数类型，只加 `Id` 访问器。I2-7 在 `.bytes` 和 `ObjectDeserializer` 还在的时候把它们换成 ID：`ObjectDeserializer` 临时加一个整数到 ID 的转换，烘焙器照旧从 `.bytes` 全量重烘；I3 删除旧路径排在 I2-7 之后。
- `LootCrateType`、`BasePart.PartTier`、`PlayerProgress.ExperienceType` 不开放，只补数值快照；关卡、章节有字符串身份，ID 随 I3 的 `LevelDefinition` 来；成就和本地化没有需要建表的东西（见"其他身份"）。

### 盘点（`origin/main` `51265d74`，路径相对 `Assets/Scripts/Assembly-CSharp/`，namespace 机械提交后按 `tools/format/namespaces/layout.json` 移动）

**代码里的用法。** `PartType` 出现在 62 个文件、343 行（411 处）；其中 `BasePart.PartType` 61 个文件、357 处；`PartType.<成员>` 字面量 160 处（38 个不同成员，`Pig` 27、`Unknown` 18、`Balloon` 12）；`m_partType` 另有 38 个文件 209 处。按 `BasePart.PartType` 次数排前十：`Contraption` 73、`PartListing` 31、`ConstructionUI` 18、`GameMode` 15、`GameData` 14、`CustomizePartUI` 14、`BasePart` 13、`PredefinedRewards` 12、`LevelComplete` 12、`LevelManager` 10。

- 没有 `switch` 语句，只有 5 条反编译出来的 if 链：`BasePart.cs:37-55`（`BaseType`，气球类/沙袋）、`CartWheel.cs:31-38` 和 `Engine.cs:57-62`、`FanPropeller.cs:225-228`（只选音效）、`InGameFlightMenu.cs:78-85`（只分组按钮）。`modding.md` 说的"按 switch 迁移"实际是这 5 条链。
- 没有对枚举值做 `<`/`>`、算术、排序或数组下标。
- 枚举数值顺序只在三处可见：`PartListing.cs:8-17` 按 `Enum.GetNames` 顺序填 `parts` 字典，`PartListing.cs:153` 按它实例化选择图标（只有 UI）；`CustomizePartUI.cs:23-27` 遍历 0..49（含 `MAX`），把下标存成按钮参数；`CheatsUtility.cs:447-452`（作弊菜单"补满"）用 `Enum.GetValues` 遍历，跳过 `Unknown`、`ObsoleteWheel`、`JetEngine`，但**包括 `MAX`**，经 `GameProgress.AddSandboxParts`/`GetSandboxPartCount`（`GameProgress.cs:727-747`）读写 `part_MAX` 键。
- 硬编码整数：`LevelManager.cs:1399` `partType == 10`（`Pig`）。`SetAutoBuildOrder` 把猪换到自动搭建的最后，改变实例化顺序。
- 按枚举作键并遍历的字典：`Contraption.cs:848,875,879`（只计数和清空）和上面的 `PartListing.cs:153`。.NET/Mono 的 `Dictionary` 按插入顺序枚举，与键的哈希无关。
- **运行时改写身份**：`Balloon.cs:62` 在 `Initialize` 里先 `m_partType = Balloon`，再调 `ChangeOneShotPartAmount(BaseType(m_partType), …)`；`Sandbag` 相反，先在 `Sandbag.cs:39` 用改写前的 `Sandbag2/3` 计数（`BaseType` 把它们归到 `Sandbag`），到 `Sandbag.cs:49` 才改成 `Sandbag`。两者都在 `Instantiate(gameObject)` 复制额外的气球或沙袋之前改写。`Instantiate` 复制的是序列化字段的当前值，所以副本一出生就是 `Balloon`/`Sandbag`。之后 `Contraption.cs:793` 只给 `Balloon` 装平衡关节，`Contraption.cs:1008`（`ActivateOnePartOfType`）按改写后的类型找零件，prefab（`Part_Balloons2_01_SET.prefab:175`、`Part_Sandbags2_01_SET.prefab:66`）上存的仍是 `Balloons2`/`Sandbag2`。
- 排序与解析的细节：`Contraption.PartOrder`（`Contraption.cs:2472-2490`）只按横坐标比较，任何一方是气球类时返回相等，`List.Sort` 不稳定，结果依赖输入顺序；皮肤界面播外星猪音效时调用全局 `Random`（`PartListing.cs:1346`）；`PartSelector.cs:160-188` 读 `PartOrder.bytes` 时，没有 prefab 的 `JetEngine`（第 19 行）记成 `Unknown`，序号照常递增；`PartListing.cs:349` 和 `PredefinedRewards.cs:98-103` 的 `Enum.Parse` 都接受数字串。
- 按零件查 prefab 全是线性扫描、取第一个匹配：`GameData.GetPart`（`GameData.cs:9-19`，扫 `m_parts`）、`GetCustomPart`（`:21-67`，`Pumpkin` 要有 `SecretPumpkin` 键）、`ConstructionUI.FindPartDesc`（`:66-76`）、按名字匹配的 `GameData.cs:126-129`、`PartSelector.cs:177-180`。`GameData.asset` 的 `m_parts` 有 46 个 prefab，数值各不相同，缺 `Basket`（8）和 `JetEngine`（37），顺序不是枚举顺序（7、6、27、4、5、1、2、3…）。

**影响 `Random` 和实例化的顺序来源。** 都不是枚举顺序：

| 来源 | 位置 |
|---|---|
| `GameData.m_parts` 顺序 | `CustomizationManager.GetAllTierParts`（`:154-185`）→ 随机取零件 `:273`、`:302`、`:326`（宝箱、合成、转盘、`LootCrateOpenDialog.cs:106,128-133`、`WorkshopMenu.cs:660`、`LootWheelRewards.cs:134-137`）；`ConstructionUI.cs:191-197,362-366` 实例化零件模板；国王最爱（`CakeRaceKingsFavorite.cs:31-36`，PlayFab 种子 → `(PartTier)random.Range(0,4)` → `GetAllTierParts` 下标） |
| `m_customParts` 与每个 `PartList` 的顺序 | 同上（非普通档）；`MenuContraptionController.cs:68-100` 每种零件首次出现时 `Random` 选皮肤 |
| 装置数据里的零件顺序 | `GameMode.cs:460-478`、`LevelManager.cs:1313-1360` 搭建；`GameMode.cs:395-398`、`Contraption.cs:608-611` 写回 |
| `PartOrder.bytes` | `PartListing.cs:369-388`、`PartSelector` 排序 |
| 配置 `reward_0..n` 顺序 | `PredefinedRewards.cs:115-166`，`Random` 在 `:120`、`:133` |

**落盘和跨边界的形式。**

| 形式 | 位置与数量 | 读写代码 |
|---|---|---|
| 整数，关卡 `.bytes`（277 个） | `LevelManager.m_partTypeCounts[].type` 全部 277 个、10,471 项；`m_partsToUnlockOnCompletion` 134 项；`m_extraPartsForSecondStar` 21 个文件里都是空表；`DontUsePartChallenge.m_partType` 77 个文件 79 处；`PartBox.partType` 只在 `MMSandbox`，40 处；`Collectable.m_extraTargetPart` 2 处 | `ObjectDeserializer.cs:139-141,616-618,977` 把 `Enum` 行当整数，按字段名反射赋值 |
| 整数，烘焙关卡 prefab（277 个） | 只写与模板 `Assets/Prefab/LevelManager.prefab`（默认 35 项）不同的 override：`m_partTypeCounts…type` 272 个文件 1,980 处，`…count` 277 个文件 8,626 处；`m_partsToUnlockOnCompletion` 134 处；`DontUsePartChallenge` 79 处；`PartBox` 40 处。记录表只按模板 GUID 指向 `Part_*` prefab（10 关 20 条） | Unity 序列化 |
| 整数，prefab/场景/资产 YAML（`LevelBaked` 之外） | 294 个文件含 `m_partType:` 键（`BasePart` 约 289 个文件，另有 `InGameFlightMenu.prefab` 里 68 个 `GadgetButton`、2 个 `PartCounter`、`DontUsePartChallenge.prefab`）；`GameData.asset` 的 `CustomPartInfo.partType` 44 项；`CakeRaceData.asset` 的 `PartCount` 426 项；`EpisodeRaceLevels.prefab` 的 `UnlockableTier.m_part` 108 项；`Goal.m_extraTargetPart` 20 处；`PartBox.partType` 3 个 prefab；`TransportChallenge.partToTransport` 1 处 | Unity 序列化 |
| 整数，装置 XML | `[XmlAttribute("partType")] int`（`ContraptionDataset.cs:39-40`），`customPartIndex` 是 `CustomPartInfo.PartList` 里的位置（`:42-43`，`GameData.cs:54-67`）。发货蓝图 `Assets/TextAsset/*_contraption*.bytes` 608 个、5,348 个零件，`Resources/menucontraptions` 31 个、502 个；SaveCompat 样本 | 写：`Contraption.cs:611`、`GameMode.cs:397` → `WPFPrefs.cs:66-81`；读：直接强转，`GameMode.cs:468,485`、`LevelManager.cs:1316`、`MenuContraptionController.cs:72`。未定义的整数在 `GameMode.cs:469` 被悄悄丢掉，在 `LevelManager.cs:1323`、`MenuContraptionController.cs:73` 抛 NRE |
| 成员名，存档键 | `part_`、`part_unlocked_`、`<关卡>_part_`、`<关卡>_part_unlocked_`（`GameProgress.cs:731-774`）；`Pre_RewardGiven_`（`PredefinedRewards.cs:177,190`）；`IsPartTutorialShown_`（`PartBox.cs:14` 的属性 getter，I2-1a 起进 namecheck 快照）；`race_level_part_unlocked_<关卡>_<名>`（`PartSelector.cs:234-236` → `GameProgress.cs:313,318`，#288 审查的跟进起快照记成 `{}_{BasePart.PartType}`）；`Settings.xml` 的 `LastUsed_<名>`（`CustomizationManager.cs:332,337`，值是 `customPartIndex`） | `ToString()` 拼接 |
| prefab 名，存档键 | 皮肤解锁 `<prefab>`、`<prefab>_isNew`、`<prefab>_isUsed`（`CustomizationManager.cs:13-73`） | — |
| 成员名，文本与配置 | `PartOrder.bytes` 47 个名（`PartListing.cs:349` `Enum.Parse`，`PartSelector.cs:160-188` 按名匹配）；`PartReactions.bytes` 46 个（`GameData.cs:88-135`）；`rawAppConfig.bytes` 的 `first_predefined_reward`/`predefined_rewards` 11 个（`PredefinedRewards.cs:64-103` `Enum.Parse`，也接受数字串）；`alien_part_craft_order` 15 个 prefab 名（`AlienCustomizationManager.cs:43-62`） | — |
| 成员名，界面对象名与分析桩 | 选择图标和零件盒图标的 GameObject 名是成员名（`PartListing.cs:157`、`PartBox.cs:27`）；`LevelComplete.cs:592` 把成员名传给空的 Flurry 桩（`:1130`） | 无落盘，按名字找对象的代码要跟着查 |
| 成员名，工具与测试 | `Replay/SimIds.cs:65` 的 `part:<x>,<y>:<名>`，`SimWorld`/`SimAttempt` 的 JSON `type`，SimHost `structure` 里的 `protoPartTypes`、`runningPartTypes`、`challenges[].partType`（`SimAttempt.cs:588-610`），Python 覆盖工具直接比较这些字符串（`tools/physics-replay/sim/rs_sim.py:1240`）；`tools/physics-replay/guides` 6 个、`guides-unaccepted` 2 个脚本按名字调用（`sim.part("Bellows")`）；`SimHost.cs:226` 拒绝数字；`RetailProgress.xml.bytes` 5 个 `part_` 键；`tools/namecheck/expected/part-types.txt` 50 行 | — |
| 联网 | 没有：PlayFab 全部只读调用、`CakeRaceReplay` JSON、Hatch、分析桩都不带零件身份 | — |

### ID 格式

`ResourceId` 是 `namespace:path`：namespace 匹配 `[a-z0-9_]+`，path 匹配 `[a-z0-9_]+(/[a-z0-9_]+)*`（只用小写、数字、下划线和分隔层级的 `/`），总长不超过 128。原版用 `rs`，模组用清单里的模组 ID（`mymod:jetpack`）。零件不带类别前缀（`rs:balloon`），因为每类内容有自己的注册表；皮肤和关卡用层级（`rs:balloon/…`、`rs:episode_1/level_05`）。

- **拼写已定**（维护者把这项交给主代理决定）：原版零件的 path 是成员名的 snake_case，词首大写处和数字前加下划线，全部小写：`Balloons2` → `rs:balloons_2`，`TNT` → `rs:tnt`，`SpringBoxingGlove` → `rs:spring_boxing_glove`。结果**写死在表里**，运行时不推导。I2-2 合并起这套拼写冻结，之后只能新增，不能改。
- `Unknown` 对应 `ResourceId.None`（`default`，`IsValid == false`）。`MAX` 不是零件，不进表。
- 原版 ID 一旦合并就永不改名、永不复用。

### 冻结兼容表 `LegacyPartIds`

一张静态表（`RiseAndSwine.Parts`），每行 `(旧整数, 旧成员名, ResourceId)`，48 行，永不增删改：

1 `Balloon` `rs:balloon` · 2 `Balloons2` `rs:balloons_2` · 3 `Balloons3` `rs:balloons_3` · 4 `Fan` `rs:fan` · 5 `WoodenFrame` `rs:wooden_frame` · 6 `Bellows` `rs:bellows` · 7 `CartWheel` `rs:cart_wheel` · 8 `Basket` `rs:basket` · 9 `Sandbag` `rs:sandbag` · 10 `Pig` `rs:pig` · 11 `Sandbag2` `rs:sandbag_2` · 12 `Sandbag3` `rs:sandbag_3` · 13 `Propeller` `rs:propeller` · 14 `Wings` `rs:wings` · 15 `Tailplane` `rs:tailplane` · 16 `Engine` `rs:engine` · 17 `Rocket` `rs:rocket` · 18 `MetalFrame` `rs:metal_frame` · 19 `SmallWheel` `rs:small_wheel` · 20 `MetalWing` `rs:metal_wing` · 21 `MetalTail` `rs:metal_tail` · 22 `Rotor` `rs:rotor` · 23 `MotorWheel` `rs:motor_wheel` · 24 `TNT` `rs:tnt` · 25 `EngineSmall` `rs:engine_small` · 26 `EngineBig` `rs:engine_big` · 27 `NormalWheel` `rs:normal_wheel` · 28 `Spring` `rs:spring` · 29 `Umbrella` `rs:umbrella` · 30 `Rope` `rs:rope` · 31 `CokeBottle` `rs:coke_bottle` · 32 `KingPig` `rs:king_pig` · 33 `RedRocket` `rs:red_rocket` · 34 `SodaBottle` `rs:soda_bottle` · 35 `PoweredUmbrella` `rs:powered_umbrella` · 36 `Egg` `rs:egg` · 37 `JetEngine` `rs:jet_engine` · 38 `ObsoleteWheel` `rs:obsolete_wheel` · 39 `SpringBoxingGlove` `rs:spring_boxing_glove` · 40 `StickyWheel` `rs:sticky_wheel` · 41 `GrapplingHook` `rs:grappling_hook` · 42 `Pumpkin` `rs:pumpkin` · 43 `Kicker` `rs:kicker` · 44 `Gearbox` `rs:gearbox` · 45 `GoldenPig` `rs:golden_pig` · 46 `PointLight` `rs:point_light` · 47 `SpotLight` `rs:spot_light` · 48 `TimeBomb` `rs:time_bomb`

- `Basket` 和 `JetEngine` 没有 prefab，也进表：表管的是数据里可能出现的整数，不管零件存不存在。
- 接口：`ToId(int)`、`ToId(LegacyPartType)`、`TryToLegacy(ResourceId, out LegacyPartType)`、`SaveName(ResourceId)`（旧成员名，用来拼存档键）、`FromSaveName(string)`、`InLegacyOrder`（按旧整数升序的 48 行）。整数或名字查不到时记一条错误日志，返回 `ResourceId.None`。
- 旧整数和旧名字**只**存在这张表里，`PartDefinition` 不带 `legacyType`/`legacyName` 字段：一处真相；模组零件永远没有旧值；公开 API 不暴露原版兼容细节。
- `PartIds` 给代码用：48 个 `static readonly ResourceId`（`PartIds.Balloon`），取自表。
- I2-6 把枚举本身改名为顶层的 `LegacyPartType`，显式写出 `= 1` … `= 48`，成员名不变（存档键用的就是成员名）。

### 类型

放在已有的 `RiseAndSwine.Modding` 程序集（今天只装 `AnimationPlayback`，只引用 Unity），I4 拆 asmdef 时不用再搬：

- `ResourceId`：`[Serializable] struct`，`IEquatable<ResourceId>`，只有一个 `[SerializeField] private string m_value`，没有修改它的成员。**不写成 C# `readonly struct`**：Unity 不序列化 readonly 字段，而 I2-7 要把它放进 prefab。`Parse` 校验格式后驻留（intern）字符串，相等先比引用再按序数比较，不分配；`ToString()` 返回原串。`GetHashCode` 是字符串的哈希，CoreCLR 上每个进程不同，所以任何顺序都不能依赖它。
- `ContentDefinition : ScriptableObject`，只有 `Id`。
- `Registry<T> where T : ContentDefinition`：`Register`（ID 重复或无效：记错误并抛异常）、`Freeze`（之后 `Register` 抛异常）、`TryGet`、`Get`（查不到：记错误并抛异常）、`All`（`IReadOnlyList<T>`，注册顺序）。字典只用于查找，枚举永远走 `All`。`Override` 留给 I5。
- `PartDefinition : ContentDefinition`：I2 只有 `Id` 和 `Prefab`。档位、类别与标签、建造菜单顺序、猪的反应、皮肤在 I3 加进来。
- `PartRegistry`（Game 侧）：从 `GameData.m_parts` 按列表顺序为每个 prefab 在内存里建一个 `PartDefinition`（`ScriptableObject.CreateInstance`，ID 取 `LegacyPartIds.ToId(prefab 上的 m_partType)`），注册完立刻冻结。只读 prefab 资产的序列化字段，不实例化、不调 `Random`、不触发 `Awake`。在 `GameManager` 拿到 `gameData` 之后、第一次查零件之前建好；更早的查询记错误。编辑器工具和 EditMode 测试从 `AssetDatabase` 读 `GameData.asset` 显式构建。Play 模式每次重载脚本域（[Unity 6.7 域重载](../../implemented/bug-fix/2026-11-29-unity67-domain-reload.md)），静态状态不会跨轮残留。I3 有了 `PartDefinition` 资产以后，只换数据来源，顺序仍是 `m_parts` 的顺序。
- `BasePart.Id` 是**实例的运行时身份**，与"这个 prefab 属于哪个定义"分开：I2-1 到 I2-6 期间是 `LegacyPartIds.ToId(m_partType)`，`Balloon`/`Sandbag` 在原来的位置改写 `m_partType`，`Id` 自然跟着变。I2-7 把它换成序列化字段 `[SerializeField] private ResourceId m_partId`（必须序列化：`Instantiate` 只复制序列化字段，副本靠它继承改写后的身份），`Balloon.Initialize`/`Sandbag.Initialize` 在各自原来的位置写 `PartIds.Balloon`/`PartIds.Sandbag`。I3 给 prefab 挂的定义引用只回答"来自哪个 prefab"，**不得**用来代替 `Id` 做比较；`Contraption.cs:793,1008` 和 `BaseType` 一律比较 `Id`。
- `LevelManager.PartCount`、`CustomPartInfo` 等序列化类型加 `Id` 访问器，字段本身不动（理由见下一节）。

### 旧数据怎么继续读写（逐字节不变）

- **装置 XML**：`ContraptionDatasetUnit.partType` 仍是整数，写的时候 `(int)LegacyPartType` 取自 `LegacyPartIds.TryToLegacy(part.Id)`，读的时候 `LegacyPartIds.ToId(unit.partType)`。未定义的整数照今天的结果处理（`GameMode` 丢掉该零件，另外两处仍走到原来的空引用），只在前面多记一条错误日志，不顺手"修好"。`partType == 10` 写成 `(int)LegacyPartType.Pig`，编译出的 IL 相同。`part="rs:…"` 属性推迟到 I5：只有模组零件需要它，而模组存档是独立档案；现在加只会改动维护者的存档字节和黄金样本，却没有读者。
- **存档键**：`GameProgress`、`PredefinedRewards`、`PartBox`、`PartSelector`、`CustomizationManager` 的零件参数改成 `ResourceId`，键用 `LegacyPartIds.SaveName(id)` 拼，所以字符串与今天一样。非原版 ID 的键怎么拼由 I5 在模组档案里定，I2 里遇到就记错误。作弊菜单"补满"会读写 `part_MAX`：`MAX` 不进表，所以 `CheatsUtility` 继续遍历旧枚举，`GameProgress` 保留按 `LegacyPartType` 拼键的 `AddSandboxParts`/`GetSandboxPartCount` 重载（与 ID 重载拼出同一个字符串），作弊路径走它，`part_MAX` 键照旧写。"所有零件键都能由表解析"的检查把 `part_MAX`（以及 `{关卡}_part_MAX`）列为已知例外，并且要区分共用 `_part_` 前缀的零件盒标记：`GameProgress.AddPartBox`（`GameProgress.cs:395-404`）写 `{关卡}_part_{零件盒对象名}` 和 `{关卡}_parts`，后缀是关卡里零件盒的 GameObject 名，不是零件名；检查从关卡数据收集零件盒名，按"成员名或零件盒名"解析这一族键。零件盒名取的是 `PartBox.GetNameKey`（`PartBox.cs:57-70`）给出的名字：父物体名含 `FloatingPartBox` 时是**父物体名**（漂浮零件盒），父物体是 `PartBoxes` 时是零件盒自己的名字，所以收集时两种都要按同一规则从关卡层级算出来，旧存档里的漂浮零件盒标记才能被认出来。不借这次删掉这个作弊项：它不影响物理，删掉要单独决定。
- **皮肤**：`customPartIndex` 和 `LastUsed_` 的值是 `PartList` 里的位置，皮肤解锁键是 prefab 名。I2 不动它们，只用测试钉住 `m_customParts` 每个零件的 `PartList` prefab 名顺序：重排一次就换掉所有存档里的皮肤。`SkinDefinition` 随 I3 来。
- **关卡 `.bytes` 和 YAML 里的整数**：I2-1 到 I2-6 字段类型保持枚举。烘焙器本身就是用 `ObjectDeserializer` 读 `.bytes` 生成覆盖值的（`LevelBaker.cs:352` 把 `.bytes` 交给 `BakeInto`，`:447-450` 挂上 `ObjectDeserializer.Observer` 后调 `ReadForBake`），所以**不能**先删 `.bytes` 再迁移，否则 I2-7 无法重烘。I2-7 的做法：
  - **旧名字必须继续绑定**。`ObjectDeserializer.SetProperty` 先按数据里的名字找字段（`ObjectDeserializer.cs:332`），找不到才查 `[LevelDataName]` 别名（`:360`，`Generic` 块里的 `PartCount` 元素也走这条路，`:141` → `SetProperty`）。关卡数据里的零件字段名是 `m_partTypeCounts`/`m_partsToUnlockOnCompletion`/`m_extraPartsForSecondStar` 的元素字段 `type`、`DontUsePartChallenge.m_partType`、`PartBox.partType`、`Goal.m_extraTargetPart`（`Collectable` 继承）。如果 I2-7 只改类型或改名而不留别名，这些名字就绑定不上：读取器记错误、烘焙失败，零件盒的奖励之类的覆盖值丢失。例如 `Assets/LevelBaked/episode_mm/mmsandbox.prefab:10569` 把一个 `PartBox` 的 `partType` 覆盖成 28（`Spring`），而模板 `Assets/Prefab/PartBox_0.prefab:150` 的默认值是 1（`Balloon`）。
  - 所以每个字段按同一个模式迁移：新字段用新名字（如 `PartBox.m_part`、`PartCount.Part`、`BasePart.m_partId`），类型 `ResourceId`，带 `[LevelDataName("旧名")]`；Unity YAML 这边不能用 `[FormerlySerializedAs]`，因为它不跨类型转换（YAML 里的整数读不进结构体），而是在同一个 PR 里先保留旧字段，编辑器迁移脚本按表把旧字段的值写进新字段并保存资产，再删掉旧字段，保存时 Unity 不再写旧键。`BasePart.m_partType` 不在关卡数据里（关卡只按模板 GUID 引用零件 prefab），只走 YAML 迁移。
  - **别名在派生类上必须可见**。`ObjectDeserializer` 对数据里的组件类型（例如 `Collectable`）反射，别名表由 `type.GetFields(Instance | Public | NonPublic)` 建（`ObjectDeserializer.cs:469-471`），它只含该类型自己的字段和基类的非私有字段。所以 `Goal` 上的新字段（`Collectable` 继承它，2 个关卡覆盖 `m_extraTargetPart`）必须是 `protected` 加 `[SerializeField]`，或者把别名放在派生类可见的成员上；基类私有字段上的别名会被 namecheck 拒绝（"private to a base class"），实际加载时也找不到。`PartCount`（`LevelManager` 的嵌套类）、`PartBox`、`DontUsePartChallenge` 的字段都在被反射的类型自己身上。
  - **prefab 覆盖与变体**：实测 `Assets/LevelBaked` 之外没有任何 prefab、场景或资产覆盖这些零件字段（没有 `propertyPath` 指向它们），也没有带零件字段的 prefab 变体。迁移脚本仍要按依赖顺序处理（先基 prefab，再变体和嵌套实例），把每个指向旧字段的 `PropertyModification` 改写成新字段和转换后的值；遇到处理不了的覆盖就失败。验收时对比迁移前后每个资产"哪些属性被覆盖"的集合，要求只有字段名变化：覆盖不能消失，未覆盖的值也不能变成覆盖。烘焙关卡里的覆盖不归脚本管，由 `BakeAll` 重写。
  - `ObjectDeserializer` 加一条临时转换：`Enum` 数据行的目标字段（或 `Generic` 元素字段）类型是 `ResourceId` 时，整数经 `LegacyPartIds.ToId` 转换，`0` 转成 `ResourceId.None`，未定义的整数记错误。别名和转换都随 `ObjectDeserializer` 一起删掉。namecheck 的关卡名检查（`tools/namecheck/LevelDataNames.cs`）同步：别名要能解析到新字段，`Enum` 行只允许落到枚举字段或 `ResourceId` 字段，其他组合照旧报错。
  - `.bytes` 加载路径因此照常工作，烘焙器用 `LevelBaker.BakeAll()` 从 `.bytes` 全量重烘，烘焙产物仍然只由烘焙器写，不手改，也不用脚本直接改写烘焙 prefab。**重烘与 bundle 切换的先后**：`BakeAll` 会把 loader 的 `m_bakedLevel` 写回项目路径（`LevelBaker.cs:367` 调 `:607` 的 `SetBakedLevelReference`）。I3 计划第 3 步把烘焙产物放进 bundle、`m_bakedLevel` 改存裸资产名之后，一次普通的全量重烘就会把它们改回项目路径。所以 I2-7 排在那一步之前（[烘焙关卡进 player](2026-12-05-baked-levels-in-bundles.md) 提议改由 loader 直接引用烘焙关卡，`BakeAll` 写的就是发货要的引用；按它落地的话，这条先后约束不再存在）；如果那一步先合并，I2-7 先让烘焙器保留已有的 bundle 引用（`setLoaderReference: false` 那条路径），并验证 loader prefab 一个字节都不变。注意 `BakedLevelLoader` 只在 Editor 里能按项目路径加载烘焙关卡（`BakedLevelLoader.cs:54` 起），所以"两条路径都对照"只在 Editor 里做；player 里只能验证 `.bytes` 路径，烘焙关卡进 bundle 之后才能在 player 里对照烘焙路径。
  - 证明，覆盖**所有**零件字段而不只是数量表：(1) 一个 EditMode 测试在 Editor 里用 `.bytes` 路径读全部 277 关，记下每条记录上每个零件字段的值（`PartCount` 的类型和数量、`m_partsToUnlockOnCompletion`、`DontUsePartChallenge`、`PartBox`、`m_extraTargetPart`），I2-7 之前记整数，之后记 ID，要求逐条 `新 == LegacyPartIds.ToId(旧)`，`MMSandbox` 的 40 个零件盒都在其中；(2) 读上一版烘焙 prefab（`git show` 出旧文件）与新版，按 `propertyPath` 逐条对照所有零件字段的覆盖值和模板默认值；(3) 重烘确定性；(4) Editor 里 `BakedPilotLevelsMatchBytes`、两种 `DataSource` 的严格回放；(5) 一个 PlayMode 测试在 `MMSandbox` 收一个覆盖值为 `Spring` 的零件盒，检查加到的是 `Spring` 的零件键（与迁移前用同一操作得到的键和数值相同）。
  - I3 删 `ObjectDeserializer`、`.bytes` 的那一步排在 I2-7 合并之后。
- **文本与配置**（`PartOrder.bytes`、`PartReactions.bytes`、`rawAppConfig.bytes`）：解析方式原样保留，结果再经表转成 ID。今天用 `Enum.Parse` 的地方（`PartListing.cs:349`、`PredefinedRewards.cs:98-103`）继续对 `LegacyPartType` 调 `Enum.Parse`，所以数字串仍被接受，解析失败时的行为（`PredefinedRewards` 整体停用、`PartListing` 跳过）也不变；今天按名字比较的地方（`PartSelector.cs:160-188`、`GameData.cs:126-129`）只在已有 prefab 的零件（`GameData.m_parts`）里匹配：`PartOrder.bytes` 里的 `JetEngine` 在表里有 ID，却没有 prefab，今天被记成 `Unknown` 且序号照常递增。所以这两处在注册表（与 `m_parts` 同一批零件）里按旧成员名精确匹配，匹配不到记成 `ResourceId.None`、序号照样加一；不能直接用表的 `FromSaveName`，否则 `JetEngine` 会多出一个排序位。每个调用点保留自己的过滤。`PartOrder.bytes`、`PartReactions.bytes` 在 I3 并进 `PartDefinition`。
- **回放工具**：`SimIds`、指南脚本继续用旧成员名，已接受的指南不用改；`SimHost` 另外接受 `rs:` ID。模组零件用完整 ID。

### 顺序与物理：必须守住的不变量

1. I2-1 到 I2-6 的每个 PR 都**不得**改动 `Assets/` 下任何 YAML、`.bytes`、XML 资产，SaveCompat 黄金样本逐字节不变。改到烘焙输入清单里的脚本（`LevelManager.cs`、`PartBox.cs`、`DontUsePartChallenge.cs` 等，`tools/ci/level-bake-inputs.txt`）时，`tools/ci/affected.py level-bake` 会选中全量重烘（约 3 分钟），重烘必须零差异；这是预期的额外成本，不绕开触发条件。
2. 实例身份的改写（`Balloon.cs:62`、`Sandbag.cs:49`）**必须**保持各自原来的时点：`Balloon` 在计数之前改写，`Sandbag` 在计数（`Sandbag.cs:39`）之后改写，两者都在 `Instantiate` 复制副本之前；改写后的 `Id` 必须让 `Contraption.cs:793`、`:1008` 得到与今天相同的匹配结果。
3. 注册表的枚举顺序**必须**是 `GameData.m_parts` 的顺序。今天按枚举数值遍历的三处（`PartListing.cs:8-17`、`CustomizePartUI.cs:23-27`、`CheatsUtility.cs:447-452`）**必须**继续按旧数值遍历（`InLegacyOrder` 或直接遍历 `LegacyPartType`），包括 `CustomizePartUI` 遍历到 `MAX` 的那一格。不得用一种顺序替换另一种。
4. 把 `Dictionary<PartType, …>` 换成 `Dictionary<ResourceId, …>` 时，插入和删除的次序必须原样保留；**永不**按 `ResourceId` 的哈希排序或分桶。
5. 线性扫描改成字典时，保留"第一个匹配胜出"。46 个 prefab 今天没有重复，测试钉住这一点。
6. 注册表构建、`ResourceId.Parse`、表查询都**不得**调 `UnityEngine.Random`、实例化对象或触发组件回调。
7. 查不到的 ID、整数或名字必须记错误日志，不得静默跳过；但出错后的控制流与今天相同。
8. 热路径上只比较已驻留的 `ResourceId`，不在 `FixedUpdate`/`Update` 里 `Parse`。

### 其他身份

- **`LootCrateType`**（`None = -1`，其余 0–6）不开放：整数在配置里作位掩码 `1 << (int)type`（`LootCrateRewards.cs:482`）、整数列表（`CakeRaceMode.cs:752-762` 的 200 项、`DailyChallengeProgram.cs:51,77`）和数组下标，名字在 7 族存档键和配置键里。开放它要改配置格式，而模组架构里没有新宝箱类型的需求。冻结方式：补"名字 = 数值"快照。出现真实的模组需求时再按本篇的模式开表。
- **`BasePart.PartTier`**（5 档）不开放：档位是闭合的稀有度刻度，有数组下标、`(PartTier)random.Range(0,4)`、算术比较，名字是配置键和 `CraftCount<档>`。模组零件从现有档位里选。补数值快照。
- **`PlayerProgress.ExperienceType`**：名字是配置键和 `exp_` 存档键，`GameProgress.cs:1065,1069` 按偏移 0 和 3 做算术，顺序可见。补数值快照，不开放。
- **关卡与章节**：存档键用的已经是场景名字符串，没有整数要兼容。ID（`rs:episode_1/level_05`）和 `LegacySaveName` 随 I3 的 `LevelDefinition`/`EpisodeDefinition` 落地，规则同零件：原版键保留旧拼写，ID 不写进原版存档。
- **成就**：游戏里没有成就数据。`AreaAchievement.achievementId`、`CollectBoxAchievement.achievementId` 只在 3 个烘焙关卡里有值、代码从没读过，不是身份，不建注册表；它们是删死代码的对象。
- **本地化**：`localization_data.bytes` 的 559 个键都是字面量，没有一个由零件名拼出。模组的命名空间键（`mymod:part.name`）由 I4 的 `Localizer.RegisterTable` 处理，I2 不涉及。

### 与其他工作的先后

- **#275 / H3f 目录与 namespace 先合并**。除本篇以外，I2 的 PR 全部在那次机械提交之后开始，不与它同时在飞。
- **H3 按子系统清理**和 I2-5 改同一批文件。同一子系统先做 H3 清理再做 I2-5，或者合成一个 PR，不并行开两个。
- **I3**：I2-1 到 I2-6 不改烘焙器和烘焙产物，但改到烘焙输入清单里的脚本时会触发全量重烘，结果必须零差异（不变量 1）。I2-7 必须在 I3 删除 `ObjectDeserializer` 和 `.bytes` **之前**合并：迁移要靠烘焙器从 `.bytes` 重烘。I3 的 `PartDefinition` 资产（档位、顺序、反应、皮肤）建立在 I2-4 的类型和注册表上。
- **I4**：公开 API 直接暴露 `ResourceId`、`Registry<T>`、`PartDefinition` 和带 ID 的零件事件（I2-5e）。I2 完成之前不冻结 API 版本。
- **I5**：装置 XML 的 `part` 属性、模组档案里的零件存档键、`Registry.Override` 都在 I5，具体规则见 [I5 模组加载器](2026-12-05-mod-loader.md)的“模组档案”与 L5、L6。
- **H3e 存档键目录**（[存档键目录与 DTO](2026-12-05-save-dtos.md)）：I2-5d 之前先合并 H3e-2，零件键直接写成 `ProgressKeys`/`SettingsKeys` 的键族，实参是 `LegacyPartIds.SaveName(id)`；I2-1b 的"存档操作对照"与 H3e-0 的操作对照是同一个测试，基线都是旧代码对同一输入的输出。

### PR 计划

验证用语：**严格回放**指 `tools/physics-replay/README.md` 的全量严格基线对照（277 关 × 607 个蓝图，`osxeditor-arm64.strict.json`），**本机检查**指 `tools/ci/local-unity-check.sh <pr>`（EditMode 含 SaveCompat、NameGuards，加 Play 模式冒烟）。每个改 C# 的 PR 推送前跑 `python3 -I tools/ci/compile-check.py`，每个提交前跑 `python3 -I tools/check.py`。

| 步 | 内容 | 验证 | 风险 | 规模 |
|---|---|---|---|---|
| I2-1a 静态守护 | namecheck `SaveKeys` 跟进游戏属性 getter 的返回值，`IsPartTutorialShown_{BasePart.PartType}` 进快照（`race_level_part_unlocked_{}_{BasePart.PartType}` 已由 #288 审查的跟进补上）；`expected/frozen-enums.txt` 记 `PartTier`、`LootCrateType`、`ExperienceType` 的“名字 = 数值”；只许变短的 `known-part-type-uses.txt`（`Assets/Scripts`、`Assets/Editor`、`Assets/Tests` 里每个文件按 Roslyn 绑定到枚举的名字计数，含 `using` 别名和 `nameof`，每个文件按它的 `#if` 符号的所有组合各解析一遍，所以只在 Editor 或某个平台编译的代码也算；61 个文件 357 处，与盘点一致；有基线时不得超过基线）；`Assets/` 下根元素为 `ContraptionDataset` 的 `.bytes`（测试夹具除外）里每个 `partType` 都是除 `Unknown`、`MAX` 以外的枚举成员；NameGuards EditMode 测试 `GameDataPartsTests` 按 `GameDataParts.txt` 钉住 `m_parts` 的顺序与类型、`m_customParts` 每个 `PartList` 的 prefab 名顺序，并要求 `m_parts` 里没有两个同类型的 prefab | namecheck `--self-test` 加破坏用例：改 `PartBox` 的键前缀、改 `PartTier` 数值、蓝图写 49、缺 `partType`、一个蓝图都没有、新文件（含别名、只在 `#if UNITY_EDITOR` 里、`nameof`）引用枚举、删一处引用不更新清单；对 Git 基线：清单超过基线、删掉清单里的文件（`git mv` 后重写清单则通过）；本机检查跑 EditMode 测试 | 低：不改游戏代码 | M |
| I2-1b 样本先行 | "抽奖黄金样本"测试：固定 `Random` 种子，按档调用 `CustomizationManager` 的三种随机取零件、`PredefinedRewards.GetReward` 和国王最爱下标，记下零件名和之后的 `Random.state`；为 5 条 if 链和 `LevelManager.SetAutoBuildOrder` 记下逐值对照样本（50 个值 → 结果）；**自动搭建顺序样本**：严格回放直接调 `GameMode.BuildContraption`（`PhysicsReplay.cs:726`），按 XML 顺序搭建，不经过 `LevelManager.cs:848` 的自动搭建和 `SetAutoBuildOrder`（`:1393-1408`，把第一只猪和最后一项对调），所以另写一个 EditMode 测试，对 `Assets` 下全部 639 个蓝图（不含测试夹具；严格回放用其中 607 个）调用 `SetAutoBuildOrder`，记下交换后的 `(partType, x, y)` 序列，并在一个自动搭建关卡里记下实际创建零件的顺序；**存档操作对照**：一个脚本化的操作序列（加沙盒零件、`part_MAX` 补满、设 `LastUsed_`、标记教程已看、发放预设奖励、存一个装置），在 `RS_SAVE_DIR` 指向的维护者存档副本上运行（未设置时跳过，存档不提交），输出 `Progress.dat` 解密后的键值、`Settings.xml` 和装置 XML。基线是**旧代码对同一副本执行同样操作的输出**，不是原文件：`SettingsData.Save`（`SettingsData.cs:124`）按字典枚举顺序写键、浮点用固定区域格式，而加载器（`:265`）也接受旧区域格式，所以旧版自己的读写往返就可能规范化字节。这个样本在 I2-1b 用现有枚举生成，之后每步对照；I2-1b 还用现有枚举核对副本里的零件键（建表之前）。这些样本要在集成 Editor 里用旧代码录基线，I2-1a 只做不开 Unity 的检查，所以拆出；必须在 I2-5 迁移对应代码**之前**合并 | 本机检查跑 `Assets/Tests/Samples` 的 EditMode 测试和 PlayMode 的 `AutoBuildSampleTests`，与 `Samples/Expected/` 逐字节比较；维护者存档的对照由 `local-unity-check.sh` 在 `~/rs-save-baseline` 存在时打开 | 低：不改游戏代码 | M |
| I2-2 类型（已完成） | `ResourceId`、`ContentDefinition`、`Registry<T>` 进 `RiseAndSwine.Modding`，EditMode 测试（格式、驻留、相等、`default`、冻结、重复、查不到时的错误日志、`All` 的顺序、Unity 序列化往返） | 本机检查 | 无：游戏代码不用 | S |
| I2-3 冻结表（已完成） | `LegacyPartIds`、`PartIds`；枚举显式写 `= N`；namecheck 快照 `legacy-part-ids.txt`（整数、成员名、ID），规则：每个枚举成员（除 `Unknown`、`MAX`）恰好一行且整数和名字一致，ID 合法且唯一，已有行永不删改，表只能由字面量构成 | `compare_il.py` 证明显式数值不改 IL；EditMode：双向映射、`GameData` 里每个 prefab 和每个 `CustomPartInfo` 都能映射；namecheck 自测（改一行 ID、删一行、两行同 ID） | 低 | S |
| I2-4 注册表（已完成） | `PartDefinition`、`PartRegistry`、`BasePart.Id`、`GameData.GetPart(ResourceId)` 与皮肤查询的 ID 版本，旧重载转调新的 | EditMode：注册顺序等于 `m_parts`；ID 等于表映射；对全部 50 个枚举值，旧 `GetPart`/`GetCustomPart`/`FindPartDesc` 与新版本返回同一对象（含 `Basket`、`JetEngine` 返回 null、`Pumpkin` 的 `SecretPumpkin` 分支）；严格回放；本机检查 | 低到中：构建时机 | M |
| I2-5a 零件行为（已完成） | `BasePart.BaseType` 等 5 条 if 链、`Balloon`、`Sandbag`（身份改写按不变量 2 原位保留）、`Pig`、`Glue`、`GrapplingHook`、`SpringBoxingGlove`、`CloudCollider`、`RigidbodyFreezer`、`LightManager`、`AncestorPig`、`OneTimeCollectable` 改比较 `PartIds` | 严格回放；EditMode 逐值对照：I2-1b 的逐值对照样本不变；PlayMode 测试：一个含 `Balloons2`、`Balloons3`、`Sandbag3` 的装置启动后，各零件的 `Id`、平衡关节数和 `ActivateOnePartOfType` 选中的零件与迁移前样本相同 | 中：物理代码 | M |
| I2-5b `Contraption`（已完成） | 单独一个 PR（73 处），`Dictionary` 键换成 `ResourceId`，保持插入删除次序；`PartOrder` 比较器的"气球类返回相等"和 `List.Sort` 的输入顺序不变 | 严格回放；统计回放（`osxeditor-arm64.statistical.json`） | 中 | L |
| I2-5c 搭建界面 | `PartListing`、`ConstructionUI`、`PartSelector`、`InGameBuildMenu`、`InGameFlightMenu`、`GadgetButton(List)`、`CustomizePartUI/Widget`、`RotationTutorial`、`Tutorial`、`PartCounter`、`DessertSelector`；三处旧顺序遍历按不变量 3 处理；`PartSelector` 读 `PartOrder.bytes` 时 `JetEngine` 记成无 ID 且序号照常递增、`Enum.Parse` 接受数字串，这些解析行为原样保留；外星猪音效的 `Random` 调用不动；图标对象名仍是旧成员名 | 严格回放；本机检查（含 cutover 截图冒烟）；`tools/screenshots` 比对搭建界面 | 低到中：只有 UI 和 `ConstructionUI` 的模板实例化 | L |
| I2-5d 进度与奖励 | `GameProgress`、`PredefinedRewards`、`CustomizationManager`、`LevelComplete`、`CheatsUtility`、`PartBox`、`RewardView`、`VisibilityConditionManager`、宝箱与转盘对话框；namecheck `SaveKeys` 认 `LegacyPartIds.SaveName(...)` 产生 `{LegacyPartType}` 段；作弊菜单保留旧枚举重载（`part_MAX`）；传给 Flurry 桩的仍是旧成员名 | `gameprogress.txt`/`usersettings.txt` 除类型标签外不变；SaveCompat 全部通过；抽奖黄金样本不变；存档操作对照与 I2-1b 的旧代码输出逐字节相同 | 中：存档键 | M–L |
| I2-5e 事件（已完成） | `PartPlacedEvent`、`PartRemovedEvent`、`PartSelectedEvent`、`PartCountChanged`、`GadgetControlEvent`、`DragStartedEvent`、`DraggingPartEvent`、`CustomizePartUI.PartCustomizationEvent`（零件加皮肤下标，发送方 `CustomizePartUI.cs:77`、`PartSelector.cs:298`，订阅方 `ConstructionUI.cs:787`、`PartSelector.cs:110`）改带 `ResourceId`，皮肤下标不变，订阅者跟着改 | 严格回放；本机检查 | 低 | M |
| I2-5f 关卡、模式与边界 | `LevelManager`、`GameMode`、`BaseGameMode`、`CakeRaceMode`、`MenuContraptionController`、`Goal`、`TransportChallenge`、`DontUsePartChallenge`、`RaceLevels`、`CakeRaceInfo` 的使用方；装置读写走表（含未定义整数的错误日志）；`== 10` → `LegacyPartType.Pig`；序列化字段加 `Id` 访问器 | 严格回放（覆盖 `BuildContraption`）；I2-1b 的自动搭建顺序样本（覆盖严格回放不走的 `SetAutoBuildOrder`）；SaveCompat；存档操作对照；改到 `LevelManager.cs` 等烘焙输入，全量重烘零差异 | 中：自动搭建顺序 | M–L |
| I2-5g 工具与测试支撑 | `Replay/`（`structure` 的 `protoPartTypes`、`runningPartTypes`、`challenges[].partType` 和 `part:` id 仍输出旧成员名）、`TestSupport/`、`Desktop/ScreenshotCapture`、`tools/retail-save` | `tools/physics-replay` 的 Python 测试；已接受指南重跑通过 | 低 | S–M |
| I2-6 收口 | 枚举改名为顶层 `LegacyPartType`；`known-part-type-uses.txt` 变成固定的边界白名单（表、装置读写、序列化字段所在类型、`PartOrder`/`PartReactions`/配置的解析、`SimHost`、三处旧顺序遍历、作弊菜单）；快照里的 `{BasePart.PartType}` 改成 `{LegacyPartType}`。改名是单独的机械提交，哈希进 `.git-blame-ignore-revs` | `compare_il.py` 带类型改名映射（`--namespace-map` 表达不了嵌套类型移到顶层时先扩展它）；namecheck 自测：边界外引用 `LegacyPartType` 报错 | 低 | M |
| I2-7 序列化字段换成 ID（I2-6 之后，I3 删除 `ObjectDeserializer` 和 `.bytes` **之前**） | `BasePart`（`m_partId`，运行时可改写，见不变量 2）、`PartCount`、`CustomPartInfo`、`Goal`、`PartBox`、`TransportChallenge`、`DontUsePartChallenge`、`RaceLevels.UnlockableTier`、`GadgetButton`、`PartCounter` 的整数字段换成 `ResourceId`；编辑器迁移脚本按表改写非烘焙的 prefab、场景、资产；`ObjectDeserializer` 加整数到 ID 的临时转换；`LevelBaker.BakeAll()` 从 `.bytes` 全量重烘；重建 AssetBundle | 校验：每个 ID 要么在 `LegacyPartIds` 里（包括没有 prefab 的 `Basket`、`JetEngine`：`LevelManager.prefab` 的默认表含 `Basket`，270 个烘焙关卡的数量表显式写了 `JetEngine`），要么在注册表里；允许"无"的字段（`Goal.m_extraTargetPart`、`PartCounter`、`DontUsePartChallenge` 默认值）接受 `ResourceId.None`，其余字段拒绝；任何 YAML 里不再有旧键；新旧烘焙覆盖值逐条对照；重烘确定性；`.bytes` 与烘焙两条路径的严格回放；截图比对；存档操作对照 | 中：大批资产改写 | L |

I2-5 各批可以按子系统并行（文件不重叠时），但每批都要先跑完 H3 对同一子系统的清理。

I2-1a 落地时的发现：`SaveKeys` 跟进属性 getter 以后，快照多出的不只是 `IsPartTutorialShown_{BasePart.PartType}`。`CakeRaceMode`/`BaseGameMode` 的 `Tutorial_Promotion_Count_{}`、`Mechanic_Promotion_Count {}`（中间是空格），`SchematicButton.LastLoadedSlotKey` 的 `{}_LastLoadedContraptionSlotIndex`、`cr_{}_LastLoadedContraptionSlotIndex`，`GameManager.CurrentEpisode` 拼出的 `RaceLevelSelection_3starred`，以及 `GameManager.CurrentSceneName` 经 `SandboxSelector.FindLevelFile` 的兜底值拼出的 `UndefinedSandboxFile_*` 一族，以前都不在快照里，都是真实会写的键；它们一并进快照，H3e 的存档键目录要收录。蓝图检查和引用计数没有发现现存的违规：639 个蓝图的 `partType` 都在 1–47 之内，`GameData` 的 46 个 prefab 类型各不相同。

I2-1b 落地：样本由 `TestSupport/PartSampleTestSupport.cs`（EditMode）和 `AutoBuildSampleTestSupport.cs`（PlayMode）生成，测试在 `Assets/Tests/Samples/PartSampleTests.cs` 和 `PlayModeSmoke/AutoBuildSampleTests.cs`，期望文件在 `Assets/Tests/Samples/Expected/`：`PerValue.txt`（0 到 `MAX` 的 50 个值，每行是 `BaseType`、`CombinedTypeForGadgetButtonOrdering`、`Engine`/`FanPropeller`/`CartWheel` 选中的声音和 `SetAutoBuildOrder` 的结果）、`BlueprintAutoBuildOrder.txt`（`Assets` 下全部 639 个蓝图，不只是严格回放的 607 个）、`AutoBuildLevel.txt`、`LootDraws.txt`、`SaveOperationTrace.txt`。每次运行的输出写到 `Library/Samples/`，录样本就是从旧代码的运行里把它复制过去。录的时候发现的事：

- `CommonAudio` 的声音在运行时才从 AssetBundle 加载（`CommonAudio.Initialize`），资产里全是空引用，直接在 EditMode 里跑三条声音链，结果全是“none”或异常，什么也守不住。改成在 `GameData` 的内存副本上换一个每个字段一个替身声音（以字段名命名）的 `CommonAudio`，样本记字段名。`CartWheel.SpawnSound` 对非轮子类型抛 `NullReferenceException`（`m_loopingWheelSound` 为空），这是现有行为，样本照记。
- 1-1 的机械师自动搭建之后，装置的零件表不是 `SetAutoBuildOrder` 的顺序：猪放进已有木框的格子时，`Contraption.SetPartAt` 把木框移出再加到猪后面。所以 PlayMode 样本和 EditMode 的蓝图样本各守一层，都要保留。
- 抽奖样本在新档上先解锁三分之一的皮肤，否则 `onlyLocked` 和 `Locked` 标志过滤不到东西；`PredefinedRewards` 在第一轮就发出首个奖励（配置里的 `Pig`），三轮之后全部发完，后面走普通抽取。
- 存档操作对照的输入是零售样本（`SaveCompat/Fixtures/Retail*`），另一份在维护者存档的冻结副本上跑。副本在 `~/rs-save-baseline/save/`，旧代码的输出在旁边的 `expected.txt`，生成它的提交在 `commit.txt`，都不提交。`local-unity-check.sh` 发现这个目录时把它复制到 `Logs/` 下，在 Editor 进程里设 `RS_SAVE_DIR`，测试再复制一次才运行。变量活在常驻 Editor 进程里、副本在 `worktree_reset` 保留的 `Logs/` 下，所以脚本在设置之前（上一次可能被 SIGKILL）和每次退出时（含失败、超时、信号）都清掉两者；变量未设置或指向不存在的目录时测试跳过。维护者存档里的 24 个零件键都能用现有枚举解析。零件键的识别只认没有下划线的结尾段，`S-1_part_box_1`（星星箱）这类键不算。
- 设置文件和装置 XML 用 CRLF 换行，样本文本统一成 LF，每个文件另记 SHA-256 钉住原始字节。
- I2-1a 的引用清单也数 `#if UNITY_EDITOR` 里的代码，新文件不能引用枚举，所以样本代码按旧整数取值，经反射调用零件类型的 API（`PartSampleTestSupport` 开头的一组 `MethodInfo`，用 `nameof` 和参数类型查找）。I2 的某一步改了这些签名时改这里的查找，样本文件不动。

I2-3 落地时的发现：表把 `Unknown` 双向当作 `ResourceId.None`：`ToId(0)`、`FromSaveName("Unknown")` 返回 `None` 不记错误，`SaveName(None)` 返回 `"Unknown"`，`TryToLegacy(None)` 返回 true 和 `Unknown`，所以今天值为 `Unknown` 的地方经过表往返后拼出的键和写出的整数不变。`TryToLegacy` 遇到不在表里的合法 ID（模组零件）返回 false、不记错误，由调用方决定；`SaveName` 遇到它记错误并返回空串。代码风格要求三个字母以上的缩写按普通大小写，所以字段是 `PartIds.Tnt`，表里的成员名仍是 `TNT`，EditMode 测试按不分大小写的名字把字段和表行对上。`known-part-type-uses.txt` 只许变短，而表本身必须引用枚举：所以有三个文件是 I2-6 边界白名单的头几项，`PartTypeUses` 不计它们，清单不变长：表 `Game/Parts/LegacyPartIds.cs`、从表取值的 `Game/Parts/PartIds.cs`，以及只在 Editor 编译的 `Game/TestSupport/LegacyPartIdsTestSupport.cs`（它要逐行核对表和枚举，必须引用枚举）。豁免按路径钉死，每个文件在所有 `#if` 组合下都只能声明自己那一个顶层类型（按带命名空间的全名比较）；多出别的顶层类型就报错并照常计数，别处同名的类型不豁免任何东西。审查时证明过只按短类型名豁免会漏：任意文件声明一个空的 `PartIds` 类，就能让同文件里的新引用逃过清单。表按旧整数升序写，`InLegacyOrder` 就是表本身；namecheck 还拒绝初始化器以外对 `s_rows` 的写入，并拒绝在初始化器以外构造 `LegacyPartIds.Row`（用 Roslyn 绑定，`new(...)` 也算），这样不在表里的行进不了查找字典。`compare_il.py` 要求检出的文件与编译输入快照一致，而叠在 #314 上的分支没有对应的快照，所以 IL 证明在快照所属的提交 `4bc23312` 上做：把同一个 `BasePart.cs`（它在 `4bc23312` 和本分支的父提交里相同）放上去，Editor、macOS IL2CPP、iOS IL2CPP 共 28 个程序集的 IL 全部相同。

I2-4 落地时的做法：`PartDefinition`（`Id`、`Prefab`）放进 `RiseAndSwine.Modding`，`ContentDefinition.SetId` 是 protected，而 `PartRegistry` 在 Assembly-CSharp，所以它带一个公开的工厂 `PartDefinition.Create(id, prefab)`，在内存里建实例；按 A1 的规则这是纯新增，`ModdingApi.Version` 升到 `0.2.1`，namecheck 的 Unity 存根补上 `GameObject`。`PartRegistry`（`Game/Parts`）的 `Build(GameData)` 按 `m_parts` 的顺序为每个 prefab 建一个定义、注册、冻结，只读 prefab 上 `BasePart.m_partType` 的序列化值，不实例化、不调 `Random`；空条目、没有 ID 的类型、与前面重复的 ID 记错误并跳过，而不是让 `Registry.Register` 抛异常：这样"第一个匹配胜出"原样保留，`GameManager.Awake` 也不会因为数据坏了而中断。`GameManager.Awake` 在 `SetAsPersistant()` 之后立刻调 `PartRegistry.Initialize(m_gameData)`，同一份 `GameData` 再调不重建。`GameData` 的查询走 `PartRegistry.For(this)`：还没建、或者建它的不是这份 `GameData` 时，记一条错误，再用这份数据建，所以查询结果仍与旧的线性扫描相同，只多一条日志，冒烟测试能看到。定义不设 `hideFlags`：静态字段引用着它们，`Resources.UnloadUnusedAssets` 会检查静态变量，不会卸载；查询只读托管字段 `m_prefab`，就算对象被销毁也拿得到 prefab。按 ID 查与旧扫描等价的前提是 prefab 资产的 `m_partType` 在运行中不变：全仓库只有放置后的实例（`Balloon.cs:67`、`Sandbag.cs:51`）和 `PartCounter`（`PartSelector.cs:267`）写这个字段，prefab 资产没人写。`BasePart.Id` 每次读 `LegacyPartIds.ToId(m_partType)`，所以气球、沙袋改写之后 `Id` 跟着变；`CustomPartInfo` 提前加了 `Id` 访问器（本来排在 I2-5f），因为 `GetCustomPart(ResourceId)` 要按它比较。`GetCustomPart(ResourceId)` 保留原来的循环形状，`Pumpkin` 的 `SecretPumpkin` 判断仍在循环里逐项调 `GameProgress.HasKey`，调用次数不变；`GetCustomPartIndex`、`GetCustomPart(id, index)` 的方法体除类型外照抄，没有皮肤表时仍在原来的位置抛空引用异常；`ConstructionUI.FindPartDesc(ResourceId)` 比较 `partDesc.part.Id`，即实例的当前身份。旧重载全部经 `LegacyPartIds.ToId` 转调新的，所以传 `MAX` 时多一条"49 is not a part integer"的错误日志、结果仍是 null；今天没有调用方传 `MAX`（`CustomizePartUI` 遍历到 `MAX`，但 `GetPartTierInstances(MAX)` 先返回 null，走不到查询）。EditMode 测试 `PartRegistryTests` 运行游戏代码，所以不放 NameGuards（那里的测试只读资产），而是单独的程序集 `Assets/Tests/Parts/`（`RiseAndSwine.PartTests`，仿 `LevelDataNameTests`），拆卸时检查没有留下 GameObject、标了不保存的对象和内容定义（注册表建的定义不设 `hideFlags`，`NameGuardTest` 的检查看不到它们，另有一个测试证明这项检查能看到泄漏的定义）；测试支撑 `PartRegistryTestSupport` 自己建注册表（`PartRegistry.Swap` 临时换上、结束换回）、临时 `GameProgress.m_data`（有或没有 `SecretPumpkin` 键）和一个隐藏的 `ConstructionUI`（按 `m_parts` 顺序填 `PartDesc`），把旧扫描的原样拷贝当参照：对除 `MAX` 外的 49 个枚举值，旧重载、ID 版本与参照逐一比较 `GetPart`、`GetCustomPart`、每个下标（-1 到皮肤数加一）的 `GetCustomPart(…, index)`、每个 prefab 名和皮肤名的 `GetCustomPartIndex`、`FindPartDesc`，对象按引用比较，异常按类型比较；`MAX` 单独测，预期 6 条错误日志。生命周期另有测试，用 `LogAssert` 钉住每条错误：`Initialize(null)` 记错误、不建；`Initialize` 之前的查询记错误并建；同一份数据再 `Initialize` 不重建；在另一份 `GameData`（资产的隐藏内存副本）上查询记错误、为它重建，再查不再重建；`Build` 对空条目、没有零件组件的对象、`Unknown` 和 `MAX` 类型、重复 ID 各记错误并跳过，重复时第一个胜出；`Build(null)` 记错误并抛 `ArgumentNullException`。参照拷贝必须引用枚举，所以 `PartRegistryTestSupport.cs` 成了 `PartTypeUses` 边界的第四个文件，规则与前三个相同。它改到的脚本都不在烘焙输入清单里，`tools/ci/affected.py level-bake` 判定跳过重烘。

I2-5a 落地时的做法：五条 if 链（`BasePart.BaseType`、`CartWheel.SpawnSound`、`Engine.Start`、`FanPropeller.PlayPropellerSound`、`InGameFlightMenu.CombinedTypeForGadgetButtonOrdering`）和行里列出的文件都改成比较 `BasePart.Id` 与 `PartIds`，分支、顺序和短路次序逐条照抄；这几个文件里不在链上的比较也一起改了（`BasePart` 断裂特效选图、`FanPropeller.GetJointConnectionStrength` 和 `FixedUpdate` 里旋翼的超速阻力），因为别的批次不再覆盖这些文件。`BaseType` 和 `CombinedTypeForGadgetButtonOrdering` 有了 `ResourceId` 版本；还拿着枚举的调用方（`Balloon`、`Sandbag`、`Rope` 把结果交给 `Contraption.ChangeOneShotPartAmount`，`MenuContraptionController`，`Contraption` 的放置统计与 `PartOrder`，`InGameFlightMenu` 与 `GadgetButton.m_partType` 的比较）走保留的枚举重载，它经表转调 ID 版本再转回枚举，各自的 I2-5 批次再删。没有 ID 的值原样返回：`Unknown` 本来就映射到自己，`MAX` 在 `ToId` 记一条错误后也原样返回，与旧链结果相同。逐值对照样本仍调这两个枚举重载，所以 50 个值都经过了新链，`PerValue.txt` 一个字节没动；但 `MAX` 现在在七处记错误（两个重载各一次，引擎声音、风扇声音各两次，车轮声音一次，后三者读 `Id` 时由 I2-4 的 getter 记），`PerValueSamplesMatch` 用 `LogAssert.Expect` 钉住这七条，这是不变量 7 要求的日志，控制流不变。

身份改写按不变量 2 原位保留：`BasePart.Id` 加了 `protected` setter，经 `TryToLegacy` 写回 `m_partType`（`Instantiate` 复制的仍是这个序列化字段），表里没有的 ID 记错误、零件不变；`Balloon.Initialize` 在原来那一行写 `Id = PartIds.Balloon`（计数之前），`Sandbag.Initialize` 在原来那一行写 `Id = PartIds.Sandbag`（计数之后），都在复制副本之前。I2-7 把 setter 的落点换成 `m_partId`，调用点不用再动。`Contraption` 只加了一个 `FindPart(ResourceId)`（`RigidbodyFreezer`、`LightManager`、`AncestorPig` 用），平衡关节（`Contraption.cs:793`）、`ActivateOnePartOfType`、计数字典仍比较枚举，归 I2-5b。`Pig` 的两个私有字段（不序列化）改名为 `m_placedPartId`/`m_removedPartId`；I2-5e 先合并，事件已经带 `partId`（发送方读 `BasePart.Id`，即 `ToId(m_partType)`），所以合并时去掉了 I2-5e 在 `Pig` 里经 `TryToLegacy` 换回枚举的过渡写法，直接存 `data.partId`。它唯一的查询 `GameData.GetPartReaction` 换成只收 `ResourceId`，`m_partReactions` 改按 ID 作键（只查不遍历）。表里的 ID 查到的反应与以前按枚举查到的相同；`None` 和模组 ID 以前经 `TryToLegacy` 成了 `Unknown`，查不到、返回 null，现在同样返回 null，但按不变量 7 记一条错误。`PartReactions.bytes` 的 46 个名字正好是 `m_parts` 的 46 种零件，所以发货内容里放置、移除任何零件都查得到，这条错误只在数据坏了或模组零件上出现，`PartReactions.bytes` 的解析（`PartNameToType`）不动，属于 I2-6 的边界。`known-part-type-uses.txt` 从 61 个文件 356 处减到 47 个文件 308 处，`BasePart` 剩 5 处（序列化字段、`BaseType` 枚举重载、setter）。

证明：新增 PlayMode 测试 `PlayModeSmoke/BalloonSandbagSampleTests`（`TestSupport/BalloonSandbagSampleTestSupport.cs`），在 1-1 搭一个装置：木框、猪、两个木框一排，`Balloons2`、`Balloon`、`Balloons3` 分别在第一个木框、猪、第二个木框上，`Sandbag3`、`Sandbag2` 挂在第一、第三个木框下，再在远处放一个上方没有零件的 `Sandbag`（最远，但没挂上，`ActivateOnePartOfType` 必须跳过它）。1-1 的零件表只有木框和猪，`BuildContraption` 会跳过关卡不提供的零件，所以测试按 `GameMode.PreBuildContraption` 的做法从 `GameData.GetPart` 直接放；`AttemptSeed` 固定，`SetGameState(Running)` 之后在同一帧、任何物理步之前记下：每个运行中零件的 `Id`、组件类型和格子坐标，每个 `BalloonBalancer` 的气球数和关节弹簧值，以及反复调用 `ActivateOnePartOfType` 依次选中的气球、沙袋，直到选不到。期望文件 `Samples/Expected/BalloonSandbagStart.txt` 是迁移前的代码（本 PR 的第一个提交 `4e8ae4c4`）在集成 Editor 里录的，测试按反射调用 `ActivateOnePartOfType`，参数是枚举时传旧整数、是 `ResourceId` 时传 ID，I2-5b 改签名后不用改测试。录到的结果：16 个运行中零件（6 个副本都以 `rs:balloon`/`rs:sandbag` 出生），3 个平衡关节的弹簧值都是"该零件上的气球数 × 20 / 6"（6 是改写后计入 `Balloon` 的总数），6 个气球、5 个挂着的沙袋依次被选中，没挂上的那个从未被选中。审查时补上了按钮读的一次性零件计数：开局后、最后一个气球破掉后、最后一个沙袋掉下后，各记 `m_oneShotPartAmount` 里 `Balloon`、`Sandbag` 按 8 个方向的计数和 `HasOneShotParts`、`HasActiveParts` 为真的方向（开局 6 个气球、5 个挂着的沙袋，都记在方向 0；之后依次归零）。只看真假的话，初始化时少加一个计数也能通过，所以连原始计数一起记。这几行同样用迁移前的代码录：在 `4e8ae4c4` 上只换这个测试支撑文件的临时提交 `d5e7526d`，已有的各行一个字节没变。改到 `AncestorPig.cs` 等烘焙输入，全量重烘必须零差异（不变量 1）。

热路径开销：唯一每帧执行的新比较是 `FanPropeller.FixedUpdate` 里每个风扇、旋翼每个物理步一次的 `Id == PartIds.Rotor`。`Id` 每次读都经 `Dictionary<int, Row>` 查表，再比较驻留字符串的引用，不分配，但比枚举比较慢：集成 Editor（Mono）里各跑一千万次，枚举比较每次 0.5–1.7 ns，`Id == PartIds.Rotor` 每次 17.5–19 ns，零分配。按每个装置几十个风扇、每秒 50 个物理步算，每秒多出的时间在微秒级，这一批不为它加缓存；I2-5b 让 `Contraption` 每帧按 `Id` 比较（`FindPig` 等）之前，再决定是否把 `LegacyPartIds.ToId` 的查找换成按整数下标的数组。

I2-5e 落地：八个事件的零件字段换成 `ResourceId`，字段名随类型改成 `partId`（`PartSelectedEvent` 原来叫 `type`），`PartCustomizationEvent.customizedPart` 不改名；皮肤下标、档位、位置、方向、数量原样保留。发送方读 `BasePart.Id`（`partDesc.part.Id`、`removedPart.Id` 等，即实例的当前身份，与原来读的 `m_partType` 一一对应），`CustomizePartUI` 用按钮参数里的整数 `LegacyPartIds.ToId(partTypeIndex)`，`GadgetButton` 用序列化的整数 `ToId(m_partType)`，`DessertSelector` 用 `PartIds.Balloon`。发送点、发送次数、订阅和退订的位置一处没动。

- 订阅方：`PartCounter`（`data.partId == LegacyPartIds.ToId(m_partType)`）、`InGameBuildMenu`（`PartIds.Egg`）、`PartSelector.OnPartCustomized` 直接比较 ID，`ConstructionUI.OnPartCustomization` 落到 I2-4 的 `FindPartDesc(ResourceId)`。另外三个订阅方背后的 API 属于别的批次，在处理函数入口用 `TryToLegacy` 把 ID 换回枚举：`LevelManager.ReceiveGadgetControlEvent`（`Contraption.ActivatePartType`，I2-5b）、`Pig` 的放置和移除反应（`GameData.GetPartReaction`，I2-5a）、`CustomizePartWidget.OnPartSelected`（`PartListing.CenterOnPart`，I2-5c）。表是双射，`None` 对 `Unknown`，所以原版零件换回来的值与以前逐个相同；模组零件没有旧值，换成 `Unknown`：激活不到零件、猪没有反应、列表不居中。那几批迁移各自的 API 时把这三处换回删掉。
- 引用清单只许变短，`LevelManager` 的换回要写一次枚举名，所以同一个文件里自动搭建的 `FindPartDesc((BasePart.PartType)datasetUnit.partType)` 改成 `FindPartDesc(LegacyPartIds.ToId(datasetUnit.partType))`：旧重载本来就是这样转调的，结果和错误日志都相同，这个文件的计数不变。`Pig` 和 `CustomizePartWidget` 用 `out` 直接写进已有的枚举字段，不多出引用。清单去掉 7 个事件文件和 `DessertSelector`，`InGameBuildMenu` 从 4 降到 2，`CustomizePartUI` 从 14 降到 11。改到烘焙输入 `LevelManager.cs`，所以本机检查会全量重烘，结果必须零差异。
- 回放：`SimAttempt` 用反射记录每个事件的公开字段，`SimIds.Value` 原来没有 `ResourceId` 的分支，会把它当普通结构体按字段展开；加了一个分支，记成 ID 字符串（`"partId": "rs:bellows"`）。事件载荷只进 SimHost 的 `events` 输出，`tools/` 和指南脚本没有读这几个字段的；严格回放的哈希和 `eventCounts` 只看物理状态和事件类型名，不受影响。
- I4：`RiseAndSwine.Modding` 里还没有公开事件（随 C1），`modding-api.txt` 和 `ModdingApi.Version` 不变；将来 `PartPlaced`/`PartRemoved` 直接取 `partId`。
- 测试：`Assets/Tests/Parts/PartEventTests`（经 `TestSupport/PartEventTestSupport` 反射调用）。八个事件对无零件、表里的 48 个 ID 和一个模组 ID 各发一次，订阅者恰好收到一次，零件和其余载荷不变；`InGameFlightMenu.prefab` 的 68 个 `GadgetButton` 存的整数都在表里，表的往返已由 I2-3 的测试证明，所以 `LevelManager` 换回的类型、激活的零件与以前相同。
- 与 I2-5a 并行：`Pig` 只改了两个处理函数里的赋值。I2-5a 把同两行改成 `m_placedPartId = LegacyPartIds.ToId(data.partType)`，后合并的一方解决冲突时写成 `m_placedPartId = data.partId`、`m_removedPartId = data.partId`。

I2-5b 落地：`Contraption` 里对零件身份的比较、查找和计数全部改成 `ResourceId`，枚举引用从 73 处降到 0。逐条一一对应：`part.m_partType == BasePart.PartType.X` 换成 `part.Id == PartIds.X`，分支、顺序、短路次序不变；`HasPart`、`GetPartCount`、`FindPart`、`FindPartOfType`、`IsPartTypeAt`、`Has{Active,OneShot,Powered,Pushable}Parts`、`Change{OneShot,Powered,Pushable}PartAmount`、`AnyPartsEnabled`、`ActivatePartType`（及私有的 `ActivateOnePartOfType`）只换参数类型，`FindPart` 删掉 I2-5a 留下的枚举重载，`PartPlacementInfo.partType` 换成 `partId`，`PartOrder` 比较器原样（气球类返回相等，`List.Sort` 的输入顺序不变）。

- 三个计数字典改成 `Dictionary<ResourceId, int[]>`。它们从不 `Remove`，`Dictionary` 在没有删除时按插入顺序枚举，与键的哈希无关；插入的调用和次序没变，表在原版零件上是双射，所以枚举顺序与以前逐项相同。枚举它们的只有 `EnginePoweredPartTypeCount`（求和）和 `CountActiveParts`（清零），本来就与顺序无关。`None` 同时对应 `Unknown` 和 `MAX`，但零件实例从不是这两个值，不会撞键。
- 装置数据：`StartContraption` 写回 `m_contraptionDataSet`（跑动后 `SaveContraption` 存的就是它）时整数取自新加的 `LegacyPartIds.ToInteger(part.Id)`：表里的 ID 给出它的整数，`None` 给 0，表外的 ID（模组零件）记错误、给 0（读回时 `GameMode` 会丢掉它，与"未定义整数照今天处理"一致）。`GameMode.cs:409` 的同一行留给 I2-5f，直接用这个方法。`LegacyPartIdsTests` 补了 `ToInteger` 的往返、`None` 和表外 ID 的用例。
- 调用方：零件（`Balloon`、`Sandbag`、`Rope` 的 `BaseType(Id)`，`TNT`、`Rocket`、`Kicker`、`TimeBomb` 的 `Id`）、字面量（`GameMode`、`CakeRaceMode`、`InGameBuildMenu`、`GoalAreaTestSupport`）、`ConstructionUI` 读 `basePart.Id` 直接改；还持有枚举字段或参数的（`GadgetButton`、`InGameFlightMenu` 比较按钮、`RotationTutorial`、`DontUsePartChallenge`、`Goal`、`LevelManager.IsPartTransported`）在调用处用 `LegacyPartIds.ToId(...)`，与 I2-5e 的 `GadgetButton` 做法相同，那些字段随各自的批次或 I2-7 再改。`LevelManager.ReceiveGadgetControlEvent` 删掉 I2-5e 的 `TryToLegacy` 换回，直接传 `data.partId`：按钮存的整数都在表里（I2-5e 已核对 68 个），所以激活的零件不变；以前模组 ID 会被换成 `Unknown`、什么也不激活，现在按 ID 激活。`BasePart.BaseType` 和 `CombinedTypeForGadgetButtonOrdering` 的枚举重载不再有游戏调用方（前者只剩菜单装置），保留给 I2-1b 的逐值样本，它故意经枚举重载调用，好与旧代码录的结果比较。
- 热路径：每帧会走到的是 `IngameCamera` 每帧调的 `BoundingBox`（相机跟着猪时，每个零件两次 `Id` 比较）、碰撞里的 `IsConnectedToPig`、`GadgetButton` 每帧三次 `ToId` 和字典查找。都不分配；按 I2-5a 量的每次 18 ns 算，每帧在微秒级；#364 把 `ToId` 换成按整数下标的数组后更低，这一批不另加缓存。
- 证明：先在旧代码上录样本。新增 PlayMode 测试 `PlayModeSmoke/ContraptionSampleTests`（`TestSupport/ContraptionSampleTestSupport.cs`），在 1-1 依次搭 9 个发货蓝图（贪心选出，合起来含所有蓝图里出现过的零件类型）和一个补上 `Sandbag3`、`ObsoleteWheel`、`TimeBomb` 的小蓝图，按 `GameMode.PreBuildContraption` 的方式直接放零件，固定 `AttemptSeed` 和全局 `Random` 种子后启动，同一帧里不跑物理步。对 `None` 和表里 48 个 ID：蓝图上的 `HasPart`（含各档位）、`GetPartCount`、`FindPart`、`FindPartOfType`，每个有零件的格子按每种旋转的 `IsPartTypeAt`，每个零件的关节方向和 `ValidateContraption`；启动后它要保存的装置 XML、零件、猪和相机目标、关节表、连通分量、绳连分量、`IsConnectedToPig`、`BoundingBox`、三个计数字典按枚举顺序的内容、按钮排序用的 `PartPlacements`、`EnginePoweredPartTypeCount`、按钮每帧问的全部查询（每个方向、每个档位）；再按 ID 和方向依次调 `ActivatePartType`，记下每次哪些零件的在场、启用、沙袋挂载状态变了；回到搭建后每个零件 `AutoAlign` 的结果。`Contraption` 的零件参数在迁移前是枚举、之后是 ID，样本经反射调用，两边都能跑：迁移前优先调枚举版本（调用方当时用的就是它）。第一个提交只加样本，期望文件 `Samples/Expected/ContraptionQueries.txt` 由本机检查在旧代码上生成，迁移提交之后逐字节相同；I2-5a 的 `BalloonSandbagStart.txt` 和 I2-1b 的逐值样本、存档操作对照也不变。改到 `LevelManager.cs`、`DontUsePartChallenge.cs`、`Goal.cs`（烘焙输入），本机检查全量重烘，必须零差异；严格回放逐位相同。计划表写了统计回放，同引擎的重构以严格回放逐位相同为准，它相同则统计回放必然相同，所以不另跑。
- 与 I2-5a、I2-5e 的合并：样本录制时 I2-5a 还没合入 `origin/main`，录的旧代码是 I2-5a 分支合入当时的 `origin/main`（含 I2-5e）之后的状态，`Contraption` 仍按枚举。两个样本支撑类的安装 ID 按 `main` 新加的检查改成 `InstallId.SetAutomationOverride`（不许测试直接写 `PlayerPrefs`），与 I2-5a 合并时的改法相同。

### 落地时要同步的文档

`docs/architecture/modding.md` 的 I2 节和里程碑 3 有几处与本篇不同，I2-2 合并时同步改正：`ResourceId` 不是 `readonly struct`；旧整数和旧名字只在 `LegacyPartIds`，不在 `PartDefinition` 上；I2 的定义在内存里由 `GameData.m_parts` 生成，资产随 I3；装置的 `part` 属性推迟到 I5；注册表在 I2 只有 `Parts`，`Levels`/`Episodes`/`Backgrounds` 随 I3 的定义，没有 `Achievements`；"按 switch 迁移"改成 5 条 if 链；`GameProgress.cs:676-725` 的行号现在是 727–776。另外要写明：`BasePart` 的实例身份可在运行时改写，定义引用不代替它；I3 删除 `.bytes` 和 `ObjectDeserializer` 以 I2-7 合并为前提（同步到[关卡烘焙试点](../../implemented/architecture/2026-12-04-level-baker-pilot.md)的"全量转换"计划）。

## Alternatives considered

- **原版命名空间用 `bp`（`bp:engine`）** — 最强理由：内容确实来自 Bad Piggies，模组作者一看就知道是原版。否掉：`modding.md` 已定 `rs`，两份独立方案都选了它；ID 会出现在模组清单、日志和文档里，原版商标在这些地方能少则少（维护者对原版内容冷处理）；`rs` 指"这个发行版自带的内容"，以后加的非原版内容也归它。
- **path 直接用旧成员名（`rs:Balloons2`）** — 最强理由：`SaveName` 等于 path，表可以省掉一列，不会写错。否掉：大小写混用的 ID 在大小写不敏感的文件系统和手写清单里容易出错，ID 也就和 C# 拼写绑死；表本来就要冻结，多一列不增加风险。
- **原版继续用枚举，只有模组零件用字符串（`PartKey` 联合类型）** — 最强理由：几乎不用改调用点，I2 只剩几百行。否掉：每个判断都要写两条分支，模组零件永远是二等公民，违背 `modding.md` 原则 2；I4 的事件和 API 也得暴露这个联合类型。
- **运行时用注册表下标（整数）作身份，只在落盘时转字符串** — 最强理由：比较最快，字典可以换成数组，像 Minecraft 的 raw id。否掉：每帧比较的次数在几百次量级，驻留字符串的引用比较已经够快；下标随模组加载顺序变化，一旦被谁顺手写进存档或回放就是隐患，`modding.md` 明确要求运行时下标不落盘。
- **现在就把落盘格式改成 ID（装置写 `part="rs:balloon"`、存档键写 ID）并迁移旧存档** — 最强理由：一步到位，以后不再有两种表示。否掉：唯一玩家的存档要么迁移、要么双读，[改名与存档目录](../../implemented/feature/2026-11-30-product-name-and-save-folder.md)已经否掉为这种情况写迁移；没有模组零件之前，新格式没有读者；SaveCompat 的零售样本要重做。
- **I2 就生成 46 个 `PartDefinition` 资产（`modding.md` 里程碑 3 的写法）** — 最强理由：I3 不用再换数据来源，资产可以直接在 Inspector 里看。否掉：资产放 `Resources` 还是共享 bundle 还没定（烘焙试点笔记的"全量转换"第 3 步），资产与 `GameData.m_parts` 会在过渡期同时存在两份身份；I2 只需要 ID 和 prefab，内存里生成更小，也不改变任何资产加载时机。
- **一开始（I2-4 前后）就把序列化字段改成 `ResourceId`** — 最强理由：只迁移一次，调用点迁移时直接面对最终类型。否掉：那时调用点还在用枚举，字段换类型会把 I2-5 的七批改动挤进同一个 PR；放到 I2-6 之后，字段换类型只剩边界文件受影响。
- **I3 删掉 `.bytes` 和 `ObjectDeserializer` 之后，用脚本直接改写烘焙 prefab 里的整数覆盖值** — 最强理由：不用往要删掉的 `ObjectDeserializer` 里加代码。否掉：烘焙产物按规定只由烘焙器生成、从不手改，直接改写的产物以后无法再从源头重烘出来；删掉 `.bytes` 之后也就没有独立的第二条路径来证明改写正确。`ObjectDeserializer` 里的临时转换只有十几行，随它一起删。
- **把 `LootCrateType`、`PartTier` 也做成注册表** — 最强理由：模式统一，模组以后能加宝箱和档位。否掉：没有这样的需求；宝箱整数在配置位掩码和整数列表里，开放要改 `rawAppConfig.bytes` 的格式；档位是有算术和数组下标的闭合刻度。

## Acceptance criteria

- I2-1 到 I2-6 每一步：严格回放与基线完全一致；SaveCompat 全部通过且样本逐字节不变；抽奖黄金样本、逐值对照样本、自动搭建顺序样本不变；触发全量重烘时零差异；Play 模式冒烟通过；`python3 -I tools/check.py` 输出 `All checks passed.`；`Assets/` 下没有 YAML、`.bytes`、XML 资产变动。
- I2-6 之后：`LegacyPartType` 只出现在边界白名单的文件里；边界之外没有 `PartType.<成员>` 字面量；零件比较、查找、事件都用 `ResourceId`；`legacy-part-ids.txt` 有 48 行。
- I2-7 之后：任何 prefab、场景、资产、烘焙关卡里都没有零件整数；剩下的旧表示只有装置 XML 的 `partType`、存档键、配置和文本里的名字、回放指南，全部经过 `LegacyPartIds`。
- 在维护者的存档副本上执行同一操作序列，I2-5d 和 I2-7 之后的输出与 I2-1b 用旧代码生成的输出逐字节相同；`part_MAX` 键照旧读写。
- `Balloons2/3`、`Sandbag2/3` 的实例在启动后身份变成 `rs:balloon`/`rs:sandbag`，平衡关节和 `ActivateOnePartOfType` 的匹配结果与迁移前相同。

## Risks

- **漏掉的隐式整数用法**：反射、`Enum.Parse` 接受数字串（`PredefinedRewards`）、`ObjectDeserializer` 的按名赋值。缓解：只许变短的引用清单加 I2-6 的边界白名单，加 I2-1a 的蓝图检查；表是双向的，所以漏改的地方仍然得到同样的值，只是还在用枚举。
- **严格回放覆盖不到的路径**：宝箱、转盘、奖励、皮肤选择不走物理回放。缓解：抽奖黄金样本、逐值对照样本和 SaveCompat；这些样本必须在迁移它们的 PR **之前**合并。
- **与 H3 的冲突**：两边改同一批文件。缓解：按子系统串行，见"先后"。
- **注册表构建时机**：建得太早拿不到 `gameData`，建得太晚第一次查询失败。查询前未构建会记错误，冒烟测试会看到。
- **I2-7 的资产改写量大**：约 300 个 prefab/场景/资产加 277 个烘焙关卡和 bundle。缓解：非烘焙资产由脚本按表改写，烘焙关卡只由 `BakeAll` 从 `.bytes` 重烘，新旧覆盖值逐条对照；改写和代码改动分开提交。
- **I2-7 与 I3 的排期**：I3 若先删掉 `.bytes` 和 `ObjectDeserializer`，I2-7 就只能直接改写烘焙产物。缓解：I3 的删除步骤把 I2-7 合并列为前提，写进烘焙试点笔记的"全量转换"计划。
- **实例身份被定义引用取代**：I3 给 `BasePart` 挂定义引用后，若有人拿定义代替 `Id` 比较，多气球和多沙袋会漏掉平衡关节。缓解：不变量 2 和 I2-5a 的 PlayMode 样本。
- **I6 换到 CoreCLR 后字符串哈希每次运行不同**：不变量 4 禁止依赖哈希；Mono 和 IL2CPP 上同样遵守，换后端时不会冒出顺序差异。
- 回滚：I2-1 到 I2-6 不改数据，任何一步都可以单独 revert；I2-7 连同重烘产物一起 revert。
