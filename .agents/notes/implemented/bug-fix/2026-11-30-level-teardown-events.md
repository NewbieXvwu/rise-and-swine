# Agent Note: 关卡拆除时的事件异常让旧关卡的游戏模式一直挂在 UIEvent 上

Status: implemented

## Problem

全关卡截图扫描（`tools/screenshots/capture.py --editor`）里有两个现象：离开 `scenario_58`（关卡选择里的 1-11）后报一次 `MissingReferenceException`；之后第 6 章夜间关 6-06～10、6-21～25、6-36～40 开跑时 `LightManager.OnGameStateChanged` 抛 `NullReferenceException`，开跑镜头全部失败。只跑第 6 章不出现。

在未修改的代码上完整扫描一遍，拿到的调用栈说明两者是同一条因果链：

1. `scenario_58` 带 `RotationTutorial`。旋转教程没完成时，它在 `Start` 里订阅 `GameStateChanged`，并把指针和旋转图标实例化成独立的场景根物体。场景卸载时这两个物体可能先于 `LevelManager` 被销毁；`LevelManager.OnDestroy` 发出最后一次 `SetGameState(Undefined)`，`RotationTutorial.Pointer.Show(false)` 对已销毁的 `GameObject` 调 `SetActive`，抛 `MissingReferenceException`。
2. 异常从 `EventManager.Send` 一路抛出 `LevelManager.OnDestroy`，后面的 `m_gameMode.CleanUp()` 没有执行。`GameMode.Initialize` 订阅的 `UIEvent` 和 `Pig.PigOutOfBounds` 就再也没退订：旧关卡的 `GameMode` 留在多播委托里，而且排在后来所有关卡的游戏模式前面。
3. 之后每次发 `UIEvent.Play`，旧 `GameMode.ReceiveUIEvent` 先跑。旧 `LevelManager` 的状态是 `Undefined`，于是走 `Continue` 分支，`BaseGameMode.SetGameState` 把它变成 `Running`，再把 `GameStateChanged(Running, Undefined)` 发给当前关卡的全部处理者，这时当前关卡的装置还没克隆出来。夜间关的 `LightManager` 读 `ContraptionRunning.FindPig()` 时抛 `NullReferenceException`，异常又打断了这次 `UIEvent` 的多播，当前关卡自己的 `GameMode` 根本收不到 Play，装置就启动不了。非夜间关不抛异常，但每次开跑都会先收到一次多余的 `Running`。

玩家看得到的后果：在 1-11 的旋转教程完成前离开这一关后，本次游戏进程里每个 UI 事件（开跑、暂停、预览、下一关、回关卡选择）都会先交给已经死掉的游戏模式处理，直到重启游戏。第 6 章夜间关按开始键没有反应；其他关卡开跑时 HUD 先切到一次飞行状态，截图扫描里看到的道具按钮随会话不同，就是这个原因。

## Decision

- `LevelManager.OnDestroy` 把 `SetGameState(Undefined)` 放进 `try`，`m_gameMode.CleanUp()` 放进 `finally`。`Initialize` 和 `CleanUp` 这对订阅/退订不再依赖最后一次状态变化的处理者都不抛异常；异常照常抛出，照常进控制台。
- `RotationTutorial.Pointer.Show` 对指针和旋转图标先判断物体是否还在，和 `Tutorial.Pointer.Show`、同一方法里的 `m_clickIndicator` 原有写法一致。拆除时不再抛异常，排在后面的 `GameStateChanged` 处理者也能收到 `Undefined`。
- 顺带补上审计时发现的另外两处只订阅不退订（没有复现，靠读代码确认）：
  - `CakeRaceMode.CleanUp` 退订 `TimeBombExplodeEvent`。原来只有 `EndRace` 退订；从暂停菜单退出进行中的蛋糕赛时，旧模式会收到下一场比赛的炸弹爆炸事件，对已销毁的关卡再结算一次。
  - `MainMenu.OnDestroy` 退订 `PlayerChangedEvent`。原来每进一次主菜单就多挂一个处理者；切换玩家时，已销毁的主菜单会各自实例化一个隐藏的制作人员菜单留在当前场景。

改动的处理者一览：`LevelManager.OnDestroy`（`GameMode.ReceiveUIEvent`、`GameMode.OnPigOutOfBounds` 的退订现在总会执行）、`RotationTutorial.ReceiveGameStateChanged` 经由 `Pointer.Show`、`CakeRaceMode.OnTimeBombExplode`、`MainMenu.OnPlayerChanged`。

`EventManager.Send` 不变：一个处理者抛异常仍会中断其余处理者。

## Alternatives considered

- **在 `EventManager.Send` 里逐个处理者 `try/catch` 并记日志** — 一个处理者出错不再连累别的处理者，以后再出类似 bug 也不会漏状态；但它会掩盖这次这种订阅泄漏，旧 `GameMode` 照样挂着、照样先处理每个 UI 事件，只是不再抛异常。它还改变了所有事件的异常语义，每次发送都要分配调用列表。根源修好后没有剩下需要它兜底的已知情况，所以不加。
- **把 `CleanUp` 挪到 `SetGameState(Undefined)` 之前** — 同样能保证退订；但会改变拆除顺序，`GameMode` 在最后一次状态变化里还订阅着 `UIEvent`，处理者可能在这次状态变化里发 UI 事件。`try/finally` 保持原顺序。
- **拆除时不再发 `Undefined`** — 最省事；但这是原版行为，所有订阅 `GameStateChanged` 的对象（包括常驻的 `MusicManager`，它对这个状态只做通用的原生音乐检查）都会在拆除时收到它，删掉会改变它们看到的事件序列。

## Consequences

- **收益**：在旋转教程未完成时离开 1-11 后，游戏不再带着一个死掉的游戏模式继续跑；第 6 章夜间关可以正常开跑。截图扫描的开跑镜头不再随 Editor 会话变化，可以重新评估是否改用严格阈值（见 [每关截图对比](../testing/2026-11-30-screenshot-comparison.md)）。
- **代价与已知上限**：只修了拆除时实际抛异常的处理者。拆除时对象的销毁顺序没有保证，以后新增的 `GameStateChanged` 处理者如果在 `Undefined` 上碰别的场景物体，还会中断其余处理者；不过 `GameMode` 已经不会再因此泄漏。让这一类泄漏在结构上不再可能的提案见 [属主订阅](../../proposed/architecture/2026-12-10-owner-scoped-event-subscriptions.md)。蛋糕赛和主菜单两处没有实际复现。正常路径上不抛异常时，代码行为与原来逐条相同，`UnityEngine.Random` 的调用次数和顺序不变。

## Verification

- 未修改代码，完整截图扫描（1920x1080）：15 个夜间关开跑镜头失败；控制台有 1 次 `RotationTutorial.Pointer.Show` ← `LevelManager.OnDestroy` 的 `MissingReferenceException`，15 次 `LightManager.OnGameStateChanged` ← `LevelManager.SetGameState` ← `GameMode.ReceiveUIEvent` 的 `NullReferenceException`。
- 修改后完整扫描：568 张全部拍到，没有失败；这两类异常消失。剩下的错误与拆除无关，修复前后都有（`Pig.SetExpression` 引用缺失的恐惧音效、沙盒关卡选择页按钮的数据问题、`level/race/R-1` 自动建造里的 `NullReferenceException`）。
- 同一段序列 `--filter '^level/(Episode1LevelSelection/1[0-2]|Episode6LevelSelection/(0[7-9]|10|21))'`：修改前 6 个错误，5 个开跑镜头失败；修改后错误数 0，16 张全部拍到。
- 物理严格回放按 `tools/physics-replay/README.md` 的方式跑（`ReleaseBuildSteps.StageAssetBundles` 暂存包，关掉常驻 Editor 后 `unity test "$PWD" --mode PlayMode --filter PhysicsReplayTests.Strict --timeout 1800 -- -job-worker-count 0`）：修改前后都通过。在跑过截图扫描的同一个常驻 Editor 里跑，修改前后都在 `episode_2/course_02` 起出现同样一批哈希不符，那次用的是 `Assets/Build AssetBundles` 打的包、而且不是新会话，不符合回放的前提；两版结果一样，与本改动无关。
