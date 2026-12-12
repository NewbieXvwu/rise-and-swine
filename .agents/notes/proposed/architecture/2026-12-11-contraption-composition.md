# Agent Note: Contraption 拆成三个自有对象（H5 3c）

Status: proposed

## Problem

H3g 的三个 `partial` 切片（#434 零件查询与增强件、#436 动力与连接、#440 网格编辑；三个分支是叠在一起的，#440 的分支就是三者合并后的样子）把 `Contraption` 按主题拆成了六个文件：`Contraption.cs`（608 行：生命周期、全部字段、嵌套类型）、`.Parts.cs`（446）、`.Boosts.cs`（229）、`.Power.cs`（338）、`.Connections.cs`（385）、`.Grid.cs`（593）。文件好找了，状态仍然是一袋：37 个实例字段全在主文件里，`.Power.cs` 读写的计数表、`.Connections.cs` 读写的关节表和连通分量表、`.Grid.cs` 读写的格子表，从哪个文件都能改。读者看 `GetEnginePowerFactor` 时不知道 `m_connectedComponents` 是谁建的、什么时候重建；`m_jointMap` 被五个文件里的方法读写。[H5 计划](../../../../docs/plans/phase-h5.md) 3c 定了下一步：`Contraption` 持有三个纯 C# 对象，网格、动力网络、关节构建器。本篇给出这一步的设计：成员归属、物理路径怎么保持逐位相同、怎么证明、PR 顺序，以及模组看到什么。

约束（全部来自 [H3g 拆类](2026-12-08-h3g-class-split.md)，这里不重复论证）：

- **运行装置是原型的 `Instantiate` 副本**（`Contraption.Clone()`，`BaseGameMode.cs:341`、`CakeRaceMode.cs:418`），Unity 只复制序列化字段，其余字段由字段初始化器在副本的构造里重建。
- **顺序就是行为**：`StartContraption` 恰好调一次 `UnityEngine.Random.Range` 取种子；`m_parts` 的顺序是 `GetComponentsInChildren` 的顺序，也是刚体、关节的创建顺序。
- 不加 MonoBehaviour；辅助对象不 `Connect`，不缓存全局访问器，不在构造时碰全局。
- 同引擎重构的判据是严格回放逐位相同；做不到逐位相同的就不是重构，另写笔记。

盘点时发现的、设计必须照顾的事实（#440 分支）：

1. **4 个 public 字段是序列化的**：`m_cameraTarget`、`m_pig`（`BasePart` 引用，`Instantiate` 把它重映射到副本里对应的子物体）、`m_enginesAmount`、`m_jointDetached`（`int`，`Instantiate` 把原型的值抄给副本）。加上 4 个 `[SerializeField]`（`m_currentGlue`、`m_hasSuperMagnet`、`m_hasTurboCharge`、`m_hasNightVision`），共 8 个字段只能留在 `Contraption` 上。
2. **`m_parts` 会被整个换掉**：`StartContraption` 第一件事之后是 `m_parts = new List<BasePart>(GetComponentsInChildren<BasePart>())`（`Contraption.cs:38`）。辅助对象如果在构造时拿住这张表，开始运行后拿的就是旧表。`m_connectedComponents` 也是每次 `FindConnectedComponents` 都 `new` 一张（`Contraption.Connections.cs:220`）。
3. **两条重建序列顺序不同**：`StartContraption` 是 `FindConnectedComponents` → `FindComponentsConnectedByRope` → `CalculatePartPlacement` → `InitializeEngines` → `CountActiveParts`（`Contraption.cs:235-239`）；关节断开后（`Update`，`Contraption.cs:318-321`；`FinishConnectedComponentSearch`，`Contraption.Connections.cs:189-192`）是 `FindConnectedComponents` → `InitializeEngines` → `CountActiveParts` → `FindComponentsConnectedByRope`。后一条里 `InitializeEngines` 读到的绳连分量是上一次的。两条不能合成一个方法。
4. **`IsConnectedTo(BasePart part1, Collider collider1, BasePart part2)` 不用 `collider1`**，而是用 `Contraption` 自己的 `CachedCollider`（`Contraption.Connections.cs:59`，`WPFMonoBehaviour.CachedCollider` 第一次访问时 `GetComponent<Collider>()`）。调用方是 `Goal.cs:48` 的触发器回调。这是原版行为，要保留。
5. **测试支撑按名字反射私有状态**：`ContraptionSampleTestSupport.cs:66-76` 读 `m_pig`、`m_cameraTarget`、`m_jointMap`、`m_connectedComponents`、`m_componentsConnectedByRope`、`m_oneShotPartAmount`、`m_poweredPartAmount`、`m_pushablePartAmount`，并按字段名读 `JointConnection` 和 `ConnectedComponent` 的成员；`BalloonSandbagSampleTestSupport.cs:65,72` 反射私有方法 `ActivateOnePartOfType` 和 `m_oneShotPartAmount`。找不到时 `Require` 报错，不会静默跳过。
6. **`compare_il.py` 还没有 `--member-moves`**。H3g-T 计划了它（给 H3g-2 搬 WPF 访问器用），#434 分支的工具只有 `--partial-split`、`--member-renames`、`--paths`、`--split`。
7. **严格回放只跑 120 步**（约 2.4 秒），关节断开、绳子被切、引擎开关大多发生在更后面；构造模式（格子编辑、翻转、清空、蓝图存取）严格回放完全看不到，靠 I2 的样本测试。
8. **没有子类**：`protected` 的 `m_parts`、`m_partMap`、`m_jointMap`、`JointConnection` 等没有派生类读，等于 `private`。
9. **死成员**：`ConsiderCollided`（读的 `m_timeLastCollided` 没有任何写入）、`GetBytesFromString`、`InternalSetVisible`、`GetHangingFromHook`（`m_contraptionHangingFromHook` 只有它读）、`GetSwings`（`m_numberOfSwings` 只有它读）、`NumOfIntegralParts`（`m_integralParts` 只有它读）、`SetBroken`，仓库里都没有调用方。`IsIntegralPart` 的 7 个重写和基类实现都只是返回常量或 `enclosedInto` 的布尔转换，没有副作用。D 已把这些全部删掉，删了什么、怎么证明的见"PR 顺序"里 D 那一行。

失败条件：任一后端的严格回放有一行不同；样本测试的输出有一个字节不同；辅助对象让原型和运行副本共享了状态；或者拆完以后读者仍然要翻六个文件才知道一张表是谁写的。

## Proposal

### 结论

1. 新增三个 `internal sealed class`，放在 `Assets/Scripts/Game/Construction/`，各一个文件和新 `.meta`：
   - **`ContraptionGrid`（网格）**：格子表、邻居查询、连接规则 `CanConnectTo`、自动对齐、翻转、放置判断、校验缓存。
   - **`ContraptionPower`（动力网络）**：三张按方向计数的零件表、激活、引擎开关、"有没有在转的动力零件"。
   - **`ContraptionJoints`（关节构建器）**：关节表、绳子表、连通分量表（含每个分量的动力汇总、齿轮箱、马达轮、触地时间）、绳连可达搜索。
2. **编辑事务和两条生命周期序列留在 `Contraption`**：`StartContraption`、`Update`、`FinishConnectedComponentSearch`、`SetPartAt`/`RemovePartAt`/`RemovePartsAt`/`RemovePart`/`RemoveAllDynamicParts`。它们是三张表和增强件交汇的地方，按今天的顺序依次调用三个对象。
3. **辅助对象不持有任何引用到 `Contraption` 或彼此**；它读的主人状态（`m_parts`、`m_pig`、`m_enginePowerFactor`、`m_currentGlue`、主人自己）每次调用作为参数传入；必须在方法体中途现读的（X2 的 `m_parts`、X3 的 `m_currentGlue`），传入主人、在原来那一行经主人读。
4. **`Contraption` 的公开方法签名在 X 切片里一个不变**，成了一行转发；调用方的 IL 逐字节不变。转发在第 4 步 API 整形里和"查询变属性"一起改掉（R）。
5. 先删死成员（D），再做工具（T）和样本（S），然后按 X1 关节 → X2 动力 → X3 网格的顺序切，每片只搬整方法、只改字段访问，最后 R。

### 字段归属

"读/写"只列 `Contraption` 以外的调用方和跨组的读写；"生命周期"说的是搭建（原型）→ `Clone()`（`Instantiate`）→ `StartContraption`（副本）→ 重来（销毁副本、再克隆）→ 销毁。

| 字段 | 序列化 | 谁写 / 谁读 | 生命周期 | 去向 |
|---|---|---|---|---|
| `m_cameraTarget` | 是（public 引用） | 写：`StartContraption`、`SetCameraTarget`（`GameMode`）；读：`BoundingBox`、`IngameCamera`、`MenuContraptionManager`、样本 | 原型上的值经 `Instantiate` 重映射到副本 | 留 |
| `m_pig` | 是（public 引用） | 写：`StartContraption`；读：`Update`、`BoundingBox`、绳连搜索、`ActivateOnePartOfType`、`GameMode.cs:185`、样本 | 同上 | 留；作为参数传给 `ContraptionJoints`、`ContraptionPower` |
| `m_enginesAmount` | 是（public int） | 写：`Engine.Initialize`/`OnDetach`（`Engine.cs:43,55`）；读：`HasEngine`、`Engine.cs:95` 音高 | 原型的值被抄给副本 | 留 |
| `m_jointDetached` | 是（public int） | 写：`BasePart.HandleJointBreak`（`|= 2`）；`Update`、`FinishConnectedComponentSearch` 测位并右移 | 原型的值被抄给副本；两帧延迟的标志 | 留 |
| `m_currentGlue`、`m_hasSuperMagnet`、`m_hasTurboCharge`、`m_hasNightVision` | 是（`[SerializeField]`） | 增强件属性和方法 | 搭建时设，`Instantiate` 带到运行 | 留 |
| `m_parts` | 否 | 写：`StartContraption`（整表替换）、编辑事务、`AddRuntimePart`；读：几乎所有方法 | 副本上是初始化器的空表，`StartContraption` 重建 | 留；每次调用作为参数传入 |
| `m_partMap` | 否 | 写：`SetPartPos`、`MoveOnGrid`；读：`FindPartAt`、`IsPartTypeAt` | 副本上为空，`StartContraption` 逐个 `SetPartPos` 重建 | 网格 |
| `m_isValidationRequired`、`m_lastValidation` | 否 | 写：`ValidateContraption`、`RefreshNeighbours`、`SetPartAt` 末尾；读：`ValidateContraption` | 副本上回到 `true`/`false` | 网格（`SetPartAt` 末尾的写入改成网格的内部属性） |
| `m_jointMap` | 否 | 写：`AddJointToMap`（含 `Frame`、`Balloon`）、`Update` 的 `RemoveAt`、`DestroyAllJoints`；读：`FindConnectedComponents`、`PartIsConnected`、`MakeUnbreakable`、`FindPartFixedJoints`、样本 | 副本上为空，`StartContraption` 建关节时填 | 关节 |
| `m_ropes` | 否 | 写：`StartContraption`（`Clear`、`Add`）；读：绳连搜索 | 同上 | 关节 |
| `m_connectedComponents` | 否 | 写：`FindConnectedComponents`（整表替换）、`SetGroundTouchTime`；读：`GetEnginePowerFactor`、`ConnectedToGearbox`、`GetGearbox`、`HasComponentEngine`、`ComponentPartCount`、`GetGroundTouchTime`、样本 | 副本上为空表 | 关节 |
| `m_componentsConnectedByRope` | 否 | 写：`FindComponentsConnectedByRope`；读：`IsConnectedToPig`、`BoundingBox`、样本 | 同上 | 关节（`BoundingBox` 经内部属性读） |
| `m_connectionSearchState` | 否 | 搜索用的暂存队列和集合 | 同上 | 关节 |
| `m_oneShotPartAmount`、`m_poweredPartAmount`、`m_pushablePartAmount` | 否 | 写：零件的 `Initialize`/脱落（`Rope`、`Kicker`、`Sandbag`、`TNT`、`TimeBomb`、`Rocket`、`Balloon` 调 `ChangeOneShotPartAmount`）、`CountActiveParts`；读：`Has*Parts`、`EnginePoweredPartTypeCount`、`StartContraption` 的气球段、两个样本 | 副本上为空；字典的枚举顺序是插入顺序，样本按它输出 | 动力（`StartContraption` 经内部属性读） |
| `m_enginePowerFactor` | 否（由序列化的 `m_hasTurboCharge` 推出） | 写：初始化器 `1f`、`StartContraption`、`ApplyTurboCharge`/`ResetTurboCharge`；读：`FindConnectedComponents`、`SetPartAt` | 副本上回到 `1f`，`StartContraption` 按 `m_hasTurboCharge` 恢复 | 留；作为参数传给 `FindConnectedComponents` |
| `m_powerConsumption` | 否 | 写：`StartContraption` 第一圈循环；读：`PowerConsumption`（`CakeRaceMode`） | 副本上为 0，`StartContraption` 累加 | 留（见边界情况） |
| `m_partPlacements` | 否 | 写：`CalculatePartPlacement`；读：`PartPlacements`（`InGameFlightMenu`、样本） | 副本上为空 | 留（见边界情况） |
| `m_contraptionDataSet` | 否 | `Awake` 新建，`StartContraption` 填；读：`DataSet`、`SaveContraption` | 副本的 `Awake` 新建 | 留 |
| `m_gameCamera`、`m_droppedSandbagLayer` | 否 | `Awake` 写；`Update`、`PartUnderTouch` 读 | 副本的 `Awake` 重取 | 留 |
| `m_running`、`m_broken`、`m_stopTimer`、`<GameplayRandom>k__BackingField` | 否 | 生命周期方法 | 副本上为初值，`StartContraption` 设 | 留 |
| `m_staticPartCount` | 否 | 写：`IncreaseStaticPartCount`（`GameMode.cs:503`）；读：`DynamicPartCount`（`VisibilityConditionManager.cs:91,103`） | 只在原型上累加和读取，不随 `Instantiate` 复制 | 留 |
| `nightVisionGogglesPrefab`、`nightVisionGoggles` | 否 | 增强件 | `Awake` 加载预制体 | 留 |
| `m_contraptionTouchingGround` | 否 | `GrapplingHook`、`BasePart` 写和读 | 副本上为 `false` | 留 |
| `m_integralParts`、`m_contraptionHangingFromHook`、`m_numberOfSwings`、`m_timeLastCollided` | 否 | 只被死成员读 | — | D 删除 |

结果：`Contraption` 从 37 个字段降到 22 个（D 删 4 个，三个对象带走 11 个），加 3 个辅助对象字段。

### 方法归属

**`ContraptionJoints`**（X1）：`AddCustomConnectionBetweenParts`、`AddFixedJoint`、`AddJointToMap`、`GetJointConnectionStrength`、`MakeUnbreakable`、`DestroyAllJoints`、`PartIsConnected`、`FindPartFixedJoints`、`FindConnectedComponents(parts, enginePowerFactor)`、`FindComponentsConnectedByRope(pig)`、`FindRopeConnections`、`IsConnectedTo(part1, part2)`、`IsConnectedToPig`、`ConnectedToGearbox`、`GetGearbox`、`HasComponentEngine`、`ComponentPartCount`、`SetGroundTouchTime`、`GetGroundTouchTime`、`GetEnginePowerFactor`；嵌套类型 `JointConnection`、`ConnectedComponent`、`ConnectionSearchState` 一起搬过去。

**`ContraptionPower`**（X2）：`ChangeOneShotPartAmount`、`ChangePoweredPartAmount`、`ChangePushablePartAmount`、`HasActiveParts`、`HasOneShotParts`、`HasPoweredParts`、`HasPushableParts`、`EnginePoweredPartTypeCount`、`CountActiveParts(parts)`、`SomePoweredPartsEnabled(parts)`、`AllPoweredPartsEnabled(parts)`、两个 `AnyPartsEnabled(parts, …)`、`ActivatePartType(parts, pig, …)`、`ActivateParts(parts, …)`、`ActivateOnePartOfType(parts, pig, …)`、两个 `ActivateAllPoweredParts(parts, …)`、`TurnOffAllPoweredParts(parts)`、`UpdateEngineStates(parts, …)`、`EnableComponentEngines(parts, …)`、`InitializeEngines(parts)`、`HasPoweredPartsRunning(parts, …)`。

**`ContraptionGrid`**（X3）：`SetPartPos`、`FindPartAt`、`IsPartTypeAt`、`GetPartAt`、`FindNeighbours`、三个 `CanConnectTo`、`IsChassisPart`、`IsConnectionSourceTo`、`AutoAlign(part, owner)`、`Flip(part, owner)`、`RefreshNeighbours(x, y, owner)`、`RefreshNeighboursVisual(x, y, owner)`、`CanPlaceSpecificPartAt`、`MoveOnGrid(parts, …)`、`CanMoveOnGrid(parts, …)`、`ValidateContraption(parts)`。

**留在 `Contraption`**：`Awake`、`StartContraption`、`StopContraption`、`Update`、`FinishConnectedComponentSearch`、`Clone`、`CopyActiveStates`、`SetVisible`、`SaveContraption`、`PartUnderTouch`、触地和抓钩状态（`SetTouchingGround`、`GetTouchingGround`）、编辑事务（两个 `SetPartAt`、`RemovePartsAt`、`RemovePartAt`、`RemovePart`、`RemoveAllDynamicParts`、`AddRuntimePart`）、零件表查询（`RefreshConnections`、`Parts`、`DataSet`、`IsRunning`、`HasEngine`、`PowerConsumption`、`IsMovementStopped`、`IsBroken`、两个 `HasPart`、`GetPartCount`、`FindPart`、`FindPig`、`FindPartOfType`、`DynamicPartCount`、`IncreaseStaticPartCount`、`SetCameraTarget`、`BoundingBox`、静态 `AddToBoundingBox`）、出发前的道具按钮顺序（`CalculatePartPlacement`、`AddPartPlacement`、`PartPlacements`、嵌套 `PartPlacementInfo`、`PartOrder`）、全部增强件成员、`IsConnectedTo(part1, collider1, part2)`；X 切片期间，搬走的公开方法在这里留一行同签名的转发。

**边界情况和理由**：

- **连通分量表归关节，不归动力。** 表由关节表经并查集建出，`FindConnectedComponents` 一圈循环同时给零件写 `ConnectedComponent` 下标、给分量累加 `enginePower`、`powerConsumption`。拆成"关节分组 + 动力汇总"两圈，每个分量内的浮点加法顺序其实不变，但那是改写，不是搬家，IL 证明不了。读表的查询（含 `GetEnginePowerFactor`、`ConnectedToGearbox`、`GetGearbox`）跟着表走：它们只读一行，放进动力网络就要让动力网络拿到关节对象，第 3 条结论不允许。计划原文把"齿轮箱"列在动力网络下，这里改归关节，理由同上。
- **`IsConnectedTo(part1, collider1, part2)` 留下**：它要在零件是被切断的绳子时才读 `CachedCollider`（问题第 4 条）。改成参数就会每次调用都提前 `GetComponent`，所以这个重载留在 `Contraption`，内部调 `m_joints.IsConnectedTo(a, b)`。
- **编辑事务留下**：`SetPartAt` 在格子写入和邻居刷新之间调用增强件（加 `SuperMagnet`、`AddTurboChargeEffect`、`ApplyNightVisionGoggles`），`RemoveAllDynamicParts` 调 `Destroy`。搬进网格就要给网格回调主人。留在 `Contraption` 的编辑事务按原顺序调 `m_grid.SetPartPos`、`m_grid.RefreshNeighbours`。计划原文的"网格 = 编辑"改为"网格 = 格子表和规则"。
- **`RefreshNeighbours` 读的胶水类型、`Glue.ShowSuperGlue(this, …)` 要的主人**：主人作为参数传入，胶水类型在原来那一行经主人现读（先四个邻居 `OnChangeConnections`，最后读胶水、显示胶水）；把值提前读出来证明不了，见 X3 状态。
- **`m_powerConsumption` 留下**：它只在 `StartContraption` 第一圈循环里和格子写入交错累加，只被一个属性读。搬进动力网络就要在每个零件上写别人的字段，读者没有收益。
- **道具按钮顺序（`CalculatePartPlacement`）留下**：它在 #440 里被放进 `.Grid.cs`，但它不读格子表，只给 `InGameFlightMenu` 排按钮；`PartPlacementInfo` 是公开嵌套类型，`InGameFlightMenu` 和样本按名字用它。第 4 步可以再考虑它的位置。
- **`FindPartOfType` 留下**：它在 `.Grid.cs` 里，但只遍历 `m_parts`，和 `FindPart` 是一类查询。
- **`RefreshConnections` 留下**：它在 `.Connections.cs` 里，做的是搭建时刷新全部零件的连接外观（`ConstructionUI` 调），不碰关节，也不读格子表，只遍历 `m_parts`。原先以"和 `RefreshNeighbours` 同类"归网格，X3 第二轮按"是否在格子表和邻居上做事"改判留下。
- **`StartContraption`、`Update` 里的大段逻辑不搬**：关节创建段（右、下、绳子、国王猪的翅膀和框架）、断开处理的反向循环，在 X 切片里只把字段访问改成经辅助对象的内部属性（`m_joints.Connections`、`m_joints.Ropes`、`m_power.OneShotPartAmount`）。把它们抽成辅助对象的方法是"提取方法"，IL 证明不了；X3 之后单独评估（E，可选），做的话只靠回放和样本证明。

### 辅助对象的规矩

1. 只在 `Contraption` 的字段初始化器里创建：`private readonly ContraptionJoints m_joints = new ContraptionJoints();`。初始化器在原型和副本的构造里各跑一次，时机与它们替换掉的 `new List<…>()` 初始化器完全相同；不依赖 `Awake`（非激活的物体不跑 `Awake`）。
2. 构造函数无参数，只 `new` 自己的集合；不调 Unity API，不碰 `WPFMonoBehaviour` 访问器、单例、`EventManager`。
3. 不持有 `Contraption`、其他辅助对象、`m_parts` 或任何序列化字段的引用；需要的东西每次调用作为参数传入。这一条让"原型和副本共享状态"在结构上不可能。
4. 不 `[Serializable]`，不 `[SerializeReference]`，不继承 `UnityEngine.Object`。没有静态字段，所以不进静态状态重置清单。
5. 不调 `UnityEngine.Random`；`gameData`、`levelManager` 在用到的那一行现读，不缓存。
6. 方法体逐字搬：循环形式（`foreach` 还是 `for`）、短路求值顺序、浮点表达式、`Destroy` 的位置都不动；唯一允许的改动是下一节证明规则列出的那几种访问改写。
7. 没有 `OnDestroy` 要补：今天的集合随 `Contraption` 一起被回收，辅助对象也一样；它们引用的 `BasePart`、`Joint`、`Rope` 被 Unity 销毁后成为"假 null"，和今天集合里的元素一样。

### 物理敏感路径和它们怎么保持不变

| 路径 | 里面对物理有影响的东西 | 拆分后 |
|---|---|---|
| `StartContraption`（`Contraption.cs:28-266`） | 唯一一次直接 `Random.Range`（取种子，在一切之前）；`m_parts` 的顺序；第一圈 `SetPartPos` 写 `localPosition`；第二圈按 `m_parts` 顺序 `EnsureRigidbody`、右邻再下邻建关节（`AddFixedJoint`/`AddCustomConnectionBetweenParts` 里先给对方 `EnsureRigidbody`）、绳子 `Create`、弹簧本体、国王猪翅膀和框架的 `IgnoreCollision`/`AddFixedJoint`；第三圈 `Initialize`；然后问题第 3 条的启动序列、胶水 `MakeUnbreakable`、`PostInitialize`、气球 `ConfigureExtraBalanceJoint(1f / (float)balloonCount)` | 方法留在原处，调用顺序和条件一字不变，只是被调的方法换了宿主；刚体和关节的创建顺序因此不变 |
| `AddFixedJoint` | `anchor`/`connectedAnchor` = `InverseTransformPoint(...) * 0.5f`；限位 `±0.1f`；`breakForce = partStrength + otherPartStrength`（先自己后对方） | 整方法搬进关节，表达式逐字不动 |
| `SetPartPos` | `z = -0.1f + m_ZOffset + (-(float)(x + 2 * y) / 100000f)`；原型上算出的位置被克隆带进运行，是刚体的初始位姿 | 整方法搬进网格 |
| `Update`（MonoBehaviour `Update`，不是 `FixedUpdate`） | `m_jointDetached & 1` 时反向遍历关节表、处理套壳零件脱落（`OnEnclosedPartDetached`、`OnDetach`，后者会让 `Engine` 改 `m_enginesAmount`、关引擎）、`RemoveAt`，然后断开序列；右移标志；停止计时用 `Time.deltaTime`；触摸 `ProcessTouch` 和 `UserInputEvent`；`ReplayFixture.ContraptionInput` | 留在 `Contraption`；循环原地不动，只把 `m_jointMap` 换成 `m_joints.Connections`；断开序列不和启动序列合并 |
| `FinishConnectedComponentSearch` | 触发器回调里（`Goal`、`CloudCollider`、`OneTimeCollectable`）跑同一条断开序列 | 留在 `Contraption` |
| `FixedUpdate` 和碰撞回调里的查询 | `GetEnginePowerFactor`（`MotorWheel`、`StickyWheel`、`FanPropeller`、`PoweredUmbrella`）：`effectivePowerConsumption -= 0.9f * m_powerConsumption`、`Mathf.Min(enginePower / effective, 10f)`、`FloatMath.Pow(ratio, 0.585f 或 0.75f)`；`ConnectedToGearbox`/`GetGearbox`（不查越界，原版如此）；`IsConnectedToPig`；`SetGroundTouchTime`（`Time.time`）；`CanConnectTo`、`FindPartAt`、`FindNeighbours` | 整方法搬，经转发调用；浮点表达式逐字不动 |
| 激活 | `ActivatePartType` → `ActivateAllPoweredParts`/`ActivateOnePartOfType`/`ActivateParts`；`ActivateOnePartOfType` 的 `Vector3` 累加和 `/=`、`Vector3.Distance`、严格 `>` 让并列时取 `m_parts` 里第一个；`ActivateParts` 遍历 `m_parts` 的副本（`ProcessTouch` 会改表）；`UpdateEngineStates` → `EnableComponentEngines` | 整方法搬进动力；`ActivatePartType` 里的 lambda 闭包类随方法一起搬 |
| 间接的随机数 | `Initialize`、`PostInitialize`、`ProcessTouch`、`SetEnabled`、`OnDetach` 和它们触发的音效（`AudioManager.SpawnOneShotEffect` 的 `Random.Range`） | 这些调用的次数、位置、顺序都不变，因为调用它们的循环没有动 |

`m_enginePowerFactor`、`m_pig` 由字段读取变成参数读取：同一个 `float`、同一个引用，在被调方法开始前读出；被调方法里没有能改它们的调用，所以值相同。这个论证要由工具证明，现在的规则是"无调用路径或现场读"（见下面"改用结构规则"）：方法体里读之前有调用的，改成追加 `this`、在原来的位置现场读 `owner.F`。`FindComponentsConnectedByRope` 里"有绳子但没有猪"时对 `m_pig` 解引用抛异常的原版行为照样保留。

IL2CPP 把方法搬到别的类型、加一层转发后，生成的 C++ 和内联可能不同；arm64 上浮点乘加会不会因此被合成 FMA，取决于 IL2CPP 的 C++ 编译选项，**未核实**。所以每个 X 切片都要跑 macOS 回放播放器的每个后端，与合并基点逐行比较，不能只看 Editor。

### 证明：每个 X 切片要过的检查

1. **IL：`compare_il.py --member-moves`**（T 交付），Editor、`macos-il2cpp`、`ios-il2cpp` 和各组脚本宏（`--player-define-sets`）都跑。最初的设计是文档注释 ID 的映射（`<映射>`），#554 实现时换成了计划（`owner`、辅助类型的 `type`/`file`/`field`、`fields`、`methods`、`nestedTypes`、可选的 `lookups` 和 `ownerFields`），计划格式、规则和拒绝清单见 `tools/format/README.md` 的 "Moving members into helpers (H5)"；下面几条按最初的映射写，只作为历史，当前规则见下面的"工具状态"。当时的规则：
   - 映射里的方法 `Contraption::M(签名)` 对应 `Helper::M(签名 + 映射列出的追加参数)`，追加参数的次序写在映射里。
   - 被搬方法体内：`ldarg.0; ldfld Contraption::F`（F 被搬走）对应 `ldarg.0; ldfld Helper::F`；F 是映射里的"传入状态"时对应 `ldarg.k`；作为值使用的 `ldarg.0`（`part.contraption = this`、`Glue.ShowSuperGlue(this, …)`）对应主人参数 `ldarg.k`；对被搬方法 N 的调用对应 `Helper::N`，追加参数按映射压栈。
   - 留在 `Contraption` 的方法内：对被搬字段的读写对应 `ldarg.0; ldfld m_helper` 加映射指定的内部属性 getter/setter；对被搬方法的调用对应 `ldarg.0; ldfld m_helper; 原实参; 追加参数; callvirt Helper::N`（实参求值顺序不变；`call` 变 `callvirt` 只多一次空检查）。
   - 转发方法的体只能是 `ldarg.0; ldfld m_helper; ldarg.1..n; 追加参数; callvirt Helper::N; ret`。
   - 编译器生成的闭包类、缓存委托随方法换宿主（规则同 `--generated-names`）。
   - 其余一切逐字节相同；`Contraption` 和新类型以外的程序集内容逐字节相同。
   - 自测要有拒绝用例：换了实参顺序、浮点表达式换了结合、多读一次主人字段、转发里多一条指令、计划外的差异。
   - **工具状态（2026-12-11）**：计划式证明已在 `ci/compare-il-member-moves` 实现（`tools/format/SourceProof/IlMoves.cs`；计划格式、规则和拒绝清单见 `tools/format/README.md` 的 "Moving members into helpers"）。落地时定下的细节：被搬字段在辅助对象以外是直接访问还是经内部属性，由计划逐字段写明（`property`）；辅助对象只能在主人的字段初始化器里创建，被搬字段的初始化器只许分配（常量、数组、无参的 corlib `List`/`Dictionary`/`HashSet`/`Queue`/`Stack`，或本程序集里直接继承 `object`、没有静态构造函数、构造函数也只分配的类的 `new`），按 head 的字段顺序进辅助对象的构造函数；有转发的被搬方法，`Contraption` 和辅助对象内部的调用必须直接调辅助对象，其他类型照旧调转发；`this.F op= v` 改写后按编译器的 `dup` 形态比较。被搬方法读追加字段的时刻从"用到时"变成"被调用时"：只有从方法入口到这次读取的任何路径上都没有可能改它的指令（调用、`new`、触发静态构造函数的静态字段访问、对该字段或任何地址的写）时才接受（中间一度改成写入可达性，第四轮审查后又回到这条路径规则并收紧，见下面"改用结构规则"；只读字段的豁免和"只被主人构造函数写自己的私有字段"的豁免都已取消）；否则拒绝并列出中间的每条指令。被搬方法写追加字段或取它的地址一律拒绝。自测 41 个用例，覆盖上面的拒绝用例和只搬字段、静态方法、虚方法（拒绝）、闭包和 lambda、迭代器、嵌套类型、别的类型和别的程序集的引用。
   - **可靠性审查的修复（2026-12-11）**：DeepSeek 对工具的审查用自测夹具证明它接受过真实的行为变化，已全部改成拒绝，每条一个夹具（旧代码上失败、修复后通过）：追加字段按名字匹配，会把基类同名字段（`new` 隐藏）的读取换成参数，现在要求就是那个字段；搬走的闭包里对留下的方法（如 `GetType`）建委托，目标会从主人变成辅助对象，现在只许对被搬方法建委托；初始化器"只分配"原来信任一切 corlib `new`、不看静态构造函数，现在按上面的白名单；追加字段的读取原来只在摘要里列出、结论仍是相同，现在按上面的路径规则拒绝；按名字找成员的字符串（`GetField("m_jointMap")` 之类）原来看不见，现在基点或 head 里任何等于被搬成员名（或以 `.`、`+`、`/` 接它结尾）的字符串都拒绝，除非计划的 `lookups` 列出并经审查；持有字段被 Unity 序列化且辅助类型 `[Serializable]`（或 `[SerializeReference]`）时拒绝；`Synchronized` 方法和 vararg 方法拒绝（锁的对象会变）。另外：方法键带上调用约定；Unity 消息名改用 `tools/namecheck/UnityMessages.cs` 的共用清单；`compare_il.py` 要求每个编译计划程序集的配置都给出了搬动证明；构造函数对 `this` 调两次构造函数、MonoScript 表里被搬嵌套类型重复或已有辅助文件的行时拒绝。
   - **X1 草稿的结论（2026-12-11，修复后重跑）**：被拒绝。`FindComponentsConnectedByRope` 读 `m_pig` 之前有 `List<int>.Clear`、`List<Rope>.Count`、`UnityEngine.Object` 的隐式转换、`Queue<int>.Clear`、`HashSet<int>.Clear`；`FindConnectedComponents` 第二次读 `m_parts`（循环里）和读 `m_enginePowerFactor` 之前有 `DisjointSet` 的构造和 `Union`/`FindSet`、`Dictionary<BasePart,int>` 的读写、`BasePart.Id`、`BasePart.ConnectedComponent` 的 setter、`PartIds` 的静态字段等。上面"被调方法里没有能改它们的调用"的说法对工具不成立：按源码看这些调用都改不到 `Contraption` 的字段，但那是审查的论证，不是 IL 证明；三处是按审查例外放行、改映射（例如不追加这些字段、改传 `this`）还是换写法，由编排者定。草稿证明用的 head 里样本支撑仍按名字在 `Contraption` 上找 `m_jointMap` 等三个字段，工具也报了出来（真实 X1 改了这一段，要么列进 `lookups`，要么把它算在证明之外单独审查）。真实代码试跑：把三张动力计数表、9 个方法（含追加 `m_parts` 的 `CountActiveParts`）和嵌套类型 `PartOrder` 搬进临时的 `ContraptionPower`，Editor、macOS 和 iOS IL2CPP、回放播放器、截图播放器 5 种配置共 44 个程序集全部相同（Editor 里 MonoScript 表的新行和计数也对上）；把其中一个被搬方法的 `> 0` 改成 `>= 0`，证明报出差异。
   - **写入可达性（2026-12-11）**：编排者没有采用"计划里给这几处读取加审查例外"，而是让工具证明中间的指令写不到该字段（`tools/format/SourceProof/WriterReach.cs`，规则全文见 `tools/format/README.md` 的 "Moving members into helpers"）。做法：在改动前的基点上，对编译计划程序集和同一配置的其他全部程序集（`compare_il.py` 用 `--also` 传入）的每个方法记下每条指令可能运行什么、写什么，再按调用图传递。可能运行的有：直接调用；虚方法的所有重写、接口方法在每个实现类上最近声明的那个方法（从外部基类继承来的算未知）；被调方法、`new` 的类型和静态字段所属类型的静态构造函数；委托按类型分桶，`ldftn M; newobj D::.ctor` 的目标只进兼容的 `D`（泛型实参两向相关即算兼容），反射建的委托必须能界定类型（`typeof(D)`，或泛型方法类型参数的全部实例化）或目标（`typeof(C).GetMethod("名字")`，可经 `MakeGenericMethod` 和只存一次的局部变量），界定不了就让所有委托都算未知。程序集以外的方法只认 `WriterReach.External` 白名单，并按它的回调通道展开：集合和 LINQ 调相关类型的 `Equals`/`GetHashCode`/`CompareTo` 和这些类型的比较器；未知类型的枚举器可能是 LINQ 迭代器；`Debug.Log*` 调日志回调（`Application.LogCallback` 目标和 `ILogHandler` 实现）；`object` 参数按实参的静态类型调相关的 `ToString`。名单之外的（`Instantiate`、`SetActive`、`AddComponent`、`SendMessage`、`ParticleSystem.Play`、`GameObject.layer` 的 setter 等）一律算未知，未知即算写。字段被取过地址时，经地址的存储也算写。不建模的：别的线程和终结器写字段，以及白名单方法经名单以外的通道回调（名单本身就是这个断言，每条按代码审查）。自测 55 个用例，覆盖传递写入、虚方法重写、`Dictionary` 键的 `GetHashCode`、委托调用（目标写与不写）、按类型分桶、反射建委托（界定与不界定）、基类方法实现接口、`Object.op_Implicit`（接受）和 `Object.Destroy`（拒绝）、另一个比较程序集里的重写。
   - **写入可达性下的结果（2026-12-11）**：X1（计划加上三条 `lookups`，已推到 `refactor/h5-contraption-joints`）在 macOS、iOS IL2CPP、回放播放器、截图播放器 4 种配置下全部相同，三处读取（`FindComponentsConnectedByRope` 的 `m_pig`、`FindConnectedComponents` 的 `m_parts` 和 `m_enginePowerFactor`）都证明了没有写入可达；Editor 配置仍被拒绝：`BasePart.Id` → `LegacyPartIds.ToId` 在零件类型未知时 `Debug.LogError`，日志回调里有只在 Editor 编译的测试支撑（`PlayModeSmokeTestSupport.RecordLog`），它再经 LINQ 和迭代器走到工具界定不了的调用（如 `MemoryStream` 的构造）。其余 43 个程序集相同。X2 在 5 种配置下都被拒绝：`ActivateAllPoweredParts`、`EnableComponentEngines`、`TurnOffAllPoweredParts` 在循环里调 `BasePart.SetEnabled`（以及 `ProcessTouch`）之后再读 `m_parts`，这些重写会走到粒子、音频、UI 等约 940 个不在白名单的引擎和库调用；最短路径上的是 `ParticleSystem.Play`/`Stop` 和 `GameObject.layer` 的 setter。另外 X2 的计划要列 7 条 `lookups`（两个样本支撑按名字找计数表和 `ActivateOnePartOfType` 等）。X2 要过证明，可行的是改映射：这三个方法追加 `this`、在方法体里照旧读 `owner.m_parts`，或者把它们留在 `Contraption`；靠扩白名单走不通（要证明大半个引擎不回调脚本）。
   - **精确化之后（2026-12-11）**：编排者定的做法是"让分析更精确，不把测试支撑排除在证明之外；白名单只补 `RecordLog` 那条链真正走到的 corlib 方法"。实际追下去，那条链根本到不了 `MemoryStream`：`LegacySandboxSceneError` 对 `stackTrace.Split('\n')` 调 `FirstOrDefault(lambda)`，工具把数组实参当成"所有元素为 `string` 的可枚举对象"、把 lambda 当成"所有 `Func<string,bool>` 兼容委托的目标"，再经测试程序集里的泛型迭代器、`IEnumerator.MoveNext` 的接口分派（对所有协程状态机）一路扩到 `LevelManager.SetGameState` → `StartContraption`，连真正写 `m_parts`、`m_enginePowerFactor` 的 `stfld` 都可达。补白名单解决不了，于是改了三条规则，都按"只缩小过近似、不放宽未知"做，每条有接受和拒绝两类自测，并确认去掉该规则时接受用例失败：（1）虚方法和接口方法的分派按接收者的静态类型（局部变量、参数、字段、返回值、转换、`newobj`）收窄，只保留某个比较程序集里的类能同时派生自两者的重写；`IEnumerable<T>`/`IEnumerator<T>` 上的枚举方法只到元素类型可赋给 `T` 的枚举器（与迭代器规则同一集合）。（2）实参的静态类型是数组、而形参本身不是数组时，这个对象不跑任何比较程序集的代码（数组不是它们的对象，也不持有回调；元素的 `Equals`、`ToString` 仍按方法种类算）。（3）委托实参若每个来源都是就地的 `ldftn M; newobj D::.ctor`（可经 `dup`），或读自编译器生成的 lambda 缓存字段 `<>9__…` 且该字段的所有写入都是这种形式，就只跑这些 `M`，不再跑该委托类型的全部目标。`ValueType` 顺带认出 `ldarg` 的静态类型。**白名单一条没加**：精确化后 Editor 配置里的日志回调（`RecordLog`、`CutoverScreenSmokeTestSupport` 的 `HandleLog`、`LevelBaker` 的 lambda、`PhysicsReplay` 的 lambda）都证明到不了写入，`MemoryStream`、`StreamWriter`、`Encoding`、`XmlReader` 等不在任何可达路径上，所以没有它们回调与否的结论要下。另加计划键 `ownerFields`：留在主人上的字段可以在非公开访问级别之间改（如 `protected` → `internal`），让被搬方法经追加的 `this` 现场读它；改成或改自 `public` 拒绝（反射的 `Public`/`NonPublic` 和 Unity 序列化都看这个）。自测 65 个用例全过（`self-test member-moves`），整套 `self-test` 通过。
   - **结果（2026-12-11，T 精确化后的工具，快照 `59aa4810…`）**：X1（`B` = `9766370786`、`H` = `cd3ec6978`、计划取 `395becf5d`）`44 assemblies compared, 0 different`，Editor 配置也证明了 `FindConnectedComponents` 的 `m_parts`、`m_enginePowerFactor` 和 `FindComponentsConnectedByRope` 的 `m_pig` 没有写入可达。X2 按编排者的改映射（`TurnOffAllPoweredParts`、`ActivateAllPoweredParts(int)`、`EnableComponentEngines` 改为追加 `this`、在方法体里现场读 `owner.m_parts`，`m_parts` 经 `ownerFields` 改为 `protected internal`；详见 X2 分支上的 X2 状态）后 `44 assemblies compared, 0 different`。
   - **第三轮可靠性审查的修复（2026-12-11）**：DeepSeek 又找到 7 处工具报"相同"而行为已变的程序（多数用 .NET 8 实测过），全部按保守方向修，每处一个旧工具接受、新工具拒绝的自测夹具：（1）"只被主人构造函数写的私有字段"不再免检：反射 `FieldInfo.SetValue`、Unity 反序列化 `[SerializeField]`、`MemberwiseClone` 写字段都不经 `stfld`，现在只有 `readonly` 免检，其余走写入可达性（那些调用在其中是未知）。（2）类从外部基类继承来的实现（`IList<T>.Add` 落到 `Collection<T>.Add`，它再调游戏重写的 `InsertItem`）原来对 corlib 接口算"什么都不跑"，现在不论接口属于谁都按 `InheritedFrom` 算：`Object` 自己的 `Equals`/`GetHashCode`/`ToString` 什么都不跑，`ValueType`、`Attribute` 的 `Equals`/`GetHashCode` 跑字段类型的，白名单里的纯方法、集合方法照它被直接调用时的回调通道，其余未知；类虚方法（`StringWriter.ToString` 之于 `Object.ToString`）和相等、比较器、枚举器、格式化、日志回调这几组也一样；找不到实现时查接口默认方法体（游戏接口的默认体算目标，外部的算未知），再找不到就算未知。（3）非泛型 `Array.Sort(Array)`、`BinarySearch`、`IndexOf`、`LastIndexOf` 会调元素的 `CompareTo`/`Equals`：数组实参的元素类型和 `object` 实参的静态类型并入相关类型，静态类型不是数组时算任意类型；只搬动或计数的 `Clear`、`Copy` 等不算，`Array.Initialize`（跑元素的构造函数）算未知。（4）`Tuple`、`KeyValuePair`、`Nullable` 的 `ToString`（以及重复键、缺键异常的消息）会调值的 `ToString`：集合种类也跑相关类型的 `ToString`。（5）经局部变量或字段调用委托时没算目标所属类型的静态构造函数，现在委托的每个目标都带上它（只算声明类型，调用派生类型的静态方法不触发基类的）。（6）`<>9__` lambda 缓存的捷径取消：游戏代码对静态字段用 `FieldInfo.SetValue`（`SaveCompatTestSupport` 等），反射可能往缓存里放同类型的任何委托；可靠的条件要界定全部反射写入，代价太大，于是只留"就地 `ldftn; newobj`"。（7）`ownerFields` 拒绝静态字段和常量；`access` 不是六种之一、`member` 不是 `名字(类型,...)` 时报"plan error"（退出码 2），不再是"internal error"。
   - **补精度（同一轮）**：上面（2）（4）让 X1-X3 一度全被拒，追下去都是过近似，按"只缩小过近似、不放宽未知"改了：集合种类只把类型实参算作相关类型，不再把集合类型本身算进去（它从不比较或格式化自己；接口类型算进去会让所有类型都"相关"）；读值的静态类型时，泛型成员的返回值和字段类型代入引用的类型实参（`Dictionary<K,int[]>` 的索引器返回 `int[]` 而不是 `TValue`）；从外部继承的纯比较方法（`UnityEngine.Object.Equals`）什么都不跑，接口参数照直接调用时跑它的实现。白名单加了两条，都与已有条目同一断言：委托的 `Equals`/`GetHashCode`（已列的 `op_Equality` 就是调 `Equals`，按引用比目标和方法）和 `UnityEngine.Object.ToString`（原生代码返回名字和类型，与已列的 `get_name` 同类）。自测 78 个用例全过，整套 `self-test` 通过。
   - **第三轮修复后的结果（2026-12-11，快照 `59aa4810…`）**：X1（同样的 `B`、`H`、计划）、X2（`H` 换成带 `UpdateEngineStates` 现场读的临时提交）都是 `44 assemblies compared, 1 different`：四种播放器配置相同，Editor 配置被拒（X1 是 `FindConnectedComponents` 的 `m_parts`、`m_enginePowerFactor`；X2 是 `AnyPartsEnabled` 的 6 处和 `ActivatePartType` 的 5 处）；X3（`B`、`H` 换成并入新 X2 的临时提交）`44 assemblies compared, 0 different`。X1、X2 的 Editor 拒绝的每条最短链都是同一个根：`BasePart.Id` → `LegacyPartIds.ToId` 在零件类型未知时 `Debug.LogError` → 日志回调里只在 Editor 编译的 `PlayModeSmokeTestSupport.RecordLog` → `LegacySandboxSceneError` 对 `FirstOrDefault` 传的是从 `<>9__` 缓存读出的 lambda，取消（6）后它算"任何 `Func<string,bool>` 目标" → 其中 `BuildUiSampleTestSupport` 的 lambda 带出它的静态构造函数 → `Type.GetProperty`（未知）。把缓存捷径临时加回去，两个 Editor 配置都相同，所以别的修复没有造成拒绝。可选的出路由编排者定：接受 Editor 配置不证明、只靠播放器配置和 Editor 里的严格回放；让 `RecordLog` 那条链不用缓存 lambda（例如把谓词写成就地的闭包或普通循环，属于改测试支撑）；或者给这两处读取改映射（追加 `this`、现场读）。工具不为此放宽。
   - **改用结构规则（2026-12-11，第四轮审查后）**：第四轮 DeepSeek 审查又找到写入可达性漏掉的回调：反射写 `readonly` 字段；经 `System.Object` 分派的 `Tuple`/`object.ToString`/`GetHashCode`；`Exception.ToString` 调虚的 `Message`；`ReadOnlyCollection<T>` 转调游戏实现的 `IList<T>`；私有 `new` 方法冒充 `Collection<T>.Add`、`ValueType.Equals`（调用实际绑定的是被隐藏的 corlib 方法）。四轮下来每轮都有新洞，手写的 corlib/Unity 回调模型证明不了完整，编排者决定删掉写入可达性（`WriterReach.cs` 和 `--also`），换成不需要任何外部代码模型的结构规则：追加字段只在"从方法入口到这次读取的任何路径上（含循环回边）都没有可能运行别的代码或存储的指令"时才作为参数读——`call`/`callvirt`（含委托 `Invoke`）/`newobj`/`calli`/`jmp`，有静态构造函数、不是 beforefieldinit 或解析不了的类型的 `ldsfld`/`ldsflda`/`stsfld`/`box`，有 `<Module>` 静态构造函数（`[ModuleInitializer]`）的模块里的这些指令和 `ldftn`/`ldvirtftn`，任何对象上同名字段的 `stfld`/`ldflda`，往结构体里的 `stfld` 和经地址的存储，以及不在"已知不运行代码、只写栈/局部变量/参数/数组元素"清单里的任何指令；方法里有任何异常处理器（`try`、`catch`、filter、`finally`，包括 `foreach` 对可释放枚举器生成的那一个）就拒绝该方法里的全部追加读取：异常流不建模，读取可能落在已经跑过代码之后。只读字段不再豁免。调用方那一侧由形态保证：转发固定是 `ldarg.0; ldfld helper; ldarg.1..n; 追加; callvirt; ret`，主人和辅助对象里的调用在调用指令前紧挨着插入 `ldfld F`，字段读取和被调方法入口之间没有指令；head 若提前读就是差异（自测有接受和报差异两例）。其余读取一律现场读：方法追加 `this`，在原位置读 `owner.F`，IL 映射把基点的 `ldarg.0; ldfld F` 对应到 `ldarg owner; ldfld F`，位置和次数由逐条比较保证相同。`ownerFields` 保留，现场读要靠它把字段放宽到辅助对象能访问的非公开级别。自测：前四轮的漏洞夹具全部保留为回归用例，现在都在调用处被拒；写入可达性曾接受的"调用之后读"（数学函数、`List<int>`、`UnityEngine.Object` 的隐式转换）也改为拒绝；新增循环回边、有静态构造函数的类型的静态字段和 `box`、经 `ref` 参数存储、别的主人对象上写同名字段、无静态构造函数的静态字段（接受），以及现场读的接受和报差异（提前读、多读一次）用例；方法里有任何异常处理器（`try`/`finally`、`catch` filter、`catch` 里读取）整方法拒绝；两程序集的模块初始化器用例（`ldsfld` 和 `ldftn` 都拒绝，无初始化器时接受）；`self-test member-moves` 90 例全过，整套 `self-test` 通过。
   - **lookups 按声明类型适用（2026-12-12，#589 之后）**：`IlMoves` 原来把计划里的每条 `lookups` 与当前比较的这一个程序集/配置的方法表核对。X1 的三条指向只在 Editor 编译的 `RiseAndSwine.TestSupport.ContraptionSampleTestSupport`（`#if UNITY_EDITOR`），player 构建里没有这个类型，于是每条都报 `lookup ... names no method in base or head`，54 个程序集全部不同，而计划本身是对的。现在一条 `lookups` 只在它的声明类型存在于 base 或 head 的构建里检查：两个构建都没有这个类型就不适用、静默跳过；类型在而方法在两边都没有仍然拒绝。`compare_il.py` 让每个构建用 `--lookups-report` 报告适用的条目，所有构建都报告后在末尾拒绝“没有任何构建适用”的条目一次：声明类型被改名或删掉后，过时条目不会因为永远不适用而蒙混过关。
   - **规则的边界（2026-12-11）**：上面的规则只建模被搬方法自己的指令；调用不展开，别的线程或终结器在调用方读到字段和被搬方法读到字段之间写它，是一个明确的假设，工具看不到。动画事件、`UnityEvent` 的方法名和序列化数据里的名字由 NameGuards 和 Unity 检查负责，`--member-moves` 只认 IL 里的字符串，不看这些。`ownerFields` 把 `protected` 字段放宽到 `protected internal`（例如 `m_parts`），以及把 `JointConnection`、`m_jointMap`、`m_partMap` 这类 protected 成员搬进 internal 辅助对象，都会把它们从子类 API 里去掉；现在没有子类使用，接受这个代价。反射仍要 `NonPublic`，Unity 序列化看 `[SerializeField]` 而不是访问级别，两者都不变。
   - **结构规则下的结果（2026-12-11，T 在 `b0c919b45`，快照 `9bb3cb32…`）**：三片都把新规则拒绝的追加读取改成追加 `this`、现场读，同一方法里同一字段只要有一处读之前有调用，整个方法就现场读（映射对一个方法的一个字段只有一种形式）。X1：`FindComponentsConnectedByRope` 的 `m_pig`、`FindConnectedComponents` 的 `m_parts` 和 `m_enginePowerFactor` 都改为现场读（0 处保持参数，3 处现场读），`m_parts`、`m_enginePowerFactor` 经 `ownerFields` 改为 `protected internal`（`internal` 会让风格棘轮报 `m_` 命名的新债）；X2：9 个方法的 `m_parts`（`ActivatePartType`、`ActivateOnePartOfType` 另有 `m_pig`）改为现场读，只有 `InitializeEngines`、`ActivateParts` 在方法入口、任何调用之前读 `m_parts`，保持参数（2 处保持，11 处现场读），样本支撑随 `ActivateOnePartOfType` 的新签名改为传装置本身；X3：`MoveOnGrid`、`CanMoveOnGrid`、`ValidateContraption` 都改为现场读（0 处保持，3 处现场读）。每片的临时提交链照旧（`B` 是上一片拼接后的头，`H` 是本片拼接后的头），三片都是 `44 assemblies compared, 0 different`，五种配置都证明了搬动。
2. **`python3 -I tools/ci/compile-check.py`** 打印 `no errors`；**`python3 -I tools/check.py`** 打印 `All checks passed.`。
3. **本机 Unity 检查（`tools/ci/local-unity-check.sh`）**：严格回放在 Editor 逐位相同；PlayMode 冒烟；NameGuards（新文件只增加 MonoScript 表的行，嵌套类型搬走会改 `Contraption.cs` 那一行，确认 prefab 脚本引用和 bundle 暂存不受影响）；`ContraptionSampleTests`、`BuildUiSampleTests`、`AutoBuildSampleTests`、`BalloonSandbagSampleTests`、`PartSampleTests` 的输出逐字节相同。样本反射的字段路径在同一个 PR 里改（T 之后只改路径字符串）。
4. **macOS 回放播放器**：`gh workflow run macos-release.yml --ref <分支> -f strict_replay=true -f strict_replay_base=<合并基点的运行>`，每个后端（IL2CPP、Mono、CoreCLR）逐行与合并基点相同。
5. **长严格回放**：同一个集成 Editor 里，以 `PHYSICS_REPLAY_STEPS=1000`、`PHYSICS_REPLAY_RECORD=1` 分别在合并基点和分支上录一次严格回放，用 `match_baseline.py <分支报告> <只放基点报告的目录>` 比较，要求逐行相同。它补上 120 步看不到的关节断开、切绳和引擎开关。T 先在基点上连录两次，确认噪声为零；不为零就找出原因再用，不能带着噪声比。
6. **统计层**：同引擎重构不靠统计层判定（[物理回放的两层](../../implemented/testing/2026-11-29-physics-replay-tests.md)；它的容差是 5 个百分点，看不见逐位回归）。X3 合并后跑一次完整的统计层，与 `osxeditor-arm64.statistical.json` 比较，作为整组改动的手感确认；在容差内的通关数变化也要查明。

### PR 顺序

所有 PR 都在 #434、#436、#440 合并之后，也在 H5 第 2a 步（H4d 程序集拆分）之后（计划的第 3 步本来就排在 2a 后）。同一时间只有一个 PR 改 `Contraption*.cs`。

| PR | 内容 | 证明 | 需要的 Unity 检查 |
|---|---|---|---|
| D `refactor/h5-contraption-dead-members`（已做） | 删了问题第 9 条的 7 个死成员和它们独占的 4 个字段（`m_integralParts`、`m_contraptionHangingFromHook`、`m_numberOfSwings`、`m_timeLastCollided`；都不序列化，prefab 和场景里没有这几个键）。两个只写这些字段的方法 `SetHangingFromHook`、`SetSwings` 也删了，连同 `GrapplingHook` 里的 5 处调用；其中 `Winding` 分支的 `if (contraption.IsConnectedToPig(this, GetComponent<Collider>()))` 只用来挑 `SetHangingFromHook` 的实参，两边删空后整个 `if`/`else` 一起删。这个查询对钩子本身（不是绳子）只读 `m_componentsConnectedByRope.Contains`，`GetComponent`、`Id`、`GetEntityId` 都没有副作用；`contraption` 在运行的零件上不会是 null（`StartContraption` 给每个零件赋值），所以删掉的调用也不会再抛空引用。`StartContraption` 里 `IsIntegralPart()` 和 `m_integralParts.Add` 删除后，`BasePart.IsIntegralPart` 和 7 个重写没有调用方了，按"废弃趁早删"一起删掉。核对过：没有调用方（编译通过即证明），不是 Unity 消息、动画事件或 UnityEvent 目标，`Assets/Tests`、`TestSupport`、`tools/` 里没有按名字反射它们，模组 API 和加载器不用它们，`expected/` 快照里没有它们（`tools/format/renames/h2-contraption-workshop.json` 里 `GetBytesFromString` 那一条是 H2 的改名记录，不再被检查读取） | `compare_il.py --player-dag 200000P --player-define-sets`：差异只有删掉的成员、`Contraption` 构造函数里两个字段初始化器、`StartContraption` 的那一段和 `GrapplingHook.OnTouch`/`FixedUpdate` 里删掉的调用；审查逐条核对 | 本机检查（严格回放、冒烟、五个样本，在合并队列里跑） |
| T `ci/h5-member-moves-proof` | `SourceProof il --member-moves` 和 `compare_il.py` 的入口（上节规则和自测；已在 `ci/compare-il-member-moves` 单独完成）；两个样本支撑改成按字段路径（如 `m_joints.m_jointMap`）逐级反射，路径表集中在一处；长严格回放的录制和比较脚本，含噪声测量 | 工具自测；样本支撑改动后输出逐字节相同 | 本机检查（样本支撑是 C#） |
| S `test/h5-grid-samples` | 计划 3c 已定：在旧代码上录清空、蓝图存取、翻转的样本（现有样本没覆盖的部分）。可与 T 并行，不碰 `Contraption*.cs` | 样本在旧代码上稳定（连跑两次相同） | 本机检查 |
| X1 `refactor/h5-contraption-joints`（草稿，见下文"X1 状态"） | `ContraptionJoints` | 上节 1-5 | 全部 |
| X2 `refactor/h5-contraption-power` | `ContraptionPower` | 上节 1-5 | 全部 |
| X3 `refactor/h5-contraption-grid` | `ContraptionGrid`；之后跑上节 6 | 上节 1-6 | 全部 |
| E（可选）`refactor/h5-contraption-start-sections` | 把 `StartContraption` 的关节创建段、`Update` 的断开循环提取到关节对象；写这两条序列的"为什么"注释（计划规则 5） | 无 IL 证明，只靠严格回放（含长回放）、播放器逐行和样本；X3 后再定做不做 | 全部 |
| R（第 4 步内） | `Contraption` 暴露 `Grid`、`Power`、`Joints` 三个只读属性，被搬方法的 `Contraption` 外调用点（文本匹配约 140 处、38 个文件，含 `BasePart.CanConnectTo` 这类同名方法，是上界）改成直接调辅助对象，删转发；与第 4 步"无副作用查询变属性"在同一批改，同一个调用点只动一次 | `--member-moves` 对调用方的规则（调用目标换宿主、多一次属性读取） | 全部 |

每个 X 切片约 400-700 行改动（搬动按删一行加一行算），在规则 2 的 1,500 行以内。X1 先做：它的状态全是私有、不序列化的，H3g 已经把它列为第一候选；物理路径最多，工具的毛病最早暴露在最需要它的地方。X2 是三片里收益最小的（自有状态只有三张计数表），X1 之后如果证明成本明显高于预期，X2 第一个放弃，结论写回本篇。

**X1 状态（2026-12-11，草稿 PR，叠在 D 上）**：按上面的归属全部搬完，没有哪个成员因语句顺序搬不动。

- 搬进 `ContraptionJoints` 的字段：`m_jointMap`（`protected` 改 `private`）、`m_ropes`、`m_connectedComponents`、`m_componentsConnectedByRope`、`m_connectionSearchState`；嵌套类型 `JointConnection`（`protected` 改 `internal`，`Update` 的断开循环要用）、`ConnectedComponent`、`ConnectionSearchState`。主人只经内部属性 `Connections`、`Ropes`、`ComponentsConnectedByRope` 访问前者里的三张表（`StartContraption`、`Update`、`BoundingBox`），另两个字段主人不再碰。
- 搬走的 20 个方法体逐句不变，只有上面证明规则允许的改写：`FindConnectedComponents`、`FindComponentsConnectedByRope` 追加 `this`，在原来的位置现场读 `owner.m_parts`、`owner.m_enginePowerFactor`、`owner.m_pig`（计划的 `ownerFields` 把 `m_parts` 改为 `protected internal`、`m_enginePowerFactor` 也改为 `protected internal`：命名规范里 `m_` 前缀只给私有和受保护字段，改成 `internal` 会让风格棘轮报新债），`Destroy` 写成 `Object.Destroy`（同一个静态调用）。16 个公开方法在 `Contraption` 留一行转发；`AddCustomConnectionBetweenParts`、`AddFixedJoint`、`FindConnectedComponents`、`FindRopeConnections` 原本就是私有的，不留转发，主人里的调用直接调 `m_joints`。`IsConnectedTo(part1, collider1, part2)` 按边界情况留下。`Update` 的断开序列和三参 `IsConnectedTo` 各加了一段"为什么"注释（风险里那两条）。
- 样本支撑 `ContraptionSampleTestSupport` 先读 `Contraption.m_joints`，再读 `ContraptionJoints` 的三个字段；T 的路径表还没做，这里是最小改动。
- 风格棘轮：嵌套结构体的 13 个旧字段名债务随文件搬到 `ContraptionJoints.cs`，而它不是 `Contraption` 的 partial 文件，按文件计的棘轮会当成增长。改了设施：`PartialGroups` 读 `tools/format/moves/*.json` 的搬家计划，把每个辅助对象的文件并进主人的文件组，组内总数不增即可；计划指向不存在的文件算问题；自测加了接受和拒绝用例。X2、X3 同样适用。
- 计划文件 `tools/format/moves/h5-x1-contraption-joints.json`，格式按 T（#554）的 "Moving members into helpers"。
- IL 证明（T 的 `compare_il.py --member-moves`，五种配置）：现有快照只编译没有 partial 文件的版本，所以照 D 的做法走一条链。B 是把 D 的六个 partial 文件按固定顺序拼回一个 `Contraption.cs` 的临时提交，H 是对本分支（去掉样本支撑那一处）做同样拼接的临时提交。`--partial-split B → D`：44 个程序集 0 处不同；`--member-moves B → H`：44 个程序集里只有 `Assembly-CSharp` 在五种配置下各差一行，都是 `FinishConnectedComponentSearch` 的方法头 `initlocals` 由 False 变 True，指令逐条相同。原因：方法体变长，超出小方法头能放的 63 字节，编译器改用大方法头并照例设 `localsinit`；这个方法没有局部变量，这个标志不起作用。这是工具的缺口，已报给 T：没有局部变量时应忽略这个标志。拼接本身没有对本分支单独证明（带辅助对象文件的提交做基点会被判为快照过期），依据是 B 用同一个拼接脚本、`B → D` 已证明拼接只改布局。
- 证明的后续（2026-12-11）：T 加了 `initlocals` 规则、可靠性修复和写入可达性之后，计划补上样本支撑的三条 `lookups`（`395becf5d`）；Editor 配置一度因 `PlayModeSmokeTestSupport.RecordLog` 经过近似走到未知调用而被拒，T 把分析精确化（接收者静态类型收窄分派、数组实参、lambda 缓存委托；白名单没有加条目）后，同样的 `B`/`H` 重跑：44 个程序集 0 处不同，三处追加字段的读取在五种配置下都证明了没有写入可达。
- 测试支撑去掉缓存 lambda（2026-12-11，编排者定）：T 第三轮取消 `<>9__` 缓存捷径后，Editor 配置里 `FindConnectedComponents` 的 `m_parts`、`m_enginePowerFactor` 两处读取被拒，最短链都经 `BasePart.Id` → `LegacyPartIds.ToId` → `Debug.LogError` → `PlayModeSmokeTestSupport.RecordLog` → `LegacySandboxSceneError` 的缓存 lambda → 任意 `Func<string,bool>`。在源头修：`LegacySandboxSceneError` 找第一帧游戏代码改用普通循环（独立 PR `refactor/test-support-no-cached-lambda`，从 X 系列与 main 的合并基点 `8eacac1ee` 开出，合进本分支）；循环对每个堆栈返回的帧与 `FirstOrDefault(...) ?? string.Empty` 相同。工具没有放宽，游戏代码没有搬回。重跑（T 在 `d411f8a08`；快照 `59aa4810…` 已被清理，改用 `9bb3cb32…`，即 main `586da44ea`，与前者只差两个测试支撑 `.cs` 文件的内容，文件表、包和项目设置相同，所以编译命令行相同；`B`、`H` 是原来的 `9766370786`、`cd3ec6978` 各加上这处修改的临时提交 `cdc5b4157`、`95399839b`）：44 个程序集 0 处不同，五种配置下三处追加读取都证明了没有写入可达。
- 改用结构规则（2026-12-11，编排者定）：第四轮审查后 T 删掉写入可达性，追加字段只在从方法入口到读取的路径上没有任何调用、静态构造函数触发或存储时才作为参数读，其余必须现场读。本片原来的三处追加（`FindComponentsConnectedByRope` 的 `m_pig`，`FindConnectedComponents` 的 `m_parts`、`m_enginePowerFactor`）读之前都有调用（`List.Clear`/`Count`、`DisjointSet`、`Dictionary`、`BasePart.Id` 等），新规则全部拒绝，于是两个方法都改为追加 `this`、现场读，每处读取的位置和次数与原方法相同（IL 映射逐条比对 `ldarg owner; ldfld F` 与原来的 `ldarg.0; ldfld F`）。保持参数形式的：0 处；改为现场读的：3 处（2 个方法）。重跑（T 在 `b0c919b45`；快照 `9bb3cb32…`；`B` 仍是 `cdc5b4157`，`H` 是 `95399839b` 加上这处改动的临时提交 `7b639d59c`）：44 个程序集 0 处不同，五种配置都证明了搬动，摘要里不再有按参数读的追加状态。
- 合并 main 后（2026-12-12，#554 已合并）：T 的 `--member-moves` 在合并 head 上重跑（`--base 432a85840`，head 是把样本支撑那一处还原的临时提交，计划的三条 `lookups` 覆盖这些字符串，样本支撑的改动按 T 的说明另行审查）：**54 个程序集 0 处不同**，五种配置都证明了搬动。main 改的 `StartContraption` 种子行（`ReplayFixture.AttemptSeed`）保留；main 新增的 `silent-lookup` 规则让 `FindConnectedComponents` 的两条 `TryGetValue` 债务随方法搬到 `ContraptionJoints.cs` 的基线，基线总数不变。
- 真实 head 上重跑（2026-12-12，`--base 432a85840 --head 0a9e04d62`，计划不变）：**54 个程序集 1 处不同**，只有 Editor 配置的 `Assembly-CSharp`，差异全在 `ContraptionSampleTestSupport` 及其 `Runner`（新的 `s_joints` 字段、三张关节表改在 `ContraptionJoints` 上反射、`Runner` 多一个 `joints` 局部变量）；四种播放器配置仍逐条相同（5 个字段、20 个方法（16 个有转发）、3 个嵌套类型搬进 `ContraptionJoints`，两个主人字段的新访问级别）。样本支撑那一处是同一装置对象上同一批表的反射路径，逐行核对取值相同。
- 还要跑：合并队列里的严格回放、五个样本逐字节相同、PlayMode 冒烟；macOS 回放播放器三个后端逐行比合并基点；1000 步长严格回放。

**X2 状态（2026-12-11，草稿 PR，叠在 X1 上）**：按上面的归属全部搬完，没有搬不动的成员，也没有改归属。

- 搬进 `ContraptionPower` 的字段：三张计数表 `m_oneShotPartAmount`、`m_poweredPartAmount`、`m_pushablePartAmount`，在辅助对象里改成 `readonly`（从来不整表替换）。主人只在 `StartContraption` 的气球段经内部属性 `OneShotPartAmount` 读第一张表。`Contraption` 的字段声明处换成 `private readonly ContraptionPower m_power = new ContraptionPower();`，位置就是原来第一张表的位置。
- 搬走的 23 个方法体逐句不变，只有证明规则允许的改写：`InitializeEngines`、`ActivateParts` 的 `m_parts` 变成追加的 `parts` 参数，其余读 `m_parts`（`ActivatePartType`、`ActivateOnePartOfType` 还有 `m_pig`）的 13 个方法追加 `this`、在原位置现场读 `owner.m_parts`、`owner.m_pig`（经过见下面"改用结构规则"）；辅助对象内部互相调用时，`ActivatePartType` 把 `owner` 传给另外两个现场读的方法，给 `ActivateParts` 的是在调用前紧挨着读出的 `owner.m_parts`。`ActivatePartType` 的 lambda 只捕获 `partId`、`direction`、`startAll`，闭包类随方法搬走。20 个公开方法在 `Contraption` 留一行转发；原本私有的 `ActivateOnePartOfType`、`EnableComponentEngines`、`InitializeEngines` 不留转发，主人的三处启动/重建序列（`StartContraption`、`Update`、`FinishConnectedComponentSearch`）直接调 `m_power.InitializeEngines(m_parts)`、`m_power.CountActiveParts(m_parts)`，顺序不变。
- 样本支撑：`ContraptionSampleTestSupport` 先读 `Contraption.m_power` 再读三张表，输出里的表名不变；`BalloonSandbagSampleTestSupport` 原来反射调私有的 `Contraption.ActivateOnePartOfType(part)`，现在调 `ContraptionPower.ActivateOnePartOfType(part, contraption)`，传入运行中的装置本身，与 `ActivatePartType` 传的相同（结构规则之前这里传的是 `running.Parts` 和 `running.m_pig`）。`static-state.txt` 增加两个 `s_power`。
- 风格棘轮：`new int[8]` 三处和 `Value[3]` 一处的 `magic-number` 债务随方法从 `.Parts.cs`、`.Power.cs` 搬到 `ContraptionPower.cs`，X1 加的"搬家计划把辅助文件并进主人文件组"直接适用，组内总数不变。
- 计划文件 `tools/format/moves/h5-x2-contraption-power.json`。
- IL 证明（T 在 3001b5d64，含 `initlocals` 规则）：仍走临时提交链。B 是 X1 头 `70f999f5f` 把六个 partial 文件按 X1 的顺序拼成一个 `Contraption.cs`，再把 `ContraptionJoints.cs` 作为第二个命名空间块接在后面（它的 using 放进块内，免得文件顶层的 `using System` 让 `Object.Destroy` 有歧义）；H 是本分支做同样拼接，两个样本支撑文件取 X1 的版本。`--member-moves`：44 个程序集 0 处不同，五种配置下 `Assembly-CSharp` 都是"3 个字段、23 个方法（20 个有转发）、1 个生成成员搬进 `ContraptionPower`"。工具列出的"追加状态改在调用处读"共 16 处：15 处 `m_parts`、1 处 `m_pig`（`ActivateOnePartOfType`）。逐条核对：`m_parts` 只在初始化器和 `StartContraption` 开头整表替换，`m_pig` 只在 `StartContraption` 的第一圈循环里写，两者都早于主人在 `StartContraption` 里调动力网络的位置；被搬的方法体只调零件的方法（`SetEnabled`、`ProcessTouch`、`InitializeEngine` 等）和调用方给的谓词，`StartContraption` 只由游戏模式在新克隆上调（`BaseGameMode`、`CakeRaceMode`、`MenuContraptionController`），碰不到正在执行的这个装置；没有 `Contraption` 的子类。所以每处读到的值与原来相同。
- 没证明的仍是两处：拼接对本分支的布局中性（理由同 X1），和样本支撑改动。
- 写入可达性下的改映射（2026-12-11）：T 加了写入可达性后，`TurnOffAllPoweredParts`（6 处）、`ActivateAllPoweredParts(int)`（8 处）、`EnableComponentEngines`（2 处）在循环里调 `SetEnabled` 之后再读 `m_parts` 的 16 处读取被拒（重写走到粒子、音频等引擎调用，工具跟不进去）。编排者定的做法：这三个方法留在 `ContraptionPower`，改为追加 `this`，在方法体里照原样逐次读 `owner.m_parts`，读的位置和次数与搬之前相同；`m_parts` 由 `protected` 改为 `protected internal`（子类照旧能用；两者都不被 Unity 序列化，反射都要 `NonPublic`；命名规则对 `protected internal` 仍要求 `m_` 前缀，改成 `internal` 会多一条风格债），计划用 T 新加的 `ownerFields` 写明；`UpdateEngineStates` 要把主人传给 `EnableComponentEngines`，追加改为 `m_parts` 和 `this`（第三轮审查后又改了，见下）。其余 12 个方法仍追加 `m_parts`（`ActivatePartType`、`ActivateOnePartOfType` 另有 `m_pig`），都证明了没有写入可达。计划另列了 14 条 `lookups`：两个样本支撑 `.cctor` 里按名字找计数表和方法的 7 条（编排者给的那 7 条），加上 `ContraptionSampleTestSupport` 的 `<>c::<.cctor>b__33_7`…`_13` 七个 lambda 里 `nameof(Contraption.HasActiveParts)` 等 7 条（它们在 `Contraption` 上找的是留下的转发，查得到）。证明（T 在精确化之后的工具，快照 `59aa4810…`，`B` 仍是 `e52fe8ee6`，`H` 是 `db775116d` 加上这次改动的临时提交 `aa74b8bf3`）：`44 assemblies compared, 0 different`，五种配置下 `Assembly-CSharp` 都相同，摘要里有"owner fields with a new access: m_parts (protected internal)"。
- `UpdateEngineStates` 也现场读（2026-12-11，T 第三轮可靠性审查后编排者定）：它的第一个循环原来用追加的 `parts`，原代码是每一圈都读 `m_parts`；工具证明了循环里没有写入可达，结果本来也对，但为了和原代码逐句一致，改成和另外三个方法一样只追加 `this`、每圈读 `owner.m_parts`。现在现场读 `owner.m_parts` 的是四个方法（`TurnOffAllPoweredParts`、`ActivateAllPoweredParts(int)`、`UpdateEngineStates`、`EnableComponentEngines`），其余 11 个方法追加 `m_parts`（`ActivatePartType`、`ActivateOnePartOfType` 另有 `m_pig`）。`ContraptionPower` 的类注释原来说方法体与 `Contraption` 的"逐句相同"，这只对现场读的四个成立；注释改成写明其余方法在转发处读一次 `m_parts`（和 `m_pig`），由 IL 证明保证读之前没有东西能替换它们。证明（T 在第三轮修复后的 `d411f8a08`，快照 `59aa4810…`，`B` 仍是 `e52fe8ee6`，`H` 是 `aa74b8bf3` 加上这次改动的临时提交 `37d1af8c8`）：`44 assemblies compared, 1 different`。四种播放器配置下 `Assembly-CSharp` 相同，摘要列出 10 个方法的 `m_parts` 和 2 个方法的 `m_pig`，都是"没有写入可达"；Editor 配置被拒：`AnyPartsEnabled` 的 6 处、`ActivatePartType` 的 5 处读取，每条最短链都经 `BasePart.Id` → `LegacyPartIds.ToId` → `Debug.LogError` → Editor 专用的 `PlayModeSmokeTestSupport.RecordLog` → `LegacySandboxSceneError` 的缓存 lambda。这是 T 取消 `<>9__` 缓存捷径的结果，不是这次改动造成的（把捷径临时加回去，Editor 配置相同）；出路由编排者定，见 T 分支上这篇笔记的"第三轮修复后的结果"。
- 测试支撑去掉缓存 lambda 后重跑（2026-12-11）：编排者选了在源头修，`LegacySandboxSceneError` 改用普通循环（见 X1 一节），经 X1 合进本分支。同样的计划（`175c21c49`），T 在 `d411f8a08`，快照 `9bb3cb32…`（`59aa4810…` 已被清理，理由同 X1），`B`、`H` 是 `e52fe8ee6`、`37d1af8c8` 各加上这处修改的临时提交 `85c5e8926`、`a32bc801d`：44 个程序集 0 处不同。五种配置下 `Assembly-CSharp` 都相同，原先在 Editor 被拒的 `AnyPartsEnabled` 6 处、`ActivatePartType` 5 处读取现在都证明了；摘要列出 10 个方法的 `m_parts` 和 2 个方法的 `m_pig`，都是"没有写入可达"，以及"owner fields with a new access: m_parts (protected internal)"。
- 改用结构规则（2026-12-11，编排者定）：第四轮审查后 T 删掉写入可达性，追加字段只在从方法入口到读取的路径上没有任何调用、静态构造函数触发或存储时才作为参数读，其余必须现场读。经 X1 合进来的改动：X1 已把 `m_parts` 改为 `protected internal`，本片计划的 `ownerFields` 随之去掉。原来追加 `m_parts` 的 11 个方法和追加 `m_pig` 的 2 个方法里，读之前有调用的（`for` 循环条件经回边排在循环体的调用之后，`foreach` 字典、`Vector3.zero`、`PartIds` 的静态字段等）改为追加 `this`、现场读：`CountActiveParts`、`SomePoweredPartsEnabled`、`AllPoweredPartsEnabled`、两个 `AnyPartsEnabled`、`ActivatePartType`（`m_parts`、`m_pig`）、`ActivateOnePartOfType`（`m_parts`、`m_pig`）、`ActivateAllPoweredParts()`、`HasPoweredPartsRunning`，每处读取的位置和次数与原方法相同。保持参数形式的：2 处（`InitializeEngines`、`ActivateParts` 的 `m_parts`，都在方法一开始、任何调用之前读）；改为现场读的：11 处（9 个方法）。样本支撑 `BalloonSandbagSampleTestSupport` 随 `ActivateOnePartOfType` 的新签名改为传装置本身。重跑（T 在 `b0c919b45`；快照 `9bb3cb32…`；`B`、`H` 是原来的 `85c5e8926`、`a32bc801d` 加上 X1 这次的改动（`H` 再加本片的改动）的临时提交 `bb2275a5e`、`30cdde6bd`）：44 个程序集 0 处不同，五种配置下摘要只列出 `ActivateParts`、`InitializeEngines` 的 `m_parts`（nothing runs or stores before the read）。
- 异常处理器规则（2026-12-11，T 的 P1）：`ActivateParts` 和 `InitializeEngines` 的 `foreach` 让方法有异常处理器（`foreach` 生成 `finally`），T 拒绝方法里的所有追加读取。这两个方法改为追加 `this`，在方法体里现场读 `owner.m_parts`。计划相应改：七条 lambda 字符串在 `ContraptionSampleTestSupport/<>c::<.cctor>b__33_7`…`_13` 和 `b__34_7`…`_13` 下各列一条——一份 `lookups` 同时服务两个构建，`b__33` 是证明基点（X1 头）编译出的名字，`b__34` 是本分支头编译出的名字，样本支撑的改动只把 head 的序号后移。现在 13 个方法全部现场读，0 处保持参数。真实头 `0a9e04d62 → 38a397001` 上的证明（只列 `b__33` 时 Editor 拒 head 的 `b__34` 字符串，只列 `b__34` 时拒基点的 `b__33` 字符串，两者都列才比到代码）：**54 个程序集 1 处不同**，只有 Editor 配置的 `Assembly-CSharp`，差异全在两个样本支撑文件——`ContraptionSampleTestSupport`（含 `Runner`）和 `BalloonSandbagSampleTestSupport`（含它的迭代器和 `<>c`）——即新的 `s_power` 和三张计数表改在 `ContraptionPower` 上反射、`ActivateOnePartOfType` 改传装置本身；四种播放器配置逐条相同（3 个字段、23 个方法（20 个有转发）、1 个生成成员搬进 `ContraptionPower`）。样本支撑这一处按 T 的说明另行审查，逐行核对取值相同。
- 还要跑：T 合并后在真实分支上重跑证明；合并队列里的严格回放、五个样本逐字节相同、PlayMode 冒烟；macOS 回放播放器三个后端；1000 步长严格回放。

**X3 状态（2026-12-11，草稿 PR，叠在 X2 上）**：分两轮。第一轮按 T 加固后的旧规则只搬得动一半；T 加了写入可达性和 `ownerFields`（#554 @ `b1b6980e4`）之后，第二轮把留下的成员按内聚逐个重判，在格子表和邻居上做事的全部搬进 `ContraptionGrid`，只有 `RefreshConnections` 留下。

- 搬进 `ContraptionGrid` 的字段：格子表 `m_partMap`（`protected` 改 `private readonly`，从来不整表替换），校验缓存 `m_lastValidation`、`m_isValidationRequired`（初始化器 `= true` 随之进辅助对象的构造，副本上照旧从"需要校验"开始）。`Contraption` 的字段声明处换成 `private readonly ContraptionGrid m_grid = new ContraptionGrid();`，位置就是原来 `m_partMap` 的位置。主人只在 `SetPartAt` 末尾经内部属性 `IsValidationRequired` 的 setter 把缓存标脏；第一轮给 `MoveOnGrid` 清表用的 `PartMap` 属性随 `MoveOnGrid` 搬走而删掉。
- 搬走的 18 个方法体逐句不变：
  - 第一轮 11 个，不追加主人状态：`SetPartPos`、`FindPartAt`、`IsPartTypeAt`、`GetPartAt`、`FindNeighbours`、`IsChassisPart`、`IsConnectionSourceTo`、三个 `CanConnectTo`、`CanPlaceSpecificPartAt`。
  - 第二轮 7 个：`MoveOnGrid`、`CanMoveOnGrid`、`ValidateContraption` 追加主人（`this`），在原位置现场读 `owner.m_parts`（原来追加 `m_parts`，改法见下面"改用结构规则"）；`RefreshNeighbours`、`RefreshNeighboursVisual`、`AutoAlign`、`Flip` 追加主人（`this`）。
  - 15 个公开方法在 `Contraption` 留一行转发；原本私有的 `SetPartPos`、`IsChassisPart`、`IsConnectionSourceTo` 不留。主人里对它们的调用（`StartContraption` 建关节那一圈、编辑事务，含 `SetPartAt` 4 处和 `RemovePartAt` 1 处 `m_grid.RefreshNeighbours(x, y, this)`）直接调 `m_grid`，顺序不变。
- 第二轮为什么这样追加：
  - 追加 `m_parts` 的三个（写入可达性时期的做法，后来改为现场读）：读 `m_parts` 之前只有 `Dictionary.Clear`、`List.Count`、两个 `new List<BasePart>()`，写入可达性证明了它们碰不到 `m_parts`，工具逐条列为"no write reachable before the read"。第一轮被拒，是因为旧规则把一切调用都当成可能写入。
  - 追加主人的四个：`RefreshNeighbours*` 在四个邻居的 `OnChangeConnections`/`ChangeVisualConnections` 之后才读 `m_currentGlue`，零件回调会走到工具跟不进的引擎调用，把值提前到调用处读证明不了。照 X2 的做法改成经主人现读 `owner.m_currentGlue`，读的位置和次数与搬之前相同，`Glue.ShowSuperGlue(owner, …)` 照旧拿主人。`m_currentGlue` 由 `private` 改为 `protected internal`，计划的 `ownerFields` 写明：两者都非公开，反射照旧要 `NonPublic`；它带 `[SerializeField]`，Unity 按特性序列化，与访问级别无关，键名不变；改成 `internal` 会多一条命名风格债（同 X2 的 `m_parts`）。`AutoAlign`、`Flip` 拿主人只为往下传给 `RefreshNeighboursVisual`；网格不调主人的任何方法，只读这一个字段、把主人交给 `Glue`。
  - `RefreshNeighbours` 开头写的 `m_isValidationRequired` 现在是网格自己的字段。这是校验缓存跟 `ValidateContraption` 一起搬的主要理由：缓存留在主人上，网格的邻居刷新就要写主人的字段。
- 按内聚的判断：
  - `MoveOnGrid`（清空格子表、按平移后的坐标重建）、`CanMoveOnGrid`（同一组格子边界判断）、`RefreshNeighbours*`（格子上的四个邻居）、`AutoAlign`、`Flip`（按格子邻居的连接规则定零件朝向，最后刷新邻居外观）都在格子表和邻居上做事，归网格。
  - `ValidateContraption` 是边界情况：一半遍历零件表查猪、蛋、南瓜、定时炸弹和 `ValidatePart`，一半在格子上查底盘连通。归网格，因为它的缓存只被格子编辑（`SetPartAt` 末尾、邻居刷新）标脏；关卡要求在用到的那一行经 `WPFMonoBehaviour.levelManager` 现读（规矩 5），零件表作参数传入。
  - `RefreshConnections` 留在 `Contraption`：它只遍历 `m_parts` 调每个零件的 `OnChangeConnections`，不读格子表。原来归网格的理由是"和 `RefreshNeighbours` 同类"，按"是否在格子表和邻居上做事"这一条不成立。
- 结果：`Contraption` 是 22 个原有字段加 3 个辅助对象，与"字段归属"的结论相同；第一轮写的"24 个"作废。
- 样本支撑不用改：没有按名字反射被搬的字段或方法。唯一一处字符串是 `ContraptionSampleTestSupport` 按 `nameof(Contraption.IsPartTypeAt)` 取公开方法，取到的是留下的转发，签名和结果不变；计划在 `lookups` 里列了它。
- 风格棘轮：`y << 16` 的三处 `magic-number` 随方法搬到 `ContraptionGrid.cs`，第二轮搬的方法体里的常量都是具名 `const`，没有新债。
- 计划文件 `tools/format/moves/h5-x3-contraption-grid.json`。
- IL 证明（T 在 `b1b6980e4`，快照 `59aa4810…`，与 X1、X2 的重跑相同）：仍走临时提交链。B = `dc1e61eb9`，是 X2 头 `706a0df78` 把六个 partial 拼成一个 `Contraption.cs`、`ContraptionJoints.cs` 和 `ContraptionPower.cs` 作为命名空间块接在后面（using 放进块内）；H = `6fe8e927d`，是本分支 `698ed1608` 同样拼接，`ContraptionGrid.cs` 单独成文件，由计划加入。样本支撑两边都取各自提交，本片不改它们，所以两边相同。工具从一个稀疏临时工作树里跑，树是 B 的源码加 #554 的 `tools/format`（去掉 B 里有、#554 没有的 partial-split 工具文件）和它的 `tools/namecheck/UnityMessages.cs`。`--member-moves`：44 个程序集 0 处不同。五种配置下 `Assembly-CSharp` 都是"3 个字段、18 个方法（15 个有转发）、0 个嵌套类型、0 个生成成员搬进 `ContraptionGrid`"（151 处使用改写，播放器 146/148）；三处追加 `m_parts` 的读取都是"no write reachable before the read"；"owner fields with a new access: m_currentGlue (protected internal)"；Editor 列出那一条 `lookups`。
- 第三轮重跑（2026-12-11）：本分支并入 X2 的新头 `420ba5328`（`UpdateEngineStates` 改为现场读 `owner.m_parts`，只追加 `this`），合并没有冲突。工具换成 T 第三轮可靠性修复后的 `d411f8a08`，快照、拼接做法同上：B = `cf376c3fd`（`dc1e61eb9` 上做同样的 `UpdateEngineStates` 改动），H = `199ed9924`（`6fe8e927d` 上做同样改动），两个临时提交只改代码不改注释。结果 `44 assemblies compared, 0 different`，五种配置下 `Assembly-CSharp` 都相同，摘要仍是 `CanMoveOnGrid`、`MoveOnGrid`、`ValidateContraption` 的 `m_parts` 都"没有写入可达"，`m_currentGlue (protected internal)` 和一条 `lookups`。工具和本片的映射都没为此改动。
- 测试支撑去掉缓存 lambda 后重跑（2026-12-11）：本分支经 X2 并入 `LegacySandboxSceneError` 的普通循环（见 X1 一节），合并没有冲突。同样的计划（`227ff6cd8`），T 在 `d411f8a08`，快照 `9bb3cb32…`（`59aa4810…` 已被清理，理由同 X1），`B`、`H` 是 `cf376c3fd`、`199ed9924` 各加上这处修改的临时提交 `c42d8c867`、`8c02a9b1e`：44 个程序集 0 处不同，摘要与第三轮相同（3 个字段、18 个方法、15 个有转发；三处追加 `m_parts` 的读取没有写入可达；`m_currentGlue (protected internal)`；那一条 `lookups`）。
- 改用结构规则（2026-12-11，编排者定）：第四轮审查后 T 删掉写入可达性，追加字段只在从方法入口到读取的路径上没有任何调用、静态构造函数触发或存储时才作为参数读，其余必须现场读。本片追加 `m_parts` 的三个方法读之前都有调用（`MoveOnGrid` 先 `Dictionary.Clear`；`CanMoveOnGrid` 第一次读在入口，第二次在 `List.Count` 之后，同一个方法的同一个字段只能整体选参数或现场读；`ValidateContraption` 先 `new List<BasePart>()`），全部改为追加 `this`、现场读，每处读取的位置和次数与原方法相同；`m_parts` 已由 X1 改为 `protected internal`，计划不用加 `ownerFields`。保持参数形式的：0 处；改为现场读的：3 处（3 个方法）。本分支同时并入 X2 的新头（`ContraptionPower` 的现场读和样本支撑的新签名），合并没有冲突。重跑（T 在 `b0c919b45`；快照 `9bb3cb32…`；`B`、`H` 是原来的 `c42d8c867`、`8c02a9b1e` 加上 X1、X2 这次的改动（`H` 再加本片的改动）的临时提交 `12cb6c480`、`c0b0d980e`）：44 个程序集 0 处不同，五种配置下摘要里不再有按参数读的追加状态。
- 没证明的仍是拼接对本分支的布局中性（理由同 X1）。
- 还要跑：T 合并后在真实分支上重跑证明；合并队列里的严格回放、五个样本逐字节相同（搭建 UI 和自动搭建样本走网格路径，含翻转、对齐、平移）、NameGuards、PlayMode 冒烟；macOS 回放播放器三个后端；1000 步长严格回放；然后按上文证明第 6 条跑一次完整统计层。

### 模组看到什么

- **今天**：模组编译时看到 `Contraption` 的全部公开成员（4 个 public 字段、约 94 个公开方法和属性）；Harmony 的补丁目标就是这些方法。`expected/modding-api.txt` 只管 `RiseAndSwine.Modding`，不含 `Contraption`。
- **X1-X3 之后、R 之前**：公开签名一个不变，编译期看到的完全相同。但方法体已经在 `internal` 的辅助类型里，`Contraption` 上只剩一行转发。转发很小，Unity 7.0 CoreCLR 的分层 JIT 可能把它内联到调用方，打在转发上的 Harmony 补丁就可能不触发（[桌面脚本后端](2026-12-05-desktop-scripting-backend.md) 和 `modding.md` I6 把"内联后补丁是否生效"列为待验证）。现在没有用户，这个窗口可以接受。
- **R 之后**：`contraption.Joints.FindPartFixedJoints(part)` 代替 `contraption.FindPartFixedJoints(part)`，`Contraption.JointConnection` 变成 `ContraptionJoints.JointConnection`。三个属性和辅助类型是 `public` 还是 `internal` 由第 4 步按"模组要什么"决定；默认 `internal`。[模组的只读装置查询](../feature/2026-12-09-mod-contraption-query.md) 是模组读装置的正路，它要的 `m_jointMap` 只读访问器改到 `ContraptionJoints` 上，白名单里的成员名随之更新。
- **里程碑 10**：`harmony-targets.txt` 基线列出的是辅助类型里的方法体，不是转发。R 必须在那之前合并；赶不上就不做 X（H3g 的规则）。

### 与其他工作的关系（审计）

- [H3g 拆类](2026-12-08-h3g-class-split.md)：部分重叠，互链。本篇接管它为 `Contraption` 列的 X 候选（"连通分量搜索拆成 `ContraptionConnectivity`"扩成三个对象），沿用它的全部约束；它的 X 切片验收（IL 差异只在列出的类型、播放器逐行比合并基点）原样适用，本篇补上 `--member-moves` 的具体规则和长严格回放。
- [模组的只读装置查询](../feature/2026-12-09-mod-contraption-query.md)：部分重叠，单向链接。它的 Game 侧实现读 `m_jointMap`，X1 之后改读 `ContraptionJoints`；两者谁先合并，后合并的那个改名字。
- [I4 公开模组 API](2026-12-06-modding-public-api.md)、[桌面脚本后端](2026-12-05-desktop-scripting-backend.md)：部分重叠，单向链接。转发与内联的关系见上节。
- [物理回放测试](../../implemented/testing/2026-11-29-physics-replay-tests.md)：单向链接，统计层的定位按它。
- [I2 资源 ID](2026-12-05-resource-ids.md)：`Contraption` 里的零件枚举引用已在 #434 的分支上迁完（`PartIds`、`ResourceId`），不再冲突；单向链接。
- 没有被本篇完全吸收或变得过时的笔记。

## Alternatives considered

- **只保留 `partial` 文件，不拆类型** — 最强的理由：风险为零，H3g 的 P 切片已经让每个文件只讲一件事，IL 证明现成；H3g 本身也把 X 定为"默认不做"。否掉：文件分开了，状态没分开，37 个字段任何文件都能写，读者仍要全文搜索才知道 `m_connectedComponents` 何时重建；第 4 步决定模组能绑定什么时，一个 94 个公开方法的类型没法按主题收窄。降级方案保留：任何一片的证明成本失控就停在 `partial`，结论写回本篇。
- **用 ScriptableObject 承载三块状态** — 理由：Unity 原生的数据对象，Inspector 可见，可做成资产配置。否掉：`Instantiate` 复制 GameObject 时只复制对 ScriptableObject 的引用，原型和运行副本会共享同一份状态，这正是要防的；运行时 `CreateInstance` 出来的对象要手动 `Destroy`，有自己的 `OnEnable`/`OnDisable` 时机；引用要成为序列化字段才能挂在 `Contraption` 上，也就进了 prefab 和克隆语义。
- **拆成同一 GameObject 上的多个 MonoBehaviour** — H3g 已否（新的 `Awake`/`Update` 时机、`Instantiate` 的复制规则、prefab 要由 Unity 加组件），这里再加一条：零件经 `contraption.X()` 调用，换成组件就要在零件里缓存 `GetComponent` 的结果，改动扩散到全部零件类型。
- **`[SerializeReference]` 的纯 C# 类** — 理由：保留纯 C# 对象，又能在 Inspector 里看。否掉：被引用对象的状态会随 `Instantiate` 从原型抄到副本，改变运行副本继承的东西（今天这些集合在副本上都是空的）；还会写进 prefab。
- **静态辅助类或扩展方法（`ContraptionJointOps.AddFixedJoint(this Contraption c, …)`）** — 理由：没有新对象，没有生命周期问题，IL 证明更简单。否掉：状态仍在 `Contraption` 上，等于换个名字的 `partial` 文件，问题没有解决。
- **X 切片里直接改调用方、不留转发** — 理由：一步到位，不留中间态，也没有内联窗口。否掉：调用点（文本匹配上界约 140 处、38 个文件）分散在 `Parts/`、`Levels/`、`Cameras/`、`Ui/` 等目录，证明范围从一个类型扩到几十个文件；第 4 步还要把同一批调用点的查询改成属性，同一处改两次。合并成 R 在第 4 步一次做。
- **给三个对象定义接口（`IContraptionGrid` 等），让模组可替换** — 理由：为模组的服务替换铺路。否掉：I4 定了原版调用不改道；接口分派落在 `FixedUpdate` 的查询上；目前没有替换需求，出现时再为那一个服务加。
- **Editor 配置里的测试支撑（`TestSupport`、Editor 专用代码）算在写入可达性证明之外** — 理由：它们只在测试里运行，X1 的 Editor 拒绝全来自 `PlayModeSmokeTestSupport.RecordLog`。否掉：Editor 程序集就是测试跑的程序集，严格回放和样本都在 Editor 里跑，排除它们等于在最常用的验证环境里不证明；而且这次的拒绝是分析过近似造成的，精确化后不需要排除。
- **把 corlib I/O（`MemoryStream`、`StreamWriter`、`Encoding` 等）整批加进白名单** — 理由：报出来的最短路径停在 `MemoryStream..ctor`。否掉：那条路径本身是过近似（数组当任意可枚举、lambda 当任意同型委托），即使这些都进白名单，同一过近似仍能到达真正写字段的 `StartContraption`；白名单每条都是"它不回调"的断言，不该为一条不存在的路径扩。
- **为 `<>9__` lambda 缓存找一个可靠的条件，保住第三条精确化规则** — 理由：X1、X2 的 Editor 配置靠它才证明；缓存字段只被编译器生成的代码写，扫一遍 `stsfld` 就知道。否掉：游戏和测试支撑对静态字段用 `FieldInfo.SetValue`，要证明这些反射写不到缓存，得界定全部 `FieldInfo` 的来源（`GetField(字面名)` 之外还有 `GetFields()`、存在静态字段里的 `FieldInfo`、`MethodInfo.Invoke` 等），而 Editor 程序集里反射到处都是，条件在最需要它的配置里也成立不了。审查给的退路就是只留就地 `ldftn; newobj`。
- **追加字段的读取在计划里逐条列为审查例外（类似 `lookups`）** — 理由：X1 那五处读取按源码看都写不到字段，加一个计划键最快。否掉：审查结论不进工具，下一次改动读取之前的代码时没有任何东西重新检查；编排者要求由工具证明，于是先做了写入可达性分析，后来又换成结构规则（见下一条）。
- **写入可达性（按调用图加手写的 corlib/Unity 回调白名单，证明中间的调用写不到字段）** — 理由：X1、X2 大部分追加读取之前只有集合、数学、Unity 存活检查这类调用，按源码看都写不到字段；现场读要多开 `m_parts` 等字段的访问级别，参数形式的数据流也更一目了然。否掉：四轮可靠性审查每轮都找到它接受了真实行为变化的程序——第一轮后补了调用图；第二、三轮是外部基类实现游戏接口（`Collection<T>.Add` → `InsertItem`）、元组和 `KeyValuePair` 格式化元素、`Array.Sort(Array)` 调 `CompareTo`、委托目标的静态构造函数、lambda 缓存可被反射改写；第四轮是反射写 `readonly`、经 `Object` 分派的 `ToString`/`GetHashCode`、`Exception.ToString` 调虚 `Message`、`ReadOnlyCollection<T>` 转调游戏列表、私有 `new` 冒充被隐藏的 corlib 方法。白名单的每一条都是"它不回调"的断言，corlib 和 Unity 的回调通道没有可枚举的边界，证明不了完整；为了让 Editor 配置通过还要不断加精确化规则，规则越多越难审。改用的结构规则只看方法自己的 IL，不需要任何外部模型，代价是读之前有调用的地方都要现场读。上面三条（测试支撑排除在外、corlib I/O 进白名单、lambda 缓存的条件）都是写入可达性时期的选择，随它一起作废。
- **只读字段免检** — 理由：只读字段构造之后"不能变"。否掉：反射 `FieldInfo.SetValue` 照样能写 `readonly` 字段（第四轮审查实测），所以只读字段和其他字段一样按路径规则判。
- **辅助对象在 `Awake` 里创建、持有主人引用** — 理由：调用处更短（`m_joints.FindComponentsConnectedByRope()` 不用传 `m_pig`）。否掉：非激活的物体不跑 `Awake`，而 `Clone()` 后 `CopyActiveStates` 可能让副本保持非激活；持有主人引用让"辅助对象只读自己的私有状态"无法由结构保证，`m_parts` 被整表替换后还可能拿着旧表。参数传递多写几个字，换来的是数据流一眼可见。

## Acceptance criteria

- T：`--member-moves` 的自测覆盖上面列出的接受和拒绝用例；对一个只移动方法的人为改动和对 X1 的草稿各跑一次通过；长严格回放在合并基点上连录两次逐行相同；样本支撑改成路径反射后，五个样本输出逐字节不变。
- S：新样本在旧代码上连跑两次逐字节相同，覆盖清空、蓝图存取、翻转。
- 每个 X 切片：`compare_il.py --member-moves` 在全部配置下通过，差异只在 `Contraption` 和新类型；`compile-check.py`、`check.py` 通过；本机检查通过（严格回放 Editor 逐位相同、冒烟、NameGuards、五个样本逐字节相同）；macOS 回放播放器每个后端与合并基点逐行相同；1000 步长严格回放与合并基点逐行相同；新类型满足"辅助对象的规矩"（审查清单逐条打勾，跨提供方模型审查）。
- X3 后：完整统计层与 `osxeditor-arm64.statistical.json` 比较在容差内，任何通关数变化有解释。
- 完成时：`Contraption` 只剩生命周期、编辑事务、零件表查询、增强件，字段是 22 个原有字段加 3 个辅助对象；三个对象各有一段"它拥有什么、谁在什么时候重建它"的注释，每条说法注明出处；本篇的结论（含放弃了哪一片）写回 [H3g 拆类](2026-12-08-h3g-class-split.md) 的 X 候选。

## Risks

- **证明工具接受了不该接受的差异。** `--member-moves` 的规则比逐字节比较宽。缓解：规则只认上面几种形态，自测带拒绝用例；工具之外还有严格回放（两种长度）、三个后端逐行和样本，任何一层不同都算回归。
- **长回放有噪声。** 1000 步时关卡动态对象顺序曾影响过 5 次尝试（已修，见物理回放笔记）。如果基点自比还有差异，长回放只能作参考，X 切片的判据退回到 120 步严格回放加样本，并把这一点写进 PR。
- **IL2CPP 的代码生成变化改了浮点结果。** 方法换宿主后内联和 C++ 形态可能变，FMA 合成未核实。三个后端逐行比合并基点就是为此设的；有差异就先查生成的 C++，不能当噪声。
- **两条重建序列被"顺手"合并，或 `IsConnectedTo` 的 `CachedCollider` 怪癖被"修好"。** 缓解：E 或 X 切片在这两处写"为什么"注释；审查清单单列这两项。
- **测试支撑漏改反射路径。** `Require` 会让样本测试直接失败，不会静默；T 把路径集中到一张表，X 切片只改这张表。
- **与其他批次冲突。** 第 3 步排在 2a 之后，期间 H3 改名、第 1a 步的同类型限定符删除都可能碰 `Contraption*.cs`。同一文件同时只开一个 PR；限定符那一遍如果在 X 之前跑，`Contraption.JointConnection` 这类写法会先被去掉，X 的映射按当时的代码写。
- **模组的内联窗口。** X 到 R 之间打在转发上的补丁可能不触发；没有用户，R 在里程碑 10 之前合并即可。R 赶不上里程碑 10 时，转发就成了要长期维护的补丁目标，这时宁可不做 X。
- **回滚**：每个 X 切片是一个提交，`git revert` 即回到上一片的状态；辅助对象不进存档、prefab 和关卡数据，回滚不需要迁移。
