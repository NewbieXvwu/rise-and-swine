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
| `AlienTNT.LateUpdate` | `BasePart.LateUpdate`（冰面滑动音效） | 保留，列入清单 |
| `BridgeStep.Awake` | `LevelRigidbody.Awake`（读冰面材质、订阅 `GameStateChanged`，开跑时重置刚体） | 保留，列入清单 |
| `ParallaxCloudMover.Update` | `CloudMover.Update` | 有意替换（局部坐标移动），保留 |
| `SecretStatue.OnTriggerEnter` | `OneTimeCollectable.OnTriggerEnter` | 有意替换（被照亮才收集），保留 |

## Decision

### 修复

`SoftCurrencyButton.OnDestroy` 改成 `protected virtual`，`ScrapButton.OnDestroy` 改成 `protected override`：原有方法体（退订 `DoubleRewardManager.OnRewardClaimed`）照旧先执行，最后调用 `base.OnDestroy()`。两处退订的是不同的事件，先后无关；选"子类在前"是为了原有代码的执行位置一行不动。`SnoutButton` 没有自己的 `OnDestroy`，虚方法对它没有影响。

行为上唯一的变化：销毁后的废料按钮不再收到 `PlayerChangedEvent`。不涉及 `UnityEngine.Random`、物理和执行顺序。

其余四处保留：基类方法有游戏效果（音效、刚体重置、移动、收集），现在调用它就改了游戏行为。

### 检查（namecheck 第 25 项，`tools/namecheck/HiddenMessages.cs`）

- 用 Roslyn 把 `Assets/Scripts` 下的全部脚本编成只引用 corlib 的编译（游戏类型能绑定，Unity 类型是错误类型），按播放器视角和 `UNITY_EDITOR` 各读一遍。
- 只报 GameCode 判定为第一方游戏代码的类，且继承链终点是 `MonoBehaviour` 或 `ScriptableObject`。
- 报：一个名字在 Unity 消息表里、非 `static`、非 `override` 的方法，而某个第一方基类声明了同名的实例方法（任何访问级别、任何参数：Unity 按名字查找）。
- 不报：方法体里调用了 `base.<同名>()`；`override`。
- 有意保留的写在 `tools/namecheck/known-hidden-messages.txt`（`类型.方法<TAB>原因`，类型不带命名空间）。清单里已经找不到的项也报错，所以清单只能变短；游戏代码整个不在 GameCode 范围内时（缺 `BasePart.cs`）不报陈旧项，由范围检查说明原因。
- 自测三例：各种隐藏形态（`private`/`private`、虚方法被 `new`、隔一层普通基类、`ScriptableObject`、`#if UNITY_EDITOR` 分支、把 `ScrapButton` 改回去）必须全部报出；`override`、调用基类的 `new`、静态基类方法、非 Unity 类必须不报；清单里的陈旧项必须报出。

## Alternatives considered

- **只修 `ScrapButton`，不加检查** — 最强的理由：全仓库只有这一处泄漏。否掉：Unity 消息隐藏不产生编译错误也不产生警告，下一次加子类就可能再犯，而属主订阅只兜 `EventManager` 的底，管不到 C# 事件（`OnRewardClaimed`）和其他清理。
- **把四处保留的也改成 `virtual`/`override`，子类不调用基类** — 最强的理由：意图写进代码，清单为空。否掉：这是反编译的玩法代码（`BasePart`、`LevelRigidbody`），改它们的方法签名超出本任务；行为不变的写法也要逐处审查，单独做更合适。
- **要求 `override` 的消息方法必须调用 `base`** — 最强的理由：`override` 不调用基类同样会跳过清理。否掉：大量基类的虚消息方法是空的钩子，规则会报出很多无害的写法；那是另一条规则，需要另做统计。
- **用 Unity 的 EditMode 测试按反射检查** — 否掉：只有源码结构就能判定，按 CLAUDE.md 优先放进不需要 Unity 的 Roslyn 检查。

## Consequences

- **收益**：新增的 Unity 消息隐藏在本地 `tools/check.py` 和 CI 上都会失败，并告诉作者改成 `protected virtual`/`protected override`。
- **代价与已知上限**：消息表是手写的，Unity 新增的消息要补进 `HiddenMessages.Messages`；只看第一方基类，基类在第三方程序集里时看不到；不管 `override` 是否调用基类；参数不同的同名方法也报（Unity 按名字查找，宁可多报）。每次检查多编两遍 `Assets/Scripts`。

## Verification

`python3 -I tools/check.py` 输出 `All checks passed.`；`dotnet tools/namecheck/bin/Release/net8.0/NameCheck.dll --self-test` 通过，覆盖上面三例。
