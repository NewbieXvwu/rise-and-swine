# Agent Note: 回放时不用 job worker，沙盒的一步只有一个结果

Status: implemented

## Problem

[关卡烘焙试点](../architecture/2026-12-04-level-baker-pilot.md)的全量对照（#278）发现：同一个沙盒从同一份 `.bytes` 加载两次，加载后的场景快照、第 1 步前每个刚体、碰撞体、关节的 PhysX 参数都逐字节相同，借来的 `episode_6_level_17` 一星蓝图却在第 1、2 步就分开了（一轮是 `episode_6_tower sandbox` 的桥，一轮是 `mmsandbox` 叠放的木板）。非沙盒关卡从没这样过。严格回放是行为绊线，SimHost 的 guide 与验收也要求同样的输入得到同样的物理，所以必须查清。

### 查证过程

集成 worktree 的 batch-mode Editor（macOS arm64，Unity 6000.7.0b11），只跑 `mmsandbox`，二进制对二进制，每步写出刚体状态、Unity 报告的接触对（`Physics.ContactEvent`：顺序、每个接触点的位置、法线、分离量、冲量），第 1 步前另写全局物理设置、每个刚体与碰撞体的隐藏属性（`maxDepenetrationVelocity`、`maxLinearVelocity`、include/exclude 层、`providesContacts`、`hasModifiableContacts`、材质参数）和 `GameStateChanged` 订阅者的顺序：

- 结果只有两种：哈希 `858a21f21cf9432c` 或 `ee20f3237c50b38d`（120 步、都失败）。第 1 步前上面列的一切两边都相同，连 `Time.frameCount`、`Time.time` 都相同。
- 第 1 步分开的只有两摞刚开始互相接触的木板与木箱（`WoodenPlankGroup3`、`WoodenPlankGroup4`）：接触对、顺序、点数、每个点的位置、法线、分离量完全相同，冲量差几个 ulp，于是速度不同。输入相同、求解出的冲量不同：PhysX 求解器内部处理这些约束的顺序不同。
- 一个 Play 会话里把这一关连续加载 8 次（同样的 `startTicks` 槽位规则），两种结果**在同一会话里混着出现**：4 轮共 64 次里 10 次是少见的那种，9 次在进入 Play 模式后的第一个会话里。所以不是会话之间残留的状态（静态字段、对象池、分配历史），而是每一步都可能变。
- 把 `JobsUtility.JobWorkerCount` 设成 0（job 全在主线程上跑），同样 3 轮共 48 次全部是常见的那种结果，没有一次分开。按前面的比例，48 次都不出现少见结果的概率约万分之七。

结论：PhysX 把一步的模拟任务交给 Unity 的 job worker，同一步的求解结果会取决于这些线程碰巧怎么跑。为什么只在沙盒出现没有直接证据；推测是场景大到任务被拆开（沙盒地形大、刚体多、一开局就有多摞物体同时开始接触），非沙盒关卡的任务不拆，所以 607 条严格回放一直稳定。这是 Unity/PhysX 的性质，不是游戏代码或回放框架的错。[物理回放测试](../testing/2026-11-29-physics-replay-tests.md)曾把作业线程设为 0、又因"线程数对哈希没有影响"撤销：那次查的分歧来自默认物理场景的残留，测的是 607 条严格哈希，那里单线程和多线程的结果确实相同，与这里的发现不矛盾。

## Decision

- `PhysicsReplay.RunBatch` 与 `SimHost.Run` 在设置 `Physics.simulationMode = Script` 的同时调 `ReplayJobWorkers.RunOnMainThread()` 把 `JobsUtility.JobWorkerCount` 设成 0，退出时在 `finally` 里 `ReplayJobWorkers.Restore()`。回放期间所有 job（物理、动画、渲染）都在主线程上跑。在测过的回放里（见 Verification）一步只有一个结果，且就是多线程时常见的那个；没测过的关卡和步数不作保证。
- 还原必须无条件：Unity 停掉协程时不 dispose 它，取消测试或强制退出 Play 模式都会跳过 `finally`，常驻的集成 Editor 就会一直没有 worker。所以 `ReplayJobWorkers` 把要还原的数存在 `SessionState`（跨域重载），并在 `ExitingPlayMode`、脚本重载前和重载后（`InitializeOnLoadMethod`）都还原；嵌套调用只记第一次的数。`PhysicsReplay` 的 `Drive` 与 `SimHost.Flatten` 在自己被提前 dispose 时也 dispose 栈里的内层迭代器，让它们的 `finally` 照常运行。`PhysicsReplayTests.JobWorkersComeBackWhenPlayModeExits` 看住这条路径。
- 游戏本身不变：player 和 Editor 的正常 Play 照旧用全部 worker，沙盒里这种几个 ulp 的分叉在真实游玩中照样会有，结果仍取决于线程调度。它不是游戏代码造成的，也只能靠改物理设置去掉（见备选第一条），不在这里修。
- guide 的验收（Editor 里的 SimHost，或 Linux player 里的 SimHost，都经 `SimHost.Run`）同样在 0 个 worker 下跑。验收证明的是单线程下的结果；发出去的游戏用 worker，同一个 guide 在真实游玩的沙盒里可能因这几个 ulp 走出不同的轨迹。
- `BakedLevelsMatchBytes` 与 `BytesLevelsMatchBytes` 恢复给每个沙盒借用蓝图回放（`<关卡>/borrowed`），沙盒重新有回放轨迹作物理证据。

## Alternatives considered

- **打开 `m_EnableEnhancedDeterminism`。** 这是 PhysX 为确定性准备的开关，也许同样能消掉分叉；但它是项目物理设置，改了就改了出厂的物理（各岛的求解顺序），严格基线全部要重录，违背"行为不变"。没有试。
- **只在 `Simulate` 前后切换 worker 数。** 影响面最小（动画等 job 照旧并行）；但每步切两次的代价不明，而回放的结果本来就不依赖其它 job 跑在哪个线程上。整批设一次更简单。
- **维持 #278 的做法：沙盒只比加载后的场景和 PhysX 状态。** 不用改框架；但沙盒没有回放就没有物理证据，SimHost 上的沙盒 guide 也会偶尔得到不同结果，验收时好时坏。
- **把 worker 设成 1 而不是 0。** 一个 worker 加主线程仍是两个线程，照样可能抢先后。
- **Linux SimHost player 另在命令行（`tools/physics-replay/sandbox/player.py`）加 `-job-worker-count 0`。** 从进程启动起就没有 worker，不依赖运行时改数；但 `SimHost.Run` 在 player 里同样调 `RunOnMainThread()`，而 player 进程只为宿主而开，没有要还原的 Editor；两处各设一次就是两个来源，以后改一处忘一处。没有加；Linux player 上运行时设数是否生效没有单独验证，guide 的 CI 验收会先看到。

## Consequences

- 收益：测过的沙盒借用回放可重复；全量烘焙对照重新覆盖 14 个沙盒的物理；SimHost 上的 guide 与验收在沙盒里按同一个单线程结果判定（只在 Editor 的回放里测过，SimHost 没有单独做重复实验）。
- 代价：回放期间 job 不再并行。回放的场景小、每帧一步，主要时间花在加载和域重载上；全量严格回放实测没有变慢（见 Verification）。
- 严格基线不变：多线程下录的 698 项在单线程下逐项相同；`mmsandbox` 单线程的结果也是多线程时常见的那个。
- 边界：结论来自 `mmsandbox` 的统计和单线程对照，没有读 PhysX 源码确认是哪一个阶段（窄相新接触、岛生成还是求解分批）受线程影响；如果以后单线程下仍出现分叉，说明还有别的来源。

## Verification

- 诊断（临时代码，不在本 PR）：`mmsandbox` 二进制对二进制，每会话 8 次，4 轮 64 次中 10 次分叉；`JobWorkerCount = 0` 时 3 轮 48 次无分叉。分叉时第 1 步的接触对、接触点、法线、分离量逐字节相同，只有冲量不同。
- `PhysicsReplayTests.Strict`（集成 worktree，2026-12-05）：通过，698 项与 `osxeditor-arm64.strict.json` 的哈希、步数、结果全部相同；回放用时 92.3 秒（基线记录 101.9 秒），单线程没有变慢。
- 14 个沙盒二进制对二进制、借用蓝图（临时代码，每会话加载 4 次一轮、8 次三轮）：两个会话同一槽位的完整物理轨迹 392 对全部逐字节相同；`mmsandbox` 48 次第 1 步全是同一结果。
- `PhysicsReplayTests.BakedLevelsMatchBytes`（全部 277 关，沙盒借蓝图，集成 worktree，2026-12-05，590 秒）：通过，14 个沙盒的 `<关卡>/borrowed` 在二进制与烘焙之间哈希、步数、结果和完整轨迹都相同（暗沙盒仍是试点记下的 `c139062cb57717f6`）。
