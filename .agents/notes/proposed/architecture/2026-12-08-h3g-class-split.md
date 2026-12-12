# Agent Note: H3g 拆大类、收拢全局状态

Status: proposed

## Problem

H3 把名字改成了统一风格，H3f 把文件放进了目录和 namespace，但几个核心类仍然读不下去，全局状态也散在三套机制里。`modding.md` 的目标是"模组作者能像读 Minecraft 那样读游戏代码"，而 Harmony 模组打补丁的对象正是这些类的方法；公开开放模组（`modding.md` 里程碑 10）时要发布 `harmony-targets.txt` 基线，此后每次挪方法都要留一个转发桩。拆类要么在那之前做完，要么就不做。

盘点（`origin/main` `0f5f860b`；Roslyn 语义模型，引用 Unity 6000.7.0b11 macOS IL2CPP 播放器的托管程序集，解析 `Assets/Scripts` 下 `Editor` 文件夹以外的全部代码；统计范围是 Game、Desktop、Messages、Modding、ModLoader，不含 `TestSupport`；TMPro 和 Input System 没有引用，涉及它们的表达式不参与计数，不影响下面的数字）：

| 类 | 行数 | 实例字段 | 静态字段 | 属性 | 方法（public） | Unity 消息 |
|---|---|---|---|---|---|---|
| `Contraption` | 2,508 | 37 | 0 | 15 | 113（94） | 2 |
| `LevelManager` | 1,930 | 97 | 0 | 80 | 43（27） | 7 |
| `ConstructionUI` | 1,458 | 59 | 0 | 5 | 61（29） | 6 |
| `PartListing` | 1,404 | 50 | 1 | 6 | 53（15） | 5 |
| `CheatsUtility` | 1,370 | 15 | 12 | 1 | 35（0） | 2 |
| `CakeRaceMenu` | 1,347 | 31 | 1 | 14 | 62（15） | 5 |
| `LevelComplete` | 1,325 | 43 | 0 | 1 | 50（12） | 5 |
| `CommonAudio` | 1,247 | 311 | 0 | 14 | 5（2） | 0 |
| `GameProgress` | 1,196 | 1 | 6 | 2 | 141（128） | 4 |
| `BasePart` | 1,182 | 44 | 3 | 12 | 66（57） | 6 |
| `WorkshopMenu` | 1,141 | 54 | 3 | 5 | 39（8） | 6 |
| `GameManager` | 1,046 | 22 | 0 | 21 | 62（54） | 4 |
| `IngameCamera` | 1,031 | 35 | 0 | 1 | 29（2） | 4 |

更大的文件还有 `ScreenshotCapture`（3,275，Desktop 的截图工具）、`SpineCompactSkeleton`（2,460，Spine 烘焙的运行时）、`PhysicsReplay`（1,989，回放测试的游戏侧）、`ObjectDeserializer`（1,109）；它们不是玩法类，见"不在范围内"。

全局状态有三套：

- **`Singleton<T>.Instance`**：27 个类继承 `Singleton<T>`（`Core/Singleton.cs`，第一次访问时 `FindAnyObjectByType<T>()` 并缓存，`SetAsPersistant` 在 `Awake` 里把自己写进缓存），25 个封闭类型共被访问 1,173 次。最多的是 `GameManager` 280 次 / 61 个文件、`AudioManager` 189 / 92、`GameConfigurationManager` 98 / 28、`BuildCustomizationLoader` 71 / 37、`DailyChallenge` 69 / 8、`GuiManager` 67 / 31、`TimeManager` 55 / 14、`Localizer` 46 / 24。另有 13 个类自己写了 `static Instance`（`SnoutButton` 32 次、`LootCrateGraphicSpawner` 24、`PlayerProgressBar` 21、`ResourceBar` 21、`AtlasMaterials` 20、`CoroutineRunner` 19、`LightManager` 9 等，共 168 次），时机各不相同：有的在 `Awake` 赋值、`OnDestroy` 清空，有的找不到就新建对象。`CoroutineRunner` 继承 `Singleton<CoroutineRunner>`，又用 `public new static CoroutineRunner Instance` 遮住了基类的 `Instance`（找不到就新建一个 GameObject），所以 `CoroutineRunner.Instance` 和 `Singleton<CoroutineRunner>.Instance` 是两个行为不同的属性。
- **`WPFMonoBehaviour` 的 7 个静态访问器**（`Core/WPFMonoBehaviour.cs:77-187`）：`levelManager` 317 次 / 62 个文件，`gameData` 310 / 100，`hudCamera` 86 / 31，`effectManager` 20 / 14，`mainCamera` 13 / 7，`ingameCamera` 13 / 5，`levelSelector` 7 / 1，共 766 次。91 个类直接继承 `WPFMonoBehaviour`，其中不少只是为了能不加限定地写 `levelManager`；不继承的类写成 `WPFMonoBehaviour.levelManager`。每个访问器都是"缓存是 Unity 意义上的 null 就重新找"：`levelManager` 在 `GameManager.IsInGame()` 为假时返回 `null` 且不缓存，`gameData` 取 `Singleton<GameManager>.Instance.gameData`，`hudCamera` 按 `HUDCamera` 标签找。缓存字段（`s_hudCamera` 等，`protected static`）还有绕过访问器的用法：`CakeRaceMenu.cs:586` 和 `LootCrateSlot.cs:243` 直接读 `WPFMonoBehaviour.s_hudCamera`，缓存为空时传 `null`，不触发查找；`PartSampleTestSupport.cs:904,962` 按类型和字段名用反射读写 `s_gameData` 注入测试数据；`WPFMonoBehaviour.ResetStatics`（`:314`）在每次进 Play 模式时清空这 7 个字段。这些名字不合 H3 的命名规范（`WPFMonoBehaviour.cs` 的风格基线里 `property-name` 7 条），H3 反正要动它们。
- **`EventManager`**：`Send` 126 处、`SendOnNextUpdate` 2 处、`Connect` 102 处、`Disconnect` 103 处。每个事件类型一个多播委托，处理函数按订阅顺序同步调用。`GameStateChanged` 有 20 个订阅者，其中 `LevelRigidbody`、`Bridge`、`WindArea`、`TimeBomb`、`PressureButton` 管物理（[I4 公开 API](2026-12-06-modding-public-api.md)）。

物理代码读哪些全局：以 `FixedUpdate`、`OnCollision*`、`OnTrigger*`、`OnJointBreak` 为根（46 个文件里 74 个方法），沿调用图取传递闭包（虚方法算到全部重写，是上界），可达 1,393 个方法。其中读 `gameData` 的 52 个，调 `AudioManager` 的 50 个，调 `GameProgress` 静态成员的 40 个，读 `levelManager` 的 22 个，直接调 `UnityEngine.Random` 的 19 个，读 `GameManager` 的 14 个，读 `effectManager` 的 13 个；可达的 `EventManager.Send` 有 `ObjectiveAchieved`、`GameStateChanged`、`PressureButtonPressed`/`Released`、`TimeBombExplodeEvent`、`BirdWakeUpEvent` 等 12 种。根方法里直接读的：`BasePart.OnCollisionEnter` 读 `effectManager`、`gameData`；`CloudCollider.OnTriggerEnter` 读 `AudioManager`、`effectManager`、`gameData`、`levelManager`；`GrapplingHook.FixedUpdate`、`Umbrella.FixedUpdate` 读 `AudioManager`、`gameData`；`Bird.FixedUpdate`、`SuperMagnet.FixedUpdate`、`Goal.OnTriggerEnter`、`OneTimeCollectable.OnTriggerEnter` 读 `levelManager`；`Rocket.FixedUpdate` 调 `Random`。`AudioManager.SpawnOneShotEffect` 的两个数组重载在通过重复播放检查（`CheckRepeatLimit`）之后用 `Random.Range` 挑音效（`AudioManager.cs:134,144`），所以碰撞回调里每一次通过检查的音效播放都在全局随机序列上。

调用图只看得到同步调用，看不到经事件和跨帧状态传下去的物理效果：`PressureButton` 在触发器回调里 `Send(PressureButtonPressed)`（`PressureButton.cs:99`），`ActivatedHingeDoor.OnPressurePlatePress` 只改 `m_rotationState`（`ActivatedHingeDoor.cs:47`），门的力矩在下一次 `FixedUpdate` 才施加。所以"物理回调可达"只是下界，不能用来判定一处改动与物理无关。

拆类在这个项目里的特殊约束（"代码看着能拆"不等于"能拆"）：

- **运行中的装置是原型的 `Instantiate` 副本。** `BaseGameMode.cs:349`、`CakeRaceMode.cs:418` 用 `ContraptionProto.Clone()`（`Contraption.cs:2103`，即 `Instantiate(gameObject)`）得到 `ContraptionRunning`。Unity 只复制序列化字段：`Contraption` 的 4 个 public 字段（`m_cameraTarget`、`m_pig`、`m_enginesAmount`、`m_jointDetached`）和 4 个 `[SerializeField]`（胶水、超级磁铁、涡轮、夜视）从搭建带到运行，其余私有字段由字段初始化器重建。把一个序列化字段搬进辅助对象，或让辅助类可序列化，就改变了运行装置继承的状态。零件 prefab 同理。
- **字段名是数据。** 关卡数据（`ObjectDeserializer` 和烘焙关卡的 prefab 覆盖）按名字给 `LevelManager`、零件和关卡物件的字段赋值，`LevelManager.prefab` 和零件 prefab 的 YAML 也按名字存；字段一旦离开原来的类型，赋值就静默落空（namecheck 第 1、6 项会拦下）。`MethodCaller`、`PullButton.methodToCall`、动画事件按名字在组件上找方法，这些方法也不能离开原组件。
- **顺序就是行为。** `Contraption.StartContraption` 恰好调一次 `Random.Range(0, int.MaxValue)` 给 `GameplayRandom` 取种子（`Contraption.cs:588-595`），`m_parts` 的顺序是 `GetComponentsInChildren` 的顺序，也就是物理对象的处理顺序；`Contraption.Update` 在断开关节时依次 `FindConnectedComponents` → `InitializeEngines` → `CountActiveParts` → `FindComponentsConnectedByRope`，然后处理触摸并 `Send(UserInputEvent)`。事件的处理顺序等于订阅顺序，把一次 `Connect` 从 `OnEnable` 挪到构造辅助对象的时刻，就可能改变 `GameStateChanged` 处理函数的先后。
- **新的 MonoBehaviour 有自己的 `Update`。** 拆出的组件按 Unity 的组件更新顺序被调用，`Awake`/`OnEnable` 的时机也随之改变。
- **静态访问器的首次访问时机可观察。** `Singleton<T>.Instance` 和 WPF 访问器在第一次访问时才查找并缓存；同一场景里有两个候选对象、或对象正在销毁时，早一点访问拿到的可能是另一个对象。辅助对象如果在构造时把 `levelManager` 存成字段，重载关卡后就拿着已销毁的旧对象。

## Proposal

### 结论

- **大类先按 `partial` 拆文件，再看要不要真的拆出类型。** 主文件（与类同名、`.meta` 不动的 `Contraption.cs`）保留类的声明和全部会产生字段的成员：字段、自动属性（编译器生成的后备字段跟着属性走）、字段式事件，按原顺序不动；嵌套类型也留在主文件（Unity 的 MonoScript 表按文件记录类型，嵌套类型也在其中，挪动会同时改掉旧文件和新文件的行）。只有方法、有方法体的属性和索引器、有访问器的事件移到同目录的 `Contraption.Grid.cs` 这类文件。编译结果只差这些成员在元数据里的顺序，用 IL 证明。仓库里已有先例：`Modding/AnimationPlayback.cs` + `AnimationPlayback.Playables.cs`。
- **拆出新类型只做纯 C# 类，不新增 MonoBehaviour**，由原组件持有、在原来调用的位置调用。辅助类只能接管原本就不序列化的私有状态，不能是 `[Serializable]`；读全局状态时每次都经访问器读，不缓存结果；不订阅事件（订阅留在原组件原来的位置）。这类切片证明不了 IL 相同，以严格回放逐位相同为准。
- **`Singleton<T>` 机制不变，只改写法**：`Singleton<GameManager>.Instance` 改写成 `GameManager.Instance`。C# 允许经派生类名访问基类的静态成员，编译器发出的仍是 `Singleton<GameManager>::get_Instance()`，IL 逐字节相同。改写只在两个条件都成立时做：类型实参是具体的命名类型（类型参数写成 `T.Instance` 是 CS0704），而且 `T.Instance` 在该处绑定到的正是 `Singleton<T>.Instance` 这个成员。`CoroutineRunner` 用 `new static` 遮住了 `Instance`，`CoroutineRunner.Instance` 调的是它自己的属性，所以 `Singleton<CoroutineRunner>.Instance` 的写法（今天没有）一律不改写；它的调用点本来就写成 `CoroutineRunner.Instance`。改写工具逐处做绑定检查，不满足就保留原写法。
- **WPF 的静态访问器搬出基类**：六个场景对象的访问器搬进 `RiseAndSwine.Core` 的静态类 `SceneObjects`（`SceneObjects.LevelManager`、`.IngameCamera`、`.HudCamera`、`.MainCamera`、`.EffectManager`、`.LevelSelector`），`gameData` 搬成 `GameData.Current`。方法体、缓存字段和"Unity null 就重新找"的语义原样搬。直接读缓存字段的两处（`CakeRaceMenu.cs:586`、`LootCrateSlot.cs:243`）改成读搬过去的字段（`SceneObjects` 里设为 `internal`），不改成读属性：属性在缓存为空时会去查找，改变对话框拿到相机的时刻。`PartSampleTestSupport` 按名字反射的 `s_gameData` 在同一提交里改成新类型和新字段名，找不到时照旧报错。`ScreenToZ0` 跟着两个相机访问器走，`FindSceneObjectOfType` 搬成 `SceneObjects.FindFirst`；`ClipAgainstViewport` 没有任何调用，直接删掉；`GetNumberOfHighestBit` 是不碰全局状态的纯位运算，留在原处（搬走会把它的 `magic-number` 债带进新文件）。`WPFMonoBehaviour.ResetStatics` 删掉，`SceneObjects` 和 `GameData` 各有自己的重置方法，恰好清空搬过去的字段。`WPFMonoBehaviour` 只剩组件缓存（`CachedRigidbody` 等）、`GetActiveComponents`/`GetComponentsOnlyInChildren` 和 `GetNumberOfHighestBit`，不再有静态状态。按生命周期分两处，是因为 `gameData` 在进程里只有一个，而另外六个随场景换。
- **`EventManager` 不动。** 它已经是一处收拢的强类型机制，模组桥接由 [I4](2026-12-06-modding-public-api.md) 加在 `Send<T>` 里。H3g 只给拆类定规矩：`Send`、`Connect`、`Disconnect` 的调用不换位置、不换先后。H3g 之后的订阅属主见 [属主订阅](2026-12-10-owner-scoped-event-subscriptions.md)，它只加一个 `Connect` 重载，也遵守这条规矩。
- **`GameProgress` 归 [H3e](2026-12-05-save-dtos.md)。** 它的 141 个方法几乎全是存档键的读写，H3e 正在把键迁进目录；H3g 在 H3e 收尾前不碰它。

### 三种切片和各自的证明

| 切片 | 改什么 | 证明 |
|---|---|---|
| P：`partial` 拆文件 | 方法、属性、事件、嵌套类型原样移到同目录的新 `partial` 文件，带新的随机 GUID `.meta`；字段不动 | `compare_il.py`（Editor 加 `--player-dag` 的 macOS、iOS IL2CPP 配置）在新的 `--partial-split` 模式下相同。这个模式接受的差异只有三种：每个类型里方法、属性、事件的元数据顺序（按签名比较集合）；编译器生成的名字里的序号（已有的 `--generated-names` 规范化）；Unity 生成的 MonoScript 表多出"新文件 → 主文件的顶层类型"的行，且只是这一个类型、不含嵌套类型；Editor 构建里，Unity 给声明在多个文件里的类型的每一行 MonoScript 记录都置标志 `0x01000000`（今天只有 `AnimationPlayback`，其余 864 行都是 0；播放器构建没有这张表），证明要求被拆类型的所有行都带这个标志。其余一律拒绝：字段（含后备字段）的顺序或集合、嵌套类型的顺序或所在文件、MonoScript 表里已有的行、方法体；`LevelManager` 的切片另外要求整关重烘焙逐字节不变；本机检查（严格回放、PlayMode 冒烟）照常 |
| M：机械改写全局访问 | G1 单例写法、G2 WPF 访问器搬家，各一个机械提交，单独执行，不与其他源码工作并行 | G1：`compare_il.py` 逐字节相同。G2 用 `compare_il.py --member-moves` 的 `statics` 计划逐条比较静态成员和调用方的 IL。旧成员名字符串按大小写精确匹配，因为忽略大小写会把 Unity 标签 `MainCamera` 当成属性 `mainCamera`。工具在所有程序集里拒绝带 `IgnoreCase` 或标志值不明的反射查找和枚举（`Type`、`TypeInfo`、`IReflect`、`TypeDelegator`、`RuntimeReflectionExtensions`）。枚举时追踪接收类型，`castclass`/`isinst` 和 `GetTypeInfo` 不丢令牌，拒绝原类型、原类型的派生类、目标类型及其派生类的类型令牌；类型参数令牌 `typeof(T)` 当作可能是原类型，静态枚举一律拒绝。其他接收者只在枚举静态成员且指定 `FlattenHierarchy` 或静态类型可接收原类型时拒绝，因为只查实例成员的调用读不到搬走的静态成员。`System.Type` 类型的参数、字段、`Type.GetType`/`Assembly.GetType` 的结果和 `TypeInfo.AsType()` 不在一次跳转的边界内，按间接反射另行审查。工具还拒绝指向搬迁方法的委托，因为调用方能读取 `Method.DeclaringType`。拆分重置方法和删方法也查反射。严格回放、PlayMode 冒烟 |
| X：拆出类型 | 把一组内聚的私有状态和方法移进新的纯 C# 类 | `compare_il.py` 的差异只出现在 PR 列出的类型里；严格回放在 Editor 逐位相同（`local-unity-check.sh`）；每个 X 切片都跑一次 `macos-release.yml` 的 `strict_replay=true`（不按调用图挑选，见 Problem 里的事件例子），每个后端的玩家结果逐行与合并基点上同一后端的结果比较，哈希、步数、结果全部相同；只看"Editor 对已存基线、玩家对 Editor"不够（`compare_macos_players.py:239` 起的表就是这样比的），玩家对 Editor 本来就有差异时，新增的差异会被淹没；回放覆盖不到的路径（手动搭建、自动搭建、菜单）跑对应的 PlayMode 冒烟或 `TestSupport` 场景，渲染路径有变时做截图对比 |

统计层不用：H3g 不换引擎、不换后端，严格回放的哈希一位不同就是回归；统计层只在有意改行为或换后端时用（[物理回放的两层](../../implemented/testing/2026-11-29-physics-replay-tests.md)）。X 切片如果做不到逐位相同，它就不是 H3g，而是行为改动，另写笔记。

### 先后与 PR

每个 PR 约 1,500 行以内。`partial` 切片的移动按"删一行加一行"算，改动行数约是移动行数的两倍：`Contraption` 不算增强件，要移的四组已有约 1,657 行（约 3,314 行改动），所以分三个 P 切片，每个约 1,100–1,400 行改动。同一文件同时只有一个 PR 在飞：H3 的成员改名批次、I2 的调用点迁移（`Contraption` 是 I2-5b）、H3e 的键迁移和 H3g 的切片按文件串行；P 切片开工前按当时的 `main` 重新列成员清单，I2-5b 合并后的 `Contraption` 尤其要重列。H4d 程序集拆分若先合并，IL 证明用拆分后的编译输入（[程序集拆分](2026-12-05-assembly-split.md)的 T2：两边各用自己的快照）。

| PR | 内容 | 依赖 |
|---|---|---|
| H3g-T `ci/partial-split-proof` | SourceProof 的 `il --partial-split` 和 `--member-moves`；`tools/format` 加一个按成员名把声明原样移进新 `partial` 文件的 Roslyn 工具（拒绝字段、自动属性、字段式事件、嵌套类型，拒绝跨目录，拒绝移动主文件或改它的 `.meta`，生成新文件的 `.meta`）；按文件记账的棘轮（`style-debt/`、`known-part-type-uses.txt`）允许在同一 `partial` 类型的文件之间转移额度，总数不增。`--member-moves` 支持 X 的实例辅助对象和 G2 的静态字段、属性、方法。静态初始化时机可见，工具只接受触发字段一起搬走且按原顺序写入字面量的初始化器。计划格式见 `tools/format/README.md` 的 “Moving static members” 和 “Moving members into helpers” | 无 |
| H3g-1 `refactor/singleton-instance-spelling` | `Singleton<T>.Instance`、`Singleton<T>.IsInstantiated()` 改成 `T.…`（1,173 + 91 处中满足上面两个条件的）；namecheck 加一条规则：类型实参是具体类型、经 `Singleton<T>` 写法访问、而 `T.Instance` 绑定到同一成员的，报错 | H3g-T 不需要；全仓机械改写，单独跑 |
| H3g-2 `refactor/scene-objects` | `SceneObjects`、`GameData.Current`；766 处属性调用改写，2 处直接读字段改成读新字段，先单独提交源码修改，把 `PartSampleTestSupport` 的反射改成直接访问，其他同名字符串改用未搬迁且名字不同的符号做 `nameof`，同名参数改名；`ResetStatics` 拆到两个新类型各自的重置方法（[静态状态](../../implemented/architecture/2026-12-07-static-state-without-domain-reload.md)要求每个类型自己重置）；全仓搜旧成员名的字符串（namecheck 的 `ReflectionSites` 和文本搜索）必须为 0；`wpf` 风格基线里的 `property-name` 随之清掉 | H3g-T；全仓机械改写，单独跑 |
| H3g-3a/b/c `Contraption` P | 主文件留字段、自动属性、嵌套类型和生命周期（`Awake`、`StartContraption`、`StopContraption`、`Update`、`Clone`）。3a：`Contraption.Parts.cs`（计数、查找、零件状态查询，约 `:167-587`，421 行；其中 `:586` 的自动属性 `GameplayRandom` 留在主文件）和 `Contraption.Boosts.cs`（胶水、涡轮、磁铁、夜视的属性和方法，约 160 行）；3b：`Contraption.Power.cs`（激活、动力、引擎、齿轮箱，约 `:870-1154`，285 行）和 `Contraption.Connections.cs`（连通分量、绳子、关节表，约 `:1155-1477`、`:2197-2272`，399 行）；3c：`Contraption.Grid.cs`（网格编辑、自动对齐、翻转、校验，约 `:1478-1942`、`:2110-2196`，552 行）。行号以开工时重列的清单为准 | H3g-T |
| H3g-ConstructionUI P | `ConstructionUI.Dragging.cs`（选中和拖动零件、删除修饰键、定制零件列表的回调，其中 `HandleDragging` 一个方法约 220 行）、`ConstructionUI.Grid.cs`（把零件放进网格格子、清掉碰撞的零件、格子坐标换算、移动整个装置的四个按钮）；主文件留字段、属性、生命周期、零件描述与解锁、HUD 定位、UI 事件、道具开关和音效。叠在 #415（I2-5f，含 #384）上：这两个 PR 在这个文件里只把零件枚举换成资源 ID | H3g-T |
| H3g-5 `LevelManager` P | 第一片 `LevelManager.Properties.cs`（其余有方法体的属性）和 `LevelManager.Building.cs`（网格、建造区、零件计数）；第二片 `LevelManager.AutoBuild.cs`（自动搭建的启动和状态更新；`SetAutoBuildOrder` 按 `LegacyPartType.Pig` 排序，留在主文件）、`LevelManager.Desserts.cs`（甜点收集与摆放）、`LevelManager.Preview.cs`（`Update` 分派出去的其余状态更新；`Update` 本身留在主文件，H4 已定下指针事件和模式更新排最后），两片分开做以免一个 PR 超过约 1,500 行改动；主文件留全部字段、自动属性（如 `GameModeIndex`，`LevelManager.cs:49`）、`ResetStatics`/`StateStored` 等带 `#if UNITY_EDITOR` 的成员、Unity 消息和生命周期 | H3g-T |
| H3g-CakeRaceMenu P | `CakeRaceMenu.Weeks.cs`（赛季周、每周赛道、剩余天数）、`CakeRaceMenu.Rewards.cs`（奖杯、本地胜场、赛季结算与奖励）；第二片 `CakeRaceMenu.Race.cs`（开赛和回放一组：`StartRace`、`FindOpponent`、`OnReplayFetched`、`LoadOfflineReplay`、`LoadDefaultReplay`、`LoadCakeRaceLevel` 等，分开做以免一个 PR 超过约 1,500 行改动）；主文件留字段、静态开关、生命周期、联网与界面 | H3g-T |
| H3g-6 `BasePart` P | `BasePart.Connections.cs`（方向、旋转、连接判断：`IsFlipped`/`SetFlipped`、`ConvertDirection`/`IsDirection`/`InverseDirection`/`Rotate`/`RotateWithEightDirections`/`RotationTo`、`GetJointConnectionDirection`/`GetCustomJointConnectionDirection`/`GlobalJointConnectionDirection`、`CanConnectTo`/`CanCustomConnectTo`、`GetRotationAngle`/`RotateClockwise`/`GetDirectionVector`）、`BasePart.Effects.cs`（碰撞音效、碎裂效果、闪光：`PlayCollisionAudio`、`PlayBreakAudio`、`HandleJointBreak`、`AddShineEffect`、`SpawnSlidingSound`）；主文件留全部字段、自动属性、嵌套枚举（`JointType`、`PartTier`、`AutoAlignType`、`Direction`、`GridRotation`、`JointConnectionType`、`JointConnectionDirection`、`JointConnectionStrength`）、顶层 `LegacyPartType`、Unity 消息和全部虚方法（`EffectDirection`、`AutoAlignRotation`、`GetJointConnectionStrength`、`SetRotation`、`UpdateSoundEffect`、`OnJointBreak`、`OnBreak` 等；`UpdateSoundEffect` 虽属音效，因为是虚方法也留在主文件）。`BasePart` 不做 X：它有 29 个直接子类，除 `Empty` 外都重写了虚方法，这个虚方法面就是 Harmony 和子类的约定 | H3g-T |
| H3g-7 起 X（按需） | 候选：`Contraption` 的连通分量搜索（`m_connectedComponents`、`m_componentsConnectedByRope`、`m_connectionSearchState` 及其方法，都是私有、不序列化的状态）拆成 `ContraptionConnectivity`（已由 [Contraption 拆成三个自有对象](2026-12-11-contraption-composition.md) 接管并扩成网格、动力、关节三个对象）；`LevelManager` 的自动搭建拆成 `AutoBuilder`。每个候选在对应 P 切片合并后重新评估：拆完文件已经好读的，不再拆类型 | 对应的 P |
| 之后（按需） | `ConstructionUI`、`PartListing`、`WorkshopMenu`、`CakeRaceMenu`、`LevelComplete`、`GameManager` 的 P 切片。都是界面或流程代码，P 的 IL 证明足够，可交给其他代理 | H3g-T |
| H3g-LootWheel P | `LootWheel.Rewards.cs`（选奖、发奖、奖励动画、统计事件）、`LootWheel.Display.cs`（奖励图、价格、星星、勾、排序层）；主文件留字段、嵌套类型 `WheelSlot`/`WheelSlotType`、生命周期和转盘流程（`Initialize`、`Spin`、`OnSpinEnd`、`CalculateSpinPrice`）。纯界面代码，当时没有开着的 PR 改它，计划里其他类都被占着 | H3g-T |
| H3g-IngameCamera P | `IngameCamera.Input.cs`（输入、平移、缩放意图、按键）、`IngameCamera.Position.cs`（各模式的相机位置、自动缩放、跟随、预览、边界）；主文件留字段、嵌套类型、生命周期和预览过渡。它在相机渲染路径上，但 P 切片的 IL 与拆分前相同（只差成员顺序），渲染结果不可能变，所以不做截图对比；截图留给会改 IL 的 X 切片 | H3g-T |
| H3g-GuiManager P | `GuiManager.Input.cs`（指针、鼠标、触摸、双击、焦点与抓取）、`GuiManager.Layers.cs`（HUD 层、相机 Z、窗口尺寸、全屏）；主文件留字段、嵌套类型 `Pointer`/`FocusData`、静态的指针查询、生命周期和 `RayCast` 一组（它前面有 `#if UNITY_EDITOR` 分支，`SplitPartial` 不搬带预处理指令的成员）。当时没有开着的 PR 改它；更大的 `LevelLoader` 空着但没选：I3 删掉二进制关卡路径时它会大改，先拆没有意义 | H3g-T |
| H3g-LevelComplete P | `LevelComplete.Stars.cs`（星星与动画：星效、星空面板、背景与控制面板滑入、孤猪、三星印章、镜头抖动、经验粒子、甜点按钮和 `Play`/`PlayLoop` 助手）、`LevelComplete.Rewards.cs`（奖励与解锁：竞速零件、奖励展示、首次通关、下一关按钮、各解锁动画和 `ResumeAnimations`）；主文件留字段、嵌套枚举 `CoinsCollected`/`NextButtonState`、自动属性、生命周期、按键与 `OpenObjectiveTutorial`、`Load*` 入口和统计桩。`LoadRaceLevel` 一段归 I3 删二进制关卡路径（#532）去改，所以 `Load*` 都留在主文件 | H3g-T |
| H3g-PartListing P | `PartListing.Entries.cs`（零件条目的装载与计数、选中图标、图标生成与重排：`FillPartData`、`CanListPartType`、`CreateSelectionIcons`、`CreateGUI`、`CreatePartIcons`、`RepositionIcons` 等）、`PartListing.Scrolling.cs`（左右边界、指针拖动、滚轮与双指滚动、吸附和相对位置：`MoveLimit`/`RightLimit`/`LeftLimit`、`HandleScrollInput`、`Move`、`GetTargetPosition` 等）；主文件留全部字段、嵌套类型 `PartData`、生命周期和 `Update`，以及解析旧版 `LegacyPartType` 的 `ReadPartOrder`（`known-part-type-uses.txt` 的固定边界把它钉在主文件）。当时没有开着的 PR 改 `PartListing.cs`（#579 只改 `PartListingScrollbar.cs`） | H3g-T |
| H3g-GameManager P | `GameManager.LevelFlow.cs`（打开和关闭关卡集、`Load*` 关卡与过场切换、当前关卡查找）、`GameManager.Progress.cs`（星星数、分页与解锁、下一关和过场判断、赛道关卡查询）；主文件留字段、嵌套枚举 `GameState`/`EpisodeType`、有方法体的状态属性、Unity 消息、事件订阅和 `LoadNextLevel`/`LoadRaceLevelFromLevelCompleteMenu`（它们在关卡切换里发送 `EventManager` 事件）、`LoadSandboxLevel`（它的 `UndefinedSandboxFile` 占位值经 `SetCurrentLevelName` 进入 `CurrentSceneName`，namecheck 按文件收集这些存档键，挪走会让 `expected/gameprogress.txt` 变小）、状态写入方法和 `InitializeTestLevelState` | H3g-T |
| H3g-WorkshopMenu P | `WorkshopMenu.Crafting.cs`（废料与制作流程：废料标签与箭头、拉动链条、投入、螺母动画、移除与重置、按废料判断档位、制作零件和奖励展示）、`WorkshopMenu.Animation.cs`（机器动画与声音：Spine 动画切换、动画开始/结束/事件、空闲音效、液罐和异形零件剪影）；主文件留字段、嵌套枚举 `CraftingMachineAction` 和结构 `CraftingMachineEvent`、有方法体的属性、生命周期、订阅、UI 导航、`WaitForReward`/`OnPlayerLevelUp`/`CollectReward`（`EventManager` 的 `Connect`/`Disconnect` 按生命周期留在主文件）、`ShowGetMoreScrapDialog`（开工时开着的 #600 在改它，避开冲突）和 `#if UNITY_EDITOR` 的 `ShowRewardForTests` | H3g-T |

谁来做：H3g-T、H3g-1、H3g-2 和全部 X 切片由 Claude 做或批准，跨提供方审查（G2 改的是全局访问，X 改的是物理路径上的 IL）；P 切片是可证明的机械移动，其他代理可以接。

### H3g-1 运行手册

工具已备好、尚未应用：改写器 `tools/format/SingletonSpelling`（判定规则是 `tools/namecheck/SingletonSpelling.cs`，改写器和 namecheck 链接同一个文件，判定条件相同；两边绑定的输入不同（改写器用 Editor 的引用和定义，namecheck 用引擎桩、看全部 `#if` 分支），演练里结论逐处一致），namecheck 规则 `SingletonSpellingChecks`（第 31 项，`Enforced = false`，`--singleton-spelling-report` 随时可看清单）。

在 `main` `0f5f860b` 上的演练：改写 1,343 处（`Instance` 1,253，`IsInstantiated()` 90），227 个文件，都在 `Assets/Scripts/Game`（1,298）和 `Assets/Scripts/Desktop`（45）；保留 2 处，都在 `ScreenshotCapture.cs:2420`，那里 `DailyChallenge` 绑定到同名方法；Editor 定义下没有落在未激活 `#if` 分支里的写法；`tools/retail-*` 两个探针不归 Unity 编译，不动。namecheck 规则在全部 `#if` 变体上给出同样的 1,343 处和 2 处保留，改写后为 0。`compare_il.py --player-dag 200000P` 不加任何规范化，36 个程序集在 Editor、macOS IL2CPP、iOS IL2CPP 三种配置下全部相同。按文件试合并，当时 18 个开着的 PR 会多出冲突，大户是 H3e-4 的键迁移（#390、#385 各 19 个文件，#381、#371）和 I2 的调用点迁移（#398、#396、#384、#378、#372），其次是 H2 局部变量（#397、#394、#324）和按钮动作（#389、#382、#370）。

执行步骤：
1. 等开着的源码 PR 尽量合完，宣布暂停其他源码工作（全仓机械改写，CLAUDE.md 的规定）。
2. 从最新 `main` 开 `refactor/singleton-instance-spelling`；确认有该提交的编译输入快照（`snapshot_inputs.py find`），没有就先 `refresh`。
3. `first_party_files.py` 列文件，跑改写器（先不带 `--write` 看保留清单和未激活分支提醒，有新的保留理由或未激活分支里的写法就先查清），再带 `--write` 跑；提交，这个提交只含改写。
4. `compare_il.py --player-dag 200000P --base <父提交> --head <改写提交>`：必须 0 个程序集不同，不加 `--generated-names` 之类的规范化。
5. 第二个提交把 `SingletonSpellingChecks.Enforced` 改成 `true`（自测显式传开关，不用改），`--singleton-spelling-report` 应为 0 处待改写；`tools/check.py` 通过。
6. 合并后，在后续提交里把改写提交的哈希写进 `.git-blame-ignore-revs`。
7. 其他分支合入 `main` 时遇到冲突，分步合并：先合改写提交的父提交（照常解决普通冲突），再 `git merge -X ours <改写提交>`（冲突块留分支的写法，其余块取改写），然后对分支改过的文件重跑改写器，最后合入 `main` 的其余部分。不能在合入已有后续提交的 `main` 时整文件取分支版本，那会丢掉后续提交对这些文件的改动。改写器只改长写法，对已改写的树重跑不产生改动。分支增删了 C# 文件时，改写器找到的快照不列这些文件，会拒绝或跳过，改为按 `--singleton-spelling-report` 的清单手改（规则打开后 namecheck 会拒绝遗漏）。

### H3g-2 运行手册

`MoveStatics` 和 `--member-moves` 共用计划。前者按 `moves`、`newTypes` 改源码，后者按 `helpers` 对照编译产物，因为生成器也会出错。`editorOnly` 只在两边都缺席时跳过该成员。Unity 调用各个重置方法的次序未定，所以 `resets` 只接受给搬走的字段赋空值，按目标类保留原顺序和特性；每个目标的重置方法必须与原方法带同一 `[RuntimeInitializeOnLoadMethod]` 装载类型（不写参数就是默认值），否则拒绝。

`delete` 接受 `MoveStatics` 能解析的成员文档 ID：`M:`（带不带参数表，含泛型方法）、`F:`、`P:`、`E:`；方法仍须无特性、非虚、非接口实现、非 vararg，字段、属性和事件的初始化器一律拒绝。证明先查全部程序集再删成员，因为先删调用方会漏掉它对下一个待删成员的引用。Unity 消息、接口实现和反射调用都能绕过直接调用检查。`MoveSelfTest` 用 `Update`、`OnEnable`、按名查找 `Ping` 和拆分后查找原类的 `Reset` 覆盖这些入口。动画事件和序列化绑定由 namecheck 查资源。

在 `main` `9a763303` 上的演练：搬 16 个成员（7 个属性、7 个缓存字段、`ScreenToZ0`、`FindSceneObjectOfType`），删 1 个（`ClipAgainstViewport`），改写 952 处用法（`levelManager` 417、`gameData` 334、`hudCamera` 96、`effectManager` 20、`ScreenToZ0` 13、`ingameCamera` 13、`mainCamera` 12、`levelSelector` 7、`FindSceneObjectOfType` 3，缓存字段 37，其中 `CakeRaceMenu.cs:586`、`LootCrateSlot.cs:243` 读的是 `SceneObjects.CachedHudCamera` 字段）和 2 处反射（`PartSampleTestSupport.cs:904,962` 改成 `typeof(GameData).GetField("s_current")`），改 159 个文件、新建 `SceneObjects.cs`。`WPFMonoBehaviour`、`SceneObjects`、`GameData` 都没有静态构造函数和静态字段初始化器，`MoveStatics` 接受。`compile-check.py`：48 个程序集编译无错。`compare_il.py --player-dag 200000P --member-moves` 的旧扁平映射演练（本 PR 已删去那条证明）曾得到：除 `Assembly-CSharp` 外 33 个程序集相同；`dump_differences.py` 在 `Assembly-CSharp` 里列出且只列出预期的差异——Editor 5 个（`SceneObjects.ResetStatics` 少了一条 `s_gameData` 的赋值、新的 `GameData.ResetStatics`、删掉的 `ClipAgainstViewport`、`PartSampleTestSupport` 的两处反射），两个 IL2CPP 配置各 3 个（不含只在测试里编译的 `PartSampleTestSupport`）；计划式证明补上静态规则后要按这些预期差异重跑。`tools/check.py` 只要求重写 `WPFMonoBehaviour.cs` 的风格基线（债减少：`decompiler-local` 8→2、`field-name` 11→4、`property-name` 7→0），新文件没有债；namecheck 自测在把两条 level-init 探针改成不经访问器（`FindAnyObjectByType<LevelManager>()`，已在本 PR 里改好，改写前后都成立）之后通过。按文件试合并，当时 16 个开着的 PR 会多出冲突，多数只有 1–2 个文件：I2-5f #415（8 个文件）、I2-5g #398（4）、按钮动作 #416、#414、#413、#389、#382、#370，H3e #405、#390、#385，I2-5d #384，H3 #411，H2 #397、#394、#324（`WPFMonoBehaviour.cs` 本身：它改 `ScreenToZ0` 的局部变量名，合并后计划里的 `locals` 要跟着核对）。

执行步骤：
1. 等相关 PR 合完，暂停其他源码工作；从最新 `main` 开 `refactor/scene-objects`，确认有该提交的编译输入快照。
2. 不带 `--write` 跑 `MoveStatics`，核对：0 个问题，`note:` 列出的字符串（今天 0 条）逐条看过，`expected IL difference` 只有上面几类；带 `--write` 再跑一次。
3. 重写风格基线（`--write-style-baseline`），`tools/check.py` 通过；提交，这个提交只含这次移动和基线。
4. 用 `compare_il.py --player-dag 200000P --player-define-sets --member-moves <计划> --base <父提交> --head <移动提交>` 比较，所有程序集都应相同。
5. 本机检查（严格回放、PlayMode 冒烟，含 `PartSample` 测试）通过后合并；合并后把提交哈希写进 `.git-blame-ignore-revs`。
6. 其他分支合入 `main` 时遇到冲突：冲突文件取分支自己的版本，再对这些文件跑一次 `MoveStatics`（旧成员已不存在时，改用 `--plan` 里的新名字手工替换剩下的旧用法，编译错误会指出每一处）。

### 不在范围内

- `CommonAudio`：311 个音频字段的数据容器，大而平，没有逻辑可拆。
- `SpineCompactSkeleton`：归 [Spine 烘焙](../../implemented/architecture/2026-11-30-bake-spine-to-native.md)。
- `ObjectDeserializer`：关卡全部切到烘焙后删除（`modding.md` 里程碑 4），删掉的代码不拆。
- `ScreenshotCapture`、`PhysicsReplay`、`TestSupport/`：工具和测试代码，不影响模组作者读玩法，需要时随各自的工作拆。
- 13 个手写 `static Instance` 的类：时机各不相同，统一成 `Singleton<T>` 会改变首次查找或创建的时刻。只在 H3g-2 的文件里按生命周期列成清单，不改。
- 模组服务表：I4 定了原版调用不改道，等出现第一个可替换服务时，再把那个服务的全部调用点改到一个内部访问点。H3g-1 的写法统一让那一步只是改一个类型名。

### 与其他工作的关系（审计）

- [可模组化架构](2026-11-29-modding-architecture.md)、[I4 公开 API](2026-12-06-modding-public-api.md)：部分重叠，互链。本篇遵守"原版调用不改道""不引入 DI 容器"；P 切片不改方法签名，`harmony-targets.txt` 不变；X 切片和 H3g-2 改签名（H3g-1 不改），必须在里程碑 10 发布基线之前合并，I4 冻结补丁目标清单要排在这些切片之后。
- [程序集拆分](2026-12-05-assembly-split.md)：部分重叠，互链。那篇的盘点要求"跨程序集的 partial 类型为 0"，P 切片的新文件放在主文件同一目录，H3g-T 的工具拒绝跨目录。
- [静态状态逐个重置](../../implemented/architecture/2026-12-07-static-state-without-domain-reload.md)：部分重叠，互链。H3g-2 把 `WPFMonoBehaviour.ResetStatics` 拆到新类型，namecheck 第 21 项照常检查。
- [H3e 存档 DTO](2026-12-05-save-dtos.md)：`GameProgress` 归它；单向链接。
- [H3 统一命名](../../implemented/process/2026-12-03-h3-uniform-naming.md)：H3g-2 顺带清掉 WPF 访问器的命名债；单向链接。
- [目录与 namespace](../../implemented/architecture/2026-12-04-folders-and-namespaces.md)：新文件按它的布局放；单向链接。
- [I2 资源 ID](2026-12-05-resource-ids.md)：`Contraption.cs` 有 73 处 `PartType` 引用要被 I2-5b 迁移，与 H3g-3 改同一文件，串行，H3g-3 在 I2-5b 之后重列成员；单向链接。
- [按类型调用方法](2026-12-04-typed-method-calls.md)：仍由 `MethodCaller`/`PullButton` 按名字调用的方法不能移出原组件（P 切片不受影响，X 切片受影响）；单向链接。
- [Contraption 拆成三个自有对象](2026-12-11-contraption-composition.md)：部分重叠，互链。它接管本篇 `Contraption` 的 X 候选，补上 `--member-moves` 的规则和长严格回放。
- 没有被本篇完全吸收或变得过时的笔记。

## Alternatives considered

- **DI 容器（Zenject、VContainer）** — 最强的理由：依赖关系显式，测试可以注入替身，是业界的常规做法。否掉：`modding.md` 原则 4 不引入删掉的代码不比加进来的多的框架；容器在场景加载时构造和注入，替换掉"第一次访问时查找"的时机，`Awake`/`Start` 的先后跟着变；场景和 prefab 要加安装器组件；1,939 处访问的 IL 全变，证明只能靠回放。维护者是唯一用户，没有替换实现的需求。
- **把单例整体改写成服务接口加服务定位器** — 理由：为模组的服务表铺路，一步到位。否掉：在 `SingletonSpawner` 里注册的服务在生成完成前是空的，而今天的 `FindAnyObjectByType` 在那之前也能找到场景里已有的对象，时机不同；每处调用多一层接口分派，IL 不同，只能靠回放兜底；I4 已经定下原版调用不改道，可替换服务出现时只改那一个服务。
- **拆成同一 GameObject 上的多个 MonoBehaviour（如 `ContraptionGrid` 组件）** — 理由：Unity 的惯用组合方式，Inspector 里看得见。否掉：新组件有自己的 `Update` 和 `Awake` 时机，改变执行顺序；`Instantiate` 克隆时新组件的状态按它自己的序列化规则复制；prefab 和场景要由 Unity 加组件；关卡数据按名字赋值的字段换了组件就落空。
- **一次性重写 `Contraption`** — 理由：一次设计出干净的结构，不留中间态。否掉：严格回放一旦不同，无法定位是哪一处改动；2,500 行的重写审不过来。先 P 后 X，让每个 X 只改一小块、只证明一件事。
- **只做 `partial` 拆文件，全局状态不动** — 理由：风险为零，`Singleton<T>.Instance` 的写法虽啰嗦但一致。部分采纳：X 切片按需、默认不做。但 H3g-1 的 IL 逐字节相同，几乎没有成本；WPF 访问器的名字 H3 本来就要改，改名和搬家放在同一次机械改写里，代价和单独改名相同。
- **每个类型自带 `Current`（`LevelManager.Current`、`IngameCamera.Current`）** — 理由：调用处更短，按类型就能找到。否掉：`hudCamera`、`mainCamera` 返回 `UnityEngine.Camera`，不能给它加静态成员；六个场景访问器共享同一种查找和失效语义，放在一处便于对照。`gameData` 是进程级的，单独放在 `GameData.Current`。
- **按行数或成员数设棘轮（例如单个类不超过 800 行）** — 理由：可度量，和 H3 的风格棘轮一样能防回退。否掉：数字会催生只为凑数的拆分；目标是能读，衡量它的是切片清单和 H3g-1 的零容忍规则。

## Acceptance criteria

- H3g-T：工具自测覆盖接受（只移方法和有方法体的属性、只换这些成员的顺序、编译器生成名字的编号变化、MonoScript 表多出"新文件 → 主文件顶层类型"的行）和拒绝（字段换序、移动字段、移动自动属性或字段式事件、移动嵌套类型、MonoScript 表已有行变化、主文件改名或换 `.meta`、方法体变化、跨目录、新文件声明了新类型、`--member-moves` 计划外的差异）；对同一提交，新模式与现有 `compare_il.py` 结果相同；棘轮在 `partial` 组内转移额度通过，组内总数增加时失败。
- H3g-1：`compare_il.py`（Editor 和两个 IL2CPP 配置，照常规范化）相同；namecheck 的新规则对改写后的仓库为 0，对 `Singleton<GameManager>.Instance` 的破坏用例报错，对 `Singleton<CoroutineRunner>.Instance` 和泛型代码里的 `Singleton<T>.Instance` 不报错。
- H3g-2：`--member-moves` 用 `statics` 计划核对静态成员搬家，两处直接读字段的调用点在证明里仍是读字段；`WPFMonoBehaviour` 不再有静态成员；静态状态检查通过，新类型的重置方法恰好覆盖搬过去的字段；`PartSample` 的 PlayMode 测试通过；仓库里没有旧成员名的字符串。
- 每个 P 切片：`--partial-split` 证明相同；主文件保留全部字段、自动属性、字段式事件和嵌套类型且顺序不变，文件名和 `.meta` 不变；`LevelManager` 切片整关重烘焙逐字节不变；`tools/check.py` 通过；本机检查（严格回放、PlayMode 冒烟、NameGuards、SaveCompat）通过。
- 每个 X 切片：IL 差异只在列出的类型；严格回放在 Editor 逐位相同；macOS 回放播放器的每个后端逐行与合并基点上同一后端的结果相同（`compare_macos_players.py` 需要能读入基点的证据目录做这项比较，随第一个 X 切片之前的工具 PR 加上）；回放覆盖不到的路径有对应的冒烟或测试。
- H3g 完成：上表 H3g-1 到 H3g-6 合并；`Contraption.cs`、`LevelManager.cs`、`BasePart.cs` 的主文件只剩字段、自动属性、嵌套类型和生命周期方法；X 候选各有"已拆"或"不拆，理由"的结论，写回本篇。

## Risks

- **成员顺序其实被观察到。** 枚举成员的反射有三处：`ObjectDeserializer.LegacyNames` 遍历字段和属性登记 `[LevelDataName]` 别名（namecheck 拒绝重复别名，顺序不决定结果），`SimIds` 遍历字段（字段顺序不变），`SimWorld.EngineProperties` 只看引擎类型。新增按顺序枚举方法或属性的反射时，P 切片的前提就要重审；namecheck 的 `ReflectionSites` 清单是复核入口。
- **改写绑定到另一个符号。** `CoroutineRunner` 式的 `new static` 遮蔽、调用处有同名成员（`GameManager GameManager { get; }` 这种 Color Color 情形）都会让 `T.Instance` 绑到别处。改写工具逐处做绑定检查，IL 逐字节比较兜底。
- **物理效果经事件和跨帧状态传递。** 调用图分析看不到 `PressureButton` → `ActivatedHingeDoor` 这类路径，所以 X 切片不按调用图决定要不要跑玩家回放，一律跑，并按后端与合并基点逐行比较。
- **辅助对象改变首次访问时机或事件订阅顺序。** X 切片的审查清单：不缓存访问器结果，不在构造时访问全局，不新增 `Connect`，不在 `FixedUpdate` 和 `Update` 之间挪逻辑，`Random` 调用次数和位置不变。严格回放覆盖不到的路径（手动搭建、菜单）靠冒烟，覆盖面有限，所以 X 默认不做，只在 P 之后仍然难读时做。
- **和其他批次冲突。** `Contraption.cs`、`LevelManager.cs`、`BasePart.cs` 同时是 H3 成员改名、I2 调用点迁移、H3e 键迁移的对象。同一文件同时只开一个 PR；H3g-1、H3g-2 是全仓机械改写，执行时暂停其他源码工作，落地后把提交哈希写进 `.git-blame-ignore-revs`。
- **绕过访问器的缓存字段和按名反射。** G2 只搬属性而漏掉直接读字段或按名反射的地方，行为就会变（读属性会多一次查找）或测试注入静默失效。H3g-2 的清单列出了已知的 4 处，验收要求仓库里没有旧名字。
- **Unity 对 `partial` MonoBehaviour 的 MonoScript 绑定。** Unity 用与类同名的文件确定脚本 GUID，这个文件和它的 `.meta` 一直保留类的声明；Unity 的 MonoScript 表给每个文件记一行它声明的类型，`Contraption.Grid.cs` 这类文件的行列出 `Contraption`，但 Unity 按文件名匹配，它不会成为 `Contraption` 的脚本。`AnimationPlayback.Playables.cs` 已在 prefab 上验证过这一点，但那是 Modding 程序集；第一个 Game 里的 P 切片要在本机检查里确认 Unity 加载这个被拆类型时，prefab 的脚本引用、bundle 暂存和 NameGuards 都没有变化。
- **公开模组之后再拆就要留转发桩。** X 切片和 H3g-2 改方法签名，必须在里程碑 10 发布 `harmony-targets.txt` 基线前完成；赶不上的 X 候选直接放弃。
