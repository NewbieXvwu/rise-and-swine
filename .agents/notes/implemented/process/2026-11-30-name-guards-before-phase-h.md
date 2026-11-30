# Agent Note: 阶段 H 改名前补齐名字即数据的守卫

Status: implemented

## Problem

阶段 H 要大规模改名。GPT 审计 `main` 时列出八处按字符串查名字、却没有检查的地方：动画事件和动画曲线按名字找方法、字段和子物体；`InactiveButton` 用反射写 `Button.animate`；`ObjectDeserializer` 找不到关卡数据里的组件类型时静默跳过；代码里 33 处 `MethodCaller.SetMethod` 用字符串写方法名，`MethodCaller` 找不到方法时不报错；契约 XML 的属性名因为 `XmlAttribute` 被截成 `Xml` 而没进快照，`BasePart.PartType` 的数值没有快照；`Progress.dat` 里由常量、拼接或 `part.ToString()` 组成的键不在快照里；预制体和场景按 GUID 找脚本，类改名后变成丢失脚本。这些改名都能编译通过，游戏却悄悄失效。

## Decision

每个名字用最能理解它结构的工具守住，并都带一个故意破坏的例子证明检查会失败（规则见 [structure-aware-checks](2026-11-30-structure-aware-checks.md)）：

- **C# 能写死的就不用字符串**：`SetMethod` 的方法名一律写 `nameof(...)`（目标不是 `this` 时写成 `nameof(类型.方法)`）；`InactiveButton` 改走 `internal Button.SetAnimate`。`tools/namecheck/MethodCallerCodeChecks.cs` 要求名字是 `nameof` 或常量，并按 `Type.GetMethod(name)` 的规则核对：目标类型（从第一个参数的声明类型读出，读不出时用 `nameof` 的限定类型）上必须恰有一个同名公有方法。
- **存档格式进快照**：`expected/part-types.txt` 记录 `BasePart.PartType` 的"名字 = 数值"，契约 XML 存的是数值；`wpf-names.txt` 补上 `[XmlAttribute]` 的名字，以及 `XmlSerializer` 对没有命名特性的公有成员默认使用的名字（`ContraptionDatasetList` 来自公有属性，而 `[XmlArray]` 所在的受保护字段 `XmlSerializer` 根本不读）。`gameprogress.txt`/`usersettings.txt` 的键写成模式：字面量原样，看不出的值写 `{}`，枚举值写 `{类型}`，跟踪常量、拼接、`string.Format`、插值和局部变量的赋值；用到的枚举成员名也进快照，所以改一个 `PartType` 成员名会让 `part_{BasePart.PartType}` 这一族键的检查失败。
- **资产里的名字用 Unity 自己的 API 查**（`Assets/Tests/NameGuards/`，EditMode）：每个播放剪辑的 `Animation`/`Animator` 上，事件函数必须有签名兼容的接收方法（`AnimationUtility.GetAnimationEvents`），每条曲线必须能绑定（`AnimationUtility.GetFloatValue` / `GetObjectReferenceValue`）；每个预制体、场景和 ScriptableObject 引用的脚本必须有类（`MonoScript.GetClass()`、`GameObjectUtility.GetMonoBehavioursWithMissingScriptCount`）。今天就绑定不上的 6 条曲线列在测试的 `KnownUnresolved` 里并写明原因，条目过时也失败；Unity 3 时代直接动画 `Material`（class ID 21）的曲线按规则跳过，因为 Unity 不能把曲线绑到材质上。审计里那 75 个不在 `Assets/Scripts` 的脚本引用全是 URP/SRP core 包的脚本，没有丢失脚本。
- **查找失败要出声**：`ObjectDeserializer` 找不到组件类型时 `Debug.LogError`（namecheck 本来就会因 `(component)` 失败，`known-unresolved.txt` 里没有这类条目）。`MethodCaller.Call()` 在方法解析不了时先 `Debug.LogError` 写出组件和方法名，再照旧抛出原来的 `NullReferenceException`。`PrepareCall` 本身保持安静：`Button.Awake` 对每个按钮都调用它，而 `InGameFlightMenu` 的三个编辑器按钮和 `InGameMechanicGiftScreen` 的礼物盒是已知的坏数据（`known-methodcallers.txt`），这两个菜单在每个关卡开始时都以激活状态实例化，在这里报错会让每个关卡都报错。
- 只在动画数据里出现名字的方法和字段（`StarLevelTransition.LoadLevel`、`CrossPromotionOverlay.DismissDialog`、`AnimateColor.color`、`ScreenPlacement.relativePosition`）带注释，阶段 H 改名时能看到。

## Alternatives considered

- **在 `PrepareCall` 里报错** — 任务原本这样要求，失败时最早出声，冒烟测试还能顺带抓到主菜单和关卡里坏掉的按钮；但上述四个已知坏按钮每个关卡都会报错，冒烟测试（要求零错误）会一直失败，而修这些预制体数据属于名字即数据清单，要另开任务批准。改在 `Call()` 里报，只在真正调用失败时出声；坏数据清理后可以挪回 `PrepareCall`。
- **用 namecheck 读 `.anim` 文本检查曲线和事件** — 不用开 Unity，每个 PR 秒级运行；但要自己复原层级、预制体覆盖和 Animator 控制器里的剪辑，Unity 怎么绑定才是权威，所以用 EditMode 测试。
- **快照里把整族键展开成每个 `PartType` 成员一行** — 直接看得到每个键；但每族要乘以约 50 个成员，快照膨胀而信息不增加，"模式 + 枚举成员名"等价。

## Consequences

- **收益**：上述八类改名在 `tools/check.py` 或本机 PR 检查的 EditMode 测试里失败，阶段 H 可以放心改名；快照只增不减。
- **代价与已知上限**：namecheck 只读语法，表达式类型只认 `this`、局部变量、参数、字段/属性、强转、`as` 和 `GetComponent<T>()`，读不出时要求限定 `nameof`；键模式不跨方法追踪参数（只有 `{}` 的键不进快照）。EditMode 测试会以附加方式打开全部 33 个场景，然后不保存关闭。`KnownUnresolved` 和材质曲线规则是从 YAML 离线分析得出的，首次在 Unity 里运行时可能需要校准。`DraggableButton` 的 `methodToInvoke` 反射不在本次范围内。

## Verification

- `python3 -I tools/check.py` 和 `dotnet run --project tools/namecheck/NameCheck.csproj -c Release -- --root . --self-test`（新增 9 个故意破坏：关卡组件类改名、`SetMethod` 用字符串、目标方法改成私有、`nameof` 限定错类、改 XML 属性名、改 `XmlSerializer` 读的公有属性名、插入 `PartType` 成员、改 `LootCrateType` 成员名、改键族前缀）。
- `Assets/Tests/NameGuards/` 的 `EventCheckFindsMissingAndIncompatibleReceivers`、`CurveCheckFindsRenamedFieldsAndMissingPaths`、`ChecksFindTheBrokenFixture` 用内存对象和 `Fixtures/` 下的坏预制体证明检查会失败。
