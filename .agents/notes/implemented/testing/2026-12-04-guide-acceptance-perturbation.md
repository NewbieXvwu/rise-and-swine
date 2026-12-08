# Agent Note: 指南验收：扰动、新种子与独立进程

Status: implemented

## Problem

第一次真实的 GPT Pro 沙箱运行里，作者用开环指南（“第 7 帧按引擎”、参数扫描、400 KB 的脚本里抄进 `describe` 的地形）刷过了验收。原因在验收本身：种子只改变 `Contraption.GameplayRandom` 的抽取，大多数蓝图根本不用它，于是 10 个固定 held-out 种子跑出同一条轨迹，默认 `MIN_PASS = (2, 10)` 又很低。复核还指出，验收在评分进程里执行指南、把可变的 `Sim` 交给它，再从同一对象读成绩；种子、延迟和绝对时钟都能被指南看到，固定公开的种子还能被逐个预制。验收必须让这些都不可能。

## Decision

- **扰动只在验收线束里**：`rs_sim.Perturbation`（Python 自己的 `random.Random`，以 `rs-sim-acceptance:<seed>` 为种子）对每次尝试抽两样东西，模仿真实玩家两次尝试的差别：
  - **起跑时钟**（2026-12-07 起由[起跑滞后](2026-12-07-acceptance-start-lag.md)取代：主机不再接受 `launchOffset`，下面两条记录的是当时的做法和它为什么几乎不进物理）：fresh `load` 带 `launchOffset`（0–15 帧），主机把时钟推进到严格起点之后这么多帧再起跑（`SimHost` 的 `AdvanceClock(Interval × (64 + launchOffset))`，上限 `MaxLaunchOffset = 60`，只允许 fresh 加载带它）。评分器核对 `load` 回复里回显的 `launchOffset` 与发出的一致，不一致就报错，不让偏移只进报告、不进物理；回复里的 `launchTicks` 记进这次尝试的 `perturbation`。
  - **起跑偏移只动绝对时钟，作用面很窄**：主机先推时钟、再建关卡，从建关卡到起跑的帧数与偏移无关；游戏在 Play 时才放开关卡刚体（`LevelRigidbody` 在 Building 里按 `freezeOnEnd` 冻结，Building→Running 时 `ResetRigidbody`），动态物体在进入 Building 时从模板重新克隆，运行中的装置在 Running 时从原型克隆，所有计时器都在起跑时或之后才开始。所以关卡里没有任何东西会相对装置错开。偏移进物理的唯一通道是 `Time.time - start` 的 float32 舍入：Bellows、Rocket、SpringBoxingGlove、GrapplingHook、SuperMagnet 等自计时零件的阈值比较可能因此早或晚一帧。读绝对 `Time.time` 的地方只有视觉（猪脸噪声、KingPig 表情、`GoalBox` 奖杯上下浮动）和 `Effector`，而 `Effector` 的脚本 GUID 在 `Assets/` 里没有引用。一个不按任何自计时零件、或根本不发动作的指南，每个偏移都得到同一条轨迹，这是游戏本身如此，不是偏移丢了。
  - **反应延迟**：每个动作的 `act` 带 `delay`（0–3 帧），`SimAttempt` 让它在队列原位等到 `issued + delay` 帧才应用（上限 `MaxInputDelay = 15`）。
  不带这两个字段时主机行为与以前完全一致：游戏代码、`UnityEngine.Random` 序列、严格层和统计层都不动，`selftest`、`SimHostInvariance` 和作者会话保持可重复（会话可用 `session start --perturb` 主动打开）。
- **新种子**：不再有公开的固定种子表。`rs_sim.py guides` 每次运行用 `os.urandom` 抽 10 个不同的种子（不小于 2^20，在作者种子之上），写进报告的 `seeds`；`--seed-list` 事后重放同一批。selftest 用固定的 `SELFTEST_SEED`，它只比较运行之间是否一致，不是验收。
- **指南在独立进程里跑**：评分器独占主机连接、种子、扰动和评分。评分器读一次指南源码、用 `guide_header.py` 检查这段文本，再把同一段文本通过管道交给子进程编译执行，检查和执行的是同一份字节。每次尝试用 `python3 -I -B guide_api.py <读fd> <写fd>` 启动指南：环境变量清空、工作目录是临时目录、没有 stdin（`sys.stdin` 为 None），文件写入上限 1 MB（`RLIMIT_FSIZE`，日志超限进程被杀）、内存 1 GB（`RLIMIT_AS`），协议走两条私有管道。沙箱没有 root，不能换用户，所以 OS 边界由审计钩子 `guide_api.Guard` 提供：指南代码一旦触发 `open`、`math` 以外的 `import`、`socket.*`、`subprocess.*`、`os.system`/`os.exec*`/`os.spawn*`/`os.fork`、`ctypes.*`、`compile`/`exec`、`sys.addaudithook`、帧访问（`gi_frame`、`tb_frame` 等 `object.__getattr__` 事件）等，进程立即 `os._exit`，评分器记为 `rejected`，指南无法捕获。`test_rs_sim.GuideProcessTest` 用恶意指南逐条验证：读报告、`import os`、连接端口、读 stdin、经 `__subclasses__` 拿到 `os.system` 起进程或列目录、取生成器帧，全部被拒。指南拿到的 `GuideSim` 只能通过这条 JSON 行协议 `observe`（frame、part、body、goal、collectable、trigger、challenge 记录）、`act`（gadget、touch；切绳就是 touch 绳子）、`step`、`end`。评分器过滤后再回复：frame 记录去掉 `time` 和 `hash`，只留从起跑算的帧和关卡时间；`Launch`、`Action`、`ActionRejected` 事件只留类型和帧；没有 `get`、`describe`、`screenshot`、`rewind`。`Launch` 事件本身也不再带种子。主机一次只服务一个连接，评分器连着时指南连不上原始端口。指南的输出只进日志（报告里的 `guideOutput`）；指南每发一条消息前先刷出自己的 stdout/stderr，因为评分器读到 `end` 或 `error` 就杀掉进程组，输出不能等进程退出才写（Linux CI 上 `test_the_guide_sees_only_relative_state` 因此偶发丢输出，`test_output_reaches_the_log_before_each_request` 固定这一点）。
- **算数的验收在维护者这边**：作者交付的指南提交进仓库，由我们自己的 CI（SimHost 冒烟的验收步骤：仓库里全部指南、现抽的种子、我们的评分进程）重新验收；沙箱里的验收只是作者自己的预检。所以沙箱里的 OS 隔离（审计钩子、rlimit、私有管道）是纵深防御，不是保证：不再在沙箱里加 Landlock、seccomp 或命名空间。`PRO_TASK.md` 写明：只在作者沙箱里通过的指南不被接受。
- **工作进程的生命周期和异常**：Linux 上评分器在子进程 exec 前设 `PR_SET_PDEATHSIG`（SIGKILL），评分器怎么退出子进程都跟着死；评分器在每条退出路径上杀掉子进程的进程组。审计钩子从装上起直到进程结束都不关：指南自己的异常只把内置类型的类型名和消息交给评分器，指南定义的异常类只报 `guide exception`，不调用它的 `__str__`。
- **门槛**：`MIN_PASS` 默认 `(8, 10)`；`guide_header.py` 拒绝低于 8/10（2026-12-07 前是 6/10，见[起跑滞后](2026-12-07-acceptance-start-lag.md)）或少于 10 个种子。达不到的目标是 `unsolved`，不准降门槛。
- **结构检查是第一道线**（`guide_header.py`，`ast`），审计钩子和进程边界兜底：文件不超过 20 KB；整个文件的数字不超过 64 个；只能 `import math`；模块级常量和任何一个 list/tuple/set/dict/字符串/字节字面量里的数字不超过 16 个（字符串里的数字串也算，文档字符串除外）；禁止 `getattr`、`setattr`、`delattr`、`eval`、`exec`、`compile`、`open`、`globals`、`locals`、`vars`、`__import__` 等名字、任何 dunder 名字和属性、`_` 开头的属性，以及 Sim 的 `describe`、`screenshot`、`rewind`、`request` 等调用。
- **回退**：`Sim` 记下本次尝试发出的每个动作（`issued` 帧和字段，含 `delay`），包括被主机拒绝的（它们也抽过延迟）。回退把 `issued` 不晚于目标帧、被接受过的动作在原来的帧重发，所以目标帧上还在等延迟的动作重新挂起；扰动的随机流回到抽完这些延迟（含被拒动作的）之后的位置，之后的新动作抽到同样的延迟。`test_rs_sim.RewindTest` 用一个按 `SimAttempt` 规则应用延迟、会拒绝未知按钮的假主机，回退进挂起窗口后验证逐帧哈希相同；少算一次被拒动作的抽取，这个测试就失败。
- **报告**：种子和每次尝试的扰动只在评分器内存里；运行中写的报告和 `.jsonl` 去掉 `seed`、`seeds`、`perturbation`，全部指南跑完后才把它们写进报告。每次尝试记录 `perturbation`（现在是 `startLag`、`delays`，见[起跑滞后](2026-12-07-acceptance-start-lag.md)）、`guideExit` 和日志尾部，每个指南记录 `passRate` 和 `trajectories`（不同最终哈希的个数；为 1 说明所有种子重放的是同一次运行，扰动没有进物理），报告记录 `planned`（计划跑的指南）。
- **资源上限**：每条消息从第一个字节到整行都有期限（300 s），回复的写入也有期限，请求和回复最多 1 MB（回复超限时告诉指南少观察一些），每次尝试最多 1800 s，这个期限也覆盖评分器等主机回复的阻塞读（超时就断开重连，尝试失败），同一帧里最多 50 个请求；日志只从文件末尾读 4000 字节。
- **`Action.frame` 是设计如此**：指南知道自己哪一帧发出动作，也能从 `Action` 事件的帧看出它何时生效，从而算出这一次的延迟。这正是玩家看到的：按下按钮后东西何时动起来。每个动作的延迟独立抽取，知道过去的延迟不能预测下一个，所以不隐藏它。
- **主要目标优先**：`coverage` 把每个蓝图的设计目标标为 `primary`（one-star 是通关，three-star* 是同时完成全部挑战）。`PRO_TASK.md` 要求按每批不超过 25 个 primary 目标推进，一批里每个目标都被验收接受或有 coverage 的结构性 `infeasible` 结论才算关闭；只有 coverage 的结构规则能把目标判为不可能，作者自己的运行只能记为 `unsolved`。交付物只算指南和工具写的报告。
- **冒烟**：CI 的 SimHost 冒烟最后用四个播放器跑所有打包指南的验收；任何头部问题、非零退出、报告缺指南、或低于 `MIN_PASS` 都失败。

## Alternatives considered

- **只把报告写诚实（`seedSensitive: false`）** — 最初的做法：所有种子哈希相同时标出来。改动最小，但不阻止刷分；维护者否决。
- **在游戏代码里加噪声（扰动 `UnityEngine.Random`、刚体初速度或物理参数）** — 更“物理”，但碰严格回放和正常游玩共享的路径，违反“行为不能变”；全局随机序列和眨眼/表情共享，多一次抽取就改物理。
- **只加更多固定种子** — 种子不影响大多数蓝图，且固定公开的种子可以被逐个预制。
- **只靠起跑时钟偏移** — 不按自计时零件的指南完全不受它影响（见下条），按了的也只是舍入差异；反应延迟直接打乱“第 N 帧按键”，两者一起才可靠。
- **删掉起跑偏移**（2026-12-07 改为采用：#297 的报告里同延迟、不同偏移的尝试对九成哈希相同，换成[起跑滞后](2026-12-07-acceptance-start-lag.md)）— PR #267 的抽查看到不发动作的指南在 7–9 个不同偏移下哈希全同，怀疑偏移是空操作。查下来值是一路传到主机并生效的（`Sim.load` → `load.launchOffset` → `AdvanceClock` 在 `SimAttempt.Load` 之前），只是这类指南没有通道。按了自计时零件的指南在延迟相同、偏移不同时哈希不同：Linux 运行 47336746139 里 `level_14/coke-hop` 延迟都是 `(2,)`、偏移 12/0/9 得到 3 个哈希，延迟 `(3,)`、偏移 4/8/5/1 得到 4 个；`level_14/coke-lift` 两组同延迟各 4 个偏移、4 个哈希；`level_14/up-then-right` 延迟 `(0, 3)`、偏移 14/5 哈希不同。偏移和延迟都相同的尝试哈希相同（`coke-hop` 偏移 9 两次都是 `ae7eb471`），所以差异来自偏移，不是不确定性。[物理回放操作指南笔记](../../proposed/testing/2026-12-01-replay-operation-guides.md)里 tnt-boost 在不同起跑时钟下 1/10 和 10/10 也说明这个通道在混沌关卡上能决定成败。真实玩家两次尝试的绝对时钟本来就不同，所以保留。
- **改成在 Building 里空转若干帧再按 Play（让装置相对关卡晚起跑）** — 看起来更像“错开起跑时刻”，但游戏在 Play 时把关卡复位（见上），空转帧只多出猪在构建模式里眨眼、看方向的 `UnityEngine.Random` 抽取和同样的时钟推进；随机序列已经由每次尝试的种子（`Random.InitState(Seed)`）换掉。这个游戏里不存在“装置相对关卡运动物体的起跑时刻”这个自由度。
- **为指南换一个 OS 用户或容器，或用 Landlock/seccomp/命名空间** — 最强的边界，但沙箱没有 root，各家沙箱支持的内核特性也不同；而且真正算数的验收在维护者的 CI 里，沙箱里的验收只是预检。审计钩子在同一用户下拦住文件、网络、进程和本地代码，配合 rlimit 和私有管道，作为纵深防御已经足够。
- **隐藏 `Action` 事件的生效帧** — 能让延迟不可见，但玩家本来就看得到按键何时起作用；延迟逐个独立抽取，已知的延迟不泄露未来的延迟，隐藏它只会让指南更难写。
- **指南留在评分进程里，只靠 AST 限制** — 复核指出 AST 只约束源码形状：字符串里的坐标、拼接的小表、动态属性和动态取得的内建都能绕过，进程内还能改评分对象。独立进程 + 窄协议把权限放在可信一侧，AST 退为第二道线。
- **在主机里按种子抽延迟** — 更难篡改，但要在 C# 里再写一个随机源；现在评分器在独立进程之外抽取，指南看不到，报告里可见、可复现，效果相同。
- **把种子在指南锁定后由第三方生成** — 更严格，但沙箱里没有第三方；每次运行现抽、事后记录已经让作者无法提前知道。
- **延迟和偏移取更大的范围** — 0–3 帧接近人类操作抖动的下限，0–15 帧足以错开 float 时钟；更大的延迟会让需要及时反应的关卡在物理上不可能。

## Consequences

- 收益：开环、抄几何、针对种子调参的指南过不了验收；作者无法识别验收尝试，也拿不到评分对象；回退在扰动下仍精确。
- 代价：每次验收尝试多一个 Python 进程（毫秒级）；指南的 API 收窄为 observe/act/step，作者会话仍有完整 API。
- 仓库原有 8 个指南是在无扰动下写的。Linux Unity 运行 47336746139（`575d7f74`）的冒烟验收里，6 个达到 10/10，`episode_1/level_05/tnt-boost`（6/10，爆炸混沌）和 `episode_1/level_18/umbrella-brake`（7/10）没达到 8/10。两者移到 `tools/physics-replay/guides-unaccepted/`，不打包、不进冒烟验收、不算已接受，目标留给下一轮编写；门槛不降。
- 不发动作的指南（PR #267 里 4 个）在验收里只被测了一条轨迹：报告的 `trajectories` 为 1，评审据此判断它的 10/10 有多少分量，不靠扰动补。
- 结构检查挡不住所有作弊；进程边界、禁止清单和评审仍然必要。CPU 型号不同，同一指南的结果也可能不同（见 [Linux 离线 SimHost](../../proposed/architecture/2026-12-02-linux-offline-simhost.md)）。
