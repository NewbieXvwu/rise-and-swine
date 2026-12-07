# Agent Note: Play 模式测试的等待：超时不计 Mac 睡眠，主菜单要等新加载的

Status: implemented

## Problem

12-07 18:15 PR #324 的本地 Unity 检查里，`PlayModeSmokeTests` 程序集 14 个测试挂了两个，而 #324 只改局部变量名、IL 逐字节相同：

- `Batch1CrateTests.PopupCrateClosesWithItsButton`：「Timed out waiting for the close button's Intro1 to end.」，NUnit 记的耗时 9.7 s，这一步的上限是 15 s。
- `AutoBuildSampleTests.PigMechanicBuildsLevelOneInTheRecordedOrder`：「Timed out after 60s waiting for the build screen of level 1-1.」，耗时只有 5.2 s。

两个测试的上限都比它们的总耗时长，所以超时用的钟和 NUnit 量耗时的钟走得不一样。测试驱动（`Assets/Scripts/Game/TestSupport/` 里各个 `WaitFor`）用 `Time.realtimeSinceStartup` 算上限；测试框架的耗时和 `[Timeout]` 用 `Stopwatch`（`UnityWorkItem.cs`、`UnityTestExecutionContext.cs`），在 macOS 上是 `mach_absolute_time`，睡眠时不走。

那段时间 Mac 合着盖、用电池，`pmset -g log` 显示它从 17:18 起一直在睡眠和 DarkWake 之间来回：平常每 8 s 左右睡 2–4 s，18:22–18:28 之间有 28 s、171 s、48 s、49 s 的长睡眠，正是 Play 模式测试运行的时候。Editor 进程只在 DarkWake 里跑，`realtimeSinceStartup` 却把睡眠也算进去了。

关闭按钮那次的记录对得上：`Intro1` 是不循环、后面没排动画的条目，`SpineCompactAnimationState.Update` 在它到达终点的那一帧发 `Complete`，下一帧才清掉它发 `End`。报告里史诗元素和关闭按钮在同一帧（141141）complete，像是睡醒后第一帧一大步走完的样子（`GameTime` 把一帧的真实时间步长夹到 1 s）；同一帧里等待协程检查时 15 s 已经过了，`End` 要等下一帧，于是超时。`complete` 和 `end` 之间差一帧是原版 Spine 3.4 的行为，不是缺陷。#352 没有改 Play 模式测试的分组和顺序（仍是一个程序集一个请求），这两次失败也不是测试之间的顺序依赖。

另一个偶发失败是顺序依赖：PR #353 的本地检查里 `CutoverScreenSmokeTests.EveryCutoverScreenRuns` 报「The main menu has no SettingsPopup」，原样重跑又通过。Editor 日志里它紧跟在 `Batch1CrateTests.PopupCrateClosesWithItsButton` 后面跑，后者结束时停在主菜单。驱动调 `SceneManager.LoadScene("SplashScreen")` 后，场景要到下一帧才换，而它等主菜单的条件（活动场景叫 MainMenu、场景里有 `MainMenu`）被上一个测试留下的旧菜单当场满足；12 帧后找 `SettingsPopup` 时，开屏还没换回新的主菜单（`SplashScreenSequence` 要等资源包检查和配置数据），就找不到。`PlayModeSmokeTestSupport` 和 `WheelTraceTestSupport` 的等待一样；`Batch1CrateTestSupport`、`GoalAreaTestSupport`、`AutoBuildSampleTestSupport` 早已改成等 `sceneLoaded` 报来新的 MainMenu。

## Decision

`TestTimeout`（`Assets/Scripts/Game/TestSupport/TestTimeout.cs`）给测试驱动的等待计时：每次检查累加距上次检查的 `realtimeSinceStartupAsDouble` 差值，每次最多算 1 s，累计到上限才算超时。`WaitFor` 每帧检查一次，所以一帧最多算 1 s，和 `GameTime` 夹游戏自己的真实时间步长一样；Mac 睡眠或 Editor 进程被 `kill -STOP` 冻住时，醒来那一帧只算 1 s。

`AutoBuildSampleTestSupport`、`Batch1CrateTestSupport`、`CutoverScreenSmokeTestSupport`、`GoalAreaTestSupport`、`PlayModeSmokeTestSupport`、`WheelTraceTestSupport` 的 `WaitFor` 都改用它，超时的消息和上限不变。

从开屏启动游戏的驱动都等 `SceneManager.sceneLoaded` 报来一个新加载的 MainMenu，不再看活动场景的名字：`CutoverScreenSmokeTestSupport`、`PlayModeSmokeTestSupport`、`WheelTraceTestSupport` 照 `Batch1CrateTestSupport` 的写法改。游戏代码不变。

## Alternatives considered

- **改用 `Stopwatch` 计时** — 和测试框架的耗时、`[Timeout]` 用同一个钟，报出来的数对得上，也不计睡眠。但 `kill -STOP` 冻住 Editor 时 `Stopwatch` 照走（维护者离电时会这样冻住 Unity），醒来照样超时；每帧最多算 1 s 两种情况都挡住。
- **按帧数算上限** — 也不计睡眠。但同一个等待需要的帧数随机器负载变，上限很难定；场景加载这类等待本来就按真实时间走。
- **主菜单等待之后多等几帧** — Cutover 原本就等了 12 帧，开屏要多久取决于资源包检查和配置数据，帧数定不准；等新场景的加载事件不依赖时长。
- **把上限调大** — 171 s 的睡眠要把 60 s 的上限调到几分钟，测试真坏了要等很久才报；睡眠多长没有上界，调多大都不够。

## Consequences

- **收益**：Mac 合盖睡眠、Editor 被冻住都不会让 Play 模式测试在等待里超时；真没等到时仍按原来的上限报错，消息不变。测试从开屏启动时不再受上一个测试停在哪个场景影响。
- **代价**：一帧卡住超过 1 s（例如同步加载场景）时，这一帧也只算 1 s，真实等待时间会比上限长；整个测试仍受 `[Timeout]`（`Stopwatch` 时间）约束。测试驱动里新的等待要用 `TestTimeout`、新的开屏启动要等新加载的 MainMenu，都没有检查强制。
- 睡醒那一帧游戏的真实时间步长仍被夹到 1 s，游戏里按真实时间走的动画会一下走完一秒，这是游戏原有的行为，测试只是不再因此误报超时。
