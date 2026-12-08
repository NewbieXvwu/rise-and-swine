# Agent Note: 回放操作指南（SimHost 与 Python 控制器）

Status: proposed

## Problem

物理回放的两层（严格、统计）证明“行为没变”，但回答不了“这一关怎么玩、这份蓝图能不能过”。要回答它，模型需要像玩家一样逐帧观察、操作、暂停思考、截图，并在走错时退回；同一套东西以后还要在无头 Linux 播放器里跑（离线沙箱，见 [无头播放器回放](2026-11-30-headless-player-replay.md)）。同时不能改变正常游戏的物理：不能新增全局 `UnityEngine.Random` 抽取，不能改更新顺序，所有钩子在正常游玩时必须为空。

## Proposal

- **锁步主机**：游戏作为主机（`Assets/Scripts/Assembly-CSharp/Replay/SimHost.cs`，player code，未启动时什么也不做），控制器是 `tools/physics-replay/sim/rs_sim.py`（仅标准库）。两者通过本机 TCP 一行一个 JSON 通信；主机只在控制器要下一帧时跑一帧，控制器想多久就想多久，游戏时钟不动。
- **一次尝试一个 Play 会话**：游戏代码用 float 算 `Time.time - start`（Bellows、火箭等），只有从同一时钟 tick 起跑才能逐位重复。主机在尝试外保持 `Time.timeScale = 0`，新尝试从严格回放的 tick（64 帧）起跑；同一会话的第二次 fresh 加载回复 `restart`，Editor 测试开新 Play 会话，控制器重连。`fresh: false` 从当前时钟起跑，只用于快速探索。
- **替代真实时钟**：尝试期间 `ReplayFixture.RealTime` 每帧加一个固定步长，替换声音重复限制、`GameTime` 的真实增量和静音音频时钟读到的 `Time.realtimeSinceStartup`。否则控制器暂停会改变哪些重复声音播放，进而改变唤醒睡鸟的噪声。严格回放不设置这个钩子。
- **玩家动作**：`gadget(type, direction)` 激活 run-bar 上唯一匹配的按钮并补发 `UserInputEvent`；`touch(part, point)` 先用游戏自己的 `Contraption.PartUnderTouch` 做命中诚实性检查，再检查点在屏幕内，然后调用 `ProcessTouch`。被拒绝的动作以 `rejected` 结束尝试。动作在正常输入阶段（`GuiManager.Update`、`Contraption.Update`）生效。
- **全量观察**：`state` 给逐帧类型化记录（frame、part、body、goal/collectable/trigger、challenge）；`describe` 以 JSONL 给出每个碰撞体的精确形状、刚体、关节、每个游戏 MonoBehaviour 的字段和蓝图；`get(id, path)` 只读游戏类型的字段和引擎类型的 public 属性；`screenshot` 用游戏自己的相机渲染 `follow`/`level`/`rect`。所有具体 `EventManager.Event` 由反射订阅并记录，另有 PartEnabled、PartDetached、JointBroken、Collected、PartInGoal 观察事件。
- **暂停、断点、会话**：锁步本身就是暂停。指南可写 `sim.breakpoint()`、`sim.break_at(frame)`、`sim.break_on("BirdWakeUpEvent")`；交互会话里脚本停在断点，`session ... state|step|act|eval|screenshot|continue|rewind` 接管。验收运行里断点是空操作，所以可以留在提交的指南里。
- **指南与验收**：`tools/physics-replay/guides/<episode>/<level>/<name>.py`；头部 `BLUEPRINT`、`TARGET`、`MIN_PASS`、`MAX_FRAMES` 由 `guide_header.py` 用 AST 校验（`tools/check.py` 调用，不执行指南）。验收每次运行现抽 10 个新种子（记录在报告里），每个种子还会让指南在起跑后滞后 0–15 帧才接手（指南看不到滞后）、给每个动作加反应延迟，指南在只能观察/动作/步进的独立进程里跑，`MIN_PASS` 至少 `(8, 10)`（见 [指南验收](../../implemented/testing/2026-12-04-guide-acceptance-perturbation.md) 和 [起跑滞后](../../implemented/testing/2026-12-07-acceptance-start-lag.md)）。

## 试点结果（2026-12-01，macOS arm64，Unity 6000.7.0b11）

### 严格层不变

`PhysicsReplayTests.Strict` 通过，698 条结果与改动前基线逐条相同（只差 `seconds`：102.9 s → 116.1 s）。这证明移动后的 `ReplayAttempt`、`PartUnderTouch` 提取、`GamePhysics` 的空场景路径和 `ReplayFixture` 的空钩子都没有改变正常回放。另加 `PhysicsReplayTests.ReplayHooksAreInert`：六个钩子在尝试外必须全为 null，且 `RealTimeSinceStartup` 等于 `Time.realtimeSinceStartup`。

### 指南验收

10 个 held-out 种子（20261201–20261210）：

| 指南 | 目标 | 通过 | 通关时间 |
|---|---|---|---|
| `episode_1/level_05/one-star/bellows-dash` | 挑战 2 | 10/10 | 3.22 s |
| `episode_1/level_05/three-star/tnt-boost` | 挑战 1、2 | 10/10 | 3.92 s |
| `episode_1/level_14/three-star-2/coke-hop` | 挑战 2 | 10/10 | 1.24 s |
| `episode_1/level_14/three-star/coke-lift` | 挑战 1、2 | 10/10 | 2.88 s |
| `episode_1/level_14/one-star/coke-then-tnt` | 通关 | 10/10 | 1.06 s |
| `episode_1/level_14/three-star-3/up-then-right` | 挑战 2 | 10/10 | 1.22 s |
| `episode_1/level_18/three-star/roll` | 挑战 1 | 10/10 | 4.82 s |
| `episode_1/level_18/one-star/umbrella-brake` | 挑战 2 | 10/10 | 4.96 s |

### 自检

`selftest --pause 2`：bellows-dash 203 帧到 goal，11 次 2 s 暂停 + 断点 + `describe` + 截图，逐帧哈希与无暂停运行相同（`5e7842549a3daab7`）；回退到 188（8 个动作）精确，回退到最后一个动作之前也精确。`episode_4/scenario_56/one-star` 在第 1 帧按 Engine 让车动起来，四只鸟在 117–122 帧醒来；9 次 2 s 暂停（含每次醒来）后 1000 帧哈希仍为 `ffbaedfb22b1942c`；回退到 500 精确。

### 会话 CLI

- 无脚本：`session start` 返回 frame 0；`step 30`、`state --kinds frame`、`events` 正常；960×540 截图 329,576 字节；`act gadget Bellows` 在第 31 帧应用（`Action`、`GadgetControlEvent`、`UserInputEvent`、`PartEnabled`）；`get part:1,1:Pig m_interactiveRadius` 返回 0.5；`eval 'sim.frame'` 返回 35；`rewind 10` 精确（`exact: true`）；`session stop` 删除会话文件。
- 带脚本断点：`session start --script <临时指南>` 停在 `sim.breakpoint("start")`（`script: "break"`）；`eval` 读到 frame 0 和 `Bellows.enabled == False`；`step 20` 后 `continue` 跑到 goal（frame 224，`completionTime` 3.24 s，挑战 2 完成）；`rewind 10` 精确；`session stop` 清理。临时指南用完即删。

### 成本

- 单次尝试：同一 Play 会话约 1 s；每次新 Play 会话约 4–6 s。
- 8 份指南 × 10 种子：约 16 分钟（机器上同时跑着多个 Editor；单次尝试 6.7–19.6 s）；自检约 159 s。
- `describe` 一个关卡（level_05 全量）约 3.9 MB（6,017 行 JSONL）；960×540 截图约 250–470 KB。
- Editor 的 `Library` 约 1.5 GB；运行期间 Editor 常驻内存约 5 GB。

## 发现

1. **float 时钟决定了一次尝试一个会话**。同一会话里重复跑无输入的弹簧车是逐位相同的，但 bellows/coke 车在第 10 / 103 帧分叉：游戏代码用 `Time.time - start` 的 float 值，后一次尝试起跑更晚。时钟不能倒退，所以每次 fresh 尝试都从 64 帧 tick 起跑，代价是一次新的 Play 会话。
2. **真实时间会经声音进入物理**。`AudioManager.CheckRepeatLimit` 用真实时间决定一次声音（连同它的全局随机选择）是否播放；睡鸟把正在播放的声音噪声累加进 disturbance。控制器暂停 2 s 会让鸟的唤醒帧移动，哈希随之改变；替代时钟把这条路封住，selftest 在 scenario_56 上逐帧相同。
3. **Python 字节码会让 Unity 强制重编译**。指南模块在 `tools/physics-replay/guides/` 下生成 `__pycache__`，AssetDatabase 看到新文件后会在 Play 会话中途强制重编译并重载域，Host 测试随即失败。`rs_sim.py` 设 `sys.dont_write_bytecode = True`，测试命令加 `-B`。
4. **测试框架把域重载期间的 Editor 日志当成失败**。长时间 Host 测试跨多次 Play 会话，Editor 的 pipeline server 和游戏启动时的网络协程会在重载时记录 `ObjectDisposedException` / `Release of invalid GC handle`；Host 测试在整段运行里设 `LogAssert.ignoreFailingMessages = true`，真正的失败仍通过 `PhysicsReplay.Failure` 和控制器退出码报告。
5. **默认物理场景检查必须走 `GamePhysics`**。`ReplayAttempt` 直接用 `Physics.defaultPhysicsScene` 会被 namecheck 拒绝；改为 `GamePhysics.DefaultSceneHasCollider`，把默认场景查询留在唯一的包装层里。
6. **反射点要逐条评审**。`SimAttempt` 的事件字段、`SimIds` 的实例字段、`SimWorld` 的引擎属性和 `get` 的引擎属性查找都列进 `reflection-sites.txt`，写明名字来自哪里。
7. **暂停、`describe`、截图不改变轨迹**：自检逐帧哈希相同，说明读取和渲染都在物理步之外。
8. **tnt-boost 在新会话时钟下 10/10**：同一会话里此前只有 1/10；混沌关卡的验收结果依赖起跑时钟，这既是必须 fresh 的证据，也说明换后端/Unity 版本要重测。

## Alternatives considered

- **规则表而不是程序** — 设计文档已否：规则表覆盖不了状态空间，而且模拟点击没有意义。
- **模拟鼠标/触摸** — 我们拥有代码，直接调用玩家动作的终点更可靠；保留命中诚实性检查，保证“玩家在这个点确实点得到这个零件”。
- **只给摘要** — 作者模型有视觉；摘要会丢信息。用 `describe` 全量 + 截图，摘要只做派生视图。
- **同一 Play 会话跑多次尝试** — 快，但 float 时钟让 Bellows/火箭在 10/103 帧后分叉，验收不可重复。
- **直接用真实时间，暂停时 sleep** — 声音重复限制会把暂停带进鸟的噪声和物理。
- **在 C# 里画 overlay** — 会在游戏里创建对象；改在 Python 里画。
- **先做无头 Linux 播放器** — 需要播放器入口、静音音频时钟和软件渲染验证，周期长；先用 Editor 主机验证控制器与指南。
- **二进制协议/共享内存** — JSONL 可直接 grep、切片、用标准库解析，足够快。

## Acceptance criteria

- 严格层哈希与基线逐条相同（已达成）。
- `python3 -I tools/check.py` 通过，含指南头校验和 `test_rs_sim.py` 单元测试（已达成）。
- 每份指南在 held-out 种子上达到 `MIN_PASS`（已达成，见上表）。
- 自检：暂停、断点、截图、回退不改变逐帧哈希（已达成）。
- 会话 CLI 端到端可用（已达成，见上）。
- 正常游玩没有任何钩子；严格层和 `ReplayHooksAreInert` 证明（已达成）。
- 完整 EditMode/PlayMode 套件通过（本次 PR 验证）。
- 无头 Linux 播放器能跑同一主机并截图（未达成，后续任务；见 [无头播放器回放](2026-11-30-headless-player-replay.md)）。

## Review fixes (2026-12-02)

- 回退的 `exact` 同时比较逐帧哈希和动作日志：原运行或回放里出现任何 `ActionRejected`、或动作结果字段有差异，都为 false。
- 模拟尝试期间屏蔽真实输入：`GuiManager` 不再处理鼠标/触摸，`IngameCamera` 不读滚轮/平移，`KeyListener` 不转发按键，`Contraption` 不跑真实指针循环。
- 触摸先过 `GuiManager` 的 UI 射线；命中控件就拒绝。每帧最多应用 4 个触摸，其余留到下一帧。
- `Play` 改在 `GuiManager.Update` 的输入阶段发送，和玩家按 Play 同相位；启动帧因此多一帧，严格哈希变化是预期的。
- `act` 在入队时校验 kind、零件类型、方向、零件 id 和触摸点；应用时抛异常会记录 `ActionRejected` 并结束尝试。
- `describe` 不再改变 id：根对象按位置和 sibling index 排序，`Step` 每帧都调用 `IndexRoots`；自检用两次运行（第二次中途 `describe`）比较采样 id。
- `run(until=...)` 在事件帧停止，不再多走一帧；`test_rs_sim.py` 有对应单元测试。
- 协议行上限 1 MB，接收/发送超时 5 秒；半行客户端会让主机断开，而不是永远阻塞。

## Risks

- 主机路径目前只在 Editor 里跑过。`Replay/` 没有 `UnityEditor`，但播放器入口、静音音频时钟（`AudioOutput.SilentMode` 仅 Editor）和 Linux 软件渲染都没验证。
- 每次新 Play 会话 4–6 s，指南验收和并行探索都贵；离线沙箱要按 4 个模拟进程配额做槽位协调。
- `describe` 很大，全量 dump 可能到几十 MB；需要 `kinds`/`ids`/`fields` 切片。
- 反射遍历所有事件和字段，成员改名会静默丢字段；`reflection-sites.txt` 只是评审记录，不是运行时保护。
- 指南验收是概率性的；混沌关卡（tnt-boost）依赖起跑时钟，换 Unity 版本/后端要重测。
- 会话 daemon 用临时目录里的 JSON 文件协调；daemon 被杀会留下文件，`session start` 会拒绝同名会话。
- 截图在 Editor 用 GPU；无头 Linux 的 llvmpipe 路径未验证，可能改变渲染耗时但不该改变物理（自检已证明 Editor 里渲染不改变哈希）。
