# Agent Note: 暗关灯池恢复原版的创建逆序

Status: implemented

## Problem

`PointLightContainer.UpdateMeshes` 用 `FindObjectsByType<PointLightSource>()` 收集暗关的灯，按返回顺序给每盏灯建 `PointLightNN`、`BorderNN`，合成一个蒙皮网格，再按同一顺序逐个调 `PointLightSource.Init`，由它给能碰撞的灯建 `LightCollider` 触发器。Unity 6.7 的这个查询不排序，顺序随进程此前分配过的对象变：#278 实测两次二进制加载之间每轮约 15 个暗关的灯池顺序不同，烘焙关卡对比只好把灯池当集合比，截图对比在暗关上多一类噪声。 [烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md) · [关卡烘焙试点](../architecture/2026-12-04-level-baker-pilot.md)

原版（Android HD 2.3.6，Unity 2017.4）的顺序是确定的。A0（#295）在原版播放器里采了六个目标的 48 个灯池：加载、首次 `Running`、关内重试、第二次 `Running`、完整重载后再来一遍，全部是创建顺序的倒序（最新的灯在前），`Init` 也按这个顺序运行。 [原版灯池采样](../../../../docs/research/retail-light-order.md) · [动态对象顺序](2026-11-30-deterministic-dynamic-object-order.md)

## Decision

- **创建键在构造时取。** `PointLightSource` 有两个不序列化的属性：`CreationRecord` 是构造时正在加载的关卡记录号（`PointLightSource.RecordBeingLoaded`），不在加载中就是 `CreatedAfterLoad`（`int.MaxValue`）；`CreationSequence` 是一个每构造一盏灯就加一的全局序号（`Interlocked.Increment`）。原版的实例 ID 在对象被创建时分配，未激活地实例化也一样；`Awake`、`OnEnable` 要等对象激活才跑（隐藏的搭建装置、烘焙加载器暂存在未激活父对象下的副本都会错），所以两个值都由字段初始化器在 Unity 构造组件时取。副本拿自己的值，不继承原件的。
- **记录窗口。** `LevelLoader.LoadPrefabInstance`（二进制路径的每条预制体记录，以及烘焙路径里没有覆盖的记录）和 `BakedLevelLoader.LoadOverrides`（烘焙路径里带覆盖的记录）在记录开始时把 `RecordBeingLoaded` 设为记录号；`LoadBinaryLevel`、`LoadBakedLevel`、`ReadForBake`、`ReadTerrainForBake` 的 `finally` 把它复位。记录自己的对象、它的 `Awake` 和 `OnDataLoaded` 创建的灯都落在这条记录上：`StartPointLight` 由 `LevelManager` 记录的 `OnDataLoaded` 里的 `LightManager.Init` 创建，存档里恢复的装置在它之前由同一个 `OnDataLoaded` 搭建。
- **加载器显式写记录号。** `LevelLoader.MarkTemplate` 在给 `DynamicObject.LoaderRecord` 赋值的同一时刻，把记录号写给这条记录对象树里的每个 `PointLightSource`（`SetLoaderRecord`）。两条加载路径都经过这里，所以加载器的灯按记录排序不取决于某个数据源在什么时候创建记录的对象（将来烘焙关卡整份进 bundle、加载方式变了也一样）。
- **排序。** `PointLightContainer.SortInCreationOrder` 在查询之后、建灯之前排序：`CreationRecord` 降序，同一记录内（以及加载之后）`CreationSequence` 降序。查询本身、候选集合（只有激活的灯，隐藏的搭建装置不在 `Running` 的池里）、`LightManager` 的建灯批次与它的四个查询、每次进入 `Running` 给 TNT 箱新加的灯、`Init` 按池顺序运行及其新建或更新触发器的行为，全部不变。
- **回放检查。** `PhysicsReplay` 在每次加载暗关之后（`RequireLoadLightPool`）要求池按创建键排好，并且对 A0 采样的六个目标（`episode_6_level_30/8/32/ii/17` 和暗沙盒），加载后的池与原版逐项相同（`s_retailLoadLightPools`，`rN` 是记录 N 的灯，`Start` 是 `StartPointLight`）；第 1 步模拟之前（灯光刷新已冲刷）再要求一次池按创建键排好。不符就让回放失败。
- **快照按顺序写灯池。** `LevelSceneSnapshot` 删掉把灯池当集合的写法（按跟随的灯命名排序、合成网格写成三角形集合、骨骼写成集合），池对象和别的对象一样按层级顺序写；网格摘要加上骨骼权重和绑定姿势，合成网格里灯的顺序变了就是差别。

## 规则与原版采样的对应

A0 的结论是每个位置都由创建时刻决定；这里逐项说明本实现怎样得到同一个位置，以及哪些靠回放实测、哪些靠构造。

- **加载池**：加载器的灯按记录号降序，`StartPointLight` 落在 `LevelManager` 记录的位置（记录号比它大的灯之后、比它小的之前；暗沙盒的 `LevelManager` 是 54，所有灯的记录都更大，`StartPointLight` 排最后）。用 fork 的烘焙记录表推算六个目标的加载池，与原版六行逐字相同（一次性脚本，读 `Assets/LevelBaked/**` 的 `m_records` 与模板 prefab，没有提交）；回放的 `RequireLoadLightPool` 在游戏里实测这六行，`Strict` 走二进制路径，`BakedPilotLevelsMatchBytes` 在 `episode_6_level_17` 与暗沙盒上两条路径各测一遍。
- **`Running`、重试、重载**：`LightManager` 进入 `Running` 时创建的灯属于加载之后，是最新的；运行副本的灯零件由 `Contraption.Clone` 在它们之前创建；隐藏的搭建装置不在池里；返回搭建时运行副本连灯一起销毁，TNT 箱上的灯留下并在下一次 `Running` 累加；完整重载时存档装置的灯零件落在 `LevelManager` 记录里、`StartPointLight` 之前。`LightPoolOrderTests.RetailPoolsComeOutInOrder` 用 Unity 自己的 `Instantiate`、`LevelLoader.MarkTemplate` 和本排序，按原版的创建事件复现 `episode_6_level_30` 的加载、`Running`、重试、第二次 `Running`、重载后重试五个池，和 `episode_6_level_32` 的 TNT 箱累加三个池，与原版逐项相同。这个测试按原版的创建顺序手工创建灯（`LightManager` 的每个批次按原版查询的新→旧），所以它证明的是：给定原版的创建顺序，创建键加排序得到原版的池；它不证明游戏本身按这个顺序创建 `LightManager` 的灯，批内顺序正是下面记的已知不同。`KeyIsTakenWhenMade` 证明键在实例化时取（未激活实例化、后激活仍按创建时刻），同一次 `Instantiate` 里的灯按层级顺序创建（原版运行副本的灯零件是后搭的在前），以及 `MarkTemplate` 覆盖记录号。
- **不同之处：`LightManager` 批内的顺序。** 原版每个批次（TNT 零件、TNT 箱、`DynamicTNTBox`、火箭）的查询返回新→旧，灯按这个顺序创建，所以池里批内按所有者的创建顺序。Unity 6.7 的这四个查询不排序，本实现批内是该查询顺序的倒序。批内只有一盏灯时（`episode_6_level_8`、`episode_6_level_17`、`episode_6_level_II` 采到的 `Running` 池）与原版相同；`episode_6_level_30` 的三个红火箭、`episode_6_level_32` 的四个 TNT 箱、暗沙盒的火箭与 TNT 批内可能不同，批与批之间的顺序相同。要补上需要在 `LightManager` 里把这四个查询的结果按原版顺序排，这改的是 `LightManager` 的查询与建灯先后，按任务约束不在本次。
- **按构造覆盖、未采样**：`DynamicTNTBox`、金猪、`ToggleNightVision` 的刷新、蛋糕赛、桌面版 **ReplayFlight**、iOS，都按"创建逆序"这一条规则排，没有原版样本。
- **场景文件里的灯**：发货的场景里没有 `PointLightSource`。若以后有，它在加载之前构造，记为 `CreatedAfterLoad` 且序号最小，排在加载之后创建的灯的最后、加载器的灯之前；原版（场景对象实例 ID 为正）排在所有运行时对象之后。
- **直接在 Editor 里打开关卡场景**：`SingletonSpawner` 还没跑完时 `LevelManager` 把 `OnDataLoaded` 推迟到加载之后，`StartPointLight` 就属于加载之后；原版同样是那时才创建它，顺序一致。

## Alternatives considered

- **只排加载器的灯（记录号降序），其余保持无序。** 改动最小，是方案里 A0 给不出确定次序时的退路。A0 给出了：48 个池全部是创建逆序，`StartPointLight`、存档装置和运行中的灯都有确定位置，只排一部分会把其余位置留给分配历史。
- **非加载器的灯按层级逆序排。** 写起来不需要任何新状态。A0 的暗沙盒否掉了它：玩家把 TNT 放在火箭之前的层级位置，原版仍是火箭的灯在前，因为火箭批次创建得晚。
- **在 `Awake` 或 `OnEnable` 里计数。** 与[动态对象顺序](2026-11-30-deterministic-dynamic-object-order.md)否掉的做法同理：原版的 ID 在创建时分配，未激活地实例化的对象要等激活才跑这两个回调；搭建装置、烘焙加载器的暂存副本都会错位。
- **只用全局序号，不要记录号。** 今天两条加载路径都逐条记录创建对象，结果相同，代码也更少。但加载器的灯的位置就取决于加载器的实现细节；烘焙关卡进 bundle 的终态可能整份实例化，那时只有显式的记录号还对。
- **按 `EntityId` 排序。** 写法最短；`EntityId` 可复用、带版本，排序依据会变成另一个分配器的实现细节，动态对象顺序那篇已否过。
- **同时在 `LightManager` 里把四个所有者查询排成原版顺序。** 能补上批内顺序；但它改的是 `LightManager` 的查询结果与建灯先后（`isEnabled = false` 启动的协程也随之换序），还需要 TNT 箱、零件等所有者的创建键，超出本次只排灯池的范围，留作后续。

## Consequences

- **收益**：加载后的灯池与原版逐项相同，并由回放在每次 Unity 检查里实测；同一关、同一装置的灯池在各批之间不再随进程历史变（同一 `LightManager` 批内的顺序仍随 Unity 查询，见上），暗关截图少一类噪声；快照不再需要集合写法，灯池顺序漂移会被 `BytesLevelsMatchBytes`、`BakedLevelsMatchBytes` 看见。
- **画面与触发器的变化**：合成网格的顶点、三角形顺序，`PointLightNN`、`BorderNN` 的编号，以及 `Init` 建 `LightCollider` 的先后都随之改变。触发器只调 `LightTrigger` 的 `OnTriggerEnter`/`OnTriggerStay`，它们点亮灯（`isEnabled = true`，重复点亮不再起作用）；排序不改随机数调用、物理设置、刚体与关节，也不改触发器的个数和参数。#278 的几轮里约 15 个暗关的池顺序各不相同，607 条 120 步回放的哈希仍全部等于基线，所以严格层对池顺序不敏感，本次不改 `osxeditor-arm64.strict.json`。
- **代价与已知上限**：`PointLightSource` 的构造函数读一个可变的静态记录号；Unity 可能在加载线程上构造组件，读整数和 `Interlocked.Increment` 都安全，Editor 加载 prefab 资产时也会消耗序号，只影响相对顺序之外的数值。批内顺序仍随 Unity 6.7 的查询变（见上）。统计层（15 个暗关加暗沙盒，千步）在本次没有跑：严格层不敏感，更长的影响要在下一次统计层运行里看，超出容差就停下来查，不改基线了事。同一次 `Instantiate` 内按层级顺序构造是对 Unity 克隆实现的依赖，由 `KeyIsTakenWhenMade` 看住。

## Verification

- `python3 -I tools/ci/compile-check.py`：无错误（Editor 与 macOS IL2CPP player 两种配置）。
- `python3 -I tools/check.py`：全部通过。
- Unity 检查（合并队列）：EditMode `LightPoolOrderTests`（`KeyIsTakenWhenMade`、`RetailPoolsComeOutInOrder`）；`PhysicsReplayTests.Strict` 与基线一致，并在全部暗关上跑 `RequireLoadLightPool`、第 1 步前的排序检查；`BakedPilotLevelsMatchBytes` 在按顺序写灯池的快照下两源相同；`DarkLevelInitializesLightCollidersBeforeFirstStep`、`DarkLevelFailsBeforeFirstStepWithoutLightColliders` 照旧。全量 `BakedLevelsMatchBytes` 由 `tools/ci/affected.py level-parity` 选中（本 PR 改了 `LevelSceneSnapshot.cs`、`PointLightContainer.cs`）。
