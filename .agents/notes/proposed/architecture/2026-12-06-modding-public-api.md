# Agent Note: I4 公开模组 API：事件、服务表、程序集边界与 API 快照

Status: proposed

## Problem

[可模组化架构](2026-11-29-modding-architecture.md)（`docs/architecture/modding.md` 的 I4 节）定了两层：`RiseAndSwine.Modding` 是按 SemVer 管理的稳定 API，其余代码"用 Harmony 自负风险"；API 的核心是 `EventManager` 的强类型事件加一个能查询和替换系统的服务表。那一节写于盘点之前，按今天的代码（`main` `763b046d`，路径相对 `Assets/Scripts/Assembly-CSharp/`，namespace pass 之后会移动）有几处走不通：

- **事件类型不能原样搬进 Modding。** 现有 36 个事件类型（27 个 struct、9 个 class，`EventManager.cs` 的空标记接口 `EventManager.Event`），`Send` 142 处、`SendOnNextUpdate` 2 处、`Connect` 103 处、`Disconnect` 105 处。`modding.md` 想搬的几个，载荷都是 Game 的类型：`GameStateChanged` 带 `LevelManager.GameState`（24 个值，`LevelManager.cs:1711`），`PartPlacedEvent` 带 `BasePart.PartType` 和 `PartTier`，`LoadLevelEvent` 带 `GameManager.GameState`。Modding 不能引用 Game。字段全是 public 可写字段，9 个是引用类型，所有处理函数共用同一个实例。`Replay/SimAttempt.cs:541` 还用反射遍历 `typeof(EventManager).Assembly` 里所有 `EventManager.Event` 来记录回放事件，事件类型一旦搬出 Game，就会从回放记录里静默消失。
- **模组处理函数挂进原版的多播委托会改原版。** `EventManager.Send` 直接调多播委托（`EventManager.cs:7-14`），一个处理函数抛异常，排在它后面的处理函数全部不跑。`GameStateChanged` 有 20 个订阅者，其中 `LevelRigidbody`、`Bridge`、`WindArea`、`TimeBomb`、`PressureButton` 管物理；模组的处理函数一旦抛异常，就会跳过它们。
- **有的事件在物理回调里同步发出。** `Goal.OnTriggerEnter`（`Goal.cs:16`）→ `GoalBox.OnGoalEnter` → `GameMode.NotifyGoalReached`（`GameMode.cs:363`）→ `LevelManager.SetGameState`（`LevelManager.cs:862`）发 `GameStateChanged`。
- **`modding.md` 的服务清单经不起核对。** `IAudioService`：`AudioManager.SpawnOneShotEffect` 用 `UnityEngine.Random.Range` 挑音效（`AudioManager.cs:119,129`），换掉实现就改了全局随机序列，物理跟着偏。`IContraptionStorage`：签名要带 `ContraptionDataset`，即 [H3e](2026-12-05-save-dtos.md) 管的装置 XML DTO，搬进稳定 API 会把一个存档格式类型冻结成公开类型；维护者是唯一用户，没有替换存储的需求。`ILevelCatalog` 和 I2/I3 的 `Registry<T>` 重复。`IOnlineService`：联机在阶段 C 已经只读，也没有需求。
- **`RiseAndSwine.Modding` 程序集已经有公开 API**，只是没有快照：动画试点的 `AnimationPlayback` 等 7 个类型（`Assets/Scripts/Modding/`，`docs/plans/animation-and-text.md:40` 写明它们是 SemVer API）。124 个资源文件里有 312 处 `RiseAndSwine.Modding::` 类标识，`AnimationPlayback` 的 11 个 `[SerializeField]` 字段名存在 prefab 里。数据模组的资源包同样按名字存这些字段，所以对数据模组来说，序列化字段名就是 API。
- **时间表。** 按[桌面脚本后端](2026-12-05-desktop-scripting-backend.md)，6.7 期间所有发行播放器都是 IL2CPP，代码模组以 7.0 CoreCLR 为目标。I5 加载器（#286，`docs/i5-mod-loader` 分支的 `2026-12-05-mod-loader.md`，尚未合并）因此先做数据模组，`IMod` 生命周期、事件和服务都推到 C1。I5 还要求 `mod.json` 的 `api` 字段在 I4 冻结之前只接受 `0.x`。

约束：没有模组时手感一字不变（不动 `UnityEngine.Random` 的调用次数和顺序、物理代码、`Update`/`FixedUpdate` 归属）；所有检查用 Roslyn，不写正则；fork 只有一个用户，不为假想作者多做。

## Proposal

### 结论

1. **公开事件是 Modding 里自己的只读类型，原版事件不动。** Game 在 `EventManager.Send` 里，等全部原版处理函数跑完，再把 5 种原版事件转换成公开事件发给模组；模组的处理函数各自隔离异常。
2. **服务表是带类型属性的 `ModServices`，不是按类型查找的注册表。** 第一个代码模组版本只有两个查询服务（本地化、设置页），不提供可替换的服务；替换的语义现在定下来，等第一个真实需求出现时再按这里的规则加。
3. **依赖方向：Game → Modding。** Modding 只引用 Unity，对 Game、ModLoader 和自己的测试程序集开 `InternalsVisibleTo`，所以只有游戏能发事件、冻结服务表。Game 不对任何模组开 `InternalsVisibleTo`；`internal` 只约束编译期，与 Harmony 无关。
4. **API 快照放在 namecheck 里。** `tools/namecheck` 用 Roslyn 语义模型生成 `RiseAndSwine.Modding` 的公开面和序列化字段，与 `expected/modding-api.txt` 比较，并对照合并基点的快照检查版本号有没有按 SemVer 递增。这一步现在就能做，不用等 namespace pass，也不用等 H4d。
5. **事件、服务和模组入口类型与 I5 C1 同批合并**（C1 等 I6）。6.7 期间没有一个发行播放器能跑代码模组，不提前写进主线。

### 两层的边界

| 层 | 范围 | 承诺 |
|---|---|---|
| 稳定 API | `RiseAndSwine.Modding` 程序集里 public 和 protected 的成员，加上它的 Unity 可序列化类型的序列化字段名和类型、枚举成员的数值 | SemVer：快照 + 版本检查（见"版本与检查"） |
| 自负风险 | `RiseAndSwine.Game`、`.Desktop`、`.Messages`、`.ModLoader`、第三方程序集，以及 Modding 的 `internal` 成员 | 不承诺。public 也只是反编译代码原来的可见性，不代表可依赖 |

- `RiseAndSwine.Messages`（`MessageDispatch` 和 9 个接收接口）是游戏内部对旧 `SendMessage` 的强类型替代，名字受"Names are data"第 4 条约束，不进稳定 API，也不进快照。
- 不加 `[ModApi]` 标记（`modding.md` 的"Game 里实际公开的成员"）。一个成员要么在稳定 API 里，要么不在；中间层只有承诺、没有检查，一个用户也用不上。
- Game 里的 `internal`：H4d 那 19 个测试和截图钩子保持 `internal`，靠 `InternalsVisibleTo("RiseAndSwine.Desktop")` 供 Desktop 使用（与 H4d 一致）。不为模组把它们改成 public，也不为"收窄 API"把 Game 的 public 成员改成 `internal`：Harmony 的 `AccessTools` 按反射找成员，不看可见性，收窄只会产生大量改动，模组作者什么也得不到。模组要在编译期调用 Game 的 `internal` 成员，就自己用反射，或者在构建时用 publicizer，后果自负。（[Game API 塑形](2026-12-11-game-api-shaping.md)在 H5 第 4 步复核了这一点并维持：Game 保持 public，类型一级改 `internal` 已否掉，因为它让类型化的 Harmony 补丁编译不过；那篇另加 Game 全公开面的快照 `game-api.txt`，让公开面的每次变化都是评审过的差异，但它不是承诺，SemVer 仍只给 Modding。）

### 程序集与依赖方向

```
RiseAndSwine.Modding  ← 只引用 UnityEngine（今天的 asmdef：references 为空）
   ↑            ↑                ↑
RiseAndSwine.Game   RiseAndSwine.ModLoader（I5 L1：Modding + Newtonsoft）   代码模组（Modding；打补丁时另引用 Game 和 0Harmony）
   ↑
RiseAndSwine.Desktop（Game、Modding）
```

- 这和 H4d（#291，`docs/h4d-assembly-split` 分支的 `2026-12-05-assembly-split.md`）的 `plan.json` 一致：Game 已经引用 Modding（实测 297 处直接引用、44 个文件，全部指向动画播放的 5 个类型），Modding 不引用任何一方程序集。I4 不增加新的边。
- **反转**：Modding 只声明契约（公开事件类型、服务接口、`Mod`、`ModContext`），Game 提供实现，并在会话开始时把实现交给 Modding。Modding 从不调用 Game。
- `[assembly: InternalsVisibleTo]` 写在 Modding 的 `AssemblyInfo.cs` 里，指向 `RiseAndSwine.Game`、`RiseAndSwine.ModLoader` 和 Modding 的 EditMode 测试程序集。这几个程序集要等 H4d 的 S 才存在（在那之前游戏代码还在 `Assembly-CSharp`），所以带这个特性的 PR 排在 S 之后。
- `0Harmony` 只进桌面 JIT 播放器（I5 C2），Modding 不能引用它，所以 **`ModContext` 不提供 `Harmony` 属性**。模组自己 `new Harmony(ctx.Id)`，加载器只负责让 `0Harmony` 可以加载。这一条改动了 I5 草案里的 `ctx.Harmony`。
- API 只用 6.7 和 7.0 都有的 Unity 类型（`Vector3`、`AnimationClip`、`MonoBehaviour`、`ScriptableObject`、`UnityEngine.UIElements.VisualElement`），不碰 7.0 删掉的内置渲染管线类型。

### 模组入口

```csharp
namespace RiseAndSwine.Modding
{
	public abstract class Mod
	{
		public virtual void OnRegister(ModContext context) {}   // 服务就绪点之后：注册内容；服务表可读
		public virtual void OnLoaded(ModContext context) {}     // 注册表冻结后：订阅事件、打补丁
	}

	public sealed class ModContext
	{
		public string Id { get; }                 // mod.json 的 id
		public ILogger Logger { get; }            // UnityEngine.ILogger，日志带模组 ID 前缀
		public string DataDirectory { get; }      // I5 的 profiles/<档案>/modsave/<id>/
		public ModEvents Events { get; }
		public ModServices Services { get; }
	}

	public static class ModdingApi
	{
		public static string Version => "0.1.0";  // 属性不是 const：const 会被编译进模组，读到的是编译时的值
	}
}
```

- 入口用**抽象类 `Mod`**，不用 I5 草案里的 `IMod` 接口：往接口加方法会让所有实现方编译失败（破坏性改动），往抽象类加带空实现的虚方法只是新增（0.x 升修订号，1.0 以后升次版本号）。加载器找程序集里唯一一个非抽象的 `Mod` 子类。
- `ModContext` 的构造函数是 `internal`，只有加载器能创建。`DataDirectory` 就是 I5 草案里的 `ctx.Storage`：只给一个目录路径，模组自己读写，不另设存储接口。

### 生命周期与服务就绪点

`Singleton<T>.Instance` 靠 `FindAnyObjectByType` 找活的组件（`Singleton.cs:5-14`）。`Localizer` 是 `SingletonSpawner` 在第一个场景里从 `SingletonSpawner.prefab` 的 `m_commonSingletons`（13 个 prefab）实例化出来的（`SingletonSpawner.cs:14-43`），它的 `Awake` 才填好翻译表（`Localizer.cs:39-45`）。所以第一个场景之前，服务背后的单例还不存在。I5 草案却把 `OnRegister`、`OnLoaded` 排在第一个场景之前。

- **服务就绪点 S**：`SingletonSpawner.Initialize` 实例化完全部公共单例、把 `spawnDone` 设为 `true` 的那一刻（`SingletonSpawner.cs:43`）。这时 `Localizer.Awake` 已经跑完（单例被 `SetActive(true)` 时同步执行 `Awake`）。Game 在这一行之后调用加载器的一个 `internal` 入口；没有代码模组的会话里，这个入口立即返回（一次静态判断，不调 `Random`、不实例化对象）。
- **S 之前**（I5 的 `AfterAssembliesLoaded` 到第一个场景）：加载器只加载程序集、找出唯一的 `Mod` 子类、校验它（I5 的第 1 阶段）。不创建 `ModContext`，不调用任何模组代码，所以模组不可能在服务就绪之前拿到服务表。
- **S 时，按加载顺序依次**：建服务表 → 每个模组的 `OnRegister`（注册内容）→ 内容注册表冻结 → 每个模组的 `OnLoaded` → 装上事件桥接器（见"原版这一侧怎么接"）。全部在 `SingletonSpawner.Initialize` 的同一次调用里同步完成，早于第一个关卡，所以不会漏掉 `LevelLoaded`。
- I2 的零件注册表要在"`GameManager` 拿到 `gameData` 之后"建好；模组零件紧接在原版之后注册，所以 A3/A5 实现时要核实 `GameManager` 在 S 时已经拿到 `gameData`（它也是公共单例之一），没有就在 S 里先建原版注册表。
- **I5 要跟着改**：`OnRegister`、`OnLoaded` 从"第一个场景之前"挪到 S；I5 里"第一个场景之前抛异常就拦下会话"的规则，对代码模组改成：程序集加载或类型校验失败时拦下（仍在第一个场景之前，存档目录还没定）；`OnRegister`/`OnLoaded` 里抛异常，按"到达主菜单之后的失败"处理，即该模组本次会话停用，档案仍是影响上限。I5 的 `ComponentHelper` 约束（代码模组必须在第一次按名字找组件之前加载完程序集）照样满足，因为程序集在 S 之前就已加载。

### 事件

**第一版（随 C1）的 5 个公开事件**，都是 `RiseAndSwine.Modding.Events` 里的 `readonly struct`，只有只读属性，构造函数是 `internal`（只有 Game 能构造，模组只能订阅，不能发送），都实现空标记接口 `IModEvent`，**不**实现 `EventManager.Event`（所以 `SimAttempt` 的反射记录不变）：

| 公开事件 | 属性 | 来源（原版事件 / 发送点） | 发出时机 |
|---|---|---|---|
| `LevelLoaded` | `ResourceId Level` | `GameLevelLoaded`，`LevelManager.cs:665`，紧接 `m_gameMode.OnDataLoadedDone()` 之后 | 关卡物件初始化完、第一帧之前；每次进关一次 |
| `LevelPhaseChanged` | `LevelPhase Phase`、`LevelPhase Previous` | `GameStateChanged`，`LevelManager.cs:862`（唯一发送点） | 只在阶段**变化**时发；**可能在物理回调里**（过终点：`Goal.OnTriggerEnter` → `GameMode.cs:363`） |
| `PartPlaced` | `ResourceId Part`、`Vector3 Position` | `PartPlacedEvent`，`ConstructionUI.cs:683,941,1069,1112` | 搭建界面，`Update` 路径；覆盖范围见下 |
| `PartRemoved` | `ResourceId Part`、`Vector3 Position` | `PartRemovedEvent`，`ConstructionUI.cs:878,995,1213` | 同上 |
| `LocaleChanged` | `string Locale`（8 个语言代码之一） | `LocalizationReloaded`，`Localizer.cs:359` | 切换语言后，`RefreshLocalization` 末尾 |

- **零件事件是搭建界面原有的通知，不是装置变化的完整记录**，API 文档照实写明覆盖范围：
  - `PartPlaced` 只来自玩家在搭建界面的操作：拖放放下（`HandleDragging`，`:941`）、点格子放置（`TryPlacePartAtGridCell`，`:1112`）、关闭皮肤列表后放回（`OnCustomPartListClosed`，`:1069`），以及取消拖动时把零件放回原处（`CancelDrag`，`:683`，所以一次"拿起又取消"会多发一次 `PartPlaced`）。
  - `PartRemoved` 来自拖动中移走零件（`HandleDragging`，`:878,995`），以及 `SetPartAt` 在格子上已有零件时替换掉它（`:1213`）。`SetPartAt` 也被关卡按蓝图搭建时调用（`LevelManager.BuildPart`，`LevelManager.cs:1044-1055`），这条路径只会发 `PartRemoved`，不发 `PartPlaced`。
  - `ClearContraption`（`ConstructionUI.cs:1255-1264`）清空装置时只发 `PartCountChanged`，不发 `PartRemoved`。
  - 要完整的装置内容，模组应在 `LevelPhaseChanged` 进入 `Running` 时读取（以后加一个只读的装置查询服务），而不是累计这两个事件。第一版不改原版的发送点来"补全"覆盖：那会改变原版订阅者（`InGameBuildMenu`、`Pig`）收到的事件。
- **载荷只有 ID 和值类型的拷贝**，没有 `GameObject`、`BasePart` 或其他 Game 类型。模组拿不到活对象，也就改不了后面的处理函数看到的状态。要活对象就用 Harmony（自负风险层）。
- `ResourceId` 来自 I2（I2-2 把它放进 Modding）。零件事件要等 I2-5e 让原版事件带上 ID，`LevelLoaded` 要等 I3 的 `LevelDefinition` 给关卡 ID，所以第一版事件排在两者之后。代码模组反正要等 I6，这个依赖不会拖慢任何事。
- **`LevelPhase`** 是 Modding 自己的枚举：`None = 0, Building = 1, Running = 2, Completed = 3`，数值显式写出。每个 `LevelManager.GameState` 映射到一个阶段，或者"保持当前阶段"：

  | 阶段 | `LevelManager.GameState` |
  |---|---|
  | `Building` | `Building`、`AutoBuilding`、`SuperAutoBuilding`、`PreviewWhileBuilding`、`PausedWhileBuilding`、`CustomizingPart`、`ShowingUnlockedParts` |
  | `Running` | `Running`、`Continue`、`PreviewWhileRunning`、`PausedWhileRunning`、`CakeRaceExploding` |
  | `Completed` | `Completed`、`CakeRaceCompleted` |
  | 保持当前阶段 | `Undefined`、`Preview`、`PreviewMoving`、`IngamePurchase`、`Purchasing`、`TutorialBook`、`Snapshot`、`MechanicInfoScreen`、`MechanicGiftScreen`、`LootCrateOpening` |

  这张表是草案，实现的 PR 要按 `GameMode.SetGameState` 和各模式的转移逐个核实（`Continue`、`Snapshot`、`LootCrateOpening` 尤其要核），并用一个 EditMode 测试枚举全部 24 个值钉住；以后新增内部状态时，测试逼着作者做选择。每次进关时阶段重置为 `None`。`modding.md` 里的 `LevelCompleted`、`ContraptionStarted` 就是 `Building → Running` 和 `→ Completed` 两种转移，不另设事件。核对依据是[转移表](2026-12-11-levelmanager-transition-table.md)和它生成的 `docs/architecture/game-states.md`：`Continue` 从不被存下，不会出现在 `GameStateChanged` 里；`IngamePurchase`、`Purchasing`、`Snapshot`、`MechanicInfoScreen` 没有任何代码请求或读取。
- **分发**：`ctx.Events.Subscribe<T>(Action<T> handler) where T : struct, IModEvent`，返回 `IDisposable`，用来退订。同步分发，顺序是：先跑全部原版处理函数，再按 I5 的加载顺序跑各个模组，同一模组内按订阅顺序。分发时遍历的是订阅表的快照，分发中途的订阅和退订从下一次发送起生效（与多播委托相同）。处理函数里再触发的事件同步嵌套分发，和 `EventManager` 一样。
- **异常隔离**：每个模组处理函数单独 `try/catch`。异常记一条带模组 ID 和事件类型的错误日志，按 I5 的规则这个模组本次会话停用（退订它的全部处理函数），其他模组和原版不受影响。原版处理函数抛异常仍然和今天一样中断 `Send`，模组也就收不到这一次。
- **物理回调里的事件**：`LevelPhaseChanged(Completed)` 在 `OnTriggerEnter` 里同步发出。处理函数里调 `UnityEngine.Random`、改刚体或场景，都会改变原版结果；这由模组作者负责（`modding.md` 决策表"Mod events"一行），API 文档在这个事件上写明。不改成延迟到下一帧分发：`modding.md` 已经否掉了延迟分发（否决理由是做不了否决）。

**第一版不开放的事件**（以后按需加，加事件是新增：0.x 升修订号，1.0 以后升次版本号）：

- `UIEvent`（62 处发送）：`UIEvent.Type` 以数字存在按钮数据里（"Names are data"第 3 条），开放它等于把 UI 管道的编号冻进 API。
- `ObjectiveAchieved`：载荷为空，5 个发送点都在触发器回调里（`GoalBox`、`Collectable`、`Dessert`、`OneTimeCollectable`、`CakeRace/Cake`），含义不统一；过关已由 `LevelPhaseChanged` 覆盖。
- `PartCountChanged`（18 处发送）：界面计数刷新，一次操作发好几次。
- 商店、宝箱、合成、经验、升级（`PurchaseEvent`、`LootCrateDelivered`、`CraftingMachineEvent`、`PlayerProgressEvent`、`LevelUpEvent`）：属于反编译来的变现和成长系统，先不让模组接进经济。
- `PlayerChangedEvent`：玩家档案归 I5。
- `LoadLevelEvent`、`LevelLoadedEvent`：场景级的切换，带 13 个值的 `GameManager.GameState`；`LevelLoadedEvent` 还要通过 `SendOnNextUpdate` 晚一帧发（`Loader.cs:105`）。"进关"只开放一个：`LevelLoaded`，它在关卡数据初始化完之后发。
- 可否决的"之前"事件（`modding.md` 的 `PartPlacing`）：第一版没有消费者，以后加是新增（0.x 升修订号）；按 `modding.md` 的约定，绝不放在物理代码里。
- 关卡机关和物理相关的事件（`PigOutOfBounds`、`BombOutOfBounds`、`TimeBombExplodeEvent`、`BirdWakeUpEvent`、`PressureButton*`、`GameTimePaused` 等）。

### 原版这一侧怎么接（无模组时中立）

- Game 加一个泛型静态类 `ModEventHook<T> where T : EventManager.Event`，只有一个静态委托字段 `Raise`。`EventManager.Send<T>` 在 `handler(data)` 之后加一句：`ModEventHook<T>.Raise?.Invoke(data)`。原版处理函数先跑完，模组的处理函数不会插进原版多播委托的中间，也就不会因为一个模组异常跳过原版。
- 5 个转换器（原版事件 → 公开事件，`LevelPhase` 的映射也在这里）放在 Game 的 `ModEventBridge`，**只在有代码模组的会话里**，由加载器在 `OnLoaded` 之后装上。原版会话、自动化会话、只有数据模组的档案会话（I5 的会话种类）都不装，`Raise` 一直是 `null`。
- 所以无模组时，每次 `Send` 多出的只是一次静态字段读取和一次空判断：不分配内存，不调 `Random`，不注册新的 `Update`/`FixedUpdate`，不新增 MonoBehaviour，执行顺序不变。证明方式：`compare_il.py` 只在 `EventManager.Send<T>`、`SingletonSpawner.Initialize` 里服务就绪点的那一句调用和新增类型上有差异，Editor 和 macOS IL2CPP 回放播放器上严格回放哈希都不变（IL2CPP 对 36 个泛型实例的代码生成会变，以播放器上的哈希为准）。
- 不在 5 个原版发送点（10 处）逐个加调用：一处钩子不容易漏，原版发送点的代码也不用动。

### 回放与模组

- **回放入口永远是自动化会话，不加载任何模组**：Editor 里的严格和统计回放（I5 已经用 `SessionState` 的 `Automation` 键判定），以及独立回放播放器的 `-rsReplaySession <session JSON> <batch>`（`PhysicsReplay.cs:73-84`，由 `MacReplayBuild` 构建，只带 `RS_PLAYER_REPLAY`）。I5 的播放器判据现在只列了 `-rs-sim-port` 和 `-rs-capture`，要把 `-rsReplaySession` 加进去。回放结果记录 `ModLoader.Session`，断言为自动化、已加载模组列表为空。原版哈希对照只在这里做。
- **"装了代码模组但什么都不做"的中立性对照走一个显式的 JIT 测试档案**，不借用回放入口：在通过 I5 C2 验收的 JIT 播放器上（CI runner），用一个只给测试用的命令行开关指定一个临时档案目录，档案里只启用测试模组 `noop`。`noop` 订阅全部 5 个事件，只给每种事件计数。这次运行先断言会话是档案、`noop` 已加载，跑完后断言它收到了 `LevelLoaded` 和 `LevelPhaseChanged`（证明桥接器确实装上了，不是一次原版运行），再把试点关卡的严格回放哈希与**同一个 JIT 播放器**上的原版会话比较（不同后端的哈希本来就不同，不跨后端比）。IL2CPP 播放器不能加载代码，所以这个对照只在 JIT 播放器上做。

### 服务表

```csharp
public sealed class ModServices
{
	public ILocalization Localization { get; }   // CurrentLocale、Resolve(key) → string；查询
	public ISettingsUi SettingsUi { get; }       // AddSection(titleKey, Action<VisualElement> build)；在设置面板末尾追加一节
}
```

- **用带类型的属性，不按类型查找。** 编译期就知道有哪些服务、哪些能替换，没有"查不到"这条路（AGENTS.md：能写进代码的就不用运行时查找）。新增服务就是给 `ModServices` 加属性，属于新增（0.x 升修订号，1.0 以后升次版本号）。模组之间互相提供服务不走服务表：依赖方直接引用被依赖模组的程序集（I5 C1 用 `AssemblyResolve` 把模组之间的引用映射到已加载的程序集）。
- **第一版的两个服务都不能替换。** `ILocalization` 包一层 `Localizer`（原版代码仍直接调用 `Singleton<Localizer>.Instance`，`Resolve` 23 处、`CurrentLocale` 17 处，不改道）；数据模组的翻译走 I5 L4 的本地化表，不靠替换服务。`ISettingsUi` 在 `DesktopSettingsPanel` 原有的 6 节（`DesktopSettingsPanel.cs:337-503`：graphics、smooth、audio、general、controls、developer）之后，按加载顺序追加模组的节。H4d 把这个面板移进 Game（`RiseAndSwine.Menus`），所以这个服务要等 H4d。
- **查询**：服务表在服务就绪点 S 建好（见"生命周期与服务就绪点"），早于第一个模组的 `OnRegister`，此后一直可读；`ILocalization` 背后的 `Localizer` 在 S 时已经 `Awake`、翻译表已填好。服务表只在有代码模组的会话里建；建表时不调 `Random`、不实例化对象、不触发组件回调（与 I2 注册表的不变量 6 相同）。
- **替换（定下语义，第一版不提供）**。等第一个确有需要的可替换服务出现时按这些规则加：
  - 每个可替换服务在 `ModServices` 上有自己的方法 `Replace<服务名>(Func<I服务, I服务> wrap)`：传进来的是当前实现（原版的，或前一个模组的），返回新实现。不提供泛型的 `Replace<T>`，编译期就能看出哪些服务能替换。
  - 只能在 `OnRegister` 里调用，之后服务表冻结，再调用就记错误并抛异常。游戏中途不会换实现，原版调用方读到的引用在整个会话里不变。
  - 多个模组替换同一服务时，按 I5 的加载顺序层层包装，最后加载的在最外层；模组界面列出这条链。不理会 `inner` 的模组就是整体替换，后面加载的仍然能包住它。比 `modding.md` 的"后者胜并警告"多一层组合能力，代码不多。
  - 原版调用方一律经过 Game 内部的一个静态访问点（例如 `GameServices.Contraptions`）调用这个服务；默认实现原样转调旧代码。成为可替换服务的前提是：原版**所有**调用点都改道经过它（否则替换只对一部分调用生效）；接口边界上不能有 `UnityEngine.Random` 调用（像 `AudioManager.cs:119,129` 那样先随机再播放的，随机留在调用方，服务只接收选好的结果）；不在 `FixedUpdate` 或物理回调里调用。改道的 PR 用 `compare_il.py` 证明只有调用目标变了，并跑严格回放。
  - 替换实现抛出的异常不吞，照常传给调用方：服务有返回值，没有能安全替代的默认结果。它和 Harmony 补丁属于同一级信任。

### 版本与检查

- **版本号**：`ModdingApi.Version`。今天是 `0.1.0`（动画播放的现有公开类型，清单由 A1 的程序集遍历生成，不手数）；I2-2 加入 `ResourceId`、`ContentDefinition`、`Registry<T>` 时升 `0.2.0`；第一版事件、服务和 `Mod` 随 C1 升到 `0.3.0` 左右；`1.0.0` 在公开开放模组时（`modding.md` 里程碑 10）冻结。
- **0.x 的含义与 I5 的范围语法对齐**：0.x 期间次版本号表示可能有破坏性改动，修订号表示只有新增。`mod.json` 写 `"api": "^0.3.0"`，按 npm 的 caret 语义等于 `>=0.3.0 <0.4.0`，I5 L1 的范围解析必须对 `0.x` 这样处理。1.0 之后，破坏性改动升主版本号，新增升次版本号，只改行为的修复升修订号。
- **什么算破坏性改动**：
  - 删除、改名，或改变签名、返回类型、参数修饰符、默认值、泛型约束，可见性收窄，`static`/实例互换，删除或改名类型或 namespace；
  - 往任何 public 接口加成员（一律按破坏性处理，不区分"模组会不会实现它"），或者往类上加 `abstract` 成员。往抽象类（例如 `Mod`）加带默认实现的非抽象虚成员**不算**，那只是新增；
  - 改变序列化字段的名字或类型，或删除序列化字段（数据模组的资源包按名字存它们）；
  - 改变枚举成员的数值，删除或改名枚举成员；
  - 改变已开放事件的发出时机或语义（例如 `LevelLoaded` 挪到 `OnDataLoadedDone` 之前），或改变 `LevelPhase` 映射。快照看不到这些，由映射测试和 PR 审阅把关，作者手动升版本号。
  - 不算：任何 Game、Desktop、Messages、ModLoader 的改动；Modding 的 `internal` 成员；新增类型、非抽象成员、枚举成员、事件和服务。
- **快照**（A1 已实现：`tools/namecheck/ModdingApiChecks.cs`，说明在 `tools/namecheck/README.md` 第 19 节）：`tools/namecheck` 新增 `ModdingApi` 检查，结果写进 `tools/namecheck/expected/modding-api.txt`，`--update-snapshots` 重写它：
  - 范围按程序集结构找，不按路径：找 `name` 为 `RiseAndSwine.Modding` 的 `.asmdef`，取它目录下（排除嵌套 asmdef）的 `.cs`；引用它的 `.asmref`（按名字或 `GUID:`）所在目录也算进来，因为 Unity 也把那些文件编进这个程序集。namespace pass 和文件移动不会改变范围，文件挪进或挪出程序集则会。
  - 每个文件的每个 `#if` 分支（`PhysicsQueryChecks.SymbolSets` 的符号组合）生成的公开面必须相同，否则报错：快照只有一份，要对所有构建都成立。
  - 用 Roslyn 语义模型编译这些文件：BCL 引用，加一个只声明 API 签名用到的 Unity 类型的小存根，做法同 `AudioOutputChecks.cs:27` 的存根。签名里出现的类型解析不了就报错（失败即关闭），方法体里的 Unity 类型不要求能解析。可能被序列化的字段上有解析不了的特性，也报错：否则分不清它是不是 `[SerializeField]`。
  - 每行一个符号，用完全限定的显示格式：对外可见类型（含嵌套）的 public 和 protected 成员，包括参数修饰符、默认值、泛型约束、`readonly`/`static`/`abstract`/`virtual`/`sealed`、`[Obsolete]`，行首写所属类型的种类（`interface`/`class`/`struct`/`enum`/`delegate`），比较器只看行本身就能分类；枚举成员写数值。实现时行的格式是 `<种类> <所属类型> | <角色> | <文本>`，角色有 `type`（类型声明：可见性、修饰符、类型参数）、`constraint`（每个带约束的类型参数一行）、`base`（基类，枚举写底层类型）、`implements`（每个直接声明的接口一行）、`member`、`abstract`（类上的抽象成员）、`obsolete`/`obsolete-error`、`serialized`。基类、接口和 `[Obsolete]` 各自单独成行而不并进类型或成员那一行：这样给类加一个接口、把成员标成过时，只是新增一行，按 SemVer 是新增（弃用本来就只升次版本号），而不会变成"删一行加一行"被当成破坏性改动。编译器生成、C# 里叫不出名字的成员（记录类型的 `<Clone>$`）不进快照。序列化字段单独成行：从对外可见的 Unity 可序列化类型（`MonoBehaviour`、`ScriptableObject`、`[Serializable]`）出发，沿序列化字段的类型走到它们引用的 `[Serializable]` 类型（含私有嵌套类型，因为资源包里存的是这些字段），每个字段写名字和类型。哪些字段算序列化字段，复用 namecheck 已有的判定 `CodeModel.cs` 的 `IsSerializedField`（A1 把它抽成 `ModelField.IsSerialized`，两边共用；排除 `static`、`const`、`readonly`、`[NonSerialized]`，只收 public 字段和 `[SerializeField]` 字段，快照另外把 `[SerializeReference]` 字段也算上，Unity 同样按名字存它们）；序列化字段引用到的不对外可见的枚举，它的成员和数值也以 `serialized` 行记下（资源包里存的是数值），所以 `AnimationPlayback` 私有嵌套类型 `MaterialCurveBinding` 上 4 个 `[NonSerialized]` 的运行时缓存不进快照。行按序数排序。版本号单独写在第一行 `version <x.y.z>`，**不**参与公开面的差异比较。
  - 规则：(1) 生成的公开面（不含首行）与快照不同 → 报错，提示运行 `--update-snapshots` 并升版本号；(2) `ModdingApi.Version` 的字符串字面量（从语法树取）与快照首行不同 → 报错；(3) 与合并基点的快照比较（`check.py` 已经把 `merge-base` 作为 `--style-base` 传给 namecheck，`StyleChecks.cs:230` 用 `git show` 读基点文件，这里复用）。两边都去掉首行再做差异，算破坏性改动的情况：有删除的行，且没有一条新增的行是它的"放宽"（`obsolete`、`obsolete-error`、`constraint` 行的删除不算：取消弃用、去掉约束不破坏谁）；新增的 `constraint` 行比基点同一个类型参数的约束多了一项，或者给基点里已有的类型或方法的一个原本没有约束的类型参数加了约束；新增的行属于基点里已有的 `interface`（成员或继承的接口，`serialized`、`obsolete` 行除外）；新增的行是基点里已有的类上带 `abstract` 的成员（Roslyn 的 `IsAbstract`）；新增 `obsolete-error`（枚举成员也算）。"放宽"指同一种类、同一所属类型、同一角色、去掉可见性和修饰符之后声明相同，修饰符不变或只去掉了 `sealed`，可见性不变或变宽（`protected` < `protected internal` < `public`）；变宽只对不带 `virtual`/`abstract`/`override` 的成员算放宽，因为模组里的 `override` 还是旧的可见性，会编译失败。为了能这样比较，行里的可见性和修饰符由检查自己按固定顺序写在最前面，泛型约束拆成单独的 `constraint` 行（类型是 `where T : …`，方法是"方法声明 where T : …"）。新类型里的成员（包括新接口的成员）只是新增。破坏性改动要求 0.x 升次版本号、1.x 以后升主版本号；快照有其他任何变化（新增、放宽、取消弃用）时，0.x 至少升修订号、1.x 以后至少升次版本号；公开面没有变化时，版本号可以不动，也可以单调递增（行为修复）；版本号回退一律报错。基点上没有快照文件时：Git 看得出快照是从别的路径挪过来的（`git mv`），就读基点的旧路径；基点已经有这个检查（`tools/namecheck/ModdingApiChecks.cs`）却找不到快照，报错，不能悄悄跳过比较；两者都没有（第一次引入）时只做 (1)(2)。序列化字段行给 `[SerializeReference]` 字段加上标记，因为它和按值序列化在资源里的存法不同，两者互换算破坏性改动。
  - `--self-test` 的破坏用例：删一个 public 方法不升版本号；加一个方法不升版本号；接口加成员只升修订号；抽象类加 `abstract` 方法只升修订号；把 `AnimationPlayback` 的一个 `[SerializeField]` 字段改名；改一个枚举数值；签名里用一个存根没有的 Unity 类型；版本号回退。不应报错的用例：把 Modding 里的文件移到子目录；只改方法体；只改 `internal` 成员；给 `[Serializable]` 类型加一个 `[NonSerialized]` 字段；给抽象类加带空实现的 `virtual` 方法并升修订号（0.x）。A1 另加了：改公开面不更新快照、升版本号不更新快照、`#if` 里的公开方法、用 `.asmref` 把一个目录加进程序集、新增类型或取消弃用却不升版本号、给方法或枚举成员加 `[Obsolete(error)]`、把 `protected virtual` 方法改成 `public`、加约束、给类加 `sealed`（后几项都只升修订号）、基点有检查却丢了快照、1.0 以后新增只升修订号、删除只升次版本号（都报错）；没有变化、弃用一个成员、新类型带接口、新枚举成员、去掉 `[Obsolete(error)]`、把不可重写的 `protected` 方法改成 `public`、去掉 `sealed`、去掉约束（都升修订号）、删方法并升次版本号、`git mv` 过的快照照样对照基点、1.0 以后新增升次版本号、删除升主版本号、只修行为升修订号、Modding 目录里自带 `.asmdef` 的子目录（都不报错）。基点用例在自测的临时仓库里提交一份带探针接口、抽象类和枚举的快照，每个用例像作者那样重新生成快照后再检查。
- 不另写 API 变更日志文件：快照文件的 git 历史和 PR 描述已经给出逐条差异，一个用户不需要第二份。
- `harmony-targets.txt`（每个版本公布 Game 的可打补丁方法签名差异）不在本篇做。H3 统一命名、I2、I3 期间 Game 的签名一直在变，现在公布的差异全是噪音，而模组作者只有维护者自己。[Game API 塑形](2026-12-11-game-api-shaping.md)把第一份提前到 H5 第 4d 步名字稳定之后生成；按版本公布差异、改名留转发桩仍从里程碑 10 开始。到时可以复用同一个 Roslyn 生成器，换一个程序集就行。

### 明确不做（本篇范围外）

- IL2CPP 上的代码模组（各平台的提示由 I5 负责）；剥离方法体的 Game 引用程序集和 SDK 模板（I5 C3）。
- 可替换的服务（语义见上，第一版不提供）、模组之间的服务表、可否决事件。
- `[ModApi]` 标记、`harmony-targets.txt`（第一份在 H5 第 4d 步之后，按版本的差异从里程碑 10 起）、API 变更日志文件。
- 为"收窄 API"把 Game 的 public 类型或成员改成 `internal`，或为模组公开 Game 的 `internal` 成员。（[Game API 塑形](2026-12-11-game-api-shaping.md)维持这一条：类型一级的 `internal` 已否掉；只在自己类型或目录里用到的个别成员可以顺手收窄，那是风格整理，不是 API 决定。）
- 把存档 DTO（`ContraptionDataset` 等，H3e）、`UIEvent`、`RiseAndSwine.Messages` 放进稳定 API。
- `Registry.Override`、`Localizer.RegisterTable`、清单和加载顺序：它们属于 I5（L4–L6、L1）。

第一版之后按这个顺序加（维护者 2026-12-08 同意）。全部等代码模组能运行（I6 之后）再做，每一项都是 0.x 规则下的一次纯新增，只升修订号：

1. 先加一个只读的装置查询服务（零件和它们的位置），设计见[只读装置查询服务](../feature/2026-12-09-mod-contraption-query.md)。
2. 可替换的服务，按上文"服务表"已定的规则；只在某个真实模组需要时才挑出具体是哪个服务。
3. 可否决的"之前"事件，例如 `PartPlacing`；永远不在物理代码里发出。
4. 按需再加普通事件：经济类事件以后可以加；物理机制的事件只做只读通知，并写明风险；`UIEvent` 多半永远不进。

### PR 顺序

所有 C# PR 推送前跑 `python3 -I tools/ci/compile-check.py`（必须 `no errors`），提交前跑 `python3 -I tools/check.py`。

| 步 | 内容 | 要等什么 | 验证 | 规模 |
|---|---|---|---|---|
| A1 `ci/modding-api-snapshot` | **已实现**：I2-2（#314）先合并，A1 合并 main 后快照直接包含 `ResourceId`、`ContentDefinition`、`Registry<T>`，起点是 `0.2.0`（对照只有动画类型的 `0.1.0` 快照，检查接受这次纯新增的升级）。I5 L1（#322）的 `ModResolveOptions.DefaultApiVersion` 带着 `TODO(A1)`：I5 L2（#326）合并 main 时已换成 `ModResolveOptions.CurrentApiVersion`，解析 `ModdingApi.Version`，不再写死。原计划：`ModdingApi.Version = "0.1.0"`（Modding 新文件，带新 GUID 的 `.meta`）；namecheck 的 `ModdingApi` 检查、`expected/modding-api.txt`（初始内容由程序集遍历生成，不手数）、自测；`check.py` 不用改（已经传基点） | **不等** namespace pass（pass 不动 `Assets/Scripts/Modding`）和 H4d；I2-2 先合并时，A1 的初始快照就直接包含它的类型，起点是 `0.2.0` | `--self-test` 的破坏用例和不应报错的用例；`check.py`；本机检查（Modding 的 IL 只多一个类型） | S |
| A2 文档同步 | **已完成**：I5 L4（#393）先改了事件、服务两小节；A2 补齐其余部分：模组入口与生命周期（`Mod` 抽象类、`ModContext`、服务就绪点）、事件的分发顺序和 `LevelPhase`、第一版之后的顺序、两层的边界、0.x 版本规则、不设 API 变更日志、`harmony-targets.txt` 推迟到里程碑 10，以及里程碑 2、5 和 ModLoader 的依赖。原计划：`docs/architecture/modding.md` 的 I4 节和里程碑 2、5 按本篇改写（事件是 Modding 自己的类型、带类型属性的服务表、第一版服务清单、`Mod` 抽象类、不提供 `ctx.Harmony`、`harmony-targets.txt` 推迟、去掉 `[ModApi]`） | 本篇评审通过；可与 A1 同批 | `check.py` | S |
| I2 期间 | I2-2 把 `ResourceId` 等放进 Modding 时同步更新快照，升到 `0.2.0`；之后 I2、I3 每次碰 Modding 都按 A1 的规则升版本号 | I2 自己的顺序 | A1 的检查 | — |
| A3 `feat/modding-api-entry` | `Mod`、`ModContext`、`ModEvents`（订阅、`internal` 的 `Raise`、按模组隔离异常、快照遍历）、`IModEvent`、5 个公开事件、`LevelPhase`、`ModServices` 和两个服务接口、`InternalsVisibleTo`；Modding 的 EditMode 测试覆盖分发顺序、异常隔离、分发中途订阅和退订、`internal` 构造函数 | **H4d S**（`InternalsVisibleTo` 的目标程序集要存在）；I2-2（`ResourceId`）；**与 I5 C1 同批合并**（C1 等 I6） | EditMode；快照升到 `0.3.0`；本机检查 | S–M |
| A4 `feat/modding-event-bridge` | Game 的 `ModEventHook<T>`、`EventManager.Send<T>` 里的一句调用、`ModEventBridge` 的 5 个转换器、`LevelPhase` 的 24 值映射测试；服务就绪点 S 的调用；由 C1 的加载器在 `OnLoaded` 之后安装桥接器；JIT 测试档案入口和 `noop` 测试模组 | **namespace pass**、**H4d S**、I2-5e（零件事件带 ID）、I3 的 `LevelDefinition`（关卡 ID）、I5 L2（会话种类，含 `-rsReplaySession` 判为自动化）；与 C1 同批 | `compare_il.py`：只有 `EventManager.Send<T>`、`SingletonSpawner.Initialize` 里的一句调用和新类型有差异；回放入口（Editor 回放、`-rsReplaySession` 播放器）断言会话是自动化、没有加载模组，严格回放哈希与原版基线相同（Editor 和 IL2CPP 回放播放器）；PlayMode：测试模组订阅全部 5 个事件走一关，事件序列符合预期、原版处理函数先于模组运行、模组抛异常不影响原版和其他模组；JIT 测试档案（见"回放与模组"）：`noop` 已加载并收到事件，试点关卡哈希与同一播放器的原版会话相同 | M |
| A5 `feat/modding-services` | Game 侧 `ILocalization` 和 `ISettingsUi` 的实现、服务表的建立时机 | **H4d S**（设置面板移进 Game）；与 C1 同批 | EditMode：`Localization` 的结果与 `Localizer` 逐键相同；`capture.py --editor` 截图：模组的节出现在原有 6 节之后，原有 6 节不变；严格回放 | S–M |
| A6 冻结 1.0 | `ModdingApi.Version = "1.0.0"`，`harmony-targets.txt` 的发行基线（生成器和第一份在 H5 第 4d 步之后已有，见 [Game API 塑形](2026-12-11-game-api-shaping.md)） | 里程碑 10（公开开放模组） | 快照检查切到 1.x 规则 | S |

## 其他笔记的审计

- [可模组化架构](2026-11-29-modding-architecture.md)：部分重叠。它持有阶段 I 的方向，本篇细化 I4，并改动 `modding.md` 的四处：事件不是把原版类型搬进 Modding，而是 Modding 自己的类型；服务表用带类型的属性，而不是 `Get<T>`/`Replace<T>`；第一版服务清单；`[ModApi]` 和 `harmony-targets.txt` 的时间。两篇互链。
- [I5 模组加载器](2026-12-05-mod-loader.md)：部分重叠。本篇要求它改的下面七处已在 I5 L4 的 PR 里同步进那篇笔记：(1) 入口是抽象类 `Mod` 而不是 `IMod`；(2) `ModContext` 没有 `Harmony` 属性；(3) C1 的 `ctx.Storage` 改成 `ctx.DataDirectory`（同一个 `profiles/<档案>/modsave/<id>/` 目录，只给路径）；(4) `OnRegister`、`OnLoaded` 从"第一个场景之前"挪到服务就绪点 S，S 之前只加载程序集和校验类型，`OnRegister`/`OnLoaded` 抛异常按"到达主菜单之后的失败"处理（见"生命周期与服务就绪点"）；(5) 播放器的自动化判据加上 `-rsReplaySession`（`PhysicsReplay.cs:73-84` 的独立回放入口，`MacReplayBuild` 构建的播放器只带 `RS_PLAYER_REPLAY`），回放会话永远不加载模组；(6) L1 的兼容规则从"I4 冻结之前每次 API 变化都算不兼容"改成本篇的 0.x 规则：次版本号表示破坏性改动、修订号表示新增，`^0.3.0` 接受 `0.3.x`、拒绝 `0.4.0`；(7) `slice` 第 5 步的"一个服务替换"改成"一次服务查询加一个设置节"（第一版没有可替换的服务），并用 A4 的 `noop` 模组做 JIT 测试档案的对照。
- H4d 程序集拆分（#291，`docs/h4d-assembly-split` 分支，未合并）：相关。它把"`internal` 的取舍"留给 I4，本篇的回答是：Game 的 `internal` 不动，`InternalsVisibleTo` 只给 Desktop；Modding 对 Game、ModLoader 开放。依赖图不变。[Game API 塑形](2026-12-11-game-api-shaping.md)（H5 第 4 步）复核后维持这个回答：Game 保持 public，不在类型一级改 `internal`。
- [I2 资源 ID](2026-12-05-resource-ids.md)：相关。它的 I2-2 往 Modding 加类型，从 A1 起要同步更新快照、升版本号；I2-5e 是零件事件的前置。
- [H3e 存档 DTO](2026-12-05-save-dtos.md)：相关。这是 `IContraptionStorage` 不进第一版的理由之一（DTO 不进稳定 API）。
- [桌面脚本后端](2026-12-05-desktop-scripting-backend.md)：相关。A3–A5 的时间跟它走。
- [目录与 namespace](../../implemented/architecture/2026-12-04-folders-and-namespaces.md)：相关。它把 `internal` 推给 asmdef 和 Modding API；A4 在 pass 之后。
- `docs/plans/animation-and-text.md:40`：一致。动画播放的类型本来就属于 SemVer API，A1 把它们放进快照。

## Alternatives considered

- **把精选的原版事件类型搬进 `RiseAndSwine.Modding.Events`（`modding.md` 的写法）**：最强的理由是只有一套事件、不用转换，模组看到的就是游戏用的。否掉：载荷带 `LevelManager.GameState`（24 个内部状态）、`BasePart.PartType`/`PartTier`、`GameManager.GameState`，Modding 要么引用 Game（成环），要么把这些内部枚举一起冻进 API；字段是 public 可写的，9 个是引用类型；搬出 Game 后，`SimAttempt.cs:541` 的反射会悄悄漏记它们。
- **模组直接用 `EventManager.Connect` 订阅原版事件，不另设公开事件**：最强的理由是零新代码。否掉：模组的处理函数插在原版多播委托中间，一个异常就跳过排在后面的原版处理函数，`GameStateChanged` 后面就有管物理的订阅者；模组还要绑死在 Game 的类型上，变成没有承诺的那一层。
- **桥接器在启动时用 `EventManager.Connect` 订阅一次，不改 `EventManager.Send`**：最强的理由是 `EventManager` 一行都不用改。否掉：启动时订阅，桥接器排在所有场景物件之前，模组就先于原版处理函数运行，能在原版读取之前改掉状态；订阅时机变了，模组在多播委托里的位置也跟着变。`Send` 里的一句调用把顺序固定成"原版先、模组后"。
- **按类型查找的注册表 `ModServices.Get<T>()`/`Replace<T>()`（`modding.md`）**：最强的理由是加服务不用改 API 类型，模组之间也能互相提供服务。否掉：多出一条运行时"查不到"的路径，也看不出哪些服务能替换；模组之间直接引用程序集就够了；带类型的属性同样只需加成员（次版本号）。
- **按 `modding.md` 的清单开放 `IAudioService`、`IContraptionStorage`、`ILevelCatalog`、`IOnlineService`**：最强的理由是覆盖面大，I5 的 `slice` 能验证一次真正的替换。否掉：音频边界上有 `Random`（`AudioManager.cs:119,129`），替换会改物理；装置存储会把 H3e 的 XML DTO 冻进 API，也没有需求；关卡目录与 `Registry<T>` 重复；联机已经只读。机制先定好，等有了真实需求的服务再开放。
- **替换按"后者胜并警告"处理（`modding.md`）**：最强的理由是简单，与内容覆盖的规则一致。否掉：先加载的模组会悄悄失效；层层包装多不了几行代码，却能让两个模组叠加，整体替换的模组也照样能写。
- **允许任何时候替换服务（热替换）**：最强的理由是模组可以在游戏中途开关功能。否掉：原版调用方可能已经拿着旧引用，中途换实现会让同一关里前后行为不一致；I5 已经规定启用和停用在重启后生效。
- **入口用 `IMod` 接口（I5 草案）**：最强的理由是和 `IModEvent` 等标记接口风格一致，模组类可以继承别的基类。否掉：往接口加回调是破坏性改动。默认接口方法能避免这一点，但它在 Unity 的 IL2CPP 和 CoreCLR 播放器上的支持没有验证过；抽象基类加虚方法只是次版本号的变化。
- **`ctx.Harmony`（I5 草案）**：最强的理由是加载器能统一用模组 ID 给补丁命名，便于卸载和排查。否掉：Modding 要引用 `0Harmony`，可 Modding 要进所有 IL2CPP 播放器，而 `0Harmony` 只进 JIT 播放器。模组自己 `new Harmony(ctx.Id)` 就是一行。
- **用 Microsoft 的 PublicApiAnalyzers（`PublicAPI.Shipped.txt`）做快照**：最强的理由是现成、业界通用，编译时就报错。否掉：它只在 Unity 编译里运行，`tools/check.py` 和不装 Unity 的 CI 都跑不到；要多加一个分析器包；看不到序列化字段名，而那正是数据模组依赖的面；也不会对照基点检查版本号。
- **快照只看语法树（不建语义模型）**：最强的理由是不需要存根，和 namecheck 大部分检查一样。否掉：签名里的类型按源码写法记录，`using` 一变，同一个类型就成了另一行，或者不同的类型变成同一行；namecheck 已经为音频检查维护了同样的小存根。
- **`[Obsolete]`、基类和接口写进类型或成员的那一行（本篇最初的写法）**：最强的理由是一个符号一行，快照更短。否掉（A1 实现时改）：把成员标成过时、给类加一个接口，都会变成"删一行加一行"，比较器按删除判成破坏性改动；0.x 期间只是多升一次次版本号，1.0 之后就会逼出不必要的主版本号，而 SemVer 把弃用算作次版本号的变化。
- **`#if` 分支的公开面取并集，或者按构建分别出快照**：最强的理由是允许只在 Editor 里存在的 API。否掉：并集里的成员在播放器里不存在，模组照着快照编译能通过，运行时却找不到成员；按构建分快照要先定哪些构建算数。Modding 今天没有这种 API，`#if` 里只有私有的 Editor 清理钩子，所以先要求各分支相同，真有需要时再分。
- **把 `AnimationPlayback` 等移出 Modding，让 API 只剩模组框架**：最强的理由是 Modding 程序集的内容更纯。否掉：它们本来就被设计成 SemVer API（`docs/plans/animation-and-text.md:40`）；移动会改掉 124 个资源文件里 312 处 `RiseAndSwine.Modding::` 类标识，以及资源包里的脚本身份。
- **`[ModApi]` 标记 Game 里"尽量稳定"的成员（`modding.md`）**：最强的理由是给打补丁的人一个提示。否掉：没有检查的承诺等于没有；只有一个用户；里程碑 10 的 `harmony-targets.txt` 差异比标记更可靠。
- **事件、服务和入口类型现在就合进主线，用 EditMode 测试驱动**：最强的理由是能早点打磨 API 形状，A4 的钩子也能早点上严格回放。否掉：与 I5 "没有发行播放器能跑的代码不先写进主线"的结论一致；它们依赖的 H4d、I2-5e、I3 关卡 ID 也都还没落地。现在先做快照（A1），设计记在本篇里。

## Acceptance criteria

1. A1 合并后，`python3 -I tools/check.py` 会在以下情况报错：Modding 的公开面或序列化字段变了而快照没更新；版本号与快照首行不一致；对照合并基点，破坏性改动没有按 0.x 升次版本号、1.x 升主版本号，或者纯新增没有升版本号；版本号回退。`--self-test` 覆盖"版本与检查"里列出的每个破坏用例和不应报错的用例。
2. 快照只受 Modding 程序集的结构影响：namespace pass、Game 的任何改动、Modding 内部的文件移动都不改变它。
3. A4 合并后，原版会话、自动化会话（含 Editor 回放和 `-rsReplaySession` 回放播放器）、只有数据模组的会话里，`ModEventHook<T>.Raise` 全部是 `null`，服务就绪点的入口立即返回（PlayMode 冒烟和回放结果断言）；`compare_il.py` 只在 `EventManager.Send<T>`、`SingletonSpawner.Initialize` 的那一句调用和新类型上有差异；Editor 和 macOS IL2CPP 回放播放器的严格回放哈希与原版基线相同。
4. 有代码模组的会话里：原版处理函数先于模组运行；模组抛异常时，这个模组被停用，原版和其他模组照常运行。中立性的对照走 JIT 测试档案，不走回放入口：记录显示会话是档案、`noop` 已加载并收到了 `LevelLoaded` 和 `LevelPhaseChanged`，试点关卡的严格回放哈希与同一 JIT 播放器、同一后端的原版会话相同。回放入口（Editor 回放、`-rsReplaySession` 播放器）的记录始终显示自动化会话、没有加载模组。
5. `LevelPhase` 的映射测试覆盖全部 24 个 `LevelManager.GameState` 值；新增内部状态而没有映射时测试失败。
6. 每个 PR：`tools/check.py` 输出 `All checks passed.`；改 C# 的 PR 推送前 `compile-check.py` 输出 `no errors`。

## Risks

- **IL2CPP 代码生成**：`EventManager.Send<T>` 的 36 个泛型实例都会多一次静态字段读取，内联可能不同。arm64 上不会引入新的 FMA 收缩（同 H4d 的分析），最终以 IL2CPP 回放播放器的严格哈希为准。
- **物理回调里的模组代码**：`LevelPhaseChanged(Completed)` 在 `OnTriggerEnter` 里发出，模组在里面调 `Random` 会改变原版的随机序列。这是模组作者的选择，API 文档写明；验收第 4 条只证明"什么都不做的模组"是中立的。
- **`LevelPhase` 映射判断错**：模组会看到错误的阶段转移。缓解：A4 按代码逐个核实，24 值测试钉住；改映射属于破坏性改动，要升版本号。
- **存根与 Unity 的真实类型不一致**（例如存根里的 namespace 写错）：快照里会记成一个错误的完全限定名。缓解：签名类型解析不了就报错；存根只放 API 签名里出现的少数几个 Unity 类型，评审时对照 Unity 文档核对。
- **时间表**：A3–A5 跟着 I6（7.0 CoreCLR）走。后端或 Harmony 的结论如果改变模组的加载方式，入口类型可能要返工；它们还在 0.x，返工不违反承诺。
- **跨笔记改动**：I5 笔记已按"其他笔记的审计"里的 7 处同步（`IMod`、`ctx.Harmony`、`ctx.Storage`、`OnRegister` 的时机、`-rsReplaySession`、0.x 兼容规则、`slice` 第 5 步）。C1 的代码还没写；A3 与 C1 同批合并，同一批里统一，就不会出现按旧草案落地的加载代码。
- 回滚：A1 只加检查和一个类型，单独 revert 即可；A4 撤掉 `Send` 里的一句调用和桥接器，就回到今天的样子。

维护者已于 2026-12-08 确认，上文的推荐全部采纳：

1. 第一版代码模组 API = 5 个事件 + 2 个只能查询的服务，不提供可替换的服务；I5 `slice` 第 5 步相应改成"服务查询加设置节"（已同步进 I5 笔记）。第一版之后加什么、按什么顺序，见"明确不做"一节末尾。
2. A3–A5 与 I5 C1 同批合并（等 I6），不提前合进主线；现在只做 A1、A2。
3. 0.x 期间次版本号表示破坏性改动、修订号表示新增，`^0.x` 锁定次版本号；1.0 在里程碑 10 冻结。
4. 去掉 `[ModApi]` 和 API 变更日志文件，`harmony-targets.txt` 推迟到里程碑 10。
5. 入口用抽象类 `Mod`，不提供 `ctx.Harmony`（已同步进 I5 笔记）。
