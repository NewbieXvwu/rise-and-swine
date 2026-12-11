# Agent Note: EventManager 的订阅绑定属主，属主销毁后自动失效

Status: proposed

## Problem

`EventManager`（`Assets/Scripts/Game/Core/EventManager.cs`）是游戏唯一的强类型事件总线：每个事件类型一个静态多播委托 `EventTypeManager<T>.handler`，`Connect` 做 `+=`，`Disconnect` 做 `-=`，`Send` 先把委托读进局部变量再调用。由此得到今天的全部语义，模组桥接、回放记录和物理订阅者都依赖它：

- 处理函数按订阅顺序同步调用；一个处理函数抛异常，排在它后面的都不跑。
- `Send` 调用的是发送那一刻的快照：分发中途新订阅的处理函数下一次 `Send` 才收到，中途退订的处理函数本次仍会被调用。
- `Disconnect` 删掉的是调用列表里最后一个与参数相等（同一目标、同一方法）的项；没有就什么也不做。
- 每次进 Play 模式，`StaticState.ResetOnPlay` 把每个已初始化的 `handler` 清空（[静态状态](../../implemented/architecture/2026-12-07-static-state-without-domain-reload.md)）。

订阅的结束完全靠调用方记得配对 `Disconnect`，而且要保证那一行一定执行。漏掉的后果不是内存泄漏，是行为错误：已经死掉的对象继续回应后来的事件，而且排在后来者的前面。这一类已经出过三次，都是事后才发现：

- [#49](https://github.com/NewbieXvwu/rise-and-swine/pull/49)（[关卡拆除事件](../../implemented/bug-fix/2026-11-30-level-teardown-events.md)）：`LevelManager.OnDestroy` 里最后一次 `SetGameState(Undefined)` 的某个处理函数抛异常，后面的 `m_gameMode.CleanUp()` 没执行，`GameMode.Initialize` 订阅的 `UIEvent` 和 `Pig.PigOutOfBounds` 再也没退订。之后每个 `UIEvent.Play` 先交给旧关卡的游戏模式，它把 `GameStateChanged(Running)` 发给下一关的全部处理者；第 6 章夜间关因此无法开跑。修法是 `try/finally`，`LevelManager.cs:631-635` 的注释记下了原因。
- 同一次审计：`CakeRaceMode` 只在 `EndRace` 退订 `TimeBombExplodeEvent`，从暂停菜单退出比赛后，旧模式收到下一场的炸弹事件（`CakeRaceMode.cs:239-241` 的注释）；`MainMenu` 每进一次主菜单多挂一个 `PlayerChangedEvent` 处理者。

这三处都是读代码才找到的。没有检查能静态证明"`Awake` 里的 `Connect` 在所有退出路径上都有对应的 `Disconnect`"：退出路径有 `OnDestroy`、`OnDisable`、`CleanUp`，还有被异常跳过的情况。

调用点实测（`origin/main` `bd7ec065`，`rg` 文本计数，已确认没有命中注释）：

| 项 | 数量 |
|---|---|
| 事件类型（实现 `EventManager.Event`） | 36（28 个 struct） |
| `Send` | 142：Game 134，`Desktop/ScreenshotCapture.cs` 8 |
| `SendOnNextUpdate` / `SendCoroutine` 调用 | 2 / 1 |
| `Connect` | 107，73 个文件 |
| `Disconnect` | 109，72 个文件 |
| `Connect` 所在方法 | `Awake` 42、`OnEnable` 23、`Start` 18，其余 24（`Initialize` 4、`Begin` 3、`OnDataLoaded` 3……） |
| `Disconnect` 所在方法 | `OnDestroy` 64、`OnDisable` 24，其余 21（`CleanUp` 4、`End` 3……） |
| 在 Unity 类型（继承 `UnityEngine.Object`）里的 `Connect` | 95，65 个文件 |
| 在纯 C# 类型里的 `Connect` | 12：`GameMode` 2、`CakeRaceMode` 2、`RefreshLocalizer` 1、`WorldTextFontFallbacks`（静态类）1、`SimAttempt` 1、`BuildUiSampleTestSupport` 3、`WheelTraceTestSupport` 1、`PartEventTestSupport` 1 |
| 按目录的 `Connect`（处 / 文件） | Menus 30/18、Levels 17/13、Parts 10/5、Store 7/5、Construction 6/4、Ui 6/3、Rewards 5/4、TestSupport 5/3、CakeRace 4/3、Audio 4/2、Saves 3/3、Localization 3/3、Core 3/3、Replay、Presentation、Online、Cameras 各 1 |
| 同一文件里 `Connect` 与 `Disconnect` 数目不等 | `MusicManager` 2/0（`DontDestroyOnLoad`，进程内不销毁）、`CakeRaceMode` 2/3、`TimeBomb` 1/3、`AlienCraftingMachineConverter` 2/3（多出的是防御性退订） |

约束：只有一条总线，派发顺序就是订阅顺序，而这个顺序是行为（`GameStateChanged` 的订阅者里有 `LevelRigidbody`、`Bridge`、`WindArea`、`TimeBomb`、`PressureButton` 这些管物理的对象）。改动不能动派发顺序，不能动快照语义，不能给发送路径加 `UnityEngine.Random` 调用或新的 MonoBehaviour。

## Proposal

### API

`EventManager` 加一个 `Connect` 重载，其余公开成员不变：

```csharp
public static void Connect<T>(UnityEngine.Object owner, OnEvent<T> handler) where T : Event
```

- 订阅和普通 `Connect` 进**同一个**多播委托，占据普通 `Connect` 本来会占的那个位置。所以对仍然活着的属主，派发顺序、快照语义、异常中断语义与今天逐项相同。
- 属主被销毁（Unity 意义上 `owner == null`）之后，这个订阅不再被调用，并在下一次发送这个事件类型时从委托里删掉。
- `Disconnect(handler)` 签名不变，对带属主和不带属主的订阅都有效，规则仍是"删掉最后一个相等的项"。
- 不加 `Send` 的重载：`Assets/Tests/PlayModeSmoke/WorldTextLocaleTests.cs:17` 用 `GetMethod("Send")` 按名字取方法，多一个重载会变成 `AmbiguousMatchException`。仓库里没有按名字反射 `Connect` 或 `Disconnect` 的代码（`rg '"Connect"'` 为 0），加重载安全。

### 实现

属主订阅是一个私有包装对象的方法，放进同一个委托：

```csharp
private sealed class OwnedHandler<T> where T : Event
{
	private readonly UnityEngine.Object m_owner;
	private readonly OnEvent<T> m_handler;

	private bool m_connected = true;

	public void Invoke(T data)
	{
		if (m_owner == null)
		{
			// 属主已销毁：退订自己。Send 调的是快照，这里改静态字段不影响本次派发的其余处理者。
			// 嵌套的 Send 可能已经删过它，所以只删一次。
			if (m_connected)
			{
				Remove();
			}
			return;
		}
		m_handler(data);
	}

	public bool Wraps(Delegate handler) => m_handler.Equals(handler);

	public void Remove()
	{
		EventTypeManager<T>.handler -= Invoke;
		EventTypeManager<T>.OwnedCount--;
		m_connected = false;
	}
}
```

- `Connect(owner, handler)`：`owner == null`（真 null 或已销毁）时记一条 `Debug.LogError` 并且不订阅（CLAUDE.md："找不到"必须报错）；`handler` 是多播委托（`GetInvocationList().Length > 1`）时同样报错、不订阅：包装项只按它包着的那一个处理函数匹配，多播进了包装项就再也退订不掉。否则 `handler += new OwnedHandler<T>(owner, handler).Invoke`，并把 `EventTypeManager<T>.OwnedCount` 加一。
- `Send` 一行不改。不带属主的订阅仍是原来的委托，走原来的路径。
- `Disconnect(handler)`：这个事件类型的 `OwnedCount` 为 0 或参数为 null 时，直接执行原来那条 `handler -= 参数`，不读调用列表、不分配，与今天逐字节相同。否则从调用列表末尾往前找第一个匹配项：包装项比较 `Wraps(handler)`，普通项比较 `Equals(handler)`。找到的是包装项，就由它 `Remove()`（`-= Invoke` 删的正是这个独一无二的包装项，计数减一）；找到的是普通项或者什么也没找到，就照旧执行 `handler -= 参数`。包装对象各不相同，普通项按"最后一个相等"删，这正好就是找到的这一项。
- 多播参数：`-=` 把多播当作一段连续的项来删，包装项永远不可能是这段里的一项，所以普通项照旧按 `-=` 删；参数里若有一个处理函数是总线上某个包装项包着的，记一条 `Debug.LogError`（"单独退订它"），那个包装项留在总线上。没有属主订阅时不检查、不报错，结果与今天相同。今天 133 处 `Disconnect` 没有一处传多播（审查逐处核过）。
- Mono 的 `Delegate.Remove` 有个缺陷：从多播里删掉一段多播、只剩一项时（`[x, a, b] -= a + b`），它返回的仍是只装一项的多播，再删这一项就抛 `InvalidOperationException`（2026-12-11 用 Unity 6.7 自带的 Mono 写控制台小程序实测；全是普通项时也一样，这是今天就有的行为，普通 `-=` 不改）。包装项会在派发中自己 `Remove()`，在那里抛异常会截断后面的处理函数，所以 `Remove()` 先看总线是不是只剩它这一项，是就直接置 null，否则照旧 `-= Invoke`。合并队列第一次跑 `CombinedDelegatesNeverReachOwnedEntries` 时正是撞上这一点失败的。
- 分配：只有总线上有这个事件类型的属主订阅时，`Disconnect` 才调用 `GetInvocationList`（分配数组）。`Disconnect` 大多在 `OnDestroy`、`OnDisable` 和清理方法里调用，也有处理函数在派发中退订自己（`TimeBomb.cs:46,99`）；分配只影响 GC 时机，不调 `Random`，不改物理状态和执行顺序。
- 不另建登记表：包装项就在 `EventTypeManager<T>.handler` 里。新增的静态状态只有计数 `EventTypeManager<T>.OwnedCount`，在同一个 `StaticState.ResetOnPlay` 回调里与 `handler` 一起归零（`StaticStateResetTests` 的泛型槽位覆盖它）。计数只在 `Connect(owner, …)` 和 `Remove()` 里变，`m_connected` 保证一个包装项只减一次。
- 判活必须用 `UnityEngine.Object` 的 `==`，字段类型就是 `UnityEngine.Object`。不能用 `is null`、`?.`、`ReferenceEquals`：这些跳过 Unity 的已销毁检查（H3 风格检查已经拒绝这些写法）。对 MonoBehaviour 属主，`==` 只读托管侧的缓存指针，不进原生代码。

### 它怎么去掉"死关卡回应下一关的 UIEvent"这类 bug

`GameMode.Initialize(newLevelManager)` 改成 `Connect(newLevelManager, ReceiveUIEvent)`，`CakeRaceMode` 的两处同样以关卡的 `LevelManager` 为属主。即使 `CleanUp` 因为异常被跳过（#49 的情形），`LevelManager` 一销毁，旧游戏模式的处理函数就不再被调用；下一关发 `UIEvent.Play` 时，旧项在第一次被调用时发现属主已死，退订自己，不碰任何状态。`LevelManager.OnDestroy` 的 `try/finally` 保留：`CleanUp` 还做别的清理。

拆除过程本身不变：`LevelManager.OnDestroy` 里发出最后一次 `GameStateChanged(Undefined)` 时，`LevelManager` 还没销毁完，游戏模式照常收到它，和今天一样。

### 边界情况

| 情况 | 行为 | 与今天相比 |
|---|---|---|
| 属主用 `Destroy` 销毁（延迟到帧末） | 当帧剩下的派发里属主仍然活着，照常调用；销毁之后跳过并删除 | 属主在 `OnDestroy` 里退订的：相同。从不退订的：今天继续调用已销毁的对象，这正是要消除的 bug |
| 派发中途属主被 `DestroyImmediate` | 快照里排在后面的这一项发现属主已死，跳过 | **不同**：今天快照仍会调用它（`OnDestroy` 里的退订影响不到本次快照）。这是有意的改动。游戏代码里 `DestroyImmediate` 有 60 处、20 个文件（大半在 `TestSupport` 和烘焙加载）；每个迁移批次列出它的事件类型的处理函数能否走到 `DestroyImmediate`，走得到的那处单独审查 |
| 同一层级一起销毁，兄弟组件的 `OnDestroy` 发事件 | 属主组件的 `OnDestroy` 已经跑过、但对象还没释放时，属主还"活着"，处理函数照常被调用 | 所以**迁移时保留现有的 `Disconnect`**：它决定今天订阅在哪一刻结束，属主只是兜底。去掉某处 `OnDestroy` 里的退订，是另一项需要单独审查的行为改动，不在迁移批次里做 |
| 从未激活过的对象 | Unity 只对激活过的对象调用 `OnDestroy`；被外部方法（`Initialize`、`OnDataLoaded`……）订阅后从未激活就被销毁的对象，今天永远不会退订 | 属主一销毁就失效。属于要消除的那一类 |
| `DontDestroyOnLoad` 对象（`GameManager`、`AudioManager`、`MusicManager`、`GameProgress`、`PlayerProgress`……） | 进程内不销毁，属主订阅与普通订阅等价；退出 Play 模式时全部销毁，下次进 Play 由 `ResetOnPlay` 清空 | 相同。`Singleton` 的重复实例若在销毁前订阅过，属主订阅让它不再回应，今天它会继续回应 |
| 静态类和纯 C# 订阅者 | 有自然属主的写属主：`GameMode`/`CakeRaceMode` → 它的 `LevelManager`，`RefreshLocalizer` → 它包装的文本组件。没有属主的保留普通 `Connect` 并显式退订：`WorldTextFontFallbacks`（进程级）、`SimAttempt`（自己的退订表）、`TestSupport` | 相同 |
| 属主是组件还是 `GameObject` | 默认传 `this`（组件）。只销毁组件、不销毁物体时订阅随组件失效；要跟物体走就传 `gameObject` | — |
| 连接时属主已是假 null | 报错，不订阅 | **不同**：今天会订阅一个已死对象的处理函数。报错让这种情况第一次出现就被看见 |
| 分发中途对同一类型嵌套 `Send` | 内层读到的是当前委托；内层先遇到死项就把它删掉，外层快照里还留着的同一死项被调用时直接返回，不再删第二次 | 对活着的属主相同 |
| 多播委托 | `Connect(owner, a + b)` 报错、不订阅；`Disconnect(a + b)` 照旧删普通项，点名属主订阅时报错并留下它 | 不带属主的多播与今天相同；今天没有调用方传多播 |

`OnDestroy` 执行期间 `this == null` 是否为假、同一层级里先销毁的组件在兄弟组件的 `OnDestroy` 里是否已经是假 null，这两点决定上表第 1、3 行的细节。Unity 文档没有写清楚，B0 的 PlayMode 测试（`Assets/Tests/PlayModeSmoke/OwnedEventTests.cs` 的 `TeardownMatchesWhatTheOwnersAssume`，2026-12-10 在集成 Editor 上跑，Unity 6.7）实测结果：

| 实测项 | `Destroy`（帧末） | `DestroyImmediate` |
|---|---|---|
| 组件在自己的 `OnDestroy` 里 `this == null` | 假（活着） | 假（活着） |
| 同一物体的兄弟组件，它的 `OnDestroy` 已经跑过 | 活着 | 活着 |
| 同一物体的兄弟组件，它的 `OnDestroy` 还没跑 | 活着 | 活着 |
| 父物体与子物体的组件互看（已跑过 / 还没跑） | 活着 / 活着 | 活着 / 活着 |
| 属主在自己的 `OnDestroy` 里发事件，自己的属主订阅 | 收到 | 收到 |

也就是说，一个层级拆除期间，所有 `OnDestroy` 跑完之前，层级里的每个组件对 `==` 都还活着。上表第 1、3 行按预想成立：属主在自己的 `OnDestroy` 里发出的事件照常回到自己，兄弟组件 `OnDestroy` 里发出的事件也照常送到已经跑过 `OnDestroy` 的属主（所以迁移时保留 `Disconnect` 仍然必要）。测试把这些结论钉死，Unity 升级改变它们时测试失败。

### 迁移批次

1. **B0：API 和检查。** `EventManager` 的重载、`OwnedHandler<T>`、`Disconnect` 的新实现；PlayMode 测试（`OwnedEventTests`，检查本体在 `TestSupport/OwnedEventTestSupport.cs`，只发自己的探针事件）覆盖：带属主与不带属主交错时的顺序、快照（中途订阅、中途退订）、`Disconnect` 删最后一个相等项（同一处理函数普通订阅两次、属主订阅两次、属主与普通混排时删的是排在后面的那个）、退订不存在的处理函数、退订到空、处理函数在派发中退订自己（`TimeBomb` 的写法）、属主 `Destroy` 后当帧照常调用、下一帧跳过并删除、只销毁属主组件不销毁物体、派发中 `Destroy` 与 `DestroyImmediate`、`DontDestroyOnLoad` 属主在场景卸载后仍收到而场景里的属主不再收到、连接时 null 和已销毁属主都报错且不订阅、`Disconnect(null)`、嵌套 `Send` 时内层删掉外层快照仍持有的死项、多播委托（带属主连接被拒、普通项按 `-=` 删、点名属主订阅时报错并留下）、每个检查结束时 `OwnedCount` 归零、上一节实测的两点；namecheck 规则和基线（见下）。`ResetOnPlay` 不单独测：包装项就在 `handler` 里，清空 `handler` 就清掉了它们。

   B0 实际迁移的调用点：`GameMode`、`CakeRaceMode` 所在文件被在飞的 #415 改动，按"只改没有在飞 PR 的文件"推迟到它们空出来的批次，#49 的复现测试随它们一起做。B0 迁移的是这 6 处，每处都在 `Awake`/`Start`/`OnEnable`（或在 `Awake` 里构造）订阅、在同一对象的 `OnDestroy`/`OnDisable`（或 `OnDestroy` 里的 `Dispose`）退订，属主的寿命覆盖原来的订阅区间，行为不变：`RefreshLocalizer`、`SpriteLocalizer`、`MainMenu`、`DessertsCounter`、`TimeManager`、`PlayerLevelRequirement`。`RefreshLocalizer` 的属主是它包装的文本组件，这一处的"覆盖"是今天唯一使用者的性质，不是这个类本身的保证：唯一构造它的是 `DailyChallengeDialog.Awake`（文本是对话框的子物体 `TimeLeft/Text`），对话框在自己的 `OnDestroy` 里 `Dispose`，那时文本还活着（上面的实测：层级拆除期间所有 `OnDestroy` 跑完之前每个组件都还活着），所以订阅仍在 `Dispose` 这一刻结束。`PurchaseInfo` 虽然声明了 `m_offerTimeLocalizer` 并在 `OnDestroy` 里 `Dispose`，但从不给它赋值，那段代码是死的。以后的新使用者若先销毁文本、后 `Dispose`，订阅会比今天早结束，要单独审查。它们的事件（`LocalizationReloaded`、`PlayerChangedEvent`、`Dessert.DessertCollectedEvent`、`PlayerProgressEvent`）的处理函数都走不到 `DestroyImmediate`。

   B0 顺带发现一处真泄漏，留给 Store 批次单独审查：`ScrapButton` 声明了自己的私有 `OnDestroy`，Unity 只调用最派生类的那个，基类 `SoftCurrencyButton.OnDestroy` 里对 `PlayerChangedEvent` 的退订从不执行。给它加属主会改变行为（销毁后的按钮不再响应），不是机械迁移。

   按目录的批次留下三处单独定，结论都是加属主 `this`，`Disconnect` 不动：`MusicManager` 的两处（全场景只有 `SingletonSpawner` 生成一个，`DontDestroyOnLoad`，会话内不销毁；唯一的差别是会话结束拆除时 `GameStateChanged(Undefined)` 不再送到已销毁的它，那次调用什么也不做）；`TextMeshLocale.Init`（`RefreshTranslation` 也会调用它，从未激活就被销毁的文本没有 `OnDestroy`，下一次切换语言时它抛 `MissingReferenceException`，排在后面的文本不再翻译）；`WorkshopMenu` 领奖协程里的 `LevelUpEvent`（只有 `CollectReward` 退订；领奖期间从设置面板的调试菜单进 `CheatsPanel`，`EnableCheats` 的构建走得到，之后的升级让死菜单在常驻的资源栏上显示猪鼻币，再抛异常，`PlayerProgress.CheckLevelUp` 剩下的 `AddExperience(pendingExperience)` 和后面的处理者都被跳过）。后两处是有意的行为改动：旧行为只会抛异常，没有可达的玩法依赖它。`WorkshopMenu` 离开时没有释放 `BackgroundMask` 的那一层，原来要等下一次升级时死菜单的调用才顺手释放；加了属主之后这次调用没了，那一层会留在 `BackgroundMask` 的静态栈里直到重启，之后每个弹窗关掉都留着约八成黑的遮罩（审阅指出）。所以同一个 PR 里 `WorkshopMenu` 记下领奖遮罩是否还在（`m_rewardMaskShown`），`OnDestroy` 时还在就释放。
2. **B1 起：按目录分批**，每批只改一个子系统、只改没有其他在飞 PR 的文件，和 [H5 第 3 步](../../../../docs/plans/phase-h5.md)的其他工作按子系统交错。改法是机械的：Unity 类型里的 `EventManager.Connect(x)` 改成 `EventManager.Connect(this, x)`；`Disconnect` 不动，调用位置和先后不动（[H3g](2026-12-08-h3g-class-split.md) 定的规矩）。顺序建议：Ui、Menus → Rewards、Store、Online → CakeRace、Audio、Localization、Saves、Core → Levels → Parts、Construction。
3. **证明。** `compare_il.py` 的差异只在含被迁移调用的方法里（每处多一条加载属主的指令，调用的重载换成双参数版本），PR 列出这些方法；严格回放逐位相同；PlayMode 冒烟通过。规则：对活着的属主，包装项与原委托调用同一个方法、在同一个位置，所以物理订阅者看到的事件序列不变；严格回放用来兜底。

### 检查

namecheck 加风格规则 `event-owner`，进 `tools/namecheck/style-debt/` 的只减不增基线（与 `silent-lookup`、`magic-number` 同一套机制）：

- 报告：调用绑定到单参数 `EventManager.Connect<T>(OnEvent<T>)`，且所在类型（含其中的 lambda 和局部函数）继承 `UnityEngine.Object`。按语义模型判断继承关系，不看文件名或基类名字。B0 合入时的基线是 90 处、60 个文件（B0 迁移的 5 处 Unity 类型调用点已不在其中），随每个批次缩小，清零后改成硬错误。规则在 `tools/namecheck/EventOwners.cs`；调用无法绑定到唯一方法时，只要候选都是 `EventManager.Connect`，仍按实参个数判断，不跳过。
- 硬错误 `event-owner-null`：`Connect(owner, …)` 的属主参数是常量 null（`null`、`default`、它们的强制转换）。
- 不报告：纯 C# 类型和静态类里的单参数 `Connect`。它们是否有属主要看语义，规则判断不了；本篇上表把今天的 12 处逐一定了去向，新增的纯 C# 订阅由审查决定。

[事件拓扑文档](../../implemented/process/2026-12-10-event-topology-doc.md)（`docs/events.md`，H5 1b）的接收者表有一列"Owner"（属主的类型），摘要把随属主结束的订阅和真正没有退订的分开列，审查时一眼能看出哪些订阅还没有属主。每个迁移批次合并后重新生成页面（`python3 -I tools/check.py --write-events-doc`）。

### 与其他笔记的关系（审计）

- [H3g 拆大类](2026-12-08-h3g-class-split.md)：部分重叠，互链。那篇说"`EventManager` 不动"，指的是 H3g 拆类时不改它，并要求 `Send`/`Connect`/`Disconnect` 不换位置、不换先后；本篇遵守这一条（只加一个重载，调用点原地改写）。
- [I4 模组公开 API](2026-12-06-modding-public-api.md)：部分重叠，单向链接。那篇在 `Send<T>` 的 `handler(data)` 之后加 `ModEventHook<T>.Raise`，模组订阅走自己的 `Subscribe` 和 `IDisposable`；本篇不改 `Send`，两者互不影响。模组不使用 `EventManager.Connect`，本篇的重载不进稳定 API。
- [关卡拆除事件](../../implemented/bug-fix/2026-11-30-level-teardown-events.md)：本篇是那篇 bug 类别的结构性防线，互链。那篇否掉的"`Send` 里逐个 `try/catch`"本篇也不做。
- [静态状态逐个重置](../../implemented/architecture/2026-12-07-static-state-without-domain-reload.md)：包装项随 `handler` 一起清空，不新增静态状态；单向链接。
- 没有被本篇完全吸收或变得过时的笔记。

## Alternatives considered

- **全局总线加每关一条总线** — 最强的理由：关卡的订阅随关卡的总线一起消失，不用逐处写属主。否掉：订阅关卡事件的不只是关卡里的对象，`GameManager`（`UIEvent`）、`MusicManager`（`GameStateChanged`）、`AudioManager`（`GameTimePaused`、`LevelLoadedEvent`）、`GameProgress`（`LoadLevelEvent`）都是常驻对象。一个事件分到两条总线就要分两遍派发，关卡处理者和常驻处理者之间的先后就变了，而 `GameStateChanged` 的处理者里有管物理的对象。
- **把 `handler` 换成显式的订阅表（`List<Entry>` 加写时复制数组），在 `Send` 里统一判活** — 最强的理由：数据结构清楚，`Disconnect` 不用扫调用列表，也是放 I4 钩子的自然位置。否掉（至少现在）：36 个事件类型的 `Send` 和全部订阅者的调用路径 IL 全变，快照语义和"删最后一个相等项"要手工重写一遍并证明相同；包装方案让不带属主的路径保持原样，每个迁移批次只需证明自己改的那几处。全部调用点迁完之后如果还值得，再单独评估。
- **给属主挂一个隐藏组件，在它的 `OnDestroy` 里立即退订** — 最强的理由：退订是即时的，委托里不会留着死项。否掉：运行时给 65 个类的物体加组件，改变 `GetComponents<MonoBehaviour>()` 的结果、`LevelSceneSnapshot` 写出的组件列表（烘焙对照会失败）和回放的 `describe` 输出；同一物体上组件的 `OnDestroy` 先后没有保证，退订时刻反而不如今天确定；H3g 也定了不新增 MonoBehaviour。
- **弱引用或 `ConditionalWeakTable`** — 理由：不用改调用点。否掉：Unity 对象销毁后托管外壳只要还被引用就不会被回收，委托本身就引用着它，弱引用判断不了"已销毁"；回收时机还取决于 GC，不确定。
- **在 `Send` 里逐个处理函数 `try/catch`** — [关卡拆除事件](../../implemented/bug-fix/2026-11-30-level-teardown-events.md)已经否掉：它掩盖泄漏而不是消除泄漏，还改变所有事件的异常语义。
- **维持现状，靠审查保证配对** — 理由：零改动，#49 的 `try/finally` 已经修好那一处。否掉：同一类问题审计一次就找到三处，靠的是读代码；检查无法静态证明每条退出路径上都有退订。属主订阅把"什么时候结束"变成连接时就写下的一个参数，规则可以机械地检查它有没有写。

## Acceptance criteria

- B0：上面列出的测试全部通过（2026-12-10 在集成 Editor 上单独跑过 `OwnedEventTests`，3 个全过；之后为审阅补的 `CombinedDelegatesNeverReachOwnedEntries`、`Disconnect(null)` 和嵌套发送用例由合并队列的本地 Unity 检查跑；第一次跑时多播用例撞上上面的 Mono 缺陷，留下的一项又让下一个用例失败，所以测试类的 `[TearDown]` 现在清空探针事件的总线和计数、销毁剩下的属主，没失败的用例留下东西就判失败）；`compare_il.py` 对不带属主的 `Connect`、`Send`、`SendOnNextUpdate` 的 IL 相同（实测：`SendCoroutine` 只有编译器生成的状态机类名因方法序号从 `d__4` 变成 `d__6`，方法体相同），`Disconnect` 的变化在 PR 里说明，6 处迁移的方法各自只多一条 `ldarg` 并换成双参数重载；`OnDestroy` 期间判活的两点实测结论写回本篇的边界情况表；namecheck 规则的自测覆盖 MonoBehaviour、它的子类、ScriptableObject、Unity 类型里的 lambda、局部函数和静态字段初始化器、Unity 类型里嵌套的纯 C# 类型（不报）、纯 C# 和静态类型（不报）、绑定失败的调用（照报）、常量 null 属主（报错）；基线入账；PlayMode 冒烟、严格回放逐位相同（由合并队列的本地 Unity 检查跑）。
- 剩下三处的两项有意改动各有一个 PlayMode 测试钉住（都在冒烟程序集）：`TextMeshLocaleTests`（检查本体 `TestSupport/TextMeshLocaleTestSupport.cs`，不启动游戏，会话里没有 `Localizer` 时自己建一个再删掉）在未激活物体上 `RefreshTranslation`、不激活就销毁，然后发 `LocalizationReloaded`：不抛异常，排在它后面的处理函数照常收到，死项离开总线。`PlayModeSmokeTests.WorkshopLeftWithItsRewardUpLetsGoOfTheMaskAndTheLevelUp` 要启动游戏：`WorkshopMenu` 的 `Awake`、`OnDestroy` 和领奖协程要用到配置、资源栏、机器动画和场景里的转换器，单独搭一个菜单要替身的东西太多。它进车间，用仅限 Editor 的 `ShowRewardForTests` 跑真的领奖协程（不经过合成），等协程连上 `LevelUpEvent` 后回主菜单，再发一次 `LevelUpEvent`：遮罩栈里不再有菜单的那一层（仅限 Editor 的 `BackgroundMask.HeldByForTests`），不抛异常，后面的处理函数照常收到，死项离开总线。旧代码上两个测试都会失败（遮罩那一层要等到这次升级才释放，死菜单的处理函数抛异常）；还没在 Unity 里跑过，由合并队列的本地 Unity 检查跑。
- `GameMode`、`CakeRaceMode` 的批次：迁移后再加一个 PlayMode 测试复现 #49：跳过 `CleanUp` 销毁关卡，下一关的 `UIEvent.Play` 只被新游戏模式处理。
- 每个批次：IL 差异只在 PR 列出的方法；严格回放逐位相同；PlayMode 冒烟通过；基线缩小且不新增；`DestroyImmediate` 可达性的结论写在 PR 里。
- 完成：Unity 类型里的单参数 `Connect` 为 0，规则改为硬错误；本篇转 `implemented`。

## Risks

- **`OnDestroy` 期间的判活与预想不同。** 如果 Unity 在调用 `OnDestroy` 之前就让 `this == null` 成立，属主在自己的 `OnDestroy` 里发出的事件就不会再回到自己的处理函数，而今天会。B0 已实测，与预想相同（见边界情况表下的实测表）；`OwnedEventTests` 把结论钉死，以后哪次 Unity 升级改变了它，测试先失败，届时迁移只限于在 `OnDestroy` 之前就退订的调用点，或者整篇重审。
- **派发中 `DestroyImmediate` 的行为差异**是有意的，但可能有处理函数依赖"同一次派发里仍会被调用"。每批审查可达性；有疑问的调用点留到最后单独处理。
- **`Disconnect` 的语义被悄悄改变。** 新实现在没有属主订阅时就是原来那条 `-=`（由 `OwnedCount` 判断，不读调用列表）；测试覆盖重复订阅、退订不存在的处理函数、退订到空、`Disconnect(null)`、多播。
- **IL2CPP 代码生成。** `OwnedHandler<T>` 对 36 个事件类型各生成一份代码，值类型事件各自实例化；只影响代码体积，不影响浮点和执行顺序。最终以 macOS 回放播放器的严格哈希为准。
- **回退。** 每个批次只是在调用点加一个参数，可以单独回退；B0 的 API 在没有调用方时不改变任何行为。
