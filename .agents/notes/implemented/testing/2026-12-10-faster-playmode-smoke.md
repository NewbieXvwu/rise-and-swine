# Agent Note: Play 模式冒烟测试提速：跳过关卡预览的空等，战利品箱收尾改为按条件等

Status: implemented

## Problem

合并队列的本地 Unity 检查一批约 25 min，`RiseAndSwine.PlayModeSmokeTests` 程序集占 175 s。Edit Mode 的慢测试由 PR #492（资源扫描测试提速）处理，这里只看 Play 模式。

测试驱动（`Assets/Scripts/Game/TestSupport/`）里的等待几乎都是按条件等的，只有一处固定等待：`Batch1CrateTestSupport` 在最后一个废料动画结束后再空等 2.5 s，等 `LootCrateButton.ScrapDuplicateParts` 收尾。Editor 批处理模式下帧率约 3000 fps，按帧数的 `Settle` 只占毫秒级。剩下的时间要看分阶段的数据，就给集成 Editor 的日志逐行加时间戳（只读 tail，不占 Editor 锁），用队列一次检查里的 Play 模式运行来看：

- 从开屏进主菜单约 0.1–0.3 s，加载场景本身几十到一百多毫秒，都不是瓶颈。
- `LevelStub` 加载完后，要过几秒才到建造界面，这段时间日志里什么都没有。原因是关卡开场的相机预览：`LevelManager` 先进入 `GameState.Preview`，相机停在预览路径的第一个点上，直到 `PreviewTime` 超过 `m_previewWaitTime`（或玩家点一下），然后转入 `PreviewMoving` 平移，平移结束 `CameraPreviewDone` 才进 `Building`。驱动只等 `Building`，每进一关都白等这一段。冒烟测试一共进约 10 次关卡（1-1、S-F、R-1、蛋糕赛），动画测试的 `GoalAreaTestSupport` 也进一次。
- 战利品箱三个测试各 16–20 s，大头是按真实时间播放的开箱、跳出、废料动画，这是要测的东西本身。

## Decision

**关卡预览。** 新增 `LevelPreviewWait.End()`（`Assets/Scripts/Game/TestSupport/LevelPreviewWait.cs`，仅 Editor）：当前 `levelManager` 处于 `Preview` 时，把 `PreviewTime` 设成正无穷。下一次 `LevelManager.Update` 里 `UpdatePreview` 的判断 `m_previewTime > m_previewWaitTime` 成立，走的就是等待到点时的同一个 `SetGameState(PreviewMoving)`；进入 `PreviewMoving` 时 `BaseGameMode`/`CakeRaceMode` 把 `PreviewTime` 置回 0，平移仍按原速播完，`CameraPreviewDone` 照常决定进 `Building` 还是 `ShowingUnlockedParts`。不在 `Preview` 状态时它什么也不做。

驱动里每个“等关卡到建造界面”的 `WaitFor` 条件，每帧先调一次它：`Batch1CrateTestSupport`（关卡模式）、`BuildUiSampleTestSupport.LoadLevel`、`CutoverScreenSmokeTestSupport`（蛋糕赛和 1-1）、`AutoBuildSampleTestSupport`、`ContraptionSampleTestSupport`、`BalloonSandbagSampleTestSupport`、`GoalAreaTestSupport`。超时上限和消息不变。

`PlayModeSmokeTestSupport`（`MainMenuToLevelCompleteAndSave`）例外，故意不调，让预览等到时长自己结束。全部驱动都推 `PreviewTime` 的话，`LevelManager.UpdatePreview` 一旦不再走超时那一支，每关都会卡在预览第一个点上，所有测试却照样通过；留这一个测试走自然等待，这条路径才仍有覆盖，代价是这个测试多花一次 1-1 的预览等待（DeepSeek 对 #500 的审查）。

**战利品箱收尾。** `ScrapDuplicateParts` 对每个重复零件：等跳出动画结束，播废料动画，按 `GameTime.RealTimeDelta` 等 2 s，然后把这个零件图标根节点下的子物体全部 `SetActive(true)`，其中包括 `SetScrapIcon` 建好后隐藏的废料图标；最后一个重复零件做完这一步，协程就结束了。驱动在开箱前取每个重复零件所在的格子（`element.transform.parent`，`SetIcon` 把零件挂在这里，不用反射读 `m_iconRoots`），记下格子里隐藏着的子物体，也就是废料图标；一个都没有就直接失败，免得后面的等待条件一开始就成立。收尾时等记下的每个图标都还在、仍挂在原来的格子下、并且已经激活。只看“格子里没有隐藏的子物体”不够：图标被销毁或挪走时这个条件同样成立（GPT 对 #500 的审查）。上限 15 s（`ShortTimeout`），用 `TestTimeout` 计时。游戏按 `rewardElements` 的序号取格子；`LootCrateOpenDialog` 按格子顺序逐个加入元素，两者一致，万一不一致，这个测试会因为图标没亮而失败。实测最后一个废料动画（约 3.7 s）播完时，游戏那 2 s 早已过去，所以这个等待基本当帧就满足。

游戏代码不改：没有动物理、`Random` 的调用顺序，也没有把逻辑在 `Update`/`FixedUpdate` 之间挪动。断言一条没少，测试一个没删；被测路径上唯一少掉的是其余驱动里预览第一个点上的停留，见 Consequences。

## 实测

同一个集成 Editor、同一次会话（`editor_lock.py` 下，12-10 06:05–06:11），先跑 origin/main 3be98df5f，再跑本分支 2ecd1dd87，两个程序集全部通过（18/18、55/55），四份录制样本（BuildUi、AutoBuild、BalloonSandbag、Contraption）都一致。那次测量时 `MainMenuToLevelCompleteAndSave` 也跳过了预览等待，之后按审查意见改回自然等待，它会回到约 11.8 s，下表其余各项不受影响：

| 测试 | 之前 | 之后 |
|---|---|---|
| BuildUiSampleTests.BuildScreenAnswersAsRecorded（3 关） | 39.3 s | 35.3 s |
| CutoverScreenSmokeTests.EveryCutoverScreenRuns（2 关） | 32.1 s | 29.1 s |
| Batch1CrateTests.InLevelCrateOpensWithTimeStopped | 26.2 s | 21.7 s |
| Batch1CrateTests.PopupCrateClosesWithItsButton | 19.6 s | 15.1 s |
| Batch1CrateTests.PopupCrateClosesWithEscape | 19.6 s | 14.8 s |
| PlayModeSmokeTests.MainMenuToLevelCompleteAndSave | 11.8 s | 9.9 s（合并版回到约 11.8 s） |
| AutoBuildSampleTests.PigMechanicBuildsLevelOneInTheRecordedOrder | 10.3 s | 8.3 s |
| ContraptionSampleTests.ContraptionAnswersAsRecorded | 6.6 s | 4.6 s |
| BalloonSandbagSampleTests.BalloonsAndSandbagsStartAsRecorded | 6.2 s | 4.2 s |
| GoalAreaPlaybackTests.GoalBoxFinishesTheLevelAndPlaysBothClips（AnimationTests） | 7.3 s | 5.3 s |
| **PlayModeSmokeTests 程序集** | **174.6 s** | **146.0 s** |
| **AnimationTests 程序集** | **10.2 s** | **8.1 s** |

每进一关省下的是这一关的 `m_previewWaitTime`，它来自关卡数据，各关不同：只进 1-1 的测试（AutoBuild、Contraption、BalloonSandbag、GoalArea、冒烟测试）都省了 2.0 s，与 1-1 的 2 s 一致；BuildUi 进 1-1、S-F、R-1 三关，共省 4.0 s，其中 R-1 为 1 s；Cutover 进蛋糕赛 R-1 和 1-1，省 2.9 s。战利品箱弹窗两个测试省了 4.5–4.8 s，比 2.5 s 多；队列前几次检查里同一测试在 17.6–20.7 s 之间浮动，多出的部分在噪声范围内。

## Alternatives considered

- **用 `Time.timeScale` 或 `Time.captureDeltaTime` 让游戏时间跑得比真实时间快**：省得最多，关卡跑完、结算动画、开箱动画都能压缩。否掉：这改变了被测流程本身的条件。物理每帧走的步数变了，按 `Time.deltaTime` 走的逻辑（相机、计时、预览平移）每帧步长也变了；战利品箱关卡模式要测的正是“时间停住、只有真实时间时钟在走”；`GameTime.CaptureRealtime` 是截图工具的钟，测试改用它，测的就不是游戏平时的钟了。
- **模拟一次点击跳过预览**（`UpdatePreview` 会检查鼠标或触摸，`CameraPreview` 被点后平移加速 6 倍）：最贴近玩家操作，还能顺带压缩平移。否掉：要往 Input System 注入假的指针事件。这个状态是全局的，点击还会经 `GuiManager` 落到预览菜单的控件上，可能触发其他行为；推 `PreviewTime` 只走等待到点的那一条转换。
- **几个测试共用一次开屏启动或同一关**（OneTimeSetUp）：每个测试都要从开屏启动，`TestProfile.Use` 换存档目录后靠重新启动来加载新存档；开屏到主菜单只要零点几秒，省不了多少，却会让测试之间互相依赖。三个战利品箱测试也不能共用一个箱子，关闭方式各不相同。
- **把 2.5 s 的固定等待缩短**：仍然是在猜游戏要等多久；等图标重新显示，说明游戏确实做完了收尾，又不怕机器忽快忽慢。

## Consequences

- **收益**：每次本地 Unity 检查的 Play 模式部分少约 29 s（冒烟程序集实测 −28.6 s，恢复冒烟测试的自然预览等待后约 −26.6 s；动画程序集 −2 s）。战利品箱收尾现在等的是游戏实际完成的那一步，不再是一个固定时长；开箱前还会检查废料图标确实建好并隐藏着。
- **代价**：除 `MainMenuToLevelCompleteAndSave` 外，测试不再覆盖预览第一个点上的那段停留；“等待到点后自己进入平移”这条路径只剩那一个测试覆盖。这段时间里没有断言，相机停着、动态物体也还没激活；平移和 `CameraPreviewDone` 仍然照常执行。驱动里新写的“等建造界面”要记得调 `LevelPreviewWait.End()`，否则只是慢，不会出错；没有检查强制这一点。
- `LevelManager.PreviewTime` 的公开 setter 本来就有，游戏代码没有为此改动。以后有人改 `UpdatePreview` 的判断方式（比如不再读 `m_previewTime`），这个跳过就不再起作用，测试会退回原来的速度，结果不受影响。
- 剩下的时间主要花在真实时间的游戏流程上：关卡数据加载、预览平移、关卡跑到终点、结算和开箱动画。不改变时间流速的话，测试驱动这边已经没有明显可省的空等了。
