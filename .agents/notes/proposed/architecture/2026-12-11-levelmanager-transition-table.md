# Agent Note: LevelManager 的状态机先落成转移表，不做状态对象

Status: proposed

## Problem

H5 第 5 步（[phase-h5.md](../../../../docs/plans/phase-h5.md)）要整理 `LevelManager` 的关卡状态机。整理之前要先回答三件事：代码今天到底实现了哪些转移，哪些看起来不对但定义了现有行为，以及用什么证明整理后行为没变。

机制（`Assets/Scripts/Game/Levels/LevelManager.cs`、`GameMode.cs`、`BaseGameMode.cs`、`CakeRace/CakeRaceMode.cs`）：

```csharp
public void SetGameState(GameState newState)
{
	GameState previousState = this.gameState;
	this.gameState = m_gameMode.SetGameState(this.gameState, newState);
	EventManager.Send(new GameStateChanged(this.gameState, previousState));
}
```

`GameMode.SetGameState(current, requested)` 是抽象方法，`BaseGameMode` 和 `CakeRaceMode` 各有一个 `switch (newState)`：先跑被请求状态的副作用，再返回要存的状态。由此得到今天的全部语义：

- **从不拒绝请求。** 两个模式都把 `newState` 原样返回（`Continue` 除外），所以"哪些转移存在"完全由 46 个请求点各自的条件决定，没有一处集中写着。
- **先跑副作用，后存状态，最后发事件。** 模式处理期间 `levelManager.gameState` 读到的还是旧状态。
- **状态没变也发 `GameStateChanged`。**

`GameStateChanged` 有 20 个接收方，其中 `LevelRigidbody`、`Bridge`、`PressureButton`、`WindArea`、`Goal` 管物理，`AncestorPig` 在 `Building` 和 `Running` 上调 `UnityEngine.Random`。所以转移的顺序、次数和副作用顺序都是行为。

失败条件：一个重构改了某次转移的副作用顺序、多发或少发一次 `GameStateChanged`、多调或少调一次 `UnityEngine.Random`，或者让某个转移出现或消失。今天能看见这些的只有严格回放，而它只覆盖从 XML 蓝图搭出装置后的 `Building`/`Running`（H5 安全网表）。

计划原文写的"24 个状态、69 处 `SetGameState`、14 个文件"是文本计数（含 override 声明和定义本身）。按 Roslyn 绑定，`origin/main` `3f5afc66` 上是 46 个游戏代码请求（8 个文件）加 27 个工具请求（Editor 测试驱动、回放、截图工具，7 个文件）。

## 现状：代码实际实现的状态机

完整的表由 `tools/namecheck/GameStateTable.cs` 从代码生成：[docs/architecture/game-states.md](../../../../docs/architecture/game-states.md)。它列出每个请求的条件和这些条件允许的源状态、两个模式对每个被请求状态按顺序执行的语句（附带可能触及的 `UnityEngine.Random`、`Time.timeScale`、刚体标志、事件、`GameProgress` 写入）、实际存下的状态、全部接收方和读取方。它是静态上界：工具只求值"当前状态与常量的比较"，看不懂的条件一律当作任何状态都可能。下面是读表和读代码得到的结构。

### 谁请求什么

| 场景 | 请求 | 源状态（静态） |
|---|---|---|
| 进关 | `OnDataLoaded` → `Preview` | 任意（实际是初始的 `Undefined`） |
| 拆除 | `OnDestroy` → `Undefined`；UI 的 `LevelSelection`、`NextLevel`、`ReplayLevel` → `Undefined` 后加载场景 | 任意 |
| 开场预览 | `Update` 里 `UpdatePreview` 超时或点击 → `PreviewMoving`；相机平移完 `CameraPreviewDone` → 沙盒有新零件时 `ShowingUnlockedParts`，否则 `Building` | `Preview`；`CameraPreviewDone` 工具给的是任意（相机经一个赋值两次的局部变量读状态），读代码是 `PreviewMoving` |
| 开跑 | UI `Play`（空格键在 `Building` 发）：`Building` → `Running`，其他 → `Continue`；拖动零件时不响应 | 任意 |
| 重开这一趟 | UI `ReplayFlight`（`Running` 里按 R）：先 `StopRunningContraption`，再 → `Running` | 任意 |
| 过终点 | `Goal.OnTriggerEnter` → `NotifyGoalReached` → `Completed`，在物理回调里同步发生 | 任意 |
| 猪出界 | 普通模式 → `Building`；蛋糕赛 → `EndRace` | 任意 |
| 预览 | UI `Preview`：`Running` → `PreviewWhileRunning`，其他 → `PreviewWhileBuilding`；相机缩放 `Building` ↔ `PreviewWhileBuilding`；`PreviewWhileBuilding` 里按 Esc → `Building`；UI `BackFromPreview`：`PreviewWhileRunning` → `Continue`，其他 → `Building` | 见左 |
| 暂停 | UI `Pause`：`Running` → `PausedWhileRunning`，其他 → `PausedWhileBuilding`（Esc 和失焦只在 `Building`/`Running` 发 `Pause`）；`ContinueFromPause`：`PausedWhileRunning` → `Continue`，其他 → `Building` | 任意 |
| 教程书 | `OpenTutorial`：先记 `StateBeforeTutorial`，再 → `TutorialBook`；`CloseTutorial`：已过关 → `Completed`，否则回到 `StateBeforeTutorial` | 任意 |
| 自动搭建（只有普通模式） | `Blueprint` → `AutoBuilding`，`RotateSuperBluePrints` → `SuperAutoBuilding`；`UpdateAutoBuild` 结束 → `Building` | 最后一项是 `AutoBuilding`/`SuperAutoBuilding` |
| 机械师礼物 | `BaseGameMode.Update`：`openMechanicGift` 且 `Building` → `MechanicGiftScreen`；`CloseMechanicInfo*` → `Building` | `Building`；任意 |
| 沙盒新零件 | UI `Building` 且沙盒有新零件 → `ShowingUnlockedParts`；动画放完 → `Building` | 任意；`ShowingUnlockedParts` |
| 商店与弹窗 | `CustomizePartWidget` → `CustomizingPart`，关闭时回到它记下的状态；`LootCrateOpenDialog` → `LootCrateOpening`，关闭时 → `Continue`；`DailyChallengeDialog`（当前关）→ `Continue`；读存档槽 → `Building` | 任意 |
| 蛋糕赛结束 | `EndRace` 启动协程 `EndingSequence`：→ `CakeRaceExploding`，等 3 秒（缩放时间）→ `CakeRaceCompleted` | 前者任意但 `CakeRaceCompleted`；后者任意（`yield` 之后） |

### 模式做什么

一次请求的顺序固定：记下旧状态 → 模式 `switch` 跑副作用 → 存状态 → 发 `GameStateChanged(新, 旧)` → 接收方按订阅顺序处理（[events.md](../../../../docs/events.md#gamestatechanged)）。`GameTime.Pause` 在模式处理里同步改 `Time.timeScale` 并发 `GameTimePaused`，早于 `GameStateChanged`。

- `Building`：如已暂停则恢复；从 `Running`/`PausedWhileRunning` 来时 `StopRunningContraption`、重试计数加一、第 3 次重试推广教程（写存档）；普通模式每 5 次重试发机械师礼物（写存档，下一帧 `Update` 转 `MechanicGiftScreen`），蛋糕赛在第 5 次重试走机械师推广（写存档，首次送一张蓝图）。之后：若 `ToolboxOpenUponShopActivation` 则按一下工具箱按钮、`SetupDynamicObjects`、显示原型装置、打开搭建界面；蛋糕赛 `ResetCakes`；重玩暗关时恢复灯。
- `Preview`：蛋糕赛先恢复时间（普通模式不恢复）；预览速度、时间归零；隐藏原型；关搭建界面。`PreviewMoving`：预览时间归零、`SetupDynamicObjects`。
- `PreviewWhileBuilding`：预览菜单的目标和挑战、关搭建界面。`PreviewWhileRunning`：暂停时间。
- `Running`：恢复时间；计时归零；记猪的起点；`Clone()` 出运行装置；超级胶水退还或移除、磁铁/夜视/涡轮标志清掉；`StartContraption`（不在回放夹具里时调一次 `UnityEngine.Random.Range`）；蛋糕赛没有耗电零件时退还涡轮，从 `Building` 来时 `StartRace`；保存装置。
- `Continue`：恢复时间，然后改写目标（见下）。`Completed`：收起界面、关掉动力零件、胜利音效、目标与挑战。`PausedWhile*`：暂停时间。`AutoBuilding`/`SuperAutoBuilding`：`StartAutoBuild`。`ShowingUnlockedParts`：无条件 `GameTime.Pause(false)`；普通模式复制新零件列表，两个模式都重置下标和计时。
- 其余 10 个状态两个模式都什么也不做。

### 接收方与读取方

- `LevelRigidbody`、`PressureButton` 自己记 `lastTrackedState`，只在 `Building → Running` 和 `Running`/`PausedWhileRunning → Building`/`ShowingUnlockedParts` 这两种转移上动作（`LevelRigidbody` 前者 `ResetRigidbody`、后者 `EndLevel`；`PressureButton` 两者都 `Released`）。`Bridge` 用事件里的 `prevState` 判断后一种，另外在 `Preview → PreviewMoving` 时载入台阶状态。
- `AncestorPig.OnGameStateChanged` 在 `Building` 和 `Running` 上 `Recreate`，每只祖先猪调一次 `UnityEngine.Random.Range(3f, 6f)`；在 `Running` 上它排在 `StartContraption` 那一次之后。`TimeBomb` 在 `CakeRaceCompleted` 上爆炸，可能经零件断裂和音效触及 `UnityEngine.Random`。
- 另有 45 个成员读状态或比较状态（其中 3 个是回放工具）：`LevelManager.Update` 按状态分派 5 个逐帧方法，`IngameCamera`、`InGameGUI`、`Tutorial`、`ConstructionUI`、`Pig` 等按状态决定行为。大部分"状态的行为"不在 `LevelManager` 里。

## 必须保留的怪行为

这些看起来不对，但定义了现有行为。整理时原样保留；要改就单独立项、写验收。标"静态可达"的是从代码推出的路径，没有在游戏里复现过。

1. **请求从不被拒绝，事件照发。** `Building → Building` 之类的自转移会再跑一遍整个 `Building` 分支（`SetupDynamicObjects` 销毁并重新克隆动态物件），也会再发一次 `GameStateChanged`。离开关卡时 `LevelSelection`/`NextLevel`/`ReplayLevel` 先设 `Undefined`，场景卸载时 `OnDestroy` 再发一次 `Undefined → Undefined`。
2. **模式处理期间状态还是旧的，嵌套请求会被覆盖。** 静态可达：`Building` 分支里 `ToolboxButton.OnPressed` 在能量道具教程没出过时发 `UIEvent.OpenTutorial`，`GameMode.ReceiveUIEvent` 把**旧**状态记进 `StateBeforeTutorial` 并嵌套请求 `TutorialBook`（先发 `GameStateChanged(TutorialBook, 旧)`），外层返回后存下 `Building`、再发 `GameStateChanged(Building, 旧)`：教程书开着，状态却是 `Building`。
3. **`Continue` 是改写规则，不是状态。** 它从不被存下，所以也从不出现在 `GameStateChanged` 的 `state` 或 `prevState` 里（`InGameGUI` 里的 `case Continue` 标签永远匹配不到）。两个模式的改写完全相同：从 `Building`/`PausedWhileBuilding` → `Building`，从 `CustomizingPart` → `CustomizingPart`，其余 → 已过关则 `Completed`，否则 `Running`。改写后的状态**不跑**它自己的分支：从暂停回到 `Running` 不克隆装置、不调 `Random`；回到 `Building` 不 `SetupDynamicObjects`。`LootCrateOpening` 那一支与最后的 else 结果相同，是多余的。从 `Undefined` 来的 `Continue` 也会变成 `Running`，这正是 [#49](../../implemented/bug-fix/2026-11-30-level-teardown-events.md) 里死掉的游戏模式造成的那次多余 `Running`。
4. **重开这一趟（`ReplayFlight`）不复位关卡。** `Running → Running` 重跑 `Running` 分支（新克隆、`StartContraption` 的一次 `Random`、保存装置），但 `LevelRigidbody`、`PressureButton`、`Bridge` 只认 `Building → Running`，不复位；也不调 `SetupDynamicObjects`。`AncestorPig` 仍会 `Recreate`（又一次 `Random`）。
5. **从 `Completed` 回 `Building` 不停运行装置。** `Building` 分支只在源是 `Running`/`PausedWhileRunning` 时 `StopRunningContraption`，物理接收方也只在这两种源上收尾。静态可达（UI 的 `Building`、`ContinueFromPause` 等从任何状态都会请求 `Building`）；游戏界面是否给得出这条路没有核实。
6. **暂停和预览只看是不是 `Running`。** 从 `Preview`、`PreviewWhileRunning`、`Completed` 等发 `Pause` 都会进 `PausedWhileBuilding`；从 `PausedWhileRunning` 发 `Preview` 会进 `PreviewWhileBuilding`（时间仍暂停）。`ContinueFromPause` 从 `PausedWhileRunning` 以外的状态都直接请求 `Building`，跑完整的 `Building` 分支。
7. **两个模式的分支不完全相同。** 蛋糕赛的 `Preview` 先恢复时间；`Running` 有涡轮退还和 `StartRace`；`Building` 的机械师推广写存档、可能送蓝图，原来还设一个没有任何代码读的 `openMechanicInfo`（T2 已删）。
8. **`ShowingUnlockedParts` 无条件 `GameTime.Pause(false)`**，没暂停时也会改 `Time.timeScale` 并发 `GameTimePaused`。
9. **关卡数据还没加载就销毁时，`OnDestroy` 里的 `SetGameState` 因 `m_gameMode` 为空抛 `NullReferenceException`**，不发事件；`finally` 里的 `CleanUp` 有空检查，照常跳过。
10. **`EndingSequence` 的第二个请求来自协程。** 等待用缩放时间，期间状态可能被别的请求改掉，`CakeRaceCompleted` 照样会请求。

## 死状态与死分支

T0 找到的死代码，T2 已删（见下面"T2 的核查"）：

- `IngamePurchase`（11）、`Purchasing`（15）、`Snapshot`（16）、`MechanicInfoScreen`（17）：除了枚举本身，没有代码请求、处理、比较或读取。
- 蛋糕赛模式的 `ShowingUnlockedParts`、`SuperAutoBuilding` 分支：`CakeRaceMode.OnDataLoadedDone` 把 `IsSandbox` 设为 `false`，而两个请求 `ShowingUnlockedParts` 的地方（`GameMode.ReceiveUIEvent` 的 `UIEvent.Building`、`LevelManager.CameraPreviewDone`）都要求沙盒；`SuperAutoBuilding` 只由 `BaseGameMode.HandleUIEvent` 向它自己的 `LevelManager` 请求，而那个 `LevelManager` 的模式就是这个 `BaseGameMode`。
- `CakeRaceMode.openMechanicInfo`：只写不读。

留下的：

- `Continue` 不会出现在 `GameStateChanged` 里（见上），但它是请求，不是死状态。
- 蛋糕赛模式的 `AutoBuilding` 分支：游戏代码走不到（自动搭建按钮只由 `BaseGameMode.HandleUIEvent` 处理），但截图工具（`ScreenshotCapture.RaceCompleted`）在蛋糕赛里直接请求它，删掉截图就搭不出装置。保留，并在分支上写明原因。

### T2 的核查

删成员前逐项确认没有东西按数值或名字存 `GameState`：

- **序列化数据。** `LevelManager`、`LevelRigidbody`、`PressureButton` 存 `GameState` 的字段都是私有且没有 `[SerializeField]`；`GameStateChanged`、`CakeRaceMode` 不是 Unity 对象。prefab、scene、asset 里只有一处：`InGameFlightMenu.prefab` 的一个按钮，`EventSender` 的事件是 `TimeBombExplode`，参数表里留着两个 `LevelManager+GameState`（`stringValue` 22 和 6）。`EventSender.Send` 对 `TimeBombExplode` 不读参数（`TimeBombExplodeEvent` 没有构造参数），名字检查器也只检查 UI 事件的参数，所以它们从来没被读过；但它们是按数值存的。
- **存档、关卡数据、动画。** `GameProgress`、`Settings.xml`、`PlayerPrefs`、`WPFPrefs` 的键和值里没有它；`ObjectDeserializer` 读的字段里没有它（`LevelManager` 上存它的字段不在关卡数据里）；动画事件和曲线不指向它。`save-enum-names.txt` 等快照里没有它；`frozen-enums.txt` 钉住其余 20 个成员的名字和数值，删掉的 11、15、16、17 空着，重新编号或复用这些值都会让 `tools/check.py` 失败。
- **回放与记录。** `SimAttempt.EventData` 经 `SimIds.Value` 把枚举写成 `ToString()` 名字，`SimWorld` 的 `gameState` 也写名字；四个死状态从不被存下，所以名字也从不出现。T1 的观测表（#536）同样按名字记。
- **代码。** 没有 `(int)` 转换、大小比较、按它索引的数组、`Enum.Parse`/`GetValues`/`GetNames`/`IsDefined`，没有按名字字符串的 `switch`，没有反射找 `SetGameState`。模组 API（`RiseAndSwine.Modding`）不暴露它，`harmony-targets.txt` 还不存在。

结论：唯一的数值存储是那两个从不读的旧参数。为了它们，也为了以后任何按数值记录的东西，其余 20 个成员显式写出原来的值（`Undefined = 0` … `CakeRaceCompleted = 23`，11、15、16、17 空着），并加进 `frozen-enums.txt` 的冻结快照；枚举上的注释和快照一起说明这些值不能变。于是所有使用处的 IL 常量不变。

证明（`python3 -I tools/format/compare_il.py --player-dag 200000P --player-define-sets --base origin/docs/h5-levelmanager-transitions --head 02635ae6f --work /private/tmp/rs-t2-compare-il`，基线 `origin/docs/h5-levelmanager-transitions` 对本分支）：Editor、macOS IL2CPP、iOS IL2CPP、`RS_PLAYER_REPLAY`、`DEVELOPMENT_BUILD+RS_CAPTURE` 五个配置里，44 个程序集只有 `Assembly-CSharp` 不同，而且五个配置的差异完全相同：

- 少了四个枚举字面量字段和 `CakeRaceMode.openMechanicInfo` 字段；
- 只有 `CakeRaceMode.SetGameState` 一个方法体不同：`switch` 表从 19 项缩到 12 项（被删的 14、19 两项和表尾本来就落到默认出口的 13、15–18 现在都超出表、落到同一个默认出口）；删了 `openMechanicInfo = true` 的三条指令（跳过它的 `bge.s` 改指向下一条语句，即原来的落点）；删了两个分支的 22 条指令；四处长跳转因偏移变短改成短格式。其余 574 条指令逐条对齐，跳转目标全部对应。

`docs/architecture/game-states.md` 的变化：摘要里状态数 24 → 20、"没有游戏代码请求"和"什么都不碰"两项变成空；矩阵少了四行四列；四个死状态的小节删掉；`ShowingUnlockedParts` 和 `SuperAutoBuilding` 下 `CakeRaceMode` 变成"什么也不做"；`Building` 下少了 `openMechanicInfo = true` 一行。别的不变。

顺序：计划原定 T2 在 T1 的观测表之后。提前做的理由：四个状态的"死"是静态事实（没有任何代码能请求它们，`SetGameState` 只存模式返回的、即被请求的状态），观测表只能再加一层旁证，不能推翻它；两个蛋糕赛分支和 `openMechanicInfo` 的论证同样不依赖运行时。严格回放仍在合并队列里跑。

## Proposal

### 表的形式：从代码生成的静态表，加上从测试记录的观测表；都不当闸门

1. **静态上界（T0，本 PR）。** `GameStateTable` 用 Roslyn 绑定每个 `LevelManager.SetGameState` 调用，收集它外层的 `if`/`switch`/三元/短路条件、它之前的提前返回、同一块里更早的请求和 `yield`，按"源状态"逐个求值；一个只被直接调用、非虚、非接口、非 Unity 消息的方法，入口状态取它所有调用点的并集（`UpdatePreview` 由此得到 `Preview`）。模式这一侧读 `switch (newState)`：每个分支按顺序列出语句、条件和静态调用图可达的副作用，并解释对 `newState` 参数的赋值，得到"存下的状态"。生成的页面没有行号，`tools/check.py` 发现它过期就失败并列出变了的状态，所以任何改动转移的 PR 都会在 diff 里显出来。
2. **观测表（T1）。** 一个签入的文本表（`Assets/Tests/Samples/Expected/GameStateTransitions.txt`），每行是测试里真实发生过的（模式、源、请求、存下）四元组。PlayMode 测试遇到表里没有的四元组就失败；`tools/check.py` 检查每一行都在静态上界之内（名字检查器第 28 项：不在就说明生成器漏了路径）。

`LevelManager.SetGameState` 不查表、不拒绝。理由：今天没有任何请求被拒绝，按表拒绝就是改行为；只记日志也不行，静态上界太宽（大部分 UI 事件从任何状态都能请求），观测表又太窄（没被测试走到的合法路径会在玩家手里报错）。

### 转移测试（T1）

- **钩子。** `LevelManager` 加一个 `internal static event StateStored`，在 `SetGameState` 里**存状态之后、发 `GameStateChanged` 之前**调用，参数是（模式、源、请求、存下）。这个位置让记录顺序与事件顺序一致：模式处理里的嵌套请求先记（它在外层存状态之前完成），接收方里的嵌套请求后记。事件在 `ResetStatics` 里清空（不重载域时的静态状态规则）。事件声明、调用和清空都在 `#if UNITY_EDITOR` 里：记录器本来就只在 Editor 里跑，播放器不需要它，于是 macOS、iOS、回放和截图播放器的 IL 逐字节不变（证明见下表），连一次空检查也不多。Editor 里它只在测试装上记录器时非空，不碰物理、不调 `Random`、不改任何调用顺序。只订阅 `GameStateChanged` 不够：它看不到请求的是 `Continue` 还是 `Running`，而这两者一个跑 `Running` 分支（克隆、`Random`）、一个不跑。
- **记录器。** `TestSupport/GameStateRecorder.cs` 是一个只读的记录器（Editor 专用，和现有 `*TestSupport` 一样经反射调用），任何情况下都不抛异常：异常会让 `SetGameState` 跳过随后的 `GameStateChanged`，所以它把第一个问题记进 `Failure`，由测试报告。测试程序集里的 `GameStateTransitionLog` 在冒烟测试（`PlayModeSmokeTests` 的五个，都经 `Run`）和 I2 样本（`ContraptionSampleTests`、`BuildUiSampleTests`、`AutoBuildSampleTests`、`BalloonSandbagSampleTests`）开头装上它，驱动跑完后与观测表比较，表里没有的四元组让**这个测试**失败并列出它们。冒烟测试 `MainMenuToLevelCompleteAndSave`（它让预览自然超时，见[更快的 PlayMode 冒烟](../../implemented/testing/2026-12-10-faster-playmode-smoke.md)）另外钉死完整序列（`GameStateSequence.txt`），因为它的脚本是确定的，序列能抓到"多发一次 `Building`"这类集合看不见的变化。每个测试把看到的写进 `Library/Samples/GameStates/<测试>.txt`，再把这些文件的并集连同表头写成 `Library/Samples/GameStateTransitions.txt`（冒烟序列写成 `Library/Samples/GameStateSequence.txt`），所以一次完整运行之后，签入表就是把这两个文件拷过去；表里一行也没有时测试失败并给出这条指令，不会在没人播种时悄悄放过；签入文件不存在时报"缺文件"，与"未播种"分开。`[PrebuildSetup]`（测试运行器每次运行只调一次；一个测试类只能挂一个，所以三个样本测试挂 `GameStateRunStart`，冒烟和自动搭建测试由已经挂着的 `PlayModeSmokeAutomationSetup` 顺带做）在运行开始时清空 `Library/Samples/GameStates/`，所以并集恰好是这次运行看到的，不混进以前运行或已删测试留下的文件。
- **记录窗口。** 测试只负责装上记录器（`Begin`）；真正记录的区间由驱动划定：驱动加载完第一个场景（`SplashScreen` 换走上一个测试的场景、主菜单出现）之后 `GameStateRecorder.Open()`，脚本结束时 `Close()`（各驱动 `Run` 里置 `Finished` 之前；冒烟主流程在按下结果页"下一关"之后立即关）。理由：驱动的第一个 `LoadScene` 会销毁上一个测试留下的 `LevelManager`，它的 `OnDestroy` 请求 `Undefined`，不开窗口就会记进这个测试，于是钉死的序列依赖测试顺序、单独跑时不同；脚本结束后下一关还在加载、1-1 还在拆，测试读结果之前过几帧就多记几行，序列和集合的结尾都不确定。窗口没开或没关时测试失败（"驱动没有开/关窗口"），新驱动漏写不会静默地什么也不记。窗口不依赖"PlayMode 运行从空场景开始"这类约定（测试顺序无关化在另一个 PR 里做），上一个测试留下什么都一样。
- **比较不放进 `[SetUpFixture]`。** 原计划在程序集级 `[SetUpFixture]` 里装记录器、最后统一比较。改成每个测试自己开始和比较（`GameStateRunStart` 只删一个文件夹，不比较）：`OneTimeTearDown` 里的失败不归到任何一个测试，本地检查按测试结果计数，可能看不见它；每个测试自己比较，失败落在走出新转移的那个测试上，单独跑一个测试也成立。
- **工具请求。** 记录器从调用栈取 `SetGameState` 的直接调用者（跳过记录器、事件委托和 `SetGameState` 自己），按这一帧调试信息里的源文件判定：文件在记录器的 `s_toolingFiles`（`TestSupport/`、`Replay/`、`PhysicsReplay.cs`、`ScreenshotCapture.cs`；以 `/` 结尾的是文件夹）里，这一行就加 `tool ` 前缀，不进集合比较，第 28 项只检查它的格式。`GameStateTable` 不再自带名单，而是用 Roslyn 从记录器源码里读这个字段（定义 `UNITY_EDITOR` 解析），两边用同一份名单、同一条规则（文件夹前缀或整路径相等），不可能一边说游戏、一边说工具；名单缺失或不是 `Assets/` 下的字符串字面量时第 27 项失败。lambda 和迭代器的帧带着写它的文件，不必再沿嵌套类型往外找。帧上没有项目内的源文件（没有调试信息、调用者在项目外，比如 Harmony 补丁）时记录器报失败，不猜；这种调用者以前按"不在游戏程序集里"算作工具，现在失败，因为它可能正是游戏行为。样本驱动直接请求 `Running`/`Building`/`AutoBuilding`，严格回放经 `SimAttempt` 请求 `Building`/`Running`，都按此标为工具请求。
- **内联。** Editor 的代码优化是 Release 时，Mono 的 JIT 可能把很小的方法内联进调用者，栈上就看不到真正的直接调用者。危险的方向是一个请求状态的小游戏方法被内联进工具方法：栈显示工具文件，这个游戏转移就被当成工具藏掉。所以判为工具的帧还要过一道 IL 检查：逐条解码这个方法的 IL（操作码表取自 `System.Reflection.Emit.OpCodes`），它自己必须直接 `call`/`callvirt` `LevelManager.SetGameState`，否则报失败。判为游戏的帧不查：它能藏的只是工具请求，藏了也是作为游戏行出现在表里、交给第 28 项，方向是"多报"而不是"漏报"；也免得游戏方法之间的内联让测试无故失败。剩下看不见的只有一种：同一个工具方法既直接请求状态、又调用一个被内联的、也请求状态的游戏方法。
- **不用 EditMode。** 转移要有加载好的关卡和游戏模式，只能在 PlayMode 里跑游戏代码。不需要 Unity 的那一半已经由 T0 的静态检查覆盖。
- 新增四元组的处理：确认是有意的行为后把它加进观测表，PR 里写明来自哪个场景。

### 模组怎么看到

- 模组不拿原始 `GameState`，也不拿这个钩子（它是 `internal`）。[I4 公开 API](../architecture/2026-12-06-modding-public-api.md) 已经定了 `LevelPhaseChanged`：由 `GameStateChanged` 映射出 `None`/`Building`/`Running`/`Completed`，在原版处理函数之后分发，阶段不变时不发。转移表是那张映射草案的核对依据：`Continue` 从不出现在事件里，映射里那一行可以去掉；四个死状态在 T2 删掉后也从映射里去掉；状态没变也发事件这一点由"阶段不变时不发"吸收。
- `LevelManager.SetGameState` 保持唯一的入口，不拆成每个状态一个方法。Harmony 模组要拦截状态变化时只有一个目标；里程碑 10 起它进 `harmony-targets.txt`。

### 状态对象：不做

计划要求先看表再决定。表显示：

- **没有退出动作。** 所有副作用都在"进入被请求状态"时执行，只有两处看源状态（`Building` 在源是 `Running`/`PausedWhileRunning` 时停装置，蛋糕赛 `Running` 在源是 `Building` 时开赛）。`OnExit` 没有东西可放。
- **`Continue` 是规则不是状态。** 它不能成为一个状态对象，只能是转移函数的一部分。
- **大部分按状态的行为在 `LevelManager` 之外**：20 个接收方、45 个读取方。状态对象能装下的只有两个模式的 `switch` 分支和 `LevelManager.Update` 里的 5 个逐帧方法。
- **代价落在最难的地方。** 分支在跨帧的协程里被请求（`EndingSequence`），逐帧方法在 `Update` 里的位置由 H4 的规则固定（指针事件和模式更新排在最后）。把逻辑搬进对象，最容易改的就是这些顺序，而读者得到的只是把一个 `switch` 换成一组类。

重新考虑的条件：出现第三个游戏模式（例如代码模组加模式），或者表显示某些状态开始有退出动作。

### PR 顺序与证明

| PR | 内容 | 时机 | 证明 |
|---|---|---|---|
| T0 | 本笔记、计划第 5 步、`GameStateTable` 生成器与自测、`docs/architecture/game-states.md`、过期检查 | 现在 | `tools/check.py`；生成器自测覆盖每条规则；不改游戏代码 |
| T1 | 钩子、记录器、每个测试的比较、观测表、观测 ⊆ 静态的检查（第 28 项） | T0 之后；对 `LevelManager.cs` 只加两段 `#if UNITY_EDITOR` | `compare_il.py --player-dag 200000P --player-define-sets`：`Assembly-CSharp` 在 macOS IL2CPP、iOS IL2CPP、`RS_PLAYER_REPLAY`、`DEVELOPMENT_BUILD+RS_CAPTURE` 四个播放器配置下逐字节相同，只有 Editor 配置的 `Assembly-CSharp`（钩子、记录器）和 `RiseAndSwine.PlayModeSmokeTests` 不同；播放器 IL 不变，严格回放不受影响；PlayMode 冒烟和样本通过（观测表首次运行后播种） |
| T2 | 删四个死状态，其余成员显式写出现值；更新 I4 的 `LevelPhase` 草案 | T1 之后（观测表先证明它们确实不出现） | IL 只有枚举元数据不同；严格回放一致；静态页面只少这四节和摘要里的对应项 |
| T3（可选） | `Continue` 改写抽成一个纯函数，两个模式在原位置调用；生成器学会求值它 | T1 之后 | IL 只有两个 `Continue` 分支和新函数不同；严格回放一致；静态页面逐字节不变 |

T3 可选：它只去掉两段相同的 15 行，代价是生成器要多懂一种写法。

## 相关笔记（当场审计）

- [I4 公开 API](../architecture/2026-12-06-modding-public-api.md)：部分重叠，`LevelPhase` 映射以这里的表为核对依据；已在那篇加互链。
- [属主订阅](../architecture/2026-12-10-owner-scoped-event-subscriptions.md)：相关但不重叠。它不动派发顺序，T1 的钩子也不在总线上。
- [关卡拆除事件](../../implemented/bug-fix/2026-11-30-level-teardown-events.md)：本篇的怪行为 1、3、9 与它一致，无需改动。
- [更快的 PlayMode 冒烟](../../implemented/testing/2026-12-10-faster-playmode-smoke.md)：T1 的序列钉在那个故意不跳过预览的测试上。
- [H3g 类拆分](../architecture/2026-12-08-h3g-class-split.md)：无关（`Contraption`）。

## Alternatives considered

- **数据驱动的转移表（ScriptableObject 或 JSON）** — 最强的理由是模组和设计者能直接改表、不用碰代码。否掉：转移的内容是代码（克隆装置、调 `Random`、发事件），表只能指向方法名，这正是 "Names are data" 要消灭的东西；没有任何需求要求运行时改转移。
- **`SetGameState` 按表拒绝不在表里的转移** — 最强的理由是非法转移立刻显形，像 #49 那种死模式请求 `Running` 会被挡住。否掉：今天没有请求被拒绝，拒绝就是改行为；静态表太宽挡不住什么，观测表太窄会挡掉合法但没测到的路径。属主订阅从源头解决 #49 那一类问题。
- **只在 PlayMode 里记录，不做静态生成** — 最强的理由是记录到的就是真实行为，没有上界那种"宽"的问题。否掉：记录只看到测试走过的路径，看不到"代码允许但没测到"的转移，也看不到副作用的顺序；生成的页面不要 Unity、每个 PR 都跑，改到转移的 diff 直接摆在审阅者面前。两者互补，所以都做。
- **按计划原文手写一张表放进 `docs/`，附 `file:line`** — 最强的理由是零工具成本。否掉：46 个请求点散在 8 个文件里，条件要逐个读；手写的表和行号在第一个重构 PR 后就过期，而且没人知道它过期了。生成的页面不写行号，过期就失败。
- **记录器按命名空间和类型判定工具请求（T1 第一版）** — 最强的理由是不依赖调试信息。否掉：它和 `GameStateTable` 按路径的名单是两份，只靠注释互指，新增工具文件只改一边时，游戏请求可能悄悄被标成工具；现在名单只在记录器里一份，生成器读它。
- **开始记录时记下已有的 `LevelManager` 实例，忽略它们的请求** — 最强的理由是不用改驱动。否掉：只解决开头，解决不了结尾（脚本结束后新加载的关卡是新实例）；由驱动划窗口，两头都由脚本决定。
- **只订阅 `GameStateChanged` 做记录，不加钩子** — 最强的理由是零游戏代码改动，`SimAttempt` 已经这样记录全部事件。否掉：事件里没有被请求的状态，分不出"`Continue` 回到 `Running`"（不克隆）和"直接请求 `Running`"（克隆、`Random`）。
- **测试里用 Harmony 给 `SetGameState` 打补丁记录** — 最强的理由同样是不改游戏代码。否掉：钩子只在 Editor 里编译，播放器 IL 本来就不变，Harmony 这一点优势已经没有；它还要让测试多依赖一个补丁库，补丁目标的签名一变就静默失效，而一个 `internal` 事件改名或改签名是编译错误。
- **钩子留在播放器里（本笔记原先的写法：发布版只多一次空检查）** — 最强的理由是将来能在回放播放器里记录转移。否掉：今天没有任何播放器里的记录器，多出的空检查让播放器 IL 证明不再是"逐字节相同"，而要逐个解释差异；需要时再把 `#if` 放宽到 `RS_PLAYER_REPLAY`。
- **状态对象（`OnEnter`/`OnUpdate`/`OnExit`）** — 见上节"状态对象：不做"。
- **把两个模式的 `switch` 合并成基类模板方法** — 最强的理由是两段 `SetGameState` 有八成相同，合并后读者只看一处。否掉（至少现在）：差异落在 `Preview` 开头、`Building` 中间（`ResetCakes` 的位置）、`Running` 两处和 `ShowingUnlockedParts`，模板要在四五个精确位置开钩子，读起来不比两段并排更清楚；生成的页面已经把两个模式同一状态的语句并排列出，差异一眼可见。

## Acceptance criteria

- T0：`docs/architecture/game-states.md` 与代码一致，`python3 -I tools/check.py` 通过；`GameStateTableCases` 覆盖无条件请求、状态条件、依源状态而定的请求、入口状态传播、提前返回、前一个请求之后、`yield` 之后、lambda 里的非常量请求、模式改写 `Continue`、接收方、可达 `UnityEngine.Random` 的副作用，以及页面的最新、过期、缺失三种情形。
- T1：观测表签入（本 PR 只签入表头；第一次完整 PlayMode 运行后从 `Library/Samples/` 播种，之前五个冒烟测试和四个样本测试按设计失败）；在冒烟和四组样本里记录到的四元组全部在表里，冒烟序列与签入的序列一致；观测表每一行都在静态上界内（第 28 项，`GameStateTableCases` 覆盖界内、不存储、没有请求、只有别的模式的请求、只被动态请求覆盖、游戏行和工具行的格式错误、缺文件，以及记录器名单的读取）；IL 证明如上表。
- T2、T3：如上表；每个 PR 写明静态页面的变化，除此之外页面不变。

## Risks

- **静态表是上界。** 看不懂的条件（大多数 UI 事件）一律放宽为任何状态，动态请求（`StateBeforeTutorial`、`CustomizePartWidget` 记下的状态）不进矩阵；它回答"代码允许什么"，不回答"玩家走得到什么"。后者靠 T1。
- **"可能触及"不完整。** 调用图只跟随能对着名字检查器的 Unity 替身绑定的调用，不跟随 `Instantiate`、`SetActive` 等触发的 `Awake`/`OnEnable`，也不穿过事件总线（`ToolboxButton.OnPressed` 只显示"发 `UIEvent`"，嵌套的 `TutorialBook` 请求是读代码得出的）。它是绊线，不是证明；物理上的证明仍是严格回放。
- **页面会因无关改动过期。** 条件文本或可达副作用变了，页面就要重生成。失败信息列出变了的状态和重生成命令；`tools/check.py` 多花约 10 秒。
- **钩子的位置是契约。** 挪到发事件之后，嵌套请求的记录顺序就和事件顺序相反。T1 没有为嵌套请求单写记录器自测：要它就得在 Play 模式里搭一个带游戏模式的 `LevelManager`，而冒烟和样本是否走到嵌套请求，要等第一次记录才知道（怪行为 2 只是静态可达）；位置由 `SetGameState` 里的注释说明，审阅动到它的 PR 时要看住。
- **工具判定靠调试信息里的源文件。** Editor 编译的程序集带可移植 PDB，Unity 自己的 Console 堆栈也靠它显示 `Assets/...:行号`；万一某个配置下帧上没有文件名，记录器报失败而不是猜，第一次播种运行就会暴露。
- **调用栈取调用者。** Editor 的 Mono 若把 `SetGameState` 内联进调用者，它不在栈上，跳过规则照样找到调用者；栈里找不到任何调用者时记录器报失败，不猜。被内联的是调用者一侧时见上面的"内联"：工具帧有 IL 检查，剩下一种组合看不见。
- **T2 依赖"没有数据存 `GameState`"。** 删除前再用 namecheck 和 `rg` 确认没有序列化字段、存档键或回放基线按数值存它。
