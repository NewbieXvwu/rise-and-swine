# Agent Note: 本机 Unity 检查的批量模式

Status: implemented

## Problem

维护者只有一个集成 Editor（`../rise-and-swine-int`），[`tools/ci/local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh) 一次只检查一个 PR，编译、EditMode、PlayMode 和冒烟合计约 10 分钟。密集开发时 8–10 个 PR 要排 1.5 小时以上。

排队时间里大部分是 Unity 在跑，git 检出只占几秒。多数 PR 彼此独立；把它们逐个跑完，并不能多发现什么，只是让后一个 PR 一直等前一个的 Unity 会话。

## Decision

`local-unity-check.sh` 接受一个或多个 PR 号，最后可以跟一个 worktree 路径（非数字参数）。只有一个 PR 时也不再只检出 head，而是把它合并到 detached `origin/main` 上再测（2026-12-04 补充，见下）；和 main 冲突就直接失败，提示先把 main 合进分支。

多个 PR 时：

- **先过滤**：每个 PR 仍用 [`affected.py`](../../../../tools/ci/affected.py) 的 `unity` 规则检查改动文件。不改 Unity 读的文件的 PR 立即发 `local-unity-tests` success，并从批量中移除；其余进入合并。
- **临时合并**：在集成 worktree 里 `git fetch origin main`，切到 detached `origin/main`，按命令行给出的顺序对每个 head 执行 `git merge --no-ff --no-edit`。合并提交使用一次性的 `-c user.name=local-unity-check -c user.email=local-unity-check@localhost -c commit.gpgsign=false`，不建分支、不推送。顺序就是调用者给的顺序，脚本不重排。
- **冲突**：该次 merge 失败后 `git merge --abort`，把这个 PR 排除出批量，打印 `#<pr> conflicts with the batch, run alone`，继续合并下一个。已经合并的 PR 保留。
- **只跑一次**：在最终的合并树上按原顺序执行现有的编译、EditMode、PlayMode 和冒烟步骤。
- **重烘焙**：合并树的 `affected.py` 支持 `level-bake` 时，用每个已合并成员的改动文件问一次；任何一个回答 `yes`，就在合并树上跑一次 `LevelBakeTests.RebakingEveryLevelChangesNoFile`，不按 PR 重复跑。
- **成功**：给每个已合并 PR 的 head SHA 发 `local-unity-tests` success，描述是 `passed in batch with #…`（列出同批的其他 PR，不含自己），能塞进 140 字符时追加测试摘要。
- **失败**：批量不贴任何状态。退出码 2，最后一行是 `BATCH FAILED, run alone: #…`，列出这次没有拿到状态的 PR（含被冲突排除的），由调用者逐个重跑。全部因冲突被排除时退出码 3，最后一行是 `BATCH EMPTY, run alone: #…`。
- **不贴 pending**：批量如果失败本来就不贴状态，先贴 pending 会留下永远不更新的状态。
- **收尾**：`trap` 在退出时执行 `git merge --abort`（如果有）、`git checkout -- Assets` 和 `git checkout --detach origin/main`，让下一次运行从已知状态开始；每次运行开始时也会先 `git merge --abort`，清掉被 SIGKILL 杀掉的上一次运行留下的合并。单 PR 运行现在也在结束时回到 `origin/main`；改动前它停在 PR head。

为什么是“合并一次、测一次”：

- Unity 的编译和测试以“次”计费，git merge 以毫秒计费。N 个 PR 合并的额外成本可以忽略，测试成本从 N×10 分钟降到约 10 分钟。
- 合并提交比单个 PR head 更接近 GitHub 的合并结果，能发现只在组合后出现的编译错误、测试装配冲突和语义交互；单个 head 测过并不等于两个都测过。
- 状态仍贴在每个 PR 的 head 上，GitHub 的分支保护能看到，而不是贴在一个没人引用的临时提交上。

为什么单个 PR 也测合并结果（2026-12-04 补充）：只测 head 时，两个各自通过的 PR 合在一起可能让 main 挂掉。#242 删掉了 `AnimationHandler.AnimationInfo.animation`，#243 的测试 `AnimationReferenceNullGuardTests.AnimationTypedFieldsAreNotNull` 还在读它；两个 PR 的 head 各自通过，先后合入后 main 上这个测试抛 NullReferenceException，从新 main 分出的 #250 因此连续两次失败（修复见 `fix/animation-guard-playback-only`）。同一天 #241 的 GitHub 检查也在与 #240 的组合上失败，而它的本机检查只测了 head。合并队列用 GitHub 的合并提交落地，`origin/main` + head 正是将要落到 main 上的树，测它才对得上；与 main 冲突也在检查时就暴露，不再等到合并那一步。

为什么不自动二分：二分要把一次 10 分钟的测试放大成多次，而且失败可能来自两个 PR 的组合，二分最后会把“单个 PR 能过”误报成“引入问题的 PR”。脚本只回答“这一批的合并树是否通过”，调用者手里有 PR 列表，可以按需要逐个跑；是拆分批次、回退其中一个，还是接受组合结果，都属于人工判断，不该由脚本替调用者决定。

## Alternatives considered

- **维持逐个排队** — 最诚实，每个状态都对应一个明确跑过的 head，不需要新代码。但密集开发时 1.5 小时的等待是真实成本，而多数 PR 并不冲突；批量只在失败时才把成本退回来。
- **并行多个 Editor / worktree** — 能线性缩短时间。但 AGENTS.md 规定同一时间只有一个 Editor 打开一个工程，Unity 座位、内存和每个 worktree 超过 10 GB 的 `Library` 都不允许；批量是在这个约束下能做到的最大并行度。
- **不合并，逐个 head 连续测** — 省掉 merge，不会冲突。但 Unity 的运行次数不变，时间仍是 N×10 分钟；还测不到 PR 之间的组合效果。
- **失败后在脚本里二分** — 见上，测试次数放大，且会把交互失败错误归因到单个 PR。调用者逐个重跑时同样能定位，而且只在失败时才付这笔钱。
- **把状态贴到临时合并提交上** — 合并提交不推送、不属于任何 PR，状态没有消费者，也不能阻止某个 PR 合并。
- **交给 GitHub 的合并队列 / CI 跑 Unity** — 本机集成 Editor 是目前唯一的 Unity 门禁，GitHub runner 没有可用的 Unity 座位；在拿到第二个座位前，这个方案不可行。
- **把每个 PR rebase 成一条链，每个都测** — 历史更线性，但仍然是 N 次测试，还要改写每个 PR 的分支；收益和合并测试相同，成本更高。

## Consequences

- **收益**：8–10 个不冲突的 PR 从 1.5 小时降到约 10 分钟；成功状态仍覆盖每个 PR 的 head；冲突 PR 不会被误测，也不会被误发状态。
- **代价与已知上限**：批量失败时没有逐 PR 归因，调用者要把列表里的 PR 逐个重跑（每个最多 10 分钟）；这是有意的，因为归因需要人的判断，也需要额外测试。合并顺序会影响冲突结果：后面的 PR 可能只是和前面的 PR 冲突，报告只说“单独跑”，不自动换顺序重试。运行期间被 force-push 的 PR，状态仍贴在开始时测过的旧 head 上；新 head 没有状态，需要重跑。
- **单 PR 也测合并树**：状态贴在 head 上，但测的是 `origin/main` + head；检查之后 main 又前进时，合并前不会重测（与批量相同）。和 main 冲突的 PR 得到 failure 状态，要先把 main 合进分支。运行结束时 worktree 回到 detached `origin/main`。失败详情（失败的测试、编译错误、控制台错误）打印到调用者的日志，因为 `Logs/local-unity-check/` 会被下一次运行覆盖。
- **改动文件列表在本地算**：`gh pr diff` 对超过 300 个文件的 PR 返回 406（#241），以前会退回“全部重跑”并让 level-bake 探测失效；现在 fetch `refs/pull/<pr>/head` 后用 `git diff origin/main...head`。所有 `script eval` 走 `editor_eval`，超时 300 秒：CLI 默认 30 秒，Editor 在导入大检出时会超时（#241 的单独运行因此失败一次）。
- **对 level-bake 的前向依赖**：当前 main 的 `affected.py` 还没有 `level-bake`；在它出现之前，探测会以非零退出，脚本把 stderr 丢掉并按“不需要”处理。level baker 的 PR 把该检查合入后，这段代码会自动生效；如果那个检查改名或改语义，这里要同步。
- **合并提交只存在于 detached HEAD**：脚本不建分支也不推送，进程被强杀时合并提交会留在 worktree 的 reflog/对象库中，靠退出清理和下一次运行覆盖；集成 worktree 不是交付物，这些对象可以随时被 gc。

## Verification

- `/private/tmp/rs-batch-test` 里的 scratch clone 用 stub 替换 `gh`、`unity` 和 `sleep`，覆盖：两个干净 PR 的合并与双成功状态；中间 PR 冲突后被排除、后续 PR 继续合并；测试失败不发状态、退出 2、最后一行列出 PR；纯文档 PR 先发 success；单 PR 检出 head 且不是合并提交（这是补充前的行为；补充后单 PR 也走合并，未再用 stub 复测，由真实队列运行验证）；`level-bake` 为 `yes` 时只跑一次；编译失败退出 2；全部冲突退出 3。每个场景后检查 worktree 回到 `origin/main`、detached、无未提交改动、没有新建本地分支。
- `shellcheck tools/ci/local-unity-check.sh` 通过（0.11.0）。
- `python3 -I tools/check.py` 通过。
- Unity 部分没有运行：子代理不打开 Unity，集成 worktree 正被维护者的队列使用；脚本在真实 Editor 上的行为未验证。
