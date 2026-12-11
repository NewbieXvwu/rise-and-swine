# Agent Note: 子类的 Unity 消息方法不得隐藏基类的同名方法

Status: implemented

## Problem

Unity 按名字找消息方法（`Awake`、`OnDestroy`、`Update`……）：从对象的实际类型往上找，找到第一个声明了这个名字的类就停，只调用那一个。子类写一个 `private void OnDestroy()`，基类的 `OnDestroy` 不论是 `private`、`protected` 还是非虚 `public`，都不会再被调用，C# 编译器对两个 `private` 方法连警告都不给。

做 [属主订阅](../../proposed/architecture/2026-12-10-owner-scoped-event-subscriptions.md)（#517）时发现：`ScrapButton.OnDestroy` 隐藏了 `SoftCurrencyButton.OnDestroy`，基类在 `Awake` 里 `Connect` 的 `PlayerChangedEvent` 从来没有退订。废料按钮销毁后，切换玩家时它的 `OnPlayerChanged` 仍被调用，而且排在后来的订阅者前面；它会去写已销毁的 `TextMeshPro`，一旦抛出 `MissingReferenceException`，排在它后面的处理函数都不会执行。这和属主订阅那篇列出的三次泄漏是同一类：订阅的结束靠一行一定要执行的代码，而这行代码被语言规则悄悄跳过了。

`origin/main`（`54193935e`）上全部 8 处隐藏：

| 子类方法 | 被隐藏的基类方法 | 处理 |
|---|---|---|
| `ScrapButton.OnDestroy` | `SoftCurrencyButton.OnDestroy`（退订 `PlayerChangedEvent`） | 修复 |
| `FanPropeller.LateUpdate`、`Sandbag.LateUpdate` | `BasePart.LateUpdate` | 方法体里调用了 `base.LateUpdate()`，基类的工作照常执行，不算 |
| `Spring.OnJointBreak`（`new IEnumerator`） | `BasePart.OnJointBreak` | 同上，调用了 `base.OnJointBreak` |
| `AlienTNT.LateUpdate` | `BasePart.LateUpdate`（只调用 `UpdateSoundEffect`） | 保留，列入清单；调用基类不会有任何可观察的变化，见下 |
| `BridgeStep.Awake` | `LevelRigidbody.Awake`（读冰面材质、订阅 `GameStateChanged`，开跑时重置刚体） | 保留，列入清单 |
| `ParallaxCloudMover.Update` | `CloudMover.Update` | 有意替换（局部坐标移动），保留 |
| `SecretStatue.OnTriggerEnter` | `OneTimeCollectable.OnTriggerEnter` | 有意替换（被照亮才收集），保留 |

## Decision

### 修复

`SoftCurrencyButton.OnDestroy` 改成 `protected virtual`，`ScrapButton.OnDestroy` 改成 `protected override`：原有方法体（退订 `DoubleRewardManager.OnRewardClaimed`）照旧先执行，最后调用 `base.OnDestroy()`。两处退订的是不同的事件，先后无关；选"子类在前"是为了原有代码的执行位置一行不动。`SnoutButton` 没有自己的 `OnDestroy`，虚方法对它没有影响。

行为上唯一的变化：销毁后的废料按钮不再收到 `PlayerChangedEvent`。不涉及 `UnityEngine.Random`、物理和执行顺序。

其余四处保留。`BridgeStep`、`ParallaxCloudMover`、`SecretStatue` 的基类方法有游戏效果（刚体重置、移动、收集），现在调用它就改了游戏行为。

`AlienTNT` 不同：`BasePart.LateUpdate` 只调用 `UpdateSoundEffect`，冰面滑动音效要 `m_isOnIce` 为真，而 `m_isOnIce` 只在 `BasePart.OnCollisionEnter` 里置真（`OnCollisionExit` 只会置假），`AlienTNT` 把 `OnCollisionEnter` 覆写成了空方法；`m_slidingSound` 只由 `UpdateSoundEffect` 在 `m_isOnIce` 为真时生成，所以永远是空，淡出分支也进不去。调用基类只会多读一次刚体速度（以及 `CachedRigidbody` 首次缓存 `GetComponent<Rigidbody>()`），没有可观察的效果。#519 的清单把原因写成"会播放冰面滑动音效"，是错的，后续 PR 改正了原因。这里仍不加 `base.LateUpdate()`：这两个 PR 都不改游戏代码，补调用留给改 `AlienTNT` 的任务。

### 检查（namecheck 第 25 项，`tools/namecheck/HiddenMessages.cs`）

- 用 Roslyn 把 `Assets/Scripts` 下的全部脚本和 `StyleUnityApi.cs` 的 Unity 桩类型编成一个只引用 corlib 的编译（游戏类型和桩里有的 Unity 类型能绑定，其余是错误类型），按播放器视角和 `UNITY_EDITOR` 各读一遍。
- 范围：游戏程序集和 `GameCode.OtherAssemblies`（modding API、mod loader、messages）里的第一方脚本中的类，且经过任意层脚本类和桩里的 Unity 类（`UIBehaviour`、`Selectable`、`ScriptableRendererFeature` 等）继承自 `UnityEngine.Object`。继承链走到脚本和桩都没声明的类型时，如果这个类确实隐藏了基类方法，就报"无法判断"，要求把该类型补进桩，而不是静默跳过。
- 报：名字在 `UnityMessages.Names` 里、非 `static`、非 `override` 的方法，而 `Assets/Scripts` 里的某个基类声明了同名的实例方法（任何访问级别、任何参数：Unity 按名字查找）。Unity 自己的基类（桩）里的方法不查：桩只描述游戏调用的东西。
- 不报：方法体里调用了 `base.<同名>()`；`override`。这个判断是语法层面的：方法体里任何位置的调用都算（哪怕只在某个分支上）；被当前编译符号排除的 `#if` 代码是 trivia，不算，所以只在 `#if UNITY_EDITOR` 里调用基类的方法按播放器视角报出。
- 消息表 `tools/namecheck/UnityMessages.cs` 只有一份，`tools/format/RenameMembers` 的 `NameGuards`（它本来就编译 namecheck 的源码）也用它拒绝重命名。原来两份表：本检查 58 个名字，是 `NameGuards` 85 个的真子集（缺 `OnCanvasHierarchyChanged`、编辑器和状态机的消息等）。
- 有意保留的写在 `tools/namecheck/known-hidden-messages.txt`，每行 `命名空间.类型.方法<TAB>原因`（嵌套类型用 `+`，和 namecheck 其他地方的类型名一致）。没有 tab、原因为空、多于一个 tab、方法名不是 Unity 消息的行都报错，不算登记。清单里已经找不到的项也报错，所以清单只能变短；游戏代码整个不在 GameCode 范围内时（缺 `BasePart.cs`）不报陈旧项，由范围检查说明原因。`CodeModel` 已经禁止两个 Unity 对象类型只差命名空间，键带命名空间是为了不依赖那条规则、和 namecheck 的类型命名一致。
- 自测：各种隐藏形态（`private`/`private`、虚方法被 `new`、隔一层普通基类、`ScriptableObject`、`#if UNITY_EDITOR` 分支、经 `Selectable` 和 `ScriptableRendererFeature` 继承、`OnCanvasHierarchyChanged`、只在 `#if UNITY_EDITOR` 里调用基类、命名空间里的类、modding API 里的类、未知基类、把 `ScrapButton` 改回去）必须全部报出；`override`、调用基类的 `new`、静态基类方法、非 Unity 类、只有 Unity 基类声明的消息必须不报；清单里的陈旧项、不带命名空间的登记、格式不对和重复的行必须报出。

## Alternatives considered

- **只修 `ScrapButton`，不加检查** — 最强的理由：全仓库只有这一处泄漏。否掉：Unity 消息隐藏不产生编译错误也不产生警告，下一次加子类就可能再犯，而属主订阅只兜 `EventManager` 的底，管不到 C# 事件（`OnRewardClaimed`）和其他清理。
- **把四处保留的也改成 `virtual`/`override`，子类不调用基类** — 最强的理由：意图写进代码，清单为空。否掉：这是反编译的玩法代码（`BasePart`、`LevelRigidbody`），改它们的方法签名超出本任务；行为不变的写法也要逐处审查，单独做更合适。
- **要求 `override` 的消息方法必须调用 `base`** — 最强的理由：`override` 不调用基类同样会跳过清理。否掉：大量基类的虚消息方法是空的钩子，规则会报出很多无害的写法；那是另一条规则，需要另做统计。
- **两份消息表各自维护，再加一项检查比对两者** — 最强的理由：两个工具互不依赖。否掉：`RenameMembers` 的工程本来就编译 namecheck 的全部源码，共用一份表即可，比对检查只是多一处要维护的规则。
- **用 Unity 的 EditMode 测试按反射检查** — 否掉：只有源码结构就能判定，按 CLAUDE.md 优先放进不需要 Unity 的 Roslyn 检查。

## Consequences

- **收益**：新增的 Unity 消息隐藏在本地 `tools/check.py` 和 CI 上都会失败，并告诉作者改成 `protected virtual`/`protected override`。
- **代价与已知上限**：消息表是手写的，Unity 新增的消息要补进 `UnityMessages.Names`（两个工具一起生效）；只查 `Assets/Scripts` 里的基类，Unity 自己基类的同名方法（如 `UIBehaviour.OnEnable`）看不到；不管 `override` 是否调用基类；`base` 调用的判断是语法层面的，有调用但走不到也算调用了；参数不同的同名方法也报（Unity 按名字查找，宁可多报）。每次检查多编两遍 `Assets/Scripts`。

## Verification

`python3 -I tools/check.py` 输出 `All checks passed.`；`dotnet tools/namecheck/bin/Release/net8.0/NameCheck.dll --self-test` 通过，覆盖上面的自测。
