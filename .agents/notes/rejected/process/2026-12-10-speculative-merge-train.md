# Agent Note: 合并队列的推测合并列车（几个集成 Editor 各查一组，后面的组叠在前面组的计划合并上）

Status: rejected — 在未合并的组上做推测，让队列要推理的状态成倍增加；GPT-6.2-Astra 两轮审查各找出一批新漏洞，改用同一批次在两个 Editor 里分测试组（[并行测试组](../../implemented/process/2026-12-10-parallel-test-groups.md)）

## Problem

本机合并队列一次只用一个集成 Editor 检查一组（最多 5 个 PR），一次检查约 20–25 分钟，每小时约合并 3 个 PR，队列里排着约 40 个；M5 Pro（15 核、48 GB）检查期间 CPU 约 78% 空闲。目标是在不削弱"GitHub 合并出来的 tree 就是本机 Unity 检查通过的 tree"这一前提下提高吞吐。

## Proposal

PR #504（2026-12-10，`ci/merge-train`）实现过两版，都没有安装。

**共同点。**
- 几个集成 worktree（`rise-and-swine-int`、`rise-and-swine-int2`…）同时各查一组。
- 后面的组以前面各组的**计划合并**为基底：`train.py plan` 用 `git merge-tree` 把成员依次合成提交。
- 检查带 `LOCAL_UNITY_CHECK_BASE`，状态先写进文件（`LOCAL_UNITY_CHECK_DEFER`），轮到这一组时再贴出。
- 组严格按顺序处理；一组没按计划合并时，停掉它后面的所有组，把它们的行排回队首。

**第一版**：按历史验证。
- 列车有一个锚点（列车为空时的 `origin/main`）。
- `train.py verify` 要求 main 自锚点起的 first-parent 历史正好是计划成员按序合并。
- 不改 Unity 文件的成员（标 `n`）可以缺。
- `merge-h2.sh` 每次合并前都跑这个验证。

**第二版**：按 tree 验证。
- 每个成员合并前要求 `tree(main) ==` 计划的合并前 tree，合并后核对合并提交。
- 检查记录实际测过的 tree；组的证明是计划尾与它只差在 Unity 不读的文件上。
- 全组先过 `train-merge.sh ready` 再合并。
- 检查用计划 head（`LOCAL_UNITY_CHECK_HEADS`），脚本取自计划基底。
- 有崩溃恢复（先登记再出队、worker 存活检查、状态只贴一次）。

## Alternatives considered

- **两个 Editor 各自独立查两组，都基于当前 main** — 被否：后合并的一组合入的是已含前一组的 main，测过的 tree 不是合并出来的 tree。
- **推测组跑完后在真实 main 上正常重查一次，靠 passed-trees 命中** — 被否：被排除的不改 Unity 文件的成员让 tree 永远对不上；确认检查还要排在另一次检查后面等锁。
- **同一批次在两个 Editor 里分测试组** — 采纳，见 [并行测试组](../../implemented/process/2026-12-10-parallel-test-groups.md)：合并语义与原来完全相同，加速来自一次检查内部的并行。

## Risks

下面是两轮审查用 git/gh 桩复现的问题。重提推测式方案时，必须逐条回答。

**第一轮**（de0039a85，按历史验证）：

- **P1 分类用错了 diff。** u/n 按 PR 自己的三点 diff 判断。A 把 `docs/sample.txt` 挪进 `Assets/`，B（从旧基底切出）改 `docs/sample.txt`：B 被标成 `n`，可它的合并改的是 `Assets/sample.txt`，验证仍然通过。
- **P1 一批通过只证明最终 tree。** A 引入回归、B 修复，A+B 通过；A 合并后 B 被停放，main 停在没人测过的 A 上。原来的队列也有这个问题。
- **P1 失败的检查仍会被合并。** `own` 检查失败且贴失败状态出错时，`merge-h2.sh` 按同一个 head 以前的绿色状态合并了。`already checked on this head` 不核对基底和 tree。`--match-head-commit` 钉的是 merge-h2 重新读到的 head，不是组检查的 head。
- **P1 `own` 与脚本。** 后面的槽位拿到含新检查脚本的计划基底，却从 `origin/main` 复制旧脚本来跑。
- **P1 验证时机。** 验证做在最长 8×15 秒的可合并性等待之前，等待期间 main 变了也照样合并；组与组之间又读了一次 `origin/main`，没用验证读到的 SHA。
- **P2** 验证不检查第一个提交的 first parent 是否是锚点：只经第二父提交到达锚点的快进历史也能通过。
- **P1 崩溃恢复。** 行先从 `queue.txt` 删掉、后写进组目录，中间被杀就丢；没写 `done` 的死 worker 永远占住队首；状态 POST 已被接受、随后被杀，会贴两次。
- **P2** `drop_from` 发 TERM 后立刻删脚本副本，worker 的收尾（放回 worktree、存档环境）可能失败。
- **P2** merge-h2 内联修 blame 清单时把 `$expect` 换成刚推的提交，却沿用旧 head 的 Unity 成功。
- **P2** PlayerPrefs 共享：另一槽位在两次读取之间创建 InstallId，会让 `AutomationOverridesActiveJsonAndNeverWritesVanillaInstallId` 误报。
- **P2** checks key 不含 `activeBuildTarget`，不同构建目标的槽位会互相复用通过记录。
- **P3** passed-trees、passed-level-inputs、check.py 账本的裁剪在槽位之间有竞争，会丢行。
- **P3** 旧 snapshot 还在编译时最后一组合并，最新的 main 就不会再有快照。

**第二轮**（20bf1d0e8，按 tree 验证）：

- **P1** 证明用的是主检出里的 `affected.py`，不是钉住的那份脚本。
- **P1** 旧 `own` 脚本不记录测过的 tree，队列拿计划 tree 顶替，等于没有证明。
- **P1** `own` 行重新排队时丢了 `own`。
- **P1** 成员过了 `ready`，GitHub 仍可能拒绝合并，留下已合并的前缀。
- **P1** tree 相同但合并基不同的情况，以及最后一次 fetch 失败的情况，都会先合并、后发现。
- **P1** "MERGED, NOT AS PLANNED" 之后重启，停车标志丢失。
- **P1** `drop_from` 和去重仍会丢行。
- **P1** 先 `mkdir` 后写 lines：中间被杀会卡住队首；文档冲突会形成循环，同样卡住。
- **P1** 回执丢失时状态仍会贴两次。
- **P1** 被遗忘的 worker 一直占着槽位的锁。
- **P2** 构建目标文件可能与活 Editor 不一致。
- **P2** 另一个依赖 PlayerPrefs 的测试也会误报。
- **P2** 旧 `own` 脚本写账本时与新脚本有竞争。

**共同原因。** 每加一层推测（计划基底、扣下的状态、跨组作废、崩溃恢复），队列就要多推理一批组合状态；修一处，往往又暴露出新的交互。重提时至少要说明：怎样不靠这些推理也能保证"合并的 tree 就是测过的 tree"；崩溃和外部合并发生在任意时刻时，这一点为什么仍然成立。还要拿出一套比上面更完整、覆盖每条漏洞的桩回归。
