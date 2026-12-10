# Agent Note: 离线沙箱的吞吐：遥测、作业队列、按机器定槽位数和每目标预算

Status: implemented

## Problem

GPT Pro 在离线沙箱（[Linux 离线 SimHost 包](../../proposed/architecture/2026-12-02-linux-offline-simhost.md)）里写指南，上一次会话跑了约 9 小时，2167 个目标只关掉约 9 批（每批 25 个）。从它的产物量出来：一个 3000 帧目标的 10 局验收要约 116 s（每局约 11.6 s，约 260 帧/s）；它自己搭了队列却只用了一个 worker（`queues/worker-0`），并在几个难的三星目标上耗了几个小时，部分原因是 `PRO_TASK.md` 规定一批只有全部 accepted 或 coverage 判 infeasible 才算关闭。维护者想知道时间花在哪里（模型思考还是等模拟），模拟跑着时 agent 要继续干活，几个模拟要同时跑。没有数据就只能猜，而 agent 自报的耗时不可信。

## Decision

- **遥测由工具写，不由 agent 写**：`tools/physics-replay/sim/telemetry.py`。每个 `rs_sim.py` 命令（作业里的也算）、每个经库打开 SimHost 连接的进程（`Connection.__init__` 补一行 `library`）、每次 `player.py --daemon` 启动、supervisor 的每次播放器重启、`guides` 评的每个指南，都往 `/mnt/data/rs-sim-telemetry.jsonl`（`RS_SIM_TELEMETRY` 可改路径；没有可写 `/mnt/data` 也没设变量就不写）追加一行 JSON：墙钟起止、命令、槽位、关卡/蓝图/目标、模拟帧数、局数、结果，以及 `idleBefore`——距任何进程上一次结束命令的间隔，若当时还有命令在跑则为 0。旁边的 `.state`（在 `.lock` 下）记最后结束时间和正在跑的命令；runner 和 session 守护进程不算“在忙”，否则它们常驻会把空闲全遮住。每行带上一行的 SHA-256 和序号，改、删、插行都会被 `stats` 报出来——这让篡改可见，不是不可能。写失败只警告一次，不让命令失败。
- **`rs_sim.py stats`**：总墙钟、忙/闲时间和空闲间隔直方图（按忙区间并集之间的空隙算）、每槽忙碌占比、帧/s 和重启次数与耗时、每种命令的耗时、作业排队等待、按蓝图的耗时排行（指南行单独计时，带 `children` 的 `guides` 父行不重复计）。`PRO_TASK.md` 要求每次更新 `progress.json` 都先上传这份遥测。
- **作业队列** `sim/jobs.py`，`rs_sim.py jobs submit|status|wait|result|cancel|runner`：`submit` 校验后立即返回 id，并在没有 runner 时拉起一个（`runner.lock`，全 VM 一个）。作业只能是 `guides`、`trial`、`coverage`、不带截图的 `describe`，不得带 `--host`、`--shutdown`；runner 只在空闲槽位上经 `player.py --daemon --slot-timeout 5` 起播放器，不超过槽位数，播放器复用给下一个作业，先到先跑。无排队时空闲 300 s 的播放器被关掉，把槽位还给 agent 自己的会话；runner 空闲 600 s 退出。验收作业还是同一个 `guides` 命令，开跑时从 OS 取新种子。runner 死掉后新 runner 会关掉旧播放器、杀掉孤儿作业并把它重新排队一次。
- **作业不能挑验收种子，也不能互相覆盖证据**：校验读的是解析后的选项（`--shut`、`--seed-l` 这类缩写也算），验收作业不得带 `--seed-list`——手工重放仍可用，但报告写 `seedSource: given`，遥测行带同样字段，`stats` 单独告警。没给 `--report` 的作业把报告写进自己的目录；与排队或运行中的作业写同一报告/输出路径的提交被拒绝。作业 id 以队列内单调序号开头，按提交顺序排序。提交、runner 退出都在 `queue.lock` 下进行：runner 最后一次看队列和释放 `runner.lock` 之间不会有提交插进来；`status`/`wait` 见到排队作业而无 runner 时会补起一个；连续 3 次播放器起不来且无作业在跑时，排队作业以原因失败，不再无限重试。
- **`rs_sim.py trial`**：在作者种子（1 到 2^20−1）上按验收的方式评一个指南（独立进程、扰动），只报告，不接受任何东西。原来作者试扰动只能靠交互式 `session start --perturb`，没法排进队列。
- **槽位数按机器算**：`slots.slot_count()` = min(CPU 数（亲和性，再受 cgroup `cpu.max` 限制）, (内存 − 256 MiB) / 850 MiB, 8)，内存取 `MemTotal` 与 cgroup 上限的较小者；`RS_SIM_SLOTS` 覆盖但仍封顶 8。850 MiB 来自 CI 冒烟：四个各渲染一张 1280x720 的播放器 VmHWM 合计 3421 MiB（主线定时运行 47450843176）。4 核 4 GiB 的沙箱和 CI 容器都得 4，规则不变。`slots.py --count` 打印结果和依据；`RS_SIM_DATA` 可把槽位根目录移出 `/mnt/data`（单测用）。
- **模拟播放器默认用 `small` 窗口**：`player.py --graphics small|full`，`small`（默认）是 640x360 窗口和 Xvfb，`full` 是原来的 1920x1080。`jobs runner --graphics`（`RS_SIM_JOB_GRAPHICS`）默认也是 `small`。截图把相机渲染进请求尺寸的纹理（最多 2048 像素），与窗口无关，仍经过两个 render slot。换默认的前提是同机严格哈希完全相同，判据由 `sandbox/bench.py` 给出（`linux-simhost-smoke.yml` 或 `linux-unity.yml` 的 `bench: true`）：`full`、再跑一次 `full`、`small` 同时各占一个播放器，之后 `full` 再单独跑一次，跑所有打包指南的同一组 10 个固定种子、每 15 个蓝图一次 fresh 加载、全部 607 个蓝图的连续非 fresh 加载（发射时按下所有可见 run-bar 按钮，同类多个按钮带方向），比较每个哈希、结束原因和完成情况；缺失、出错或没有哈希的用例都算不同，任一 `full` 对照不同就失败。运行 47491114674（头 91a79216）四者 708 个用例 0 处不同。
- **交付要 10/10**：上一次会话沙箱里 8/10 或 9/10 通过的 35 个指南中，有 5 个在维护者 CI 的验收里只有 5–7/10（CPU 不同、种子重抽）。`guides` 报告的每个指南条目多一个 `deliverable`：这次运行的每个种子都通过（默认 10/10，`rs_sim.deliverable`），日志行在过了 `MIN_PASS` 但有种子没过时标 `MARG`；遥测的指南行和 `stats --blueprint` 的思路也带这个字段。`PRO_TASK.md` 只把 `deliverable` 的指南记为 `accepted`，其余过了门槛的记 `marginal` 并留在工作列表上。`MIN_PASS`、`accepted` 字段和 CI 的验收门槛（8/10，`smoke.py` 看的是 `accepted`）都不变：沙箱里的余量就是为了吸收 CI 每次重抽种子和起跑滞后带来的波动。2026-12-08 前余量只是多一次通过（9/10，`DELIVERY_MARGIN = 1`）；起跑滞后（[起跑滞后](../../implemented/testing/2026-12-07-acceptance-start-lag.md)）之后，CI 已接受的指南里 `episode_2/scenario_71/three-star-primary` 在 Linux Unity 运行 47901100358 是 9/10、在 main 的 47924322673 掉到 7/10，让 main 的 SimHost 冒烟变红；同两次运行里 `scenario_73/three-star-primary` 两次 9/10、`scenario_90/one-star-primary` 8/10 和 9/10，其余指南都是 10/10。离门槛一两次通过的指南在 CI 里会来回翻，这三个移到 `guides-unaccepted/`，交付门槛提到 10/10。
- **每目标预算**：`PRO_TASK.md` 不再要求一批里每个目标都 accepted 或 infeasible 才能关闭。每个目标最多 3 种实质不同的控制思路或 45 分钟有效时间（先到为准），两者都由遥测度量（`rs_sim.py stats --blueprint`，`telemetry.blueprint_budget`）：有效时间是该蓝图上每条命令、trial 和被评指南的区间并集，每段从它之前的停顿（agent 思考；作业不算）到结束，别的蓝图上的时间不算，重叠只算一次；一种思路是在该蓝图上被 `trial` 或 `guides` 评过的一个指南文件，同一文件的修订（不同 SHA-256）不算新思路。只有 `budgetSpent` 为真才能记 `unsolved`，记录里附 `stats --blueprint` 输出和每种思路的指南哈希与最新报告。用完就带证据记为 `unsolved`，继续下一个；一批在每个目标 accepted、coverage infeasible 或 unsolved 且预算用完时关闭；所有批次后用剩余时间对 `unsolved` 做第二轮。批内从易到难（一星先于三星，`MAX_FRAMES` 短的先）。模拟跑着时不许闲着：验收和 trial 都走 `jobs`，让每个槽位都忙，同时写下一个目标。所有禁止捷径原样保留。2026-12-10 的会话说明“3 种思路或 45 分钟，先到为准”会被钻空子：35 个主目标都是 3 个只跑一个种子的草稿就记成 unsolved，有效时间中位数 145 s，最短 9 s（`episode_1/level_21/one-star`），没有一个接近 45 分钟。现在 3 种思路要有效时间满 20 分钟才算用完预算（`telemetry.BUDGET_FLOOR_SECONDS`），45 分钟的上限不变。`PRO_TASK.md` 同时规定：包里已有的指南不重跑验收（那次 51 次验收中有 25 次是重验主线已有的指南）；只上传指南、报告、遥测和清单（那次上传了 48 个各 4.4 MB 的 `describe` 转储）；无输入就能完成、任何动作都改变不了的目标记为 `open`（原因 `passive`），不再算 unsolved。

## 时间花在哪里

- **每局都要重启播放器**：一次 fresh 加载要求新的 Play 会话，在播放器里就是新进程。主线冒烟（47450843176）里四个播放器并行时，验收每局约 3 s，其中 200 帧左右的模拟只占一小部分；同一播放器里不重启的第一局只要 0.8 s。沙箱里的 11.6 s/局也包含这一项。
- **渲染不是逐帧的，但窗口大小仍影响每帧成本**：主机只在千帧里画一帧（`OnDemandRendering.renderFrameInterval = 1000`）。首次 bench（47466962032，4 CPU，每档单独一个播放器，鸟关 1000 帧）：`full` 启动 1.0 s、重启 2.2 s，一次请求 353 帧/s、每帧一次请求 496 帧/s、每帧 step 加全量 guide 观察 294 帧/s，799 MiB；`small` 是 724 / 629 / 314 帧/s，650 MiB。四个播放器并发时两档每局验收都约 3.1 s，大头是重启和 guide 每帧的往返。（当时 bulk 是启动后的第一局，含预热；bench 现在先跑一局预热再计时。） 修复帧末灯光后的 47491114674（头 91a79216，预热后计时）：`full` 476.9 / 661.0 / 393.2 帧/s、798 MiB；`small` 1016.6 / 886.9 / 430.3 帧/s、649 MiB。
- **控制组不一致的根因是未画的帧**：同一构建、同一配置、同一机器上两个 `full` 播放器在连续加载中有 7/607 个蓝图哈希不同，全是第 6 章的暗关。Unity 只在画出的帧上恢复 `WaitForEndOfFrame`，暗关的灯光碰撞体在下一次画帧时才建，而画帧的帧号取决于主机等控制器时空转了多少帧。修复和取舍见 [SimHost 帧末灯光](../bug-fix/2026-12-05-simhost-end-of-frame-lights.md)。
- **`-batchmode -nographics` 不可用**：所有蓝图都报 “did not build a pig”，而且无图形时 Unity 从不结束一帧，帧末逻辑都不会跑；该档位已删除。

## Alternatives considered

- **让 agent 自己记耗时或交工作日志** — 不需要任何代码，但自报数据正是这次不可信的东西，而且会漏记思考时间；由命令自身写、带哈希链的日志不依赖 agent 配合。
- **在 runner 里用 `SandboxPlayer` 直接起播放器** — 少一层进程，但 `PR_SET_PDEATHSIG` 跟的是创建子进程的线程，线程一结束播放器就被杀；而且绕开了 agent 手册里唯一记载的启动路径。runner 改为调用 `player.py --daemon`，和 agent 手动启动完全一样。
- **把槽位数写进槽目录、全 VM 共用一个值** — 各进程不会算出不同的数，但第一次写入的值以后就改不动，`RS_SIM_SLOTS` 也失效；机器参数在同一 VM 上本来就稳定，改成文档要求“覆盖就对所有进程都设”。
- **用 `MemAvailable` 算槽位** — 能反映当下的空闲内存，但已在跑的播放器会让后来的进程算出更少的槽位，各进程的上限互相打架；`MemTotal` 加 cgroup 上限是稳定的。
- **无图形的播放器（`-batchmode -nographics`）** — 启动更快、内存只有约 368 MiB，但首次 bench 里它连一个装置都建不出来，且帧末逻辑永不运行；156 处游戏代码读 `Screen.width/height`，屏幕尺寸也无从谈起。档位已删除。
- **保留 `full` 为默认** — 与原配置一字不差，不需要证明；但 `small` 在同机严格哈希完全相同（47491114674）的前提下一次请求快约 2.1 倍、少约 150 MiB，没有理由让每个模拟播放器多付这笔开销。`full` 仍可用。
- **交付只要 9/10（多一次通过）** — 原来的规则，沙箱里少返工；但 CI 每次都重抽种子和起跑滞后，9/10 的指南单次跌到 7/10 的概率不小（上面的 `scenario_71`），一次就让 main 变红。10/10 也不保证 CI 永远过，但把真实通过率低于约 0.9 的指南大多挡在沙箱里。
- **把 CI 门槛降到 7/10 或按多次运行累计** — 能止住翻红，但就是把门槛往下放，接受更多靠运气的指南；门槛不动，余量放在交付这一侧。
- **继续要求每批全部 accepted 才关闭** — 保证不漏难目标，但上次会话把几个小时耗在少数三星目标上；预算加第二轮同样不丢目标，只是把难的推后。

## Consequences

- **收益**：维护者能用 `rs_sim.py stats` 从上传的遥测里直接看忙闲比、各槽占用、空闲间隔分布和最耗时的蓝图；agent 提交作业后立即拿回控制权，所有空闲槽位都能并行跑验收和 trial；4 核以外的机器（CI 或更大的沙箱）自动用上更多槽位，最多 8 个。
- **代价与已知上限**：遥测是防篡改可见，不是防篡改——agent 有 shell，可以改文件或设 `RS_SIM_TELEMETRY`；哈希链只能让改动露馅。作业不能截图，需要截图的会话要占一个自己的槽位。每目标预算意味着一批关闭时可能留下 `unsolved`，要靠第二轮补。重启成本仍在：每局一次进程重启是 fresh 加载的确定性要求，本次不改 C#；若 bench 显示重启占大头，下一步是让 supervisor 预热备用进程或让主机在同一进程里回到固定时钟，二者都要单独论证确定性。
- 默认档位的依据是一次具体的 bench（47491114674）；换 Unity 版本、换渲染管线或改 SimHost 的帧循环后，要重跑 bench 再保留 `small` 为默认。

## Verification

- `python3 -B tools/physics-replay/sim/test_rs_sim.py`（`tools/check.py` 现在也跑 `tools/physics-replay/sim/` 的测试）：槽位数推导与覆盖封顶、`free()`；遥测的空闲间隔、并发时为 0、守护进程不遮空闲、改行和删行破坏哈希链、帧数和局数计入命令、`summarize` 的忙闲/直方图/每槽帧率/蓝图排行；`trial` 只收作者种子；作业校验；runner 端到端：用 `fake_host.py` 假播放器，一个槽位被“agent”占着时 4 个作业全部在另一个槽位跑完，取消的作业不跑，结束后槽位全部释放，每个作业的遥测行带槽位和排队等待。
- `test_rs_sim.py` 的 `DeliveryTest` 用假连接和假评分跑 `guides` 命令：10/10 才 `deliverable`，9/10 和 8/10 只是 `accepted`（命令仍成功），7/10 失败。
- bench：`gh workflow run linux-simhost-smoke.yml --ref <branch> -f run_id=<linux-unity run> -f bench=true`，结果在 `simhost-bench` artifact 的 `bench-summary.md` 和运行摘要里。首次运行：47466962032（主线定时运行 47450843176 的播放器）。
