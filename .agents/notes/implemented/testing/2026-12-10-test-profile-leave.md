# Agent Note: 测试存档用 TestProfile.Leave 收尾，先停自动存档再还原目录

Status: implemented

## Problem

Play 模式测试共用一次 Play 会话。驱动（`Assets/Scripts/Game/TestSupport/`）在 `Begin` 里用 `TestProfile.Use` 把 `GameProgress` 绑到临时存档目录，`End` 里把 `WPFPrefs.TestProfilePath` 还原。测试结束后游戏照常运行，`GameProgress` 手里仍是测试存档的数据，`EnableAutoSave` 仍为 true，`Update` 一看到改动就写回去。`SettingsData` 的文件路径在绑定时就定了，所以这些写入只会落在测试目录：目录被测试删掉后写入失败，`m_lastSaveOk` 变成 false 后不再重试。按现在的代码，日常存档不会因此被写：重新绑定只发生在 `ChangePlayer`，调它的只有 `GameProgress.Awake`（单例在一次 Play 会话里只启动一次）和 `TestProfile.Use`（指向下一个测试目录）。但测试结束后游戏不该再写任何进度：现在要靠写入“恰好失败”兜底，哪天有代码在路径还原成空以后重新绑定，写的就是 `ModLoaderBootstrap.ResolveSessionSaveDirectory()`，也就是维护者日常用的存档目录；而且九个启动游戏的驱动里两个收尾和其余不一样，新驱动照抄哪一个全凭运气。

审计 `TestProfile.Use` 的全部调用（#489 修复时发现 GoalArea 这一处）：

| 驱动 | 收尾时停自动存档 |
|---|---|
| `PlayModeSmokeTestSupport`、`CutoverScreenSmokeTestSupport`、`Batch1CrateTestSupport` | 停（各自用反射写 `EnableAutoSave`，找不到属性时静默跳过） |
| `AutoBuildSampleTestSupport`、`BalloonSandbagSampleTestSupport`、`BuildUiSampleTestSupport`、`ContraptionSampleTestSupport` | 停，再把之前的 `m_data`、`m_currentPlayer` 和自动存档开关一起还原 |
| `GoalAreaTestSupport`、`WheelTraceTestSupport` | **不停**，只还原路径 |
| `ModLoaderTestSupport.SaveContraptionIntoDirectory` | 只为写一个蓝图临时换目录；调用时游戏没在运行（空场景），`Use` 的重新绑定用不上 |

`SaveCompatTestSupport` 和 `PartSampleTestSupport` 只直接改 `TestProfilePath`，不调 `Use`，也不启动游戏，不在此列。

## Decision

- `TestProfile.Leave(previousProfile)` 是结束测试存档的唯一出口：先调 `GameProgress.StopAutoSaveForTests()`（仅 Editor，替代各处按名字反射 `EnableAutoSave`），再还原 `TestProfilePath`。下一个测试的 `Use`（或下一次启动的 `GameProgress.Awake`）会重新打开自动存档。
- 九个启动游戏的驱动的 `End` 都改调 `Leave`。四个样本驱动先 `Leave`，再还原之前的进度对象和自动存档开关；同一次调用里改了先后，中间不跑帧，最终状态不变。`ModLoaderTestSupport` 写蓝图改成和 `SaveCompatTestSupport` 一样只临时改路径，不再调 `Use`；`EndVanillaMainMenuCheck` 直接调 `StopAutoSaveForTests`。
- namecheck 第 26 项（`tools/namecheck/TestProfileChecks.cs`）：游戏代码里调了 `TestProfile.Use` 的类型（顶层类型连同嵌套类型，partial 各部分合在一起，读所有 `#if` 分支）必须也调 `TestProfile.Leave`，并且不能自己给 `TestProfilePath` 赋值。self-test 第 32 项给出两种违规和一个 partial 跨文件的合规写法。

## Alternatives considered

- **在 Play 模式冒烟的公共收尾里断言自动存档已关、日常存档没被改** —— 能直接看到结果，也能覆盖“`Leave` 写了却没在收尾里跑”的情况。但驱动分散在多个测试程序集（冒烟、动画、Mod 加载），没有共用的 setup；要在每个测试后比对日常存档目录，就得先在测试里解析出日常目录再做快照，这本身就要碰那个目录。namecheck 不用 Unity、每次 `tools/check.py` 都跑，能拦住最常见的错法：照抄驱动时漏掉停自动存档。所以选静态检查。
- **只给 GoalArea 和 WheelTrace 各补三行反射** —— 改动最小。但停自动存档的反射已经抄了七份（三个冒烟驱动、四个样本驱动），再抄只会再漏；反射找不到属性时静默跳过，也违反“查找失败必须报错”的规矩。
- **把 `EnableAutoSave` 改成 internal，驱动直接赋值** —— 不用新方法。但游戏代码里任何地方都能打开或关闭自动存档；只开放一个 Editor 下的“停止”入口，测试能做的事就只有这一件。

## Consequences

- **收益**：任何调 `TestProfile.Use` 的测试结束后游戏都不再定时自动存档（四个样本驱动把会话原来的进度和自动存档开关原样恢复，是有意的例外）；暂停、退出时的保存和显式的 `GameProgress.Save()` 不受这个开关管，但 `SettingsData` 的路径在构造时就定了，它们写的仍是测试自己的文件夹。`UserSettings`（`Settings.xml`）不随 `TestProfile` 切换，测试里改设置会写到日常文件，这是另一个缺口，留给后续修复；新驱动漏写 `Leave` 时 `tools/check.py` 当场失败。
- **代价与已知上限**：检查只按语法认 `TestProfile.Use(...)` / `TestProfile.Leave(...)`，经 `using static` 或别名的调用看不见；它也只确认类型里调了 `Leave`，不确认 `Leave` 真的在收尾时运行。`Leave` 不处理 `UserSettings`（`Settings.xml`）和蓝图目录：它们按当前路径读写，路径还原后照常落到原来的地方，这一点与改动前相同。

## Verification

- `python3 -I tools/check.py`（含 namecheck 第 26 项）和 `tools/namecheck` 的 `--self-test`（第 32 项）。
- 把 `GoalAreaTestSupport.End` 里的 `TestProfile.Leave` 换回直接赋值，namecheck 报出该文件的两条问题。
