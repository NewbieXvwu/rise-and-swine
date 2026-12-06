# Agent Note: 暗关灯池恢复原版的创建逆序

Status: implemented

## Problem

`PointLightContainer.UpdateMeshes` 用 `FindObjectsByType<PointLightSource>()` 收集暗关的灯，按返回顺序给每盏灯建 `PointLightNN`、`BorderNN`，合成一个蒙皮网格，再按同一顺序逐个调 `PointLightSource.Init`，由它给能碰撞的灯建 `LightCollider` 触发器。Unity 6.7 的这个查询不排序，顺序随进程此前分配过的对象变：#278 实测两次二进制加载之间每轮约 15 个暗关的灯池顺序不同，烘焙关卡对比只好把灯池当集合比，截图对比在暗关上多一类噪声。 [烘焙关卡进 player](../../proposed/architecture/2026-12-05-baked-levels-in-bundles.md) · [关卡烘焙试点](../architecture/2026-12-04-level-baker-pilot.md)

原版（Android HD 2.3.6，Unity 2017.4）的顺序是确定的。A0（#295）在原版播放器里采了六个目标的 48 个灯池：加载、首次 `Running`、关内重试、第二次 `Running`、完整重载后再来一遍，全部是创建顺序的倒序（最新的灯在前），`Init` 也按这个顺序运行。 [原版灯池采样](../../../../docs/research/retail-light-order.md) · [动态对象顺序](2026-11-30-deterministic-dynamic-object-order.md)

## Decision

- **共享创建键（`CreationKey` / `ICreationOrdered`）。** `Assets/Scripts/Game/Core/CreationOrder.cs` 抽出只读值类型 `CreationKey`（不序列化）和接口 `ICreationOrdered`：`CreationKey.Take()` 记录构造时正在加载的关卡记录号（`CreationKey.RecordBeingLoaded`，不在加载中为 `CreatedAfterLoad = int.MaxValue`）与全局单调递增序号（`Interlocked.Increment`）。原版的实例 ID 在对象被创建时分配，未激活地实例化也一样；`Awake`、`OnEnable` 要等对象激活才跑（隐藏的搭建装置、烘焙加载器暂存在未激活父对象下的副本都会错），所以所有实现类都通过字段初始化器在 Unity 构造组件时取值。副本拿自己的值，不继承原件的。
- **使用范围：`PointLightSource` 与四个 `LightManager` 所有者。** `PointLightSource`（`PointLightContainer` 排整个灯池）与 `LightManager.OnGameStateChanged(Running)` 查的四类所有者——`TNT`（`AlienTNT` 继承 `TNT`）、`TNTBox`、`DynamicTNTBox`、`Rocket`——都实现 `ICreationOrdered`。
- **记录窗口。** `LevelLoader.LoadPrefabInstance`（二进制路径的每条预制体记录，以及烘焙路径里没有覆盖的记录）和 `BakedLevelLoader.LoadOverrides`（烘焙路径里带覆盖的记录）在记录开始时把 `CreationKey.RecordBeingLoaded` 设为记录号；`LoadBinaryLevel`、`LoadBakedLevel`、`ReadForBake`、`ReadTerrainForBake` 的 `finally` 把它复位。记录自己的对象、它的 `Awake` 和 `OnDataLoaded` 创建的灯或所有者都落在这条记录上：`StartPointLight` 由 `LevelManager` 记录的 `OnDataLoaded` 里的 `LightManager.Init` 创建，存档里恢复的装置在它之前由同一个 `OnDataLoaded` 搭建。
- **加载器显式写记录号。** `LevelLoader.MarkTemplate` 在给 `DynamicObject.LoaderRecord` 赋值的同一时刻，遍历对象树里的每个 `ICreationOrdered`（`PointLightSource` 及四个所有者类型）写入记录号（`SetLoaderRecord`）。两条加载路径都经过这里，所以按记录排序不取决于某个数据源在什么时候创建记录的对象（将来烘焙关卡整份进 bundle、加载方式变了也一样）。
- **`LightManager` 批内所有者排序（`CLAUDE.md` 规则的明确例外）。** `CLAUDE.md` 将无 `FindObjectsSortMode` 参数的 `FindObjectsByType` 记为"正确，不应改动"的通用规则；此处是对原版等价的有记录例外：`LightManager.OnGameStateChanged(Running)` 把 `TNT`、`TNTBox`、`DynamicTNTBox`、`Rocket` 四次 `FindObjectsByType` 的返回值各自用 `CreationKey.SortDescending` 排成最新创建在前（`Record` 降序、`Sequence` 降序），复现原版 Unity 2017.4 `FindObjectsOfType` 按有符号实例 ID 升序返回的次序。四个批之间的先后顺序（`Pig`、`GoldenPig`、然后 `TNT` → `TNTBox` → `DynamicTNTBox` 共用 `Size = 4f` 建灯循环、再是 `Rocket`）保持原样，不跨批混排，也不改变候选集合、`StartPointLight` 所在的 `LightManager.Init` 逻辑、每次 `Running` 给 TNT 箱加灯、`Random` 调用或物理时序。
- **灯池总排序。** `PointLightContainer.SortInCreationOrder` 在查询之后、建灯之前按 `CreationKey.CompareDescending` 排序。`PointLightContainer` 的 `FindObjectsByType<PointLightSource>()` 查询本身、候选集合（只取激活的灯，隐藏的搭建装置不在 `Running` 的池里）以及 `Init` 按池顺序建触发器，全部不变。
- **回放检查。** `PhysicsReplay` 在每次加载暗关之后（`RequireLoadLightPool`）和第 1 步模拟之前要求池按创建键排好，并核对 A0 采样的六个目标（`episode_6_level_30/8/32/ii/17` 与暗沙盒）加载后的池；`Attempt` 在采样蓝图的首个 `Running`（第 1 步前，覆盖五关十一个/批中五个已采蓝图）上调 `RequireRunningLightPool`（因此每次 `Strict` 与统计回放都以它为门禁）；新增 `PrepareRetailLightPoolCheck`（`PhysicsReplayTests.DarkLevelBatchLightPoolsMatchRetail`）在一次 Play 会话里连续测试 `episode_6_level_30`（3 个红火箭）、`episode_6_level_32`（4 个 TNT 箱 + 1 个 TNT）与暗沙盒（`episode_6_dark sandbox`，火箭与 TNT 交错的装置）从 `Running`、退回搭建重试到第二次 `Running` 的全部灯池，并对 `episode_6_level_32` 另做一次完整重载、进入 `Running` 再退回 `Building` 重试（核对 `reload`、`reload, Running` 与保留四个箱灯的 `reload, retry`），逐项比对 `docs/research/retail-light-order.md`。
- **快照按顺序写灯池。** `LevelSceneSnapshot` 删掉把灯池当集合的写法（按跟随的灯命名排序、合成网格写成三角形集合、骨骼写成集合），池对象和别的对象一样按层级顺序写；网格摘要加上骨骼权重和绑定姿势，合成网格里灯的顺序变了就是差别。

## 规则与原版采样的对应

A0 的结论是每个位置（含批间与 `LightManager` 批内）都由创建时刻决定；这里逐项说明本实现怎样得到同一个位置与原版证据：

- **原版批内顺序的证据（`docs/research/retail-light-order.md`、`docs/research/dynamic-object-order.md`、`docs/research/retail-trace.md`）**：反汇编原版 Android `libunity.so`（Unity 2017.4.26f1）证明 `FindObjectsOfType` 按组件的有符号 32 位实例 ID 升序返回；运行时新建对象的 ID 每次递减（每次创建 `-2`），因此返回**最新创建在前**。在 `Contraption.Clone()` 里，`Instantiate<GameObject>` 按层级（搭建）顺序构造零件并分配递减的 ID（暗沙盒 `S-D` 采样日志可证：`RedRocket(1,0)#-77588` → `TNT(2,0)#-77668` → `Rocket(4,0)#-77734` → `TNT(-1,0)#-77814` → `TNT(1,1)#-77846` → `RedRocket(-1,1)#-77864`）。`LightManager` 按这个「最新所有者在前」的顺序给同一批所有者建灯，再由 `PointLightContainer` 按最新灯在前全局倒序排列，双重倒序使**每批内部在池里表现为所有者创建正序**，同时**批间保持逆序**（`Rocket > DynamicTNTBox > TNTBox > TNT > Pig`）：
  - `episode_6_level_30`（`three-star`）：搭了 `RedRocket(0,1), (1,0), (3,0)`，原版 `Running` 池为 `RedRocket(0,1) > RedRocket(1,0) > RedRocket(3,0) > Pig > PointLight(2,0) > r96 > r93 > Start > r3`。
  - `episode_6_level_32`（`one-star`）：记录 `4..7` 四个 `TNT_Box` 加 `TNT(1,0)`，原版 `Running` 池为 `box r4 > box r5 > box r6 > box r7 > TNT(1,0) > Pig > r30 > Start > r3`（同时证实 `TNT` 批先建灯、在池里排在 `TNTBox` 批之后，批内按 `r4..r7` 创建正序），完整重载后运行并重试保留 `box r4 > box r5 > box r6 > box r7 > r30 > Start > r3`。
  - 暗沙盒 `S-D`（`episode_6_dark sandbox`）：采样日志直接给出 `LightManager` 创建灯的实例 ID（`-78048` 到 `-78084`）：先给 `Pig` 建灯（`-78048`），再按新→旧给 `TNT(1,1)`（`-78054`）、`TNT(-1,0)`（`-78060`）、`TNT(2,0)`（`-78066`）建灯，再按新→旧给 `RedRocket(-1,1)`（`-78072`）、`Rocket(4,0)`（`-78078`）、`RedRocket(1,0)`（`-78084`）建灯，最终池为 `RedRocket(1,0) > Rocket(4,0) > RedRocket(-1,1) > TNT(2,0) > TNT(-1,0) > TNT(1,1) > Pig > PointLight(3,0) > r82 > … > r74 > Start`。
- **加载池**：加载器的灯按记录号降序，`StartPointLight` 落在 `LevelManager` 记录的位置（暗沙盒 `LevelManager` 在记录 54，灯在记录 74..82，`StartPointLight` 排最后）。`RequireLoadLightPool` 在游戏里实测这六个目标，`Strict` 走二进制路径，`BakedPilotLevelsMatchBytes` 在 `episode_6_level_17` 与暗沙盒上两条路径各测一遍。
- **`Running`、重试、重载**：`LightManager` 进入 `Running` 时创建的灯属于加载之后，是最新的；运行副本的灯零件由 `Contraption.Clone` 在它们之前创建；隐藏的搭建装置不在池里；返回搭建时运行副本连灯一起销毁，TNT 箱上的灯留下并在下一次 `Running` 累加；完整重载时存档装置的灯零件落在 `LevelManager` 记录里、`StartPointLight` 之前。EditMode `LightPoolOrderTests`（`KeyIsTakenWhenMade`、`RetailPoolsComeOutInOrder`、`OwnerBatchesFollowRetailCreationOrder`）用真实的 `TNT`、`TNTBox`、`DynamicTNTBox`、`Rocket` 组件从逆序/轮换排列的查询输入出发调用 `CreationKey.SortDescending`，复现 `episode_6_level_30`、`episode_6_level_32`、暗沙盒 `S-D` 及四类所有者混合批的加载、`Running`、重试、二次 `Running` 与重载后 `Running → 重试`（其中 `level_32` 重载后重试保留 `box r4..r7`，`level_30` 与 `S-D` 因无持久保留的关卡所有者灯而回到恢复加载池）；PlayMode `DarkLevelBatchLightPoolsMatchRetail` 在完整游戏循环里实测多灯批次（`level_30`、`level_32`、暗沙盒）的加载、`Running`、重试、二次 `Running`，以及 `level_32` 重载后的 `reload`、`Running` 与重试池逐项等于原版（`level_30` 与暗沙盒无关卡累加灯，其冷加载、`Running`、`retry` 和二次 `Running` 已覆盖批序与灯零件创建序，未在 PlayMode 单独复测重载后重试）。
- **按构造覆盖、未单独采 `Running` 多灯样本的分支**：`DynamicTNTBox`、金猪、`ToggleNightVision` 的刷新、蛋糕赛、桌面版 **ReplayFlight**、iOS，都按同一条 `CreationKey` 创建逆序规则排；其中 `DynamicTNTBox` 与四类所有者同用 `CreationKey.SortDescending` 并由 `OwnerBatchesFollowRetailCreationOrder` 验证批边界与批内序。
- **场景文件里的灯**：发货的场景里没有 `PointLightSource`（也无 `TNT`/`TNTBox`/`DynamicTNTBox`/`Rocket`）。若以后有，它在加载之前构造，记为 `CreatedAfterLoad` 且序号最小，排在加载之后创建的灯的最后、加载器的灯之前；原版（场景对象实例 ID 为正）排在所有运行时对象之后。
- **直接在 Editor 里打开关卡场景**：`SingletonSpawner` 还没跑完时 `LevelManager` 把 `OnDataLoaded` 推迟到加载之后，`StartPointLight` 就属于加载之后；原版同样是那时才创建它，顺序一致。

## Alternatives considered

- **只排 `PointLightContainer` 的灯池，保留 `LightManager` 批内跟 Unity 6.7 无排序查询。** #305 先做到这一步以缩小首批改动范围；但在多灯批次（`level_30` 三枚红火箭、`level_32` 四个 TNT 箱、暗沙盒交错火箭与 TNT）上批内顺序仍会随分配历史漂移或倒反。现在通过共享 `CreationKey` 把同一机制延展到四类所有者，代码增量很小，48 个采样池不再有已知差异。
- **让四个 `LightManager` 所有者共同按创建时刻混排，不再按类型分批。** 改动同样只需一次合表排序；但原版采样清楚否定了它：`S-D` 里 `TNT(2,0)` 早于 `Rocket(4,0)` 创建、`episode_6_level_32` 里 `TNTBox`（关卡记录 4..7）远早于运行时复制的 `TNT(1,0)` 创建，而原版池里火箭始终在所有 `TNT` 之后创建、`TNTBox` 始终在 `TNT` 之后创建（池里最新在前：`Rocket > DynamicTNTBox > TNTBox > TNT`），因为 `LightManager` 逐个查询类型、先建完一种再建下一种。
- **直接给 `FindObjectsByType` 传 `FindObjectsSortMode.InstanceID`。** 只需改参数、不用维护 `CreationKey`；但在 Unity 6.7 里运行时分配的 `InstanceID` / `EntityId` 单调递增而非原版 2017.4 负向递减、槽位复用规律不同，而且无法表达 `LevelLoader.MarkTemplate` 的显式记录号（同一批若同时含关卡记录里的 `TNTBox` 与运行时对象或不同数据源），同时 `FindObjectsSortMode` 自 Unity 6.5 起已标为废弃。
- **只排加载器的灯（记录号降序），其余保持无序。** A0 已经证明 `StartPointLight`、存档装置和运行中的灯都有确定位置，只排一部分会把其余位置留给分配历史。
- **非加载器的灯按层级逆序排，或按 `EntityId` 排，或在 `Awake`/`OnEnable` 里计数。** A0 的暗沙盒否定了按层级逆序（TNT 放在火箭之前时原版仍是火箭的灯在前）；`EntityId` 会把排序绑到分配器实现细节（[动态对象顺序](2026-11-30-deterministic-dynamic-object-order.md)已否）；`Awake`/`OnEnable` 会漏掉未激活实例化并受唤醒次序污染。

## Consequences

- **收益**：A0 采样的全部多灯批次场景（`episode_6_level_30`、`episode_6_level_32`、暗沙盒 `S-D`）的加载、`Running`、重试与第二次 `Running`，以及 `episode_6_level_32` 重载后的 `Running` 与重试（`box r4..r7` 累加清理后重生成）均由 PlayMode 与 EditMode 同时验证与原版逐项一致（`level_30` 与 `S-D` 重载后的恢复加载池及 `Running → 重试` 由 EditMode 覆盖）；批间与批内都不再随 Unity 6.7 的对象分配历史漂移，`LevelManager`/`PointLightContainer` 的加载池继续与原版逐项相同，快照不再需要集合写法。
- **画面与触发器的变化**：合成网格的顶点、三角形顺序，`PointLightNN`、`BorderNN` 的编号，以及 `Init` 建 `LightCollider` 的先后都保持确定且匹配原版。触发器只调 `LightTrigger` 的 `OnTriggerEnter`/`OnTriggerStay`，它们点亮灯（`isEnabled = true`，重复点亮不再起作用）；排序不改随机数调用、`LightManager.Init` 跨批先后、每次 `Running` TNT 箱加灯、物理设置、刚体与关节，也不改触发器的个数和参数。`CreationKey` 仅加一个 `[NonSerialized]` 值字段，不改变任何 prefab、序列化数据或 `LevelBaker` 输出。
- **代价与已知上限**：`CreationKey.Take()` 在构造灯和四类所有者时读一个可变的静态记录号；Unity 可能在加载线程上构造组件，读整数和 `Interlocked.Increment` 都安全，Editor 加载 prefab 资产时也会消耗序号，只影响相对顺序之外的数值。统计层（15 个暗关加暗沙盒，千步）如果后续出现超容差差异，应停下排查而不是直接改基线。同一次 `Instantiate` 内按层级顺序构造是对 Unity 克隆实现的依赖，由 `KeyIsTakenWhenMade` 对 `PointLightSource` 与四个所有者类型一并看住。

## Verification

- `python3 -I tools/ci/compile-check.py` 与 `--define RS_PLAYER_REPLAY`：无错误（Editor、macOS player、`DEVELOPMENT_BUILD` 与 `RS_PLAYER_REPLAY` 配置）。
- `python3 -I tools/check.py`：全部通过（合并 `origin/main` 的 `#304`/`#305`/`#313`/`#315` 后，`PhysicsReplay` 不改动正常批次的 `SampleSlots`/`AdvanceClock` 时钟固定语义；暗沙盒暂用 `ContraptionDataset` 冻结整数与 `m_partType`，留 `TODO(I2-3)` 待 `#331` 合入后迁到 `PartIds` / `LegacyPartIds`）。
- Unity 检查（合并队列，在 `#305` 与 `#304` 合并到 `main` 后运行）：EditMode `LightPoolOrderTests`（`KeyIsTakenWhenMade`、`RetailPoolsComeOutInOrder`、`OwnerBatchesFollowRetailCreationOrder`）；PlayMode `PhysicsReplayTests.DarkLevelBatchLightPoolsMatchRetail`（`episode_6_level_30`、`episode_6_level_32`、`episode_6_dark sandbox` 的加载 / `Running` / 重试 / 二次 `Running`，及 `episode_6_level_32` 重载后的 `reload` / `Running` / `retry`）；`PhysicsReplayTests.Strict` 与统计/macOS player（`RS_PLAYER_REPLAY`）回放均在五个已采蓝图的第 1 步前以只读方式运行 `RequireRunningLightPool`（所有暗关另跑 `RequireLoadLightPool` 与第 1 步前排序检查，120 步严格哈希待本次 Unity 检查实测确认）；`BakedPilotLevelsMatchBytes`、`DarkLevelInitializesLightCollidersBeforeFirstStep`、`DarkLevelFailsBeforeFirstStepWithoutLightColliders` 与全量烘焙 / `LevelParity` 检查。
