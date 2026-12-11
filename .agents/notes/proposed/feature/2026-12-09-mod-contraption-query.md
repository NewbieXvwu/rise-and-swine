# Agent Note: 模组 API 的只读装置查询服务

Status: proposed

## Problem

[I4 公开模组 API](../architecture/2026-12-06-modding-public-api.md) 第一版之后的顺序已由维护者在 2026-12-08 定下：先加一个只读的装置查询服务，再加可替换的服务和可否决的"之前"事件，其余事件按需加。全部排在代码模组能运行（I6）之后，每一项都是 0.x 规则下的纯新增。2026-12-09 维护者确认了这个方向，本篇只设计第一项。

模组今天能知道的装置信息只有两个零件事件 `PartPlaced`、`PartRemoved`。I4 那篇已经写明它们只是搭建界面的通知，覆盖不全：取消拖动会多发一次 `PartPlaced`，按蓝图搭建只发 `PartRemoved`，`ClearContraption` 什么都不发。它让模组"在 `LevelPhaseChanged` 进入 `Running` 时读取"装置，但这个读取入口还不存在。模组要做的事（统计用了哪些零件、画调试信息、按装置状态显示提示、记录自己的成绩）都需要直接问"现在的装置是什么样"。

按今天的代码（`main` `a61aa675`），这个服务要面对几件事：

- **装置有两份。** 搭建时是 `GameMode.ContraptionProto`，按下开始后 `Clone()` 出 `ContraptionRunning`（`LevelManager.cs:65-77`），零件对象各是各的。两份之间只有零件的格子坐标（`BasePart.m_coordX`/`m_coordY`）能对上。
- **零件表在运行中会变。** `Contraption.m_parts` 是 `List<BasePart>`。`TNT`、`TimeBomb`、`Balloon` 爆炸或脱落时调 `RemovePart`，从表里删掉（`TNT.cs:136`、`TimeBomb.cs:83`、`Balloon.cs:234`）；`Balloon`、`Sandbag` 会把分身加进来（`AddRuntimePart`，`Balloon.cs:78`、`Sandbag.cs:61`）。所以表下标不能当零件的身份。
- **零件之间的连接**记在 `m_jointMap`（`List<JointConnection>`，两端零件加一个 Unity `Joint`），关节断开后 `Joint` 被销毁。零件自己内部还有不连别的零件的关节（气球的 `SpringJoint`、钩子、拳套、抓钩的 `ConfigurableJoint`/`FixedJoint`）。
- **位置有两种。** 桌面图形选项"物理插值"默认开（`GraphicsOptions.ContraptionInterpolation`，`DesktopGraphicsPipeline.ApplyRigidbodyInterpolation` 给装置刚体设 `Interpolate`），所以 `Update` 里读到的 `transform.position` 是插值后的渲染位置，`Rigidbody.position` 才是物理状态。原版的 `Contraption.BoundingBox()` 读的是 `transform`，结果还取决于相机目标。
- **动力状态**散在 `BasePart` 的虚方法里：`CanBeEnabled()`、`IsEnabled()`（15 个重写）、`IsPowered()`、`IsEngine()`，以及 `Contraption` 的 `PowerConsumption`、`m_poweredPartAmount`、`HasPoweredPartsRunning(componentIndex)`。
- **约束**（I4 那篇已定）：没有模组时手感一字不变；模组拿不到活的 `GameObject`/`BasePart`；稳定 API 只在 `RiseAndSwine.Modding`，按 A1 快照管 SemVer；往公开接口加成员算破坏性改动；不加 `[ModApi]` 标记。

失败条件：查询会改变物理或随机序列，或者回放哈希因为装了查询服务而变化；查询每帧分配内存；模组照着查询结果写出依赖插值设置、帧率或脚本执行顺序的代码而不自知。

## Proposal

### 结论

1. **`ModServices` 加一个属性 `Contraption`，类型是 Modding 里的密封类 `ContraptionQuery`**，不是接口：往接口加成员是破坏性改动，往密封类加方法只是新增。构造函数是 `internal`，背后是 Game 实现的一个 `internal` 接口（Modding 对 Game 开 `InternalsVisibleTo`，I4 已定）。不加 `[ModApi]`：它在 Modding 里，自然进 A1 快照。
2. **返回值全是值类型的拷贝**：`PartInfo`、`JointInfo`、`ContraptionStats` 三个 `readonly struct`，只有只读属性，构造函数 `internal`。模组拿到的是数，不是对象。
3. **只读物理状态，不读渲染状态**：位置和朝向取 `Rigidbody.position`/`rotation`，速度取 `Rigidbody.linearVelocity`，与插值开关、帧率无关。搭建阶段没有刚体在动，取格子坐标对应的位置。
4. **查询在主线程同步执行，读的是调用那一刻的状态，不建每帧快照**：没有模组调用时一行代码都不跑。
5. **零件身份是"句柄"**：一次运行里按第一次见到的顺序编号，永不复用；被销毁的零件保留句柄、`Exists` 为 false。另带格子坐标，模组可以把搭建时和运行时的同一个零件对上。
6. **不分配**：批量查询写进调用方给的 `List<T>`（容量够时零分配），单个查询按句柄返回值类型。
7. **只在有代码模组的会话里创建**；原版、自动化（含全部回放入口）和只有数据模组的会话里，服务和它背后的实现都不存在。

### 模组能问什么

```csharp
namespace RiseAndSwine.Modding
{
	public sealed class ContraptionQuery
	{
		// 当前关卡有装置可查时为 true：搭建阶段查 ContraptionProto，运行和完成阶段查 ContraptionRunning。
		public bool IsAvailable { get; }
		public LevelPhase Phase { get; }                     // 与 LevelPhaseChanged 同一个枚举
		public int Revision { get; }                          // 换了一份装置（进关、开始、重来）就加一，句柄只在同一个 Revision 内有效

		public int GetParts(List<PartInfo> into);             // 先清空再按句柄顺序填入全部零件（含已销毁的），返回个数
		public bool TryGetPart(PartHandle part, out PartInfo info);
		public bool TryGetPartAt(int gridX, int gridY, out PartInfo info);   // 按格子坐标找，搭建和运行都可用
		public int CountParts(ResourceId partId);             // 现存（Exists）的该种零件数
		public int GetJoints(List<JointInfo> into);           // 零件之间的连接，含已断开的
		public ContraptionStats GetStats();
	}

	public readonly struct PartHandle : IEquatable<PartHandle> { /* int，Revision 内唯一 */ }

	public readonly struct PartInfo
	{
		public PartHandle Handle { get; }
		public ResourceId Part { get; }          // BasePart.Id（I2-7a 起来自 prefab 的序列化字段，已驻留）
		public bool Exists { get; }              // 被炸掉、脱落后为 false，下面的物理值是最后一次可读的值
		public int GridX { get; }
		public int GridY { get; }
		public PartRotation Rotation { get; }    // 格子朝向（0/90/180/270，Modding 自己的枚举）
		public bool Flipped { get; }
		public Vector3 Position { get; }         // 物理位置，见"时间与线程"
		public Quaternion Orientation { get; }
		public Vector3 Velocity { get; }
		public int Component { get; }            // 连通分量编号（BasePart.ConnectedComponent），运行阶段有效，搭建阶段为 -1
		public PartPower Power { get; }          // NotPowered / Off / On
		public bool IsEngine { get; }
	}

	public readonly struct JointInfo
	{
		public PartHandle A { get; }
		public PartHandle B { get; }
		public JointKind Kind { get; }           // Fixed / Hinge / Spring / Configurable / Other
		public bool Broken { get; }
	}

	public readonly struct ContraptionStats
	{
		public int PartCount { get; }            // 现存零件
		public int PartsAtStart { get; }         // 开始运行时的零件数
		public int PoweredPartCount { get; }
		public int EnabledPoweredPartCount { get; }
		public int ComponentCount { get; }
		public float PowerConsumption { get; }   // Contraption.PowerConsumption
		public bool IsBroken { get; }            // Contraption.IsBroken()
		public float TotalMass { get; }
		public Vector3 CenterOfMass { get; }     // 现存零件刚体质心的质量加权平均
		public Bounds Bounds { get; }            // 现存零件物理位置的包围盒，每个零件按一格算
		public bool HasPig { get; }
		public Vector3 PigPosition { get; }
		public Vector3 PigVelocity { get; }
	}
}
```

- 名字和字段是草案，实现的 PR 按代码逐项核实再定。`PartRotation`、`PartPower`、`JointKind` 是 Modding 自己的枚举，数值显式写出，不搬 `BasePart.GridRotation` 之类的 Game 类型（理由同 I4 的 `LevelPhase`：不把内部枚举冻进 API）。
- `ContraptionStats.Bounds` 由服务自己从物理位置算，**不调** `Contraption.BoundingBox()`：那个方法读 `transform`，结果随相机目标变，而且是给相机用的。
- 动力状态由 `BasePart.CanBeEnabled()`、`IsEnabled()`、`IsPowered()` 得出，具体映射在实现时按 15 个 `IsEnabled` 重写逐个核实（见"实现的规矩"）。
- 不提供的（见"明确不做"）：任何写操作、活对象、关卡里的其他物件、搭建界面的状态、蓝图和存档。

### 时间与线程

- **只能在主线程调用。** 别的线程调用时记错误并抛 `InvalidOperationException`（一次线程编号比较，开销可以忽略）。Unity 的对象本来就不能跨线程读。
- **何时有效**：`IsAvailable` 在进关、装置建好之后为 true，一直到离开关卡。`Revision` 在换了一份装置时加一：进关、按下开始（`ContraptionProto` → `ContraptionRunning`）、重来。旧 `Revision` 的句柄传进来时 `TryGetPart` 返回 false，不抛异常。
- **读到的是什么时候的状态**：调用那一刻的刚体状态。在 `Update`、`LateUpdate`、模组事件处理函数（除了下面这条）里调用，读到的是最近一次完成的物理步之后的状态，同一帧里多次调用结果相同。
- **在 `FixedUpdate` 和物理回调里也可以调用**（例如在物理回调里同步发出的 `LevelPhaseChanged(Completed)` 的处理函数，I4 那篇写明了这条路径）。这时物理步只走了一半，读到的值取决于原版各脚本的执行顺序。API 文档在这几处写明"值合法，但不要用来做需要和别的帧比较的判断"。不为此把查询延迟到帧末：延迟需要往 Game 加一个每帧回调，没有模组时也会跑，违背第 4 条结论。
- **与插值和帧率无关**：位置、朝向、速度都是物理值，物理插值开或关、帧率多少，同一时刻查到的值相同（只在 `Update` 与 `FixedUpdate` 的对应关系上随帧率不同，这是查询时刻的不同，不是值的不同）。
- **不影响物理和随机序列**：查询只读刚体和零件字段，不调 `UnityEngine.Random`，不写任何字段、属性或刚体，不触发组件回调，不实例化对象，不改脚本执行顺序，不注册 `Update`/`FixedUpdate`。读 `Rigidbody.position` 不会让 Unity 同步变换或唤醒刚体。
- **不分配**：`GetParts`/`GetJoints` 先 `Clear()` 再 `Add`，调用方复用同一个 `List` 时，容量够就不分配；`TryGetPart`、`TryGetPartAt`、`CountParts`、`GetStats` 只返回值类型。句柄表、按格子坐标的查找表在 `Revision` 变化后第一次查询时建一次，之后增量更新（运行中加进来的零件追加到表尾），这次重建允许分配，文档里写明"`Revision` 变化后的第一次查询会分配"。

### 实现的规矩（Game 这一侧）

- Game 里一个类实现 Modding 的 `internal` 接口，只在有代码模组的会话里，由 I4 的服务就绪点 S 建服务表时创建（与 `ILocalization`、`ISettingsUi` 同一时机），通过 `LevelManager` 找到当前的两份装置。原版代码不调用它。
- **句柄表**：按 `Revision` 维护 `BasePart` → 句柄的映射和按句柄排列的零件数组。每次查询前用 `Contraption.Parts` 做一次 O(n) 的比对，把新出现的零件追加进去；不在 `Parts` 里的零件，或者 Unity 判为已销毁的，标为不存在，并保留最后一次读到的物理值。比对用 `EntityId` 作键（不分配）。
- **只调白名单里的成员**：实现文件只能调用一张白名单里的 Game 和 Unity 成员（`Contraption.Parts`、`m_jointMap` 的读取器、`BasePart` 的 `Id`、`m_coordX`/`m_coordY`、`m_gridRotation`、`m_flipped`、`ConnectedComponent`、`CanBeEnabled`、`IsEnabled`、`IsPowered`、`IsEngine`、`Contraption.PowerConsumption`、`IsBroken`、`m_pig`，`Rigidbody` 的 `position`/`rotation`/`linearVelocity`/`mass`/`worldCenterOfMass`，`Joint` 的类型判断和 Unity 的空判断）。白名单由 `tools/namecheck` 的一条 Roslyn 规则守住：实现所在的文件里，任何绑定到白名单以外的 Game 或 `UnityEngine` 成员的调用、任何赋值给 Game 或 Unity 对象成员的语句、任何 `UnityEngine.Random` 的使用，都报错。新增一项查询要先把它读到的成员加进白名单，评审时看这一处。
- **`IsEnabled` 的 15 个重写**要在实现的 PR 里逐个读一遍，确认没有副作用（不改字段、不调 `Random`、不发事件）；有副作用的那种零件不经 `IsEnabled`，改读它背后的字段，并在白名单里单列。
- `Contraption.m_jointMap` 是 `protected` 字段，实现需要一个只读的 `internal` 访问器（`IReadOnlyList<JointConnection>`）；加访问器不改原版 IL 以外的任何东西，`compare_il.py` 证明只多了这个成员。
- 不加 `MonoBehaviour`，不挂组件，不改 `Contraption`、`BasePart` 的任何方法体。

### 怎么暴露和定版本

- `ModServices` 加属性 `public ContraptionQuery Contraption { get; }`，加上上面的类型和枚举，是一次纯新增：A1 快照多出这些行，0.x 规则下只升修订号（1.0 以后升次版本号）。
- 以后往 `ContraptionQuery` 加方法、往三个 `readonly struct` 加只读属性、往枚举末尾加成员，都是新增。改已有属性的含义（例如 `Position` 从物理位置改成渲染位置、`Component` 的编号规则）快照看不出来，按 I4 "版本与检查"的规定算破坏性改动，作者手动升次版本号（0.x），并在 API 文档写明。
- 不加 `[ModApi]` 标记，不把 `Contraption`、`BasePart` 或 `ContraptionDataset` 放进稳定 API（I4 已定）。

### 怎么测试

- **EditMode（Modding 测试程序集）**：`ContraptionQuery` 对一个假的 `internal` 实现的转调、主线程检查、旧 `Revision` 的句柄返回 false、`GetParts` 复用列表时不分配（`GC.GetAllocatedBytesForCurrentThread` 前后相等）。
- **PlayMode（Game 侧实现，不需要代码模组能运行，所以 I6 之前就能写好测试）**：
  - 对试点关卡的每个蓝图（`osxeditor-arm64.strict.json` 用的那 607 个里抽一批，覆盖全部零件种类），搭建阶段查到的零件种类、格子坐标、朝向、翻转与蓝图的 `ContraptionDataset` 逐项相同；运行阶段与搭建阶段按格子坐标一一对上。
  - 运行中炸掉 TNT、让气球脱落、让沙袋掉下：句柄不变，被销毁的 `Exists` 为 false，分身拿到新句柄，`CountParts` 跟着变。
  - 预热之后，每帧对全部查询各调 100 次，持续一整关，分配为 0（`Revision` 变化后第一次查询除外）。
- **回放不受影响**（核心）：
  - 回放入口永远是自动化会话，不加载模组（I4、I5 已定），服务根本不存在。A4 的断言照样成立：回放记录显示自动化会话、已加载模组为空。
  - 另加一个直接调用 Game 侧实现的严格回放变体：在试点关卡的严格回放里，每个 `FixedUpdate`、`Update` 和每次 `GameStateChanged` 都对全部查询各调一次，哈希必须与不查询时完全相同。它不需要代码模组能运行，所以在 Editor 和 macOS IL2CPP 回放播放器上都能跑，证明"查询本身不碰物理和随机序列"。
  - 有代码模组的会话里，沿用 I4 的 JIT 测试档案：测试模组 `query` 在每个事件处理函数和自己的 `Update` 里查询全部内容，试点关卡的严格回放哈希与同一 JIT 播放器的原版会话相同。
- **静态检查**：上面"只调白名单里的成员"的 namecheck 规则，带自测（调一个白名单外的方法、写一个刚体属性、用 `Random`，都要报错；白名单里的读取不报）。
- **无模组时中立**：`compare_il.py` 证明 Game 的差异只有新增类型和 `m_jointMap` 的只读访问器；严格回放哈希与基线相同。

### 依赖与顺序

- 要等：I4 的 A3–A5 与 I5 C1 同批落地（等 I6，代码模组能运行）；H4d S（`InternalsVisibleTo` 的目标程序集）；I2-7a（`BasePart.Id` 来自 prefab 的 `ResourceId`，#469）；I2 的零件注册表（模组零件也有 ID）。
- 一个 PR：Modding 的类型和测试、Game 的实现、namecheck 白名单规则、PlayMode 测试、回放变体。与 I4 一样，不提前合进主线；PlayMode 测试和回放变体可以先在分支上跑。

### 明确不做

- **任何写操作**：开关零件、施力、改关节、触发零件动作（`ActivatePartType` 等），都不在这个服务里。以后的可替换服务和可否决事件各有自己的设计。
- **活对象**：不返回 `GameObject`、`BasePart`、`Rigidbody`、`Joint`。要活对象就用 Harmony（自负风险层）。
- **事件**：零件被销毁、关节断开、装置散架都不发事件；模组要知道就自己比较两次查询。以后按需加事件时，物理相关的只做只读通知（I4 已定）。
- **装置以外的东西**：关卡物件、目标、猪的表情、菜单里的展示装置（`MenuContraptionController`）、蛋糕赛的对手。
- **零件内部的关节**（气球的弹簧、钩子、拳套、抓钩）：它们不连别的零件，不在 `m_jointMap` 里。
- **蓝图和存档**：`ContraptionDataset` 不进 API（H3e 的 DTO，I4 已定）。
- **历史和录制**：服务只回答"现在"，不保存过去的帧。
- **每帧回调、物理查询（射线、重叠检测）**：前者会给 Game 加一个每帧调用，后者会让模组在物理世界里发起查询，两者都不是"只读装置状态"。
- **IL2CPP 上的代码模组、数据模组**：数据模组没有代码，用不到这个服务。

## 其他笔记的审计

- [I4 公开模组 API](../architecture/2026-12-06-modding-public-api.md)：部分重叠。它的"第一版之后"第 1 项就是本篇，本篇细化它；服务就绪点、`ModServices` 的形状、事件分发、回放与模组的规则、版本规则都沿用它，不重复。那篇第 1 项加了指向本篇的链接。两篇互链。
- [I5 模组加载器](../architecture/2026-12-05-mod-loader.md)：相关。会话种类决定服务是否存在；JIT 测试档案的对照沿用它和 I4 的做法。L5 盘点里"零件事件不全，模组应读装置"的说法由本篇兑现。
- [I2 资源 ID](../architecture/2026-12-05-resource-ids.md)：相关。`PartInfo.Part` 用 `BasePart.Id`；不变量 8（热路径只比较已驻留的 ID）由 I2-7a 的反序列化驻留保证。
- [可模组化架构](../architecture/2026-11-29-modding-architecture.md)：相关。`docs/architecture/modding.md` 第 153 行"只读的装置查询服务（零件和位置）"就是本篇；本篇比它多了关节、动力状态和整体统计，落地时同步那一行。
- [H3e 存档 DTO](../architecture/2026-12-05-save-dtos.md)：相关。`ContraptionDataset` 不进 API 的理由照旧。

## Alternatives considered

- **返回活对象或 Game 类型（`IReadOnlyList<BasePart>`）**：最强的理由是零新类型、模组想要什么都能拿到。否掉：模组能直接改刚体、调零件方法，"只读"无从保证；Game 的类型没有 SemVer 承诺，模组会绑死在反编译代码上。要活对象的模组本来就有 Harmony。
- **用接口 `IContraptionQuery`（I4 里服务的写法）**：最强的理由是与 `ILocalization`、`ISettingsUi` 一致，也方便以后做成可替换的服务。否掉：按 I4 的规则，往公开接口加成员一律算破坏性改动，而查询服务注定会一项项加查询；密封类加方法只是新增。只读查询也没有替换的需求。
- **每帧（或每个物理步）建一次快照，查询只读快照**：最强的理由是同一帧内结果一致，`FixedUpdate` 里查到的也是确定的步末状态。否掉：建快照需要往 Game 加一个每帧或每步的回调，有代码模组但没人查询时也在跑；在步末插回调还要挑执行顺序。按需读取在 `Update` 和事件处理函数里本来就一致，只有 `FixedUpdate` 和物理回调里依赖顺序，文档写明即可。
- **按 `transform` 读位置（与原版 `BoundingBox()` 一致）**：最强的理由是和屏幕上看到的一样，画调试信息时不用自己插值。否掉：插值开关、帧率一变，同一时刻查到的位置就不同，模组的逻辑会随图形设置变化。要画东西的模组可以自己插值，或者以后加一个明说是渲染位置的属性（新增）。
- **用 `m_parts` 的下标当零件身份**：最强的理由是简单、零额外状态。否掉：`RemovePart` 会从表里删掉零件，下标随之前移，模组拿着的下标会悄悄指向别的零件。
- **用格子坐标当唯一身份**：最强的理由是搭建和运行两份装置天然对得上。否掉：运行中加进来的分身（气球、沙袋）和原零件坐标相同。坐标作为附带信息保留，身份用句柄。
- **把查询做成可否决或可替换的服务**：最强的理由是一步到位。否掉：维护者定的顺序是先只读查询，再可替换服务，再可否决事件；只读查询没有替换的需求，也没有要否决的动作。

## Acceptance criteria

1. Modding 加了 `ContraptionQuery`、`PartHandle`、`PartInfo`、`JointInfo`、`ContraptionStats` 和三个枚举，`ModServices.Contraption` 可读；A1 快照只多新增行，`ModdingApi.Version` 升修订号；`python3 -I tools/check.py` 输出 `All checks passed.`。
2. 原版、自动化（Editor 回放、`-rsReplaySession` 播放器）、只有数据模组的会话里没有查询服务的实例；`compare_il.py` 显示 Game 只多了新类型和 `m_jointMap` 的只读访问器；严格回放哈希与基线相同。
3. 直接调用 Game 侧实现的严格回放变体（每个 `FixedUpdate`、`Update` 和 `GameStateChanged` 各查一遍）在 Editor 和 macOS IL2CPP 回放播放器上与不查询时哈希相同。
4. PlayMode：搭建阶段的查询结果与蓝图逐项相同；运行阶段按格子坐标与搭建阶段对上；爆炸、脱落、分身后句柄规则成立；预热后整关查询零分配。
5. namecheck 的白名单规则就位并有自测：实现文件里调用白名单外的成员、写 Game 或 Unity 对象、用 `UnityEngine.Random` 都报错。
6. JIT 测试档案：测试模组 `query` 每个事件和每帧查询全部内容，试点关卡的严格回放哈希与同一 JIT 播放器的原版会话相同。

## Risks

- **`IsEnabled` 等虚方法有副作用**：15 个重写里如果有哪个改了状态，查询就会影响原版。缓解：实现 PR 逐个审读，回放变体（验收第 3 条）每步都调用它们，哈希不同就能抓到。
- **读刚体属性是否真的无副作用**：Unity 文档没有承诺读 `Rigidbody.position` 不触发同步。缓解：回放变体在 IL2CPP 播放器上也跑；若哈希变了，改成只在 `Update` 之后读、`FixedUpdate` 里返回上一次的值。
- **句柄表的比对在大装置上的开销**：每次查询 O(n)，n 是零件数（最多几百）。缓解：同一帧（`Time.frameCount` 不变）只比对一次；PlayMode 测试记录耗时。
- **`FixedUpdate` 里查询的值依赖执行顺序**：模组作者可能没读文档。缓解：API 文档在 `ContraptionQuery` 类和 `LevelPhaseChanged` 上都写明；这不影响原版和回放。
- **`m_jointMap` 不全**：如果某种零件之间的连接没有登记在 `m_jointMap` 里（例如绳子），`GetJoints` 就会漏掉。缓解：实现时对全部零件种类核对 `m_jointMap` 与零件上实际的 `Joint`，把绳子单独作为一种 `JointKind` 或写进"明确不做"。
- **时间表**：全部等 I6。代码模组的加载方式如果因后端结论改变，这里的类型仍在 0.x，可以返工。
- 回滚：服务只在有代码模组的会话里存在，删掉 `ModServices.Contraption` 和实现即回到 I4 第一版（0.x 下升次版本号）。
