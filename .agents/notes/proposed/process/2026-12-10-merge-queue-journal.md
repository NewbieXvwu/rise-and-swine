# Agent Note: 合并队列只靠一份追加式日志，main 只通过一次推送移动到检查过的 tree

Status: proposed

## Problem

本机合并队列（`~/rs-logs/queue.sh`、`run-check.sh`、`merge-h2.sh`、`catch-up.sh`，仓库里的 `tools/ci/local-unity-check.sh`）要守住一件事：**main 上出现的每一个 tree，都是本机 Unity 检查通过过的 tree。** 现在守不住，`~/rs-logs/queue-hardening/README.md` 列了 14 条未解决的问题（其中 6 条来自 GPT-6.2-sol 对草稿的最后一轮检查）。

前几轮修法的共同点：每补一个洞就加一个状态文件和一条恢复路径（`main-unchecked`、`main-broken`、`merging.txt`、`stale-success.txt`、`editor-exits.txt`、`parked.txt`、`put_front`、`stop_queue`），草稿涨到 449 行，每轮审查仍能找出新的组合。根子有两个：

- **合并是逐个 PR 调 `gh pr merge`。** 一批 3 个 PR，main 依次经过 `B+1`、`B+1+2`、`B+1+2+3`，只有最后一个 tree 测过。中途任何一个被拒、被停放、队列被杀，main 就停在没人测过的 tree 上，于是要"事后检查 main"，于是要记"main 需要检查"，于是要处理这个记录本身写失败、被杀、是目录……
- **队列状态分散在多个可改写的文件里**，又和 agent 随手追加的 `queue.txt` 共用文件，`> tmp && mv` 改写会丢掉中间追加的行。

维护者是唯一用户：正确性（落到 main 的都检查过）优先，可用性其次，停下来叫人是可以接受的。

## Proposal

两条规则，替换掉上面所有状态文件。

### 一、main 只通过一次推送移动，而且只移动到检查通过的 tree

- 检查脚本在通过时打印一行 `TESTED result=pass tree=<T> base=<B> key=<checks key> phases=<阶段> members=<pr>:<head>,...`：它测的 tree、合并到的 main 提交、以及进入这个 tree 的成员和它们被测的 head。`run-check.sh` 把本次运行日志里的这一行原样转出来（`v2/run-check.sh.patch`，两处改动）。
- 队列不看 GitHub 上的 `local-unity-tests` 状态，只看这一行。合并时 `merge.sh build` 在 `B` 上按顺序用 `git merge-tree` + `git commit-tree` 为每个成员造一个 GitHub 风格的合并提交（`Merge pull request #N from NewbieXvwu/<branch>`），要求最后一个提交的 tree **等于** `T`，不等就停下叫人。
- `tools/check.py`（经过 `checkpy-cache.sh` 账本）在这个提交上跑一次。
- `merge.sh push`：`git push origin <C>:refs/heads/main --force-with-lease=refs/heads/main:<B>`。服务器只在 main 仍是 `B` 时接受，所以 main 要么从 `B` 一步到 `C`（tree 就是 `T`），要么不动。没有部分合并，也没有"合并期间 main 变了"。
- GitHub 看到 PR 的 head 已在 main 上，就把 PR 标成 MERGED（命令行合并的标准做法）。`merge.sh after` 只做善后：等 MERGED、把以该分支为 base 的 PR 改到 main、带租约删分支；任何一步失败只进 `attention.md`，不影响 main。
- 推送本身限时 120 秒（`alarm`），并且持有队列锁（见下）。

`main` 的仓库设置：没有分支保护，直接推送可行（2026-12-10 查过 `branches/main` 与 rulesets）。

### 二、唯一的状态是一份追加式日志 `journal.txt`

- 每一步**之前**先追加一行，写失败就停（`stop`）。行尾是 ` .`，没有它的行是崩溃截断的半行，重放时忽略；启动时补一个换行，让半行不和下一行粘在一起。
- 每轮开始从头重放（awk，约 40 行），得到：待查列表、停放列表、没做完的那一次 take、哪些 PR head 和 main tree 已经"没结果"过一次、当前 main tree 的结论。重启、被杀、崩溃后的下一轮就是普通的一轮，没有单独的恢复代码。
- 条目：

| 条目 | 含义 |
|---|---|
| `add src=<inbox 文件> <pr>:<mode>...` | 从 `queue.txt` 导入的行（mode：plain、solo、own、drop、main） |
| `take <id> <pr>:<mode>...` | 这些行离开待查列表，开始检查 |
| `result <id> pass <T> <B> <members> <key> <phases>` / `result <id> fail\|none <code>` | 检查的结论 |
| `push <id> <C> <B>` | 即将推送 |
| `landed <id> yes\|no` | 推送是否到了 origin（只由 git 判断） |
| `done <id> [merged=…] [front=…] [park=…] [nores=…]` | 这次 take 的全部去向，一行写完 |
| `accept <tree>` / `mainfail <tree>` | 检查对某个 main tree 的结论 |
| `drop <pr> <原因>` | PR 已关闭或已合并，移出列表 |

- **没写 `done` 的 take**：有 `push` 没 `landed` 时，问 origin `C` 是不是 main 的祖先（fetch 失败就等，不当作"否"）；到了就 `accept`、善后、`done merged=…`；没到，或者根本没推，就把成员原样放回队首。
- **`queue.txt` 只由 agent 追加**：队列先 `mv` 成 `inbox-<时间>-<pid>.txt`，等 1 秒，再读、写 `add src=…`、删文件。之后追加的行落进新的 `queue.txt`。日志里有 `src=` 的 inbox 文件只删不再导入。想撤掉一个 PR，追加 `<pr> drop`；队列状态的只读视图写在 `queue-view.txt`。
- **main 的结论按 tree 记**：每轮先 fetch（失败就等）。当前 main tree 没有 `accept`，先检查 main；有 `mainfail`，停止合并，直到 main 变成另一个 tree（修复合并进来），或有人追加一行 `main` 要求重查。推送后 `accept` 推上去的 tree，所以队列自己推的 main 不用再查；人手合并后的 main 会先被查一次。
- **单实例**：启动时在 fd 9 上 `flock`（perl，macOS 没有 `flock` 命令），失败就退出 75。子进程继承 fd 9；会长时间存活的（检查、sleep、check.py 预热、快照）显式关闭它，`merge.sh push` 不关。所以队列被 SIGKILL 后还活着的推送仍持有锁，它结束前新队列启动不了。

其余行为沿用安装版：批次最多 5 个 plain 行；`solo`、`own`、草稿或 needs-review 的 PR 单独查；失败的批次成员各自单独重查；单独失败且与 main 冲突时走 `catch-up.sh`；检查期间用 `checkpy-prefixes.sh` 预热账本；合并后刷新编译输入快照。

### 14 条问题的去向

| # | 问题 | 怎么关掉 |
|---|---|---|
| 1 | 合并后 `gh pr view --json state` 失败，合并了的 PR 被当成没合并 | 合并与否只由 git 判断（`C` 是否在 origin 的 main 上）；fetch 失败就是"不知道"，等。GitHub 状态只用于善后，查不到只发 attention |
| 2 | `merge-h2.sh` 在队列被 SIGKILL 后继续合并，下一个队列同时开始 | 唯一会改 main 的子进程（推送）持有队列锁，新队列在它结束前起不来；推送限时 120 秒；租约保证它只能落在检查过的 base 上 |
| 3 | `merging.txt` 写失败没检查 | 每一步之前先写日志，写失败就停，不走下一步 |
| 4 | `main-unchecked` 位置上是目录 | 没有这个文件了；日志路径不是普通文件就停 |
| 5 | 批次在任何记录之前就离开了 `queue.txt` | 行先通过 `add` 进日志，再由 `take` 取走；被杀后 `take` 没有 `done`，成员回到队首 |
| 6 | `run-check.sh main` 没打印 `PR main exit` 就退出，被当成失败 | 没有结果行、exit 4、网络错误都是"没结果"：放回队首；同一 head（或同一 main tree）第二次没结果才发 attention（PR 移出，main 记 `mainfail`） |
| 7 | 合并只信 PR head 上的 `local-unity-tests`，main 变了照样合并 | 不再读这个状态：合并的是按 `TESTED` 的 base 和 head 重建、tree 等于测过的 tree 的提交，租约钉住 base |
| 8 | 同文件捷径在选测试阶段之前，可能跳过当前 base 需要的重烘或 parity | 队列侧：只有带 `TESTED` 行的通过才能合并（旧脚本、`own` 用旧脚本的 PR 不能），阶段写进日志。**判断本身要改仓库**（见验收 R2），这里没关 |
| 9 | `queue.txt` 去重和改写丢行；`gh pr view` 失败时停放的 PR 被丢掉 | 队列从不改写 `queue.txt`（移开再读）；停放状态在日志里，只在 GitHub 明确回答 MERGED/CLOSED 时移出，没回答就继续停放 |
| 10 | 批次部分合并，main 停在没测过的 tree 上 | 一次推送整批，要么全到要么不动；有成员停放、等不到仓库检查、head 变了，整批都不推，其余成员回队首重查 |
| 11 | `front()` 在队列只剩这一行时丢掉 PR | 没有 `front()`；回队首是 `done … front=…` 一行 |
| 12 | 队列在合并中途被杀，不留痕迹 | `push` 先写日志；重放时由 git 判断到没到，再写 `landed` |
| 13 | main 失败时不停止合并 | main tree 没有 `accept` 就先查 main；`mainfail` 期间不合并，直到 main 变成别的 tree 或有人追加 `main` |
| 14 | main 的通过被算到它没测过的提交上 | 结论按检查报告的 tree 记，不按"现在的 main"记；查的过程中 main 变了，新 tree 没有结论，再查一次 |

### 草稿与测试

`~/rs-logs/queue-hardening/v2/`（没有安装）：

- `queue.sh` 275 行、`merge.sh` 95 行，合计 370 行；安装版是 323 + 173 行，上一版草稿 449 + 173 行。
- `run-check.sh.patch`：转出 `TESTED` 行。
- `tests/`：在 `~/rs-logs/queue-tests/` 的桩上扩展。
  - gh 桩：PR 的 head 到了 main 就是 MERGED，`pr list`/`pr edit`，查询失败的开关，分支删除后仍报 head。
  - 检查桩：像 `local-unity-check.sh` 一样合并并打印 `TESTED`。
  - 一个慢推送的 git 包装。
  - 每个场景结束都核对不变量：origin 上 main 的 reflog 里，除了人手提交，每个值的 tree 都在检查通过的列表里。
  - `scenarios.sh` 有 15 个场景（基本流程加上面每条一个）。

## Alternatives considered

- **保留逐个 `gh pr merge`，每次合并后核对 main 的 tree 等于预期** — 这是任务给的方向，最强的理由是合并提交仍由 GitHub 生成，`delete_branch_on_merge` 和堆叠 PR 改 base 都是 GitHub 自己做。否掉：中间的 tree（`B+1`、`B+1+2`）照样没测过，中途停下仍要"事后检查 main"，第 10、12、13 条的状态又回来了；GitHub 还可能在中途拒绝（可合并性 UNKNOWN、"cannot be cleanly created"）。核对 tree 只能事后发现，推送的租约能事前拒绝。
- **在上一版草稿（`queue-hardening/queue.sh.draft`）上继续补** — 它已覆盖 11 个场景。否掉：第 1–6 条正是在它上面找到的，每条都要再加状态；README 里说"每轮审查都找到新洞"，原因是状态分散，补丁不改变这一点。
- **每次合并后都检查 main** — 最简单的保证。否掉：每批多一次完整检查（7–13 分钟），吞吐减半；而且检查前 main 已经是没测过的 tree。
- **日志用 SQLite 或 Python 重写队列** — 结构更清楚。否掉：队列和周边脚本都是 bash，维护者和其他 agent 都按 bash 改；awk 重放 40 行足够，没有并发写者（单实例锁）。
- **`queue.txt` 用游标（已读字节数）而不是移开再读** — 没有竞争窗口。否掉：人和 agent 会手改 `queue.txt`，游标一改就错位；移开再读只有一个 1 秒的窗口（一个 `echo >>` 在 open 和 write 之间停顿超过 1 秒），可以接受。

## Acceptance criteria

安装 v2 之前，仓库要先合入这些（单独的 PR，由另一个提供商的模型审查）：

- **R1** `local-unity-check.sh` 在每一种通过时都打印 `TESTED` 行：完整检查、`main`、同文件捷径（tree 和记录里的阶段）、不改 Unity 文件的跳过（`phases=none`）、`--shortcut-only` 的通过。成员只列进了被测 tree 的那些，带被测 head。
- **R2**（第 8 条）`passed-trees.txt` 记录阶段；先选阶段再查捷径；只有记录的阶段包含这次要的阶段才用捷径；整批的 tree 也查捷径（否则推送被拒、成员回队首后，同一批要完整重跑）。
- **R3**（可选）准备阶段的失败（拿不到锁、重置 Editor、gh、fetch）用单独的退出码，不再只靠队列识别"没有结果行"。
- `CLAUDE.md` 的 "Never push to main" 加一句：合并队列推送检查过的合并是唯一例外。
- 安装后的第一个批次看 `journal.txt`、`queue.log` 和 GitHub 上 PR 的 MERGED 标记；`.git-blame-ignore-revs` 的冲突改由 `catch-up.sh` 解决（`merge-h2.sh` 里的那段搬过去）。

## Risks

- **GitHub 的善后变了。** 合并提交由本机生成（作者是维护者，不是 GitHub），`delete_branch_on_merge` 不再触发，改由 `merge.sh after` 删分支、给堆叠 PR 改 base。这一步失败时，main 是对的，但 PR 可能暂时还是 OPEN、分支还在、堆叠 PR 还指着旧分支（进 attention）。
- **停下来的情况更多。** 日志写不进、日志行读不懂、重建的 tree 和测过的不一样、main 检查失败，都会停到有人处理为止。按"可用性其次"这是有意的。
- **队列不再读 `local-unity-tests` 状态**，手动跑的检查（不经队列）不能让队列合并；需要时把 PR 排进队列，捷径会让它很快通过（R2 之后）。
- **一个批次只要有一个成员没准备好就整批不推**，其余成员要重查。R2 之前这是一次完整检查；草稿用 20 分钟的等待（仓库检查跑完）减少这种情况。
- **还没解决的**：第 8 条的仓库部分（R2）；人手直接推 main 或在 GitHub 网页上合并，队列只能事后查 main，挡不住；`inbox` 的 1 秒窗口；`own` 检查用的是 PR 自己的脚本，旧脚本没有 `TESTED` 行，这类 PR 要人手合并。
- 相关笔记：[推测合并列车](../../rejected/process/2026-12-10-speculative-merge-train.md)（被否的方案，其中"一批通过只证明最终 tree""先删行后登记"两条在这里由一次推送和先写日志解决）；[并行测试组](../../implemented/process/2026-12-10-parallel-test-groups.md)（检查内部，与本提案无关，可同时存在）；[本机批量检查](../../implemented/process/2026-12-04-local-unity-check-batch.md)（批次语义不变）。
