# Agent Note: 不重载脚本域也能进 Play 模式：静态状态逐个重置

Status: implemented

## Problem

Unity 6.8 起进 Play 模式不再重载脚本域，这是唯一选项（Unity 的 CoreCLR 升级指南；[Unity 7.0 主线](../../proposed/architecture/2026-12-05-unity7-mainline.md)记了这一点）。静态字段从此不会在两次 Play 之间自动清空。游戏靠域重载清静态状态：[Unity 6.7 下进入 Play 模式必须重载脚本域](../../implemented/bug-fix/2026-11-29-unity67-domain-reload.md)记录过，不重载时 `SingletonSpawner.spawnDone` 留着上一轮的 `true`，单例不再生成，第二次进 Play 模式卡在开屏。

实测范围（Roslyn，按 Editor 的编译符号解析 `Assets/Scripts` 下 `Editor` 文件夹以外的第一方代码，不含 vendored）：121 个文件里有 418 个可变静态成员。可变静态成员指非 `const` 的静态字段、静态自动属性和静态字段式事件；值类型、字符串、委托的 readonly 字段（及只读自动属性）初始化后改不了，不算。Project Auditor 报的 233 个只数字段，不数自动属性、事件和 `TestSupport`。

另一类同源问题：`[RuntimeInitializeOnLoadMethod]` 方法每次进 Play 模式都会运行，而引擎的静态事件（`SceneManager.sceneLoaded`、`EditorApplication.playModeStateChanged`）不随域重载以外的任何时机清空。`GuiManager.RegisterSceneCounter` 和 `CjkFontFallback.RegisterSceneHook` 订阅的是匿名委托，`WorldTextFontFallbacks.Install` 没有先退订，不重载时每进一次 Play 模式就多订一份。

不重载也是 Editor 速度的出路：[域重载越来越慢](../../implemented/bug-fix/2026-12-07-domain-reload-leak.md)记录一次本地检查约 125 次重载，Unity 每次重载泄漏 30–40 MB、越来越慢。

约束：主线还是 6.7，工程设置照旧每次重载（`m_EnterPlayModeOptions: 0`），播放器每次启动也是新域。重置在这两种情况下必须没有效果：不多调一次 `UnityEngine.Random`，不改游戏代码的执行顺序，严格回放逐位相同。

## Decision

### 每个类型一个重置方法

需要清的静态成员，在所属类型（或包含它的类型）里加一个

```csharp
// Without a domain reload, put back what the type initializer set.
[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
private static void ResetStatics()
```

方法体只有顶层的 `member = value;`、`member.Clear();`，以及先 `-=` 再 `+=` 的一对事件订阅（每个会话恰好订阅一次；处理器必须是方法名，调用或 lambda 会多跑代码，每次还得到新委托，`-=` 去不掉）；别的语句（调用、条件、日志）都会让新域里的启动多做一件事，检查拒绝。按类型分组是因为私有字段只有本类型能写，而且下面的"初始化器只造值"规则也按类型判断。目前 304 个成员有重置，分布在 88 个文件里。

重置在 Play 模式开始时运行，早于任何场景加载。有域重载时，这一刻静态字段刚由类型初始化器设好，重置写入的是同一组值，所以没有效果。为此：

- 写入的值必须和成员的初始化器写法相同（Roslyn 的语法等价），没有初始化器就写默认值（`null`、`false`、零、`default`）；`Clear()` 只能用在初始化器创建空集合、别处又不赋值的成员上。
- `[RuntimeInitializeOnLoadMethod]` 重置会把类型初始化器提前到 Play 模式开始时运行。所以这样的类型不能有静态构造函数，静态初始化器只能"造值"：字面量、常量、数组、值类型、基础类库集合的 `new`、lambda、方法组、反射查找、同类型的其他静态成员。调引擎或游戏代码的初始化器（`Screen.dpi`、`SessionState.GetBool`、`Shader.PropertyToID`、游戏类的构造函数）一律不行。
- 重置里不调任何方法（`Clear()` 除外），所以不碰 `UnityEngine.Random`，也不改游戏代码的先后。

### 不能用这个特性的类型：在静态构造函数里登记

泛型类型的封闭类型 Unity 调不到，结构体不放这个特性，初始化器不只是造值的类型又不能提前初始化。这几种类型在自己的静态构造函数里把重置交给 `StaticState.ResetOnPlay`（`Assets/Scripts/Game/Core/StaticState.cs`），`StaticState` 自己的 `SubsystemRegistration` 方法在每次进 Play 模式时依次调用已登记的重置。只有已经初始化过的类型才登记过，所以不会提前运行任何初始化器；有域重载时什么也没登记，等于不做。目前七处：`Singleton<T>.instance`、`EventManager.EventTypeManager<T>.handler`、`CreationKey`（结构体）、`AudioOutput`（`SessionState` 初始化器）、`GraphicsOptions`（选项默认值读 `Screen.dpi`，另加 `Option<T>.Unload` 把值放回默认且不发 `Changed`）、`WPFPrefs.TestProfilePath`（`CryptoUtility` 初始化器，仅 Editor）、`BalloonSandbagSampleTestSupport`（测试支持，蓝图读 `PartIds`）。

Unity 可能在加载线程上运行 MonoBehaviour 的静态构造函数，所以登记加锁。加了静态构造函数的类型失去 `beforefieldinit`，类型初始化从"首次访问静态字段之前的某个时刻"变成"首次访问任何静态成员或创建实例时"；这几处初始化器除登记外只读 `SessionState`、`Screen.dpi` 和派生密钥，不依赖精确时刻。

### 不重置的成员要列出来并写理由

`tools/namecheck/static-state.txt` 按源文件分节，每行 `member<TAB>kind<TAB>reason`，114 条：

- `const`（79）：初始化后从不赋值（检查保证），内容也不改，例如查表、反射查找、设置键名。
- `cache`（10）：只由代码和资源算出，两次 Play 之间不变，旧值等于新算的值，例如 `ObjectDeserializer.s_legacyNames`、静态构造函数从 `Resources` 读出的 `LootCrateRewards` 表。
- `cleared`（21）：游戏代码在每次读取之前自己放回，检查看不出来，理由里写明在哪，例如 `GraphicsOptions` 的 11 个选项对象由它登记的重置调用 `Unload`。
- `domain`（4）：必须活过 Play 模式，例如 `CjkFontFallback.s_originalNames`（两次 Play 之间仍加载着的字体保留着改过的 `fontNames`，清掉记录，下一次会把改过的顺序当成原始顺序再追加新语言的字体）、 `StaticState.s_resets`（静态构造函数不会再跑，登记丢了就再也清不到）、镜像 `SessionState` 的 `AudioOutput.s_silentMode`、跟随渲染器特性资源 `Create`/`Dispose` 的 `RcasRendererFeature.Available`。

拿不准的一律重置：清掉一个缓存只是重新算一次，留下一份旧状态却可能让第二次 Play 出错。

### 检查（namecheck 第 21 项）

`tools/namecheck/StaticStateChecks.cs` 用 Roslyn 绑定（`StyleUnityApi.cs` 桩），每次 `tools/check.py` 都跑：

- 每个可变静态成员要么有重置，要么在列表里；列了又重置、列了不存在的成员、重置了两次都报错。
- 重置的写法、位置和类型初始化器按上面的规则检查；`Clear()` 只认基础类库集合，且构造函数只带容量或比较器（带集合参数的构造函数会预先填入元素，清空就改了新域的初始状态）。
- 列为 `const` 的成员在 `Assets/` 任何地方被赋值、自增或按 `ref` 传出都报错。
- Editor 加载钩子（`[InitializeOnLoadMethod]`、`[DidReloadScripts]`、`[InitializeOnLoad]` 类的静态构造函数）和其他 `SubsystemRegistration` 方法不能写被重置的成员：有域重载时它们先于重置运行，重置会把它们写的值抹掉。
- `[RuntimeInitializeOnLoadMethod]` 方法只能订阅方法（不能是 lambda、调用或存委托的字段、属性），每个 `event += Handler;` 之前要有同一方法里的 `event -= Handler;`。登记重置的静态构造函数只能写 `StaticState.ResetOnPlay(() => ...)`：参数在类型初始化时求值，只有就地写的 lambda 什么都不运行。
- `--static-state-report` 列出每个成员的初始化器、重置、写入位置和类型初始化器能否提前。

检查只看 Editor 的编译符号（`UNITY_EDITOR`、`UNITY_EDITOR_OSX`、`UNITY_STANDALONE_OSX`、`UNITY_STANDALONE`）：播放器永远从新域启动，只在播放器里编译的静态状态不受影响。

### 运行时测试

`StaticStateResetTests.SecondPlaySessionWithoutDomainReloadStartsFresh`（`Assets/Tests/PlayModeSmoke/Editor/`）先请求一次脚本重载（`EditorUtility.RequestScriptReload` + `WaitForDomainReload`），得到新域，再不重载进入第一次 Play 模式：6.8 起进 Play 模式不能重载，脚本重载仍然可以，所以测试在 6.7 和 6.8 上都能跑。在空场景里记下第一方命名空间里每个没列出的静态字段（含自动属性的后备字段、事件的委托字段、有 `Clear` 重置的只读集合）。回到 Edit 模式后给每个字段写一个新会话不可能有的值：布尔取反、数和枚举加 3、字符串加后缀、引用换成一个不跑构造函数造出的对象、委托换成编译出的空委托、集合多加一项。再加一个封闭的 `Singleton<T>` 和一个事件类型的处理器。两次都设 `EditorSettings.enterPlayModeOptions = DisableDomainReload`。第二次进 Play 模式后，要求每个字段回到第一次的值：引用的有无与第一次相同且不再是写进去的对象，委托里没有写进去的处理器，集合大小和第一次相同，没有 `Count` 的键表（`AudioOutput.s_playback` 的 `ConditionalWeakTable`）查不到写进去的键。`TearDown` 还原 Play 模式选项，并把没清掉的字段放回第一次的值。

写值放在两次 Play 之间的 Edit 模式里，而不是第一次 Play 的结尾：那时没有游戏对象在跑 `Update`/`OnDestroy`，`Application.quitting` 之类的退出回调也已经跑完，不会读到写进去的值。

### 不改的东西

- `UnityEngine.Random` 的状态在引擎原生层，域重载本来就不重置它；严格回放和统计回放每次尝试都 `Random.InitState`，与域重载无关。
- `ProjectSettings/EditorSettings.asset` 照旧每次重载；关掉域重载留到升级 6.8（见 Consequences）。

## Alternatives considered

- **`[AutoStaticsCleanup]`** — Unity 7.0 笔记里和 `SubsystemRegistration` 并列提到的做法，标在类型上即可，不用逐个写赋值。但主线是 6.7，代码还要在 6.7 编译；它在 6.8 之前不存在，语义（清成默认值还是重跑初始化器、对静态构造函数填的表怎么办）也只能在 6.8 上验证。等升级时再评估能否替换手写的重置，检查规则可以跟着认它。
- **启动时用反射把所有静态字段清成默认值** — 不用改 100 多个文件。但反射拿不到初始化器的值（`WinCount = -1`、`m_lastSaveOk = true` 会被清错），会把 `const` 表、静态构造函数填的表（`LegacyPartIds`、`LootCrateRewards`）和必须活过 Play 的状态一起清掉；IL2CPP 播放器里每次启动还要多一遍反射。没有逐项审查，也就没有可检查的理由。
- **全部用 `StaticState` 登记，不用特性** — 不需要"初始化器只造值"这条规则。但要给 80 多个类型加静态构造函数，它们全部失去 `beforefieldinit`，IL2CPP 在每次访问这些类型的静态成员时多一次初始化检查，物理热路径上的类型（`BasePart`、`GameTime`）也在其中。特性方式只给类型加一个方法，类型本身的初始化语义不变。
- **把初始化器有副作用的类型里的可变状态挪进嵌套类** — 这样嵌套类可以用特性重置，不必加静态构造函数。但要改动反编译代码里所有读写这些字段的地方，改动面比登记大得多；目前只有三个非泛型类型需要登记。
- **不列清单，所有可变静态成员一律重置** — 规则最简单。但 `StaticState.s_resets` 清掉就再也没有登记，`RcasRendererFeature.Available` 清掉会关掉 RCAS（渲染器特性的 `Create` 不会再跑），静态构造函数填的表清掉不会再填。这些必须列出来。

## Consequences

由 #361 落地：重置方法、`StaticState` 登记、namecheck 第 21 项（`tools/namecheck/StaticStateChecks.cs`，不重置的成员连同理由列在 `tools/namecheck/static-state.txt`）和 `StaticStateResetTests`。验收时 `tools/check.py`、`compile-check.py`、本地 Unity 检查（含 `StaticStateResetTests`）都通过，严格回放逐位相同，namecheck 自测里第 21 项的破坏用例（缺重置、写错值、初始化器调代码、有静态构造函数、订阅 lambda、未先退订、Editor 钩子写入、写 `const` 成员、列出不存在的成员）都报在预期位置。

还没做的一步：升级 6.8 时关掉域重载，要求第二次进 Play 模式能到主菜单，且严格回放在关掉域重载时与开着时逐位相同。


- 检查只认直接写入。Editor 钩子调用的方法里再写静态字段，或者游戏代码在实例方法里订阅引擎静态事件却不退订，都看不出来；后者不重载时同样会累积。
- `cache`、`cleared`、`domain` 的理由靠人审；运行时测试跳过这些成员，只证明没列出的都清掉了。
- `cache` 假设资源在两次 Play 之间不变。只改资源（例如改 `rawAppConfig.bytes` 再导入）不重载脚本域，`LootCrateRewards` 和 `AlienCustomizationManager` 在静态构造函数里从它建的表就仍是旧的；在 6.7 的每次重载下这类改动下次 Play 就生效。要么让这两张表每个会话首次使用时重建（会改动经济系统的初始化时机），要么改了配置后重载脚本；关掉域重载之前要定下来。
- 运行时测试假设两次 Play 在空场景里启动的路径相同。若以后启动钩子在空场景里写入随时间变化的值（`Time.realtimeSinceStartup`），测试会把它报成没清掉；那时要把比较改成"不是写进去的值"，不能把字段加进列表了事。
- 登记方式的七个类型加了静态构造函数（`Singleton<T>` 的每个封闭类型都有一个），IL2CPP 对它们的静态访问多一次初始化检查；严格回放的逐位相同是这一点的验收。
- 只在 Editor 编译符号下解析：在 Editor 里切到 iOS 之类的构建目标时，`#if UNITY_IOS` 里的静态状态检查不到。
- 新的可变静态成员会让检查失败，作者要么加重置，要么写一行理由；这是有意的成本。
