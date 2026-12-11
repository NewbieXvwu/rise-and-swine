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

`TestTimeout`（`Assets/Scripts/Game/Core/TestTimeout.cs`；12-11 为 H5 2a 从 `TestSupport/` 移来，namespace 改成 `RiseAndSwine.Core`）给测试驱动的等待计时：每次检查累加距上次检查的 `realtimeSinceStartupAsDouble` 差值，每次最多算 1 s，累计到上限才算超时。`WaitFor` 每帧检查一次，所以一帧最多算 1 s，和 `GameTime` 夹游戏自己的真实时间步长一样；Mac 睡眠或 Editor 进程被 `kill -STOP` 冻住时，醒来那一帧只算 1 s。

`AutoBuildSampleTestSupport`、`Batch1CrateTestSupport`、`CutoverScreenSmokeTestSupport`、`GoalAreaTestSupport`、`PlayModeSmokeTestSupport`、`WheelTraceTestSupport` 的 `WaitFor` 都改用它，超时的消息和上限不变。

从开屏启动游戏的驱动都等 `SceneManager.sceneLoaded` 报来一个新加载的 MainMenu，不再看活动场景的名字：`CutoverScreenSmokeTestSupport`、`PlayModeSmokeTestSupport`、`WheelTraceTestSupport` 照 `Batch1CrateTestSupport` 的写法改。游戏代码不变。

### 12-08 复查：漏掉的等待和 tools 自测的时间上限

12-08 `AudioOutputTests.ListenerPauseFreezesAndResumesEveryClock` 又因为跨过一次系统睡眠而失败（PR #395 给那组测试换成了回放时钟）。之后把所有测试、测试驱动和 tools 自测里依赖墙钟的地方都过了一遍。C# 一侧逐个读了 `Thread.Sleep`、`WaitForSeconds*`、`Stopwatch`、`realtimeSinceStartup`、`DateTime.Now/UtcNow`、`unscaledDeltaTime`、`Time.time` 的用处；Python 一侧用 `ast` 找出 `time.sleep`、`time.monotonic`，以及所有拿流逝时间做断言的地方。

**改用每帧最多 1 s 计时的等待：**

- `BalloonSandbagSampleTestSupport.WaitFor` 当时漏改了，仍拿 `realtimeSinceStartupAsDouble` 算截止时间，现在改用 `TestTimeout`。
- `Batch1CrateTestSupport` 等 `ScrapDuplicateParts` 收尾的 2.5 s 原来减的是 `Time.unscaledDeltaTime`。这个值不夹，睡醒后一帧就能把 2.5 s 用完；游戏那边的 2 s 减的是 `GameTime.RealTimeDelta`，一帧最多 1 s。现在测试改用 `TestTimeout`，和游戏按同样的方式计时，所以测试不会比游戏先等完。12-10 起这段固定等待换成了等游戏把废料图标重新显示出来（`ScrapDuplicateParts` 收尾的那一步），上限 15 s 仍用 `TestTimeout` 计，见 [Play 模式冒烟测试提速](../../implemented/testing/2026-12-10-faster-playmode-smoke.md)。
- `PhysicsReplay` 等资源包加载的 30 s 改用 `TestTimeout`。为此 `TestTimeout` 的编译条件放宽到 `UNITY_EDITOR || RS_PLAYER_REPLAY`，和 `PhysicsReplay.cs` 一样。
- `ModLoaderSessionPlayTests` 等主菜单的 60 s 原来用 `realtimeSinceStartup`，`PhysicsReplayTests` 等 `rs_sim.py` 状态文件的 60 s 原来用 `DateTime.UtcNow`。这两个测试程序集引用不到 Assembly-CSharp，所以就地写了同样的累加：每帧最多算 1 s。

**没改的，及原因：**

- `SimHost`、`SimAttempt` 等资源包的 30/60 s 也用 `realtimeSinceStartup`。它们是每个 player 都会编译进去的代码，不属于测试驱动；要改，就得把 `TestTimeout` 搬进正式代码。会碰上的只有“Mac 恰好在 SimHost 加载资源包时睡着”这一种情况，所以先记在这里。
- NUnit `[Timeout]` 按 `Stopwatch` 计时，不算睡眠时间，上限也宽，不用改。
- 动画测试一律设了 `Time.captureDeltaTime`，`SpineCompactPlaybackBatchTests` 自己注入真实时间步长，`DisableAfterAnimationTests` 的 `WaitForSeconds(1f)` 只是等待，后面的断言和时长无关。
- namecheck 自测 `save-key-source` 那个 10 s 的上限：正常只要毫秒，退化后要走 2^20 条路径，余量足够。
- `CutoverScreenSmokeTestSupport` 把网络检查时间设到 `realtimeSinceStartup + 3600`，只是一个“很久以后”，不是等待。

**tools 自测：“立即结束”类测试的上限。** 12-08 晚上负载约 14 时，`test_local_unity_check_editor_exit` 的两个信号测试（慢 fetch、慢 recompile）在 `tools/check.py` 里失败过；单独跑和整套 `tools/ci` 连跑三遍（负载 37）都通过。这类测试要证明的是：某一步立即结束，不去等一个会睡 60–70 s 的替身。原来的上限只有 5–15 s，还要容下检查脚本自己的启动和退出处理，而 `check.py` 同时跑着别的检查时，这部分正好会变慢。现在的取法是：上限低于退化后最短要花的时间，也就是替身睡的时长、被测代码不该等满的那个超时。比如慢 fetch 睡 68.5 s，上限放到 30 s；等待间隔从 30 s 改成 50 s 后，上限是 25 s；停止 Editor 的单次调用上限从 20 s 改成 50 s 后，测试上限是 25 s。每处的注释写了退化时要多久。

“就绪等待”和“冒烟等待”两个测试改成从替身开始挂起时计时，并检查那次调用请求的 `--timeout` 不超过剩下的时间。原先从检查开始时计时，退化时整体只要约 31 s，离 30 s 的上限太近。原先的冒烟等待只给 2 s，第一次 2 s 停顿就把时间用完了，`GetActiveScene` 的 eval 根本走不到，所以那个测试并没有测到它的等待（DeepSeek 对 #402 的审查）。现在给 5 s。把被测脚本改回“调用拿满 30 s”后，两个测试都约 31 s 失败；正常情况下分别约 6 s 和 10 s 通过。这样负载高也不误报，代码退化了照样会失败。`test_editor_lock` 里原先用 `sleep(0.5)` 猜“持锁进程已经拿到锁”，现在改为等它把 PID 写进锁文件（`wait_for_lock_file`）。负载高时，0.5 s 内等待者可能先拿到锁，那样“等不到就以 75 退出”那个测试就会误报。

**检查（12-08）。** 只靠约定，下一个测试还会再用 `Thread.Sleep` 或 `realtimeSinceStartup` 计时，所以 namecheck 加了 `WallClockTestChecks`（README 第 30 项）。范围是 `Assets/Tests` 下和 `TestSupport` 目录里的所有第一方 C# 文件，每个 `#if` 分支都读。Roslyn 用运行库和一份 Unity 时钟的桩来绑定名字，拦下这些用法：`Time.realtimeSinceStartup*`、`Time` 的各个 unscaled 时间、`EditorApplication.timeSinceStartup`、`DateTime.Now/UtcNow/Today`、`DateTimeOffset.Now/UtcNow`、`Environment.TickCount*`、`Thread.Sleep`、`Task.Delay`，以及对 `Stopwatch`、`WaitForSecondsRealtime` 的任何引用。别名、`using static`、全名都算；注释、字符串、`nameof`、`typeof`、别处同名的类型不算。

豁免的只是 `TestTimeout.cs` 里的 `TestTimeout` 类，别的文件里再声明一个同名的类不算。其余留下的读法列在 `WallClockTestChecks.Allowed` 里，按“文件 + `类型.成员` + API”登记，写明理由和读的次数，现在共四条：

- Cutover 把网络检查时间设到一小时后；
- `ReplayHooksAreInert` 比较两个时钟；
- `ModLoaderSessionPlayTests` 和 `PhysicsReplayTests.WithSimHost` 里就地写的“每帧最多 1 s”计数。

读的次数按每处出现计，同一行写两次就是两次。次数多了或少了都报错；在被允许的方法里换成另一种时钟，也报错；没有对上任何读法的条目同样报错。别名在用到它的地方报，`using` 指令本身不报。文件通过 `Sources` 读取，这样 RenameMembers 检查的是改名后要写出的文本。以上几点来自 DeepSeek 对 #417 的审查：原先的允许名单只认方法、不认 API，同一行的几次读法也只算一次。

为什么不用 style-debt 那种计数基线：它按文件计数，同一文件里新加一次读法也会被已有的配额掩盖。允许名单按方法登记，每条都写理由，读法一变就需要人重新看。

## Alternatives considered

- **改用 `Stopwatch` 计时** — 和测试框架的耗时、`[Timeout]` 用同一个钟，报出来的数对得上，也不计睡眠。但 `kill -STOP` 冻住 Editor 时 `Stopwatch` 照走（维护者离电时会这样冻住 Unity），醒来照样超时；每帧最多算 1 s 两种情况都挡住。
- **按帧数算上限** — 也不计睡眠。但同一个等待需要的帧数随机器负载变，上限很难定；场景加载这类等待本来就按真实时间走。
- **主菜单等待之后多等几帧** — Cutover 原本就等了 12 帧，开屏要多久取决于资源包检查和配置数据，帧数定不准；等新场景的加载事件不依赖时长。
- **把上限调大** — 171 s 的睡眠要把 60 s 的上限调到几分钟，测试真坏了要等很久才报；睡眠多长没有上界，调多大都不够。

## Consequences

- **收益**：Mac 合盖睡眠、Editor 被冻住都不会让 Play 模式测试在等待里超时；真没等到时仍按原来的上限报错，消息不变。测试从开屏启动时不再受上一个测试停在哪个场景影响。
- **代价**：一帧卡住超过 1 s（例如同步加载场景）时，这一帧也只算 1 s，真实等待时间会比上限长；整个测试仍受 `[Timeout]`（`Stopwatch` 时间）约束。新的开屏启动要等新加载的 MainMenu，这一点没有检查强制。测试代码读墙钟则由 namecheck 第 30 项拦下（见下文 12-08 的检查）。
- 睡醒那一帧游戏的真实时间步长仍被夹到 1 s，游戏里按真实时间走的动画会一下走完一秒，这是游戏原有的行为，测试只是不再因此误报超时。
