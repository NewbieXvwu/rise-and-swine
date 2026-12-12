# Agent Note: 合并队列只靠一份追加式日志，main 只通过一次推送移动到检查过的 tree

Status: proposed

## Problem

本机合并队列（`~/rs-logs/queue.sh`、`run-check.sh`、`merge-h2.sh`、`catch-up.sh`，仓库里的 `tools/ci/local-unity-check.sh`）要守住一件事：**main 上出现的每一个 tree，都是本机 Unity 检查通过过的 tree。** 现在守不住，`~/rs-logs/queue-hardening/README.md` 列了 14 条未解决的问题（其中 6 条来自 GPT-6.2-sol 对草稿的最后一轮检查）。

前几轮修法的共同点：每补一个洞就加一个状态文件和一条恢复路径（`main-unchecked`、`main-broken`、`merging.txt`、`stale-success.txt`、`editor-exits.txt`、`parked.txt`、`put_front`、`stop_queue`），草稿涨到 449 行，每轮审查仍能找出新的组合。根子有两个：

- **合并是逐个 PR 调 `gh pr merge`。** 一批 3 个 PR，main 依次经过 `B+1`、`B+1+2`、`B+1+2+3`，只有最后一个 tree 测过。中途任何一个被拒、被停放、队列被杀，main 就停在没人测过的 tree 上，于是要"事后检查 main"，于是要记"main 需要检查"，于是要处理这个记录本身写失败、被杀、是目录……
- **队列状态分散在多个可改写的文件里**，又和 agent 随手追加的 `queue.txt` 共用文件，`> tmp && mv` 改写会丢掉中间追加的行。

维护者是唯一用户：正确性（落到 main 的都检查过）优先，可用性其次，停下来叫人是可以接受的。

2026-12-11 的第二轮审查又找出 5 个 P2（相对 `$0` 的重启路径、`.git-blame-ignore-revs` 的 union 修复丢失、善后失败不进 attention、不存在的 PR 卡死队列、堆叠 PR 先检查后被停放）和 6 个 P3；这些都在草稿里修了，每个修复有一条场景。

## Proposal

两条规则，替换掉上面所有状态文件。

### 一、main 只通过一次推送移动，而且只移动到检查通过的 tree

- 每次 take，队列新建一个只属于它的结果文件，用环境变量 `LOCAL_UNITY_CHECK_RESULT` 传下去（经过 `run-check.sh`、`editor_lock.py` 原样继承，`run-check.sh` 不用改）。检查通过时把一行 `TESTED result=pass tree=<T> base=<B> key=<checks key> phases=<阶段> members=<pr>:<head>,...` 写进这个文件（先写临时文件再改名）：它测的 tree、合并到的 main 提交、进入这个 tree 的成员和它们被测的 head。队列不从共享日志或输出里找这一行：共享日志里可能是另一次运行留下的。
- 队列只认这一行，不看 GitHub 上的 `local-unity-tests` 状态。批次的通过还要满足：`B` 等于这一轮开始时读到的 main（检查开始前 main 被人动过，就不用这次通过，先查 main）；每个成员的 head 都是 take 时读到的那个。不满足时成员放回队首，不算一次"没结果"。
- 合并时 `merge.sh build` 在 `B` 上按顺序用 `git merge-tree` + `git commit-tree` 为每个成员造一个 GitHub 风格的合并提交（`Merge pull request #N from NewbieXvwu/<branch>`，正文是 PR 标题），要求最后一个提交的 tree **等于** `T`，不等就停下叫人。
- `tools/check.py`（经过 `checkpy-cache.sh` 账本）在这个提交上跑一次。检查进行时，队列已在后台对同一个 base 和 head 造出同一个提交并跑过 check.py，所以这里通常命中账本。
- 推送前最后一刻：再导入一次 `queue.txt`（有成员被 `drop` 就不推），再逐个读一遍成员的状态、base 和 head（有人关掉、改了 base 或推了新提交就不推，成员回队首重查）。GitHub 没有"PR head 未变才推 main"的原子操作，读和推之间还剩几秒的窗口：窗口里推的新提交不会进 main，PR 保持 OPEN，`after` 报 attention（`kept`）。
- `merge.sh push`：`git push origin <C>:refs/heads/main --force-with-lease=refs/heads/main:<B>`。服务器只在 main 仍是 `B` 时接受，所以 main 要么从 `B` 一步到 `C`（tree 就是 `T`），要么不动。没有部分合并，也没有"合并期间 main 变了"。
- GitHub 看到 PR 的 head 已在 main 上，就把 PR 标成 MERGED（命令行合并的标准做法）。`merge.sh after` 只做善后：等 MERGED、把以该分支为 base 的 PR 改到 main、带租约删分支；分支已经是人删掉的，就写"already gone"而不是假报 `kept`；删除被拒、改 base 失败，或 head 比推上去的提交多（读-推窗口里的 late commit），都只进 `attention.md`，不影响 main。
- 推送本身限时 120 秒（`alarm`），并且持有队列锁（见下）。推送的退出码写进日志（`pushed`）。被拒而 main 仍在 `B` 上，说明不是租约（是权限、钩子之类，会一直拒），队列停下，停止信息里写着人确认后关掉这次 take 的那一行命令；不停的话会每轮重查一次、再被拒一次。

`main` 的仓库设置：没有分支保护，直接推送可行（2026-12-10 查过 `branches/main` 与 rulesets）。

### 二、唯一的状态是一份追加式日志 `journal.txt`

- 每一步**之前**先追加一行，写失败就停（`stop`）。行尾是 ` .`，没有它的行是崩溃截断的半行，重放时忽略；启动时补一个换行，让半行不和下一行粘在一起。
- 每轮开始从头重放（awk，约 40 行），得到：待查列表、停放列表、没做完的那一次 take、哪些 PR head 和 main tree 已经"没结果"过一次、当前 main tree 的结论。重启、被杀、崩溃后的下一轮就是普通的一轮，没有单独的恢复代码。
- 条目：

| 条目 | 含义 |
|---|---|
| `add src=<inbox 文件> bytes=<N> <pr>:<mode>...` | 从 `queue.txt` 导入的行（mode：plain、solo、own、drop、main），导入到该文件的第 N 字节 |
| `take <id> <pr>:<mode>...` | 这些行离开待查列表，开始检查 |
| `defer <pr>:<mode> after=<base 的 PR 号或 ->` | 堆叠 PR 等它的 base；重放时把它放回 base 那一行后面（base 不在列表时放到队尾），并记下等了几轮 |
| `result <id> pass <T> <B> <members> <key> <phases>` / `result <id> fail\|none <code>` | 检查的结论 |
| `push <id> <C> <B>` | 即将推送 |
| `pushed <id> <退出码>` | 推送命令的结果（到没到 main 仍由 `landed` 判断） |
| `landed <id> yes\|no` | 推送是否到了 origin（只由 git 判断） |
| `done <id> [merged=…] [front=…] [back=…] [park=…] [nores=…]` | 这次 take 的全部去向，一行写完 |
| `accept <tree>` / `mainfail <tree>` | 检查对某个 main tree 的结论 |
| `drop <pr> <原因>` | PR 已关闭或已合并，移出列表 |

- **没写 `done` 的 take**：有 `push` 没 `landed` 时，问 origin `C` 是不是 main 的祖先（fetch 失败就等，不当作"否"）；到了就 `accept`、善后、`done merged=…`；没到，或者根本没推，就把成员原样放回队首。
- **`queue.txt` 只由 agent 追加**：队列先 `mv` 成 `inbox-<时间>-<pid>-<n>.txt`（`n` 是同一秒、同一进程内的计数器，名字已存在就加一），等 1 秒，再读完整的行，写 `add src=… bytes=…`。之后追加的行落进新的 `queue.txt`。inbox 文件保留到 10 分钟没有再变长为止：一个在改名前打开、改名后才写的追加会落进 inbox 文件，下一轮按 `bytes=` 导入多出来的部分。只认完整的 `add` 行（以 ` .` 结尾），崩溃截断的那行不算导入过。想撤掉一个 PR，追加 `<pr> drop`；队列状态的只读视图写在 `queue-view.txt`。
- **take 期间的 drop 算数**：重放时，take 打开期间 drop 掉的成员不会被这次 take 的 `front=`/`back=` 放回去，推送前看到 drop 也不推。
- **main 的结论按 tree 记**：每轮先用明确的 refspec（`+refs/heads/main:refs/remotes/origin/main`）fetch，失败就等；origin 上没有 main 时也是失败，不会留着旧的 `origin/main`，`landed` 同理。当前 main tree 没有 `accept`，先检查 main；有 `mainfail`，停止合并，直到 main 变成另一个 tree（修复合并进来），或有人追加一行 `main` 要求重查。查 main 没结果（断网、Editor 起不来）不算失败：只重试，第二次起发 attention、放慢重试，从不写 `mainfail`。推送后 `accept` 推上去的 tree，所以队列自己推的 main 不用再查；人手合并后的 main 会先被查一次。
- **单实例**：启动时在 fd 9 上 `flock`（perl，macOS 没有 `flock` 命令），失败就退出 75。子进程继承 fd 9；会长时间存活的（检查、sleep、check.py 预热、快照）显式关闭它，`merge.sh push` 不关。所以队列被 SIGKILL 后还活着的推送仍持有锁，它结束前新队列启动不了。

仓库检查还没跑完的成员等最多 20 分钟，之后放到队尾（`back=`），不挡住后面的 PR；同批其余成员放回队首。善后只说做到的事：删分支被拒就写"kept"；PR 来自别的仓库（`isCrossRepository`）就不改 base、不删分支。

其余行为沿用安装版：批次最多 5 个 plain 行；`solo`、`own`、草稿或 needs-review 的 PR 单独查；失败的批次成员各自单独重查；单独失败且与 main 冲突时走 `catch-up.sh`；合并后刷新编译输入快照。`checkpy-prefixes.sh` 不再用：它按逐个合并的 tree 预热，和一次推送的 tree 对不上。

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
| 8 | 同文件捷径在选测试阶段之前，可能跳过当前 base 需要的重烘或 parity | 队列侧：只有带 `TESTED` 行的通过才能合并（旧脚本、`own` 用旧脚本的 PR 不能），阶段写进日志。判断本身已由仓库侧改掉（R2）：先选阶段再查捷径，记录不含所需阶段的 tree 不再走捷径 |
| 9 | `queue.txt` 去重和改写丢行；`gh pr view` 失败时停放的 PR 被丢掉 | 队列从不改写 `queue.txt`（移开再读）；停放状态在日志里，只在 GitHub 明确回答 MERGED/CLOSED 时移出，没回答就继续停放 |
| 10 | 批次部分合并，main 停在没测过的 tree 上 | 一次推送整批，要么全到要么不动；有成员停放、等不到仓库检查、head 变了，整批都不推，其余成员回队首重查 |
| 11 | `front()` 在队列只剩这一行时丢掉 PR | 没有 `front()`；回队首是 `done … front=…` 一行 |
| 12 | 队列在合并中途被杀，不留痕迹 | `push` 先写日志；重放时由 git 判断到没到，再写 `landed` |
| 13 | main 失败时不停止合并 | main tree 没有 `accept` 就先查 main；`mainfail` 期间不合并，直到 main 变成别的 tree 或有人追加 `main` |
| 14 | main 的通过被算到它没测过的提交上 | 结论按检查报告的 tree 记，不按"现在的 main"记；查的过程中 main 变了，新 tree 没有结论，再查一次 |

### GPT-6.2-sol 对第一版草稿的审查（2026-12-10）

结论是保留"一次推送 + tree 比较"，但第一版不能装。逐条：

| 发现 | 处理 | 场景 |
|---|---|---|
| P1 `TESTED` 行按字节偏移从共享日志里读，没打印它的那次运行会拿到别人的行 | 每次 take 一个结果文件（`LOCAL_UNITY_CHECK_RESULT`），只读它；核对成员和 head | `r1_result_per_take` |
| P1 `ready` 之后（check.py 期间）PR 被推了新提交，旧提交仍被推上 main | 推送前最后一刻逐个重读状态、base 和 head；剩下的几秒窗口接受（见上） | `r2_head_moves_before_push` |
| P2 检查读 main 之前 main 变了，结果被推到没查过的新 base 上 | base 必须等于这一轮读到的 main，否则不用 | `r3_base_moved_before_check` |
| P1 截断的 `add` 行被当成已导入，inbox 被删 | 只认完整的行 | `r4_torn_add` |
| P1 改名前打开、删文件后才写的追加丢失 | inbox 按字节数增量导入，10 分钟不变长才删；更晚的写接受丢失 | `r5_late_append` |
| P1 重放没做完的 take，把已经 drop 的 PR 又放回队首 | take 期间的 drop 取消这次的放回；推送前看到 drop 不推 | `r6_drop_during_take` |
| P2 main 两次没结果就写 `mainfail`，网络恢复后仍卡住 | 没结果从不写 `mainfail` | `r7_main_no_result` |
| P2 推送一直被拒时静默循环 | 被拒且 main 没动就停下，给出关掉 take 的命令 | `r8_push_refused` |
| P2 队首一个仓库检查 PENDING 的 solo 挡住后面的 PR | 等不到就放队尾 | `r9_waiting_to_back` |
| P2 普通 fetch 在 origin 删了 main 后留着旧 `origin/main`，`landed` 说 yes | 明确 refspec，取不到就是"不知道" | `r10_main_deleted` |
| P2 善后按短分支名改 base、删分支，不看仓库；删除被拒仍报"merged, retargeted" | 只对本仓库的 PR 做；按实际结果报告 | `r11_after_care` |
| P3 合并提交的信息和作者；check.py 预热对不上 | 正文加 PR 标题；作者是维护者（接受，见风险）；预热改成在要推的那个提交上跑 check.py | `r11_after_care` |
| R1：检查脚本没有把每次通过写成 `TESTED` 结果文件 | 写进验收条件 R1（`main` 入口已经在 main 上，不需要补） | — |

### 第二轮审查（2026-12-11）

结论：设计保留，草稿修 5 个 P2 和 6 个 P3；每个修复有一条场景，37 个全过。

| 发现 | 处理 | 场景 |
|---|---|---|
| P2-1 `queue.sh` 在 `cd` 后用 `exec "$0"`；从 `~/rs-logs` 相对启动时，重启会去 checkout 找 `./queue.sh` | 启动时先算 `self=$(cd -P "$(dirname "$0")" && pwd)/$(basename "$0")`，所有重启 `exec "$self"` | `p2_1_relative_self` |
| P2-2 `.git-blame-ignore-revs` 的 union 修复随 `merge-h2.sh` 退役而丢失 | 按安装清单把 `merge-h2.sh:31-54` 的 union 逻辑搬进 v2 的 `catch-up.sh`：只有这个文件冲突时两边都留，再照常跑 check.py、推送 | `p2_2_blame_union` |
| P2-3 `after` 打印 `kept`/改 base 失败，但队列只对 `not MERGED` 发 attention | 每个 `kept`、改 base 失败和 head 比推上去的多都发 attention；分支已经不在时不算 `kept` | `p2_3_after_care_attention` |
| P2-4 不存在的 PR 号（404）让队列永远等 GitHub | `info` 区分 404（终局，drop + attention）和网络失败（等）；停放列表里的 404 也一样 | `p2_4_missing_pr` |
| P2-5 堆叠 PR 在检查后才被 `ready` 停放，白跑一次完整检查 | 检查前先看 base：base 是另一个开着的 PR 且不在本批，就 `defer` 到 base 那一行后面；等满 `QUEUE_DEFER_ROUNDS`（默认 3）轮，或 base 已关闭/没有 PR 时，发 attention | `p2_5_stacked` |
| P3 非 OPEN 的 PR 被 drop 时没有 `queue.log` 行 | 每条 drop 都 `say` 一行 | `p3_drop_logged` |
| P3 `ready` 发现成员已关闭时只从队列消失 | `jw drop` + `say` | `p3_ready_closed` |
| P3 推送前只重读 head，不重读 state 和 base | 推送前逐成员重读 state、base、head；关闭、改了 base、换了 head 都不推 | `p3_reread_before_push` |
| P3 inbox 名只有秒和 PID，`exec` 后 PID 不变，同一秒的两次导入会覆盖 | 名字加计数器 `inbox-<秒>-<pid>-<n>.txt`，存在就加一 | `p3_inbox_unique` |
| P3 `after` 在分支已经被人删掉时假报 `kept` | `ls-remote` 明确没有这个分支时写"already gone" | `p3_after_gone` |
| P3 `queue-view.txt` 看不到停放中的 PR | 视图在 pending 后加一行 `parked: …` | `p3_queue_view_parked` |

### 2026-12-12 #595 审查的跟进

- 全体成员都不改 Unity 读的文件、但互相冲突时，仍然不跑 Unity：能合进内存那棵树的人按跳过发成功，冲突的人用 `merge_conflicts_with` 报 "run alone"；只和 main 冲突的人记失败。不是冲突的合并失败仍退回完整检查，因为这时 tree 并不知道。
- 锁内 `fetch origin/main` 失败不再是"exit 1 且没有状态"：单个 PR 在它的 head 上发失败状态并写明原因，批次 exit 2 并打印 `BATCH FAILED, run alone`（和钉住 base 之前一样）。
- 测试的 main-moves 钩子按 argv 认 fetch 的目标（`-q` 和 `--quiet` 两种拼写都算），并断言它真的移动了 main；另加一个 PR 模式用例，确认 main 在检查中途移动时 `TESTED` 的 `base` 仍是先读到的那个提交。

### 2026-12-12 #597 审查的跟进

- 跳过路径不再按每个成员自己的 diff 选阶段：先把真正会进入测试 tree 的成员在内存里合并，再用这棵树相对钉住的 base 的 diff（`git diff --name-only --no-renames`）交给 `affected.py` 选阶段。main 把 `docs/x.cs` 改名进 `Assets/` 后，另一个成员对旧路径的修改会在合并树里落到 `Assets/x.cs`；只看成员 diff 会得到 `phases=none` 并跳过 Unity。任何一个文件 Unity 读、或 diff 读不出来，都退回完整检查。
- 失去 Editor 锁后不再把发不出去的状态当成成功：`status` 直接失败退出，写 `TESTED` 前再查一次锁，所以不会留下没有真实状态的通过行。
- 冲突成员的状态被 GitHub 拒绝时立即失败：不再给其余成员发成功、也不写只含其余成员的 `TESTED` 行。

### 草稿与测试

`~/rs-logs/queue-hardening/v2/`（没有安装）：

- `queue.sh` 440 行、`merge.sh` 132 行、`catch-up.sh` 93 行；安装版是 323 + 173 行，上一版草稿 449 + 173 行。`catch-up.sh` 是安装版加上 `.git-blame-ignore-revs` 的 union 修复和测试用的路径覆盖，它是 v2 安装的一部分。
- `tests/`：在 `~/rs-logs/queue-tests/` 的桩上扩展。
  - gh 桩：PR 的 head 到了 main 就是 MERGED，`pr list`/`pr edit`，查询失败的开关，分支删除后仍报 head。
  - 检查桩：像 `local-unity-check.sh` 一样合并并打印 `TESTED`。
  - 一个慢推送的 git 包装。
  - 每个场景结束都核对不变量：origin 上 main 的 reflog 里，除了人手提交，每个值的 tree 都在检查通过的列表里。
  - `scenarios.sh` 有 37 个场景：基本流程、上面 14 条各一个、GPT 审查的 11 条各一个、第二轮审查的 5 个 P2 和 6 个 P3 各一个。

## Alternatives considered

- **保留逐个 `gh pr merge`，每次合并后核对 main 的 tree 等于预期** — 这是任务给的方向，最强的理由是合并提交仍由 GitHub 生成，`delete_branch_on_merge` 和堆叠 PR 改 base 都是 GitHub 自己做。否掉：中间的 tree（`B+1`、`B+1+2`）照样没测过，中途停下仍要"事后检查 main"，第 10、12、13 条的状态又回来了；GitHub 还可能在中途拒绝（可合并性 UNKNOWN、"cannot be cleanly created"）。核对 tree 只能事后发现，推送的租约能事前拒绝。
- **在上一版草稿（`queue-hardening/queue.sh.draft`）上继续补** — 它已覆盖 11 个场景。否掉：第 1–6 条正是在它上面找到的，每条都要再加状态；README 里说"每轮审查都找到新洞"，原因是状态分散，补丁不改变这一点。
- **每次合并后都检查 main** — 最简单的保证。否掉：每批多一次完整检查（7–13 分钟），吞吐减半；而且检查前 main 已经是没测过的 tree。
- **日志用 SQLite 或 Python 重写队列** — 结构更清楚。否掉：队列和周边脚本都是 bash，维护者和其他 agent 都按 bash 改；awk 重放 40 行足够，没有并发写者（单实例锁）。
- **`queue.txt` 用游标（已读字节数）而不是移开再读** — 没有竞争窗口。否掉：人和 agent 会手改 `queue.txt`，游标一改就错位。移开再读之后，inbox 文件本身按字节数增量导入（等于在每个 inbox 文件上用游标，而这些文件没人手改），改名前打开、改名后才写的追加也不会丢。

## Acceptance criteria

安装 v2 之前，仓库要先合入这些（单独的 PR，由另一个提供商的模型审查）：

- **R1（已完成）** 每种通过都把一行 `TESTED result=pass tree=<T> base=<B> key=… phases=… members=<pr>:<head>,…` 追加进 `LOCAL_UNITY_CHECK_RESULT` 指向的文件：完整检查、`main`、同文件捷径（tree 和记录里的阶段）、不改 Unity 文件的跳过（`phases=none`）、`--shortcut-only` 的通过；`--part` 与失败不写。状态都发成功之后才写这一行：v2 只在 exit 0 时读它，`gh` 失败不能留下"有通过行但 exit 1"的组合。实现在 `tools/ci/local-unity-check.sh`（`local-unity-check-result.sh`）。
- **R2（已完成）** `passed-trees.txt` 记录每次通过覆盖的阶段；先按改动选阶段再查捷径，记录的阶段不含所需阶段（旧记录没有阶段字段，只算覆盖完整检查的阶段）就不走捷径；整批的 tree 也查捷径。
- **R3**（可选）准备阶段的失败（拿不到锁、重置 Editor、gh、fetch）用单独的退出码，不再只靠队列识别"没有结果行"。
- 安装时还要等旧的 `merge-h2.sh` 子进程结束（它可能还在合并，会和 v2 的推送撞上）。
- `CLAUDE.md` 的 "Never push to main" 在安装时加一句收窄的例外：只允许 `~/rs-logs/merge.sh push`，只允许推一个批次，且这个批次的 `TESTED` tree 已有检查通过，并且推送在队列的锁下进行。
- 安装后的第一个批次看 `journal.txt`、`queue.log` 和 GitHub 上 PR 的 MERGED 标记；`.git-blame-ignore-revs` 的冲突改由 `catch-up.sh` 解决（`merge-h2.sh` 里的那段搬过去）。

## Risks

- **GitHub 的善后变了。** 合并提交由本机生成（作者是维护者，不是 GitHub），`delete_branch_on_merge` 不再触发，改由 `merge.sh after` 删分支、给堆叠 PR 改 base。这一步失败时，main 是对的，但 PR 可能暂时还是 OPEN、分支还在、堆叠 PR 还指着旧分支（进 attention）。
- **停下来的情况更多。** 日志写不进、日志行读不懂、重建的 tree 和测过的不一样、main 检查失败，都会停到有人处理为止。按"可用性其次"这是有意的。
- **合并提交的作者是维护者**（本机 git 配置），不是 GitHub；提交者也是。接受：唯一用户，历史里看得出是队列合并的。
- **队列不再读 `local-unity-tests` 状态**，手动跑的检查（不经队列）不能让队列合并；需要时把 PR 排进队列，捷径会让它很快通过（R2 已做）。
- **一个批次只要有一个成员没准备好就整批不推**，其余成员要重查。R2 之前这是一次完整检查；草稿用 20 分钟的等待（仓库检查跑完）减少这种情况。
- **还没解决的**：人手直接推 main 或在 GitHub 网页上合并，队列只能事后查 main，挡不住；读 head 和推送之间几秒的窗口；比 inbox 保留时间（10 分钟）还晚的追加；`own` 检查用的是 PR 自己的脚本，旧脚本没有 `TESTED` 行，这类 PR 要人手合并。
- 相关笔记：[推测合并列车](../../rejected/process/2026-12-10-speculative-merge-train.md)（被否的方案，其中"一批通过只证明最终 tree""先删行后登记"两条在这里由一次推送和先写日志解决）；[并行测试组](../../implemented/process/2026-12-10-parallel-test-groups.md)（检查内部，与本提案无关，可同时存在）；[本机批量检查](../../implemented/process/2026-12-04-local-unity-check-batch.md)（批次语义不变）。
