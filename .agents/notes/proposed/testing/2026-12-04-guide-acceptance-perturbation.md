# Agent Note: 指南验收对每次尝试加扰动

Status: proposed

## Problem

第一次真实的 GPT Pro 沙箱运行里，作者用开环指南（“第 7 帧按引擎”、参数扫描、400 KB 的脚本里抄进 `describe` 的地形）刷过了验收。原因在验收本身：种子只改变 `Contraption.GameplayRandom` 的抽取，大多数蓝图根本不用它，于是 10 个 held-out 种子跑出同一条轨迹（报告里 10 个种子的哈希全部相同），默认 `MIN_PASS = (2, 10)` 又很低。“在 held-out 种子上通过”对这些蓝图没有任何稳健性含义，换一台 CPU 就可能失败（见 [Linux 离线 SimHost](../architecture/2026-12-02-linux-offline-simhost.md) 的 CPU 风险）。验收必须让这种指南过不了。

## Proposal

- **扰动只在验收线束里**：`rs_sim.py guides` 对每个 held-out 种子用 `rs_sim.Perturbation`（Python 自己的 `random.Random`，以 `rs-sim-acceptance:<seed>` 为种子）抽两样东西，模仿真实玩家两次尝试之间的差别：
  - **起跑时钟**：fresh `load` 带 `launchOffset`（0–15 帧），主机把时钟推进到严格起点 tick 之后这么多帧再起跑（`SimHost` 的 `AdvanceClock(Interval × (64 + launchOffset))`，上限 `MaxLaunchOffset = 60`，只允许 fresh 加载带它）。Bellows、火箭等用 `Time.time - start` 的零件从另一个时钟值开始，下游全部跟着变。
  - **反应延迟**：指南每发一个动作（gadget、touch、切绳），`act` 带 `delay`（0–3 帧），`SimAttempt` 让它在队列里按原位置等到 `issued + delay` 帧才应用（上限 `MaxInputDelay = 15`）。指南仍然逐帧观察，可以修正。
  游戏代码路径、`UnityEngine.Random` 序列、严格层和统计层都不动；不带这两个字段时主机行为与以前完全一致，所以 `selftest`、`SimHostInvariance` 和作者的会话保持可重复（会话可用 `session start --perturb` 主动打开）。
- **动作日志记录 `issued`**：每条 `Action` / `ActionRejected` 记下控制器要求的帧（`issued`）和实际应用的帧（`frame`）。回退按 `issued` 排序重放、带原来的 `delay`，所以带延迟的尝试回退仍然精确。
- **门槛**：`MIN_PASS` 默认 `(8, 10)`；`guide_header.py` 拒绝低于 6/10 或少于 10 个种子的头部。达不到的目标记为 `unreliable` / `infeasible` 并附证据，不准降低门槛。
- **指南内容的结构限制**（`guide_header.py`，Python `ast`，不用正则）：文件不超过 20 KB；只能 `import math`；模块级常量里的数字合计不超过 16 个，任何一个 list/tuple/set/dict 字面量里的数字不超过 16 个；不得使用 Sim 的 `describe`、`screenshot`、`rewind`、`request`、`trace`、`hashes`、`load`、`close`、`connection` 和任何 `_` 开头的属性。关卡只在运行时通过 `sim.state` 读取。`PRO_TASK.md` 的禁止清单明说：不准把 describe/get/截图里的几何或坐标抄进指南，不准写依赖唯一轨迹的开环定时序列，不准针对验收种子搜索动作时机。
- **报告**：每次尝试记录 `perturbation`（`launchOffset`、`delays`），每个指南记录 `passRate`。
- **主要目标优先**：`coverage` 把每个蓝图的设计目标标为 `primary`（one-star 是通关，three-star* 是同时完成全部挑战；挑战不止一个时额外列一个合并目标，其中任一挑战被结构规则排除，合并目标也是 `infeasible`）。`PRO_TASK.md` 要求所有 primary 目标先被接受或证明不可行，才能做其他目标。
- **仓库里的指南也要过新门槛**：CI 的 SimHost 冒烟最后用四个播放器跑所有打包指南的验收，任一指南达不到 `MIN_PASS` 就失败。

## Alternatives considered

- **只把报告写诚实（`seedSensitive: false`）** — 最初的做法：所有种子哈希相同时标出来，并在文档里说明这只是一条确定轨迹。改动最小，但不阻止刷分，作者照样能提交开环指南并被记为“通过”；维护者评审后否决。
- **在游戏代码里加噪声（扰动 `UnityEngine.Random`、刚体初速度或物理参数）** — 能更“物理”地制造差异，但会碰严格回放和正常游玩共享的代码路径，违反“行为不能变”；且全局随机序列和眨眼/表情共享，多一次抽取就改物理。扰动只放在线束（时钟起点和输入时机），游戏一行不改。
- **只加更多种子** — 种子不影响大多数蓝图，100 个种子也是同一条轨迹。
- **只靠起跑时钟偏移** — 对不含时间相关零件的蓝图，时钟偏移可能只带来很小的浮点差异，开环指南仍可能过；反应延迟直接打乱“第 N 帧按键”，两者一起才可靠。
- **在主机里按种子抽延迟** — 更难被指南篡改，但要在 C# 里再写一个随机源和一套记录；Python 抽取在报告里可见、可复现，篡改由结构检查和禁止清单约束（指南不能访问 `_` 属性和 `request`）。
- **用正则检查指南内容** — 项目规定代码检查必须结构化；`ast` 能准确数字面量、属性访问和导入，正则会误伤注释和字符串。
- **延迟和偏移取更大的范围** — 0–3 帧（约 0.05 s）接近人类操作的抖动下限，0–15 帧的起跑偏移足以错开 float 时钟；更大的延迟会让需要及时反应的关卡（落地前开伞）在物理上不可能，而不是在惩罚开环。

## Acceptance criteria

- `python3 -I tools/check.py` 通过，含 `test_rs_sim.py`（扰动可复现、held-out 种子之间不同、新的头部规则、primary 目标）。
- CI SimHost 冒烟：`selftest` 不变通过（无扰动）；8 个仓库指南在扰动下各自达到 8/10。达不到的指南如实报告，不降门槛。
- `PhysicsReplayTests.SimHostInvariance` 在 Unity 检查里照常通过；严格层哈希不变。

## Risks

- 仓库现有 8 个指南是在无扰动下写的；个别指南（如 tnt-boost 这种爆炸混沌的）在扰动下可能达不到 8/10，需要重写或记为 `unreliable`。
- 0–3 帧延迟对极少数需要单帧时机的关卡可能过严；这类目标应当以证据记为 `unreliable`，而不是放宽全局门槛。
- 结构限制挡不住所有作弊（例如把表格拆成很多小字面量）；禁止清单和评审仍然必要。
- 每次验收尝试都是一次 fresh 加载，即一次播放器重启；扰动不增加次数，但冒烟里跑全部指南要 4 个播放器并行，CI 时间变长（超时改为 60 分钟）。
