# Agent Note: 本机 Unity 检查提速：新 Editor、先快后慢、parity 覆盖的回放、已通过的 tree

Status: implemented

## Problem

本机合并队列是整个项目的瓶颈：12-06 晚上排着约 12 个 PR，一次本机 Unity 检查 25–104 分钟（[批量模式](2026-12-04-local-unity-check-batch.md)那时约 10 分钟）。从 `~/rs-logs/` 最近 60 次运行、集成 Editor 日志和 12-06 23:45 那一批（#317 #320，59 分钟）逐请求抓到的测试状态看，时间花在四处：

1. **domain reload 越来越慢。** 同一个 Editor 里每一百次 reload 的总耗时：1.7、3.1、6.4、13.3、25.1 分钟（12-06 20:23 起的 Editor）；前一个 Editor（7.3 小时）最后 134 次用了 71 分钟。一次检查约 125 次 reload（严格回放每 20 关进出一次 Play 模式，全量 parity 是它的两倍，再加 Play Mode 测试和冒烟），`run-check.sh` 6 小时才重启一次，所以第四、五次检查有一半时间在 reload。这也是同样内容的检查有时 24 分钟、有时 104 分钟的主要原因。
2. **parity 检查和 Edit Mode 里的回放重复。** 23:45 那一批 Edit Mode 一次请求跑了 1702 秒：`Strict` 585、`SimHostInvariance` 445、`BakedPilotLevelsMatchBytes` 251、`WorldTextLayoutTests.TextMeshMatchesTheLayoutModel` 122、`FilteredStrictMatchesBaseline` 93 秒，其余 180 多个测试合计约 4 分钟。全量 parity（`BakedLevelsMatchBytes`，1280 秒）选中的 PR 占最近运行的大多数（H2/H3 改名改的脚本都在 `level-bake-inputs.txt` 里），而它已经包含 `Strict` 和试点 parity 断言的全部内容。
3. **失败得太晚。** 一个 0.003 秒就失败的单元测试（12-06 的 `LightPoolOrderTests`、`RegistryTests`、`ModLoaderTests`）要等整个 Edit Mode 请求跑完 28 分钟才报出来。最近 60 次里失败的 8 次合计约 140 分钟。
4. **同样的 tree 测两遍。** 状态挂在 head 提交上。PR 通过后分支合进 main（`catch-up.sh`，或作者自己合），新 head 的文件和已经测过的合并结果一模一样，却要从头再测一次（#324：23:44 通过，之后合进 main 的提交 1e15e9d4 就没有状态了）。按 GitHub 上 PR #230–#325 的全部 `local-unity-tests` 状态重放历史，12-04 到 12-06 有 14 次运行（单独运行 5 次成功，共 82 分钟，外加 9 个批量成员）测的是之前已经通过的 tree，其中 12-06 00:26 那一批两个成员都命中，整批本可以不跑。

## Decision

2026-12-10 起，全量重烘和 parity 两个阶段、`affected.py unity-inputs-key` 和 `passed-level-inputs.txt` 账本随 I3 第 (d) 步删除（[删掉二进制关卡路径](../architecture/2026-12-10-delete-binary-level-path.md)）；按合并树复用整次检查的账本 `passed-trees.txt` 照旧。

四处各改一项，都在 `tools/ci/` 里，对 Unity 测的内容不减一项。

**一次检查前换一个新 Editor。** `tools/ci/editor_reset.py --fresh-after-reloads N`：Editor 闲下来之后，如果它的日志（`RS_EDITOR_LOG`，每次启动都会轮转）里 `Domain Reload Profiling:` 的行数达到 N，就先 `EditorApplication.Exit(0)` 请它退出，`RS_EDITOR_QUIT_WAIT`（120 秒）内没退再 TERM/KILL，然后照常启动新的。`local-unity-check.sh` 在需要 Unity 时用 N=100 调它，所以每次完整检查之后的下一次检查都用新 Editor。新 Editor 在已有 Library 上 4 秒加载完，加上退出和首次编译，不到一分钟。

**测试先快后慢，parity 运行时不再跑它已覆盖的回放。** 新增 `tools/ci/unity_test_plan.py`：读 `unity command test list --mode editor` 的输出，把 Edit Mode 测试按 category 拆成几次请求。流水线的过滤器只接受一个值（名字或程序集的子串，或者一个精确匹配的 category），没有排除；Unity 把没写 `[Category]` 的测试放进 `Uncategorized`，所以一次 `Category Uncategorized` 请求就是全部快测试。`PhysicsReplayTests.cs` 给慢回放标两个 category：`PhysicsReplay`（`FilteredStrictMatchesBaseline`、两个暗关测试、`SimHostInvariance`）和 `PhysicsReplayCoveredByParity`（`Strict`、`BakedPilotLevelsMatchBytes`）。检查的顺序：

1. 快的 Edit Mode 测试（`Uncategorized`，约 4 分钟）；没人认识的 category 紧跟其后；
2. Play Mode 测试，每个程序集一次请求，和以前一样；
3. 全量重烘（选中时）；
4. `PhysicsReplay` 回放；
5. `PhysicsReplayCoveredByParity`：parity 不跑时才跑；
6. 全量 parity（选中时）；
7. 冒烟（启动画面 → 主菜单 → 1-1），和以前一样放在最后。

跳过的条件写死在 `unity_test_plan.py` 的 `COVERED_BY_PARITY` 里，只有这两个全名。别的测试被标上这个 category 也照样跑。每个非 `[Explicit]` 测试必须正好被一次请求选中（或者被跳过）；有测试同时属于两个已知 category 时，计划退回到不带过滤器的一次请求，跑全部，和改动前一样。列表读不出来、或者 tree 里还没有这些 category（本 PR 之前的分支）时，结果都是一次请求跑全部，而且不跳过任何测试。覆盖范围不只靠过滤规则推断：最后一次 Edit Mode 请求之后，`unity_test_plan.py --verify` 把各次请求实际跑过的测试名（`--detail full` 的全部结果）和计划对一遍，要求计划里的每个测试正好跑一次、没有计划外的测试，否则检查失败。流水线包更新、列表或过滤语义变了，检查会直接失败，不会悄悄少跑。12-10 起它还要求计划里的每个测试都是 `Passed`：原来一组测试只要结果非空、没有 Failed 就算过，全组都是 Skipped（`Assert.Ignore`、`Assume` 不再成立）也会贴成功（GPT-6.2-Astra 审 #502 时指出）。Play Mode 的核对用的是同一个函数。在本机检查里按设计就过不了的测试，写在 `unity_test_plan.py` 的 `ALLOWED_NOT_PASSED` 里，各自注明原因，而且只允许 Skipped 或 Inconclusive，不允许 Failed。目前只有一个：`AudioOutputTests.PlayOnAwakeStopsNativePlaybackAndKeepsItsTime`，因为检查关掉了 Unity 音频。机器上没有维护者存档时，检查用 `--allow-not-passed` 只放过这一次的存档轨迹测试。允许不通过的测试，在成功状态的摘要里写明名字和状态（`allowed not to pass: ...`），免得一次通过被读成每个测试都通过了。结果只带测试的全名，不带程序集，所以核对时按全名计数而不是看集合：两个程序集里同名的两个测试，要有两条结果（DeepSeek 审 #506 时指出）。

为什么 parity 能替代这两个测试：`BakedLevelsMatchBytes` 把 277 关的每个蓝图先从二进制数据回放一遍，每批一个 Play 会话，用同样的规范 `startTicks`，和同一份 `osxeditor-arm64.strict.json` 基线比 missing、哈希、步数和通过数，并要求基线里每一项都跑到。这正是 `Strict` 的 `Compare` 做的全部比较（`CompleteLevelSourceCheck` 与 `Compare`，`PhysicsReplay.cs`）。准备阶段的检查也相同：Unity 版本、步长、关卡集合与基线一致。它还从烘焙 prefab 再加载每一关（试点的六关也在内），要求场景快照、哈希和完整物理轨迹逐字节相同，这就是 `BakedPilotLevelsMatchBytes` 对试点关卡的全部断言。两者唯一的差别是 parity 在二进制那一侧多写了轨迹和场景快照。如果写快照改变了物理，parity 的二进制一侧会和基线对不上，检查失败，不会让本该失败的检查通过。另外，被过滤的会话能否复现全量结果，由每次都跑的 `FilteredStrictMatchesBaseline` 负责。还有一处依赖：本机没有严格基线文件时，parity 只录不比，`Strict` 会失败；这种情况下仍然要求基线文件、并让检查失败的，是始终运行的 `FilteredStrictMatchesBaseline`。这两条都写在 `COVERED_BY_PARITY` 的注释里，改这三个测试中任何一个时都要重新确认。

`unity-test-run.sh` 的前 10 次状态轮询间隔 1 秒（`UNITY_TEST_FAST_POLLS`、`UNITY_TEST_FAST_POLL_SECONDS`），不计入原来的上限。原来每次几秒钟的 Edit Mode 请求至少要等一个 10 秒轮询，实测每次请求有约 10 秒开销。状态改用 `--detail full` 读取，`$results/<mode>.json` 里有每个测试的时长，日志里每次请求多一行 `Timing:`，写明这次请求的耗时和最慢的三个测试。

**已经通过的 tree 不再测第二遍。** 相关代码是 `local-unity-check-worktree.sh` 的 `checks_key`、`record_passed_tree`、`passed_tree`、`head_passed`、`clean_merge_tree`，记录在集成 worktree 的 `Logs/local-unity-check/passed-trees.txt`（worktree 重置时不清 `Logs/`，文件只保留最新 500 行）。检查通过时只记真正从头跑到尾的那一个 tree，一行 `<tree> <checks key> <时间> phases=<阶段> <什么通过了>`：单个 PR 记它和 main 的合并，批量记整批的合并。批量里每个成员各自的前缀（A+B 一批中的 main+A）没有单独跑过，不记。之后检查一个 PR 时，在动 Editor 之前（和“PR 不改 Unity 读的文件”同一处）只看它和当前 `origin/main` 的合并：这个 tree 在同一个 checks key 下通过过，就贴 `Same files as a check that passed: ...`。PR 自己的 tree 不算：main 动过之后，它会在另一个 tree 上被测。单个 PR 命中就不再跑 Unity；批量里的成员命中后仍然合进这一批，后面的成员照样在它上面测（合并队列也是按这个顺序合并的），只是它自己的状态取自记录，这一批失败时它不必回去重跑。12-12 起（[合并队列日志笔记](../../proposed/process/2026-12-10-merge-queue-journal.md) R2）：每次通过把覆盖的阶段写进记录，需阶段的判断先于捷径，记录的阶段不含所需阶段就不算通过；整批与 main 合并后的 tree 也查记录，推送被拒、成员回队首后不必完整重跑。旧记录没有阶段字段，只算覆盖完整检查的阶段。checks key 是这些东西的哈希：检查脚本（`local-unity-check.sh`、它 source 的脚本、`unity_test_plan.py`、`staged_bundles.py`、`affected.py`、`editor_reset.py`、`unity_audio.py`）；正在跑的 Editor 的版本（从它的命令行读，Editor 是按启动时 worktree 里的 `ProjectVersion.txt` 起的，不是按被测的 tree）；macOS 版本（严格回放的哈希随平台变）；仓库外的维护者存档基线 `~/rs-save-baseline`（`RS_SAVE_BASELINE` 可改路径）是否存在，存在时还包括每个文件的内容。#321 会让一个测试读这份基线，它和本 PR 改的是 `local-unity-check.sh` 的同一段，哪个后合并，哪个就要把 `RS_SAVE_DIR` 的设置移进 `run_group` 的流程。tree 哈希相同就是全部文件相同，`ProjectVersion.txt` 也在其中。`LOCAL_UNITY_CHECK_FORCE=1` 时照常运行。

`affected.py` 把 `tools/ci/unity_test_plan.py` 加进 Unity 和 level-parity 都要跑的文件：它决定 parity 运行时少跑哪些测试。改它的 PR 和改其他检查脚本的 PR 一样，要用自己的脚本跑一次（队列里的 `<pr> own`）。

**不需要 Unity 的判断放在锁外（2026-12-08）。** 12-08 晚上 8 个进程同时等集成 Editor 的锁，只改文档、笔记或 `tools/` 的 PR 在合并队列里也要排到锁，因为 `run-check.sh` 把整个 `local-unity-check.sh` 包在 `editor_lock.py` 里，脚本拿到锁之后才发现不需要 Unity、立即贴成功。现在 `local-unity-check.sh --shortcut-only <pr>... [worktree]` 只做捷径的判断：不改 Unity 读的文件（`affected.py unity`）、与 main 合并后的 tree 已经通过（`head_passed`），以及整批与 main 合并后的 tree 已经通过。它不取锁（不在 `editor_lock.py` 下重新运行自己，贴状态也不要求持锁），不重置 Editor，不写工作区的文件，只 `git fetch`、`git diff`、`git merge-tree --write-tree` 和 `git commit-tree`（整批的 tree 在内存里合并）。通过时把一行 `TESTED` 写进 `LOCAL_UNITY_CHECK_RESULT`（合并队列日志笔记 R1）。它们不碰工作区的文件，但 `git fetch` 会移动共享的 `origin/main`，持锁的检查同时也在读它（agent 在自己检出里的 `git fetch` 一直如此）。持锁一方的 `worktree_reset` 原来先切到 `origin/main`、再确认 HEAD 等于 `origin/main`，两步之间被移动就报"not on origin/main"，检查以失败告终（#412 评审）；现在它先把 `origin/main` 解析成一个提交，切到这个提交，再和同一个提交比较。取 main 失败的 PR 不问"与 main 的合并已通过"：本地的 `origin/main` 可能是旧的，与它的合并通过过不说明与真正的 main 合并会通过（#412 评审），这时按需要 Unity 处理。什么都不剩时退出 0；还有 PR 要 Unity 时退出 10（`NEEDS_UNITY`），最后一行是 `needs Unity: <pr> ...`，按原顺序列出要在锁下运行的 PR。`run-check.sh`（不在仓库里）在取锁之前先调它，只把剩下的 PR 交给锁下的完整检查；"<pr> own" 的检查跳过这一步，因为 PR 自己的旧脚本可能还不认识这个参数（会被当成工作区路径，再在锁下重新运行）。
`run-check.sh` 把批量里剩下的唯一一个需要 Unity 的 PR 单独运行：检查脚本按单个 PR 处理它，失败时在它的 head 上贴 `failure`、日志最后一行是 `FAILED: …`（批量失败什么都不贴）。`run-check.sh` 仍然以 `BATCH exit …` 报给队列（通过时是 `PASSED batch: #<pr>`），队列的处理与批量相同。
同时改了批量里"已通过的成员"的规则（锁内外相同）：批量里只有一个成员与 main 的合并已经通过、其余成员都不改 Unity 读的文件时，不再为它跑 Unity，最后一行是 `PASSED batch: #<pr>`（队列按这一行认出它在通过的 tree 里）。原来这种批量会把它单独再跑一遍。两个或更多这样的成员仍然一起跑：它们各自与 main 的合并通过过，合在一起没有测过；有成员需要 Unity 时，已通过的成员照旧并进批量，让其他成员在它之上测。

## 相同关卡输入的重烘和 parity 不再重跑（12-09）

**测量。** 12-08 17:00 到 12-09 06:30 的本机检查日志（`~/rs-logs/local-check-*.log` 的 `Timing:` 行）：不带 parity 的检查 12–14 分钟（快 Edit Mode 测试 215–420 秒，其中 `WorldTextLayoutTests.TextMeshMatchesTheLayoutModel` 74–146 秒；Play Mode 约 200 秒；`PhysicsReplay` 95–155 秒；parity 覆盖的回放 146–177 秒）；带 parity 的检查 20–39 分钟（parity 591–1468 秒，重烘 82–147 秒）。12-09 夜里排队的大多是改了关卡输入脚本的 H2/H3 PR，7 次检查里有 parity。

**同样的关卡输入跑了两遍。** 用集成 worktree 的 `passed-trees.txt` 里每个通过的 tree 算出它的关卡输入（下面的 key）后，同一个 key 在一夜里反复出现：#397 单独跑（04:20，parity 592 秒、重烘 82 秒）的关卡输入和 03:19 已通过的 #394 #397 #401 那一批完全相同；#395 #372 #366 那一批（23:22，863 + 105 秒）和 21:53 已通过的 #378 #371 那一批相同。原因是 PR 在批量里通过后合并时冲突、catch-up 之后单独重跑，或者 main 只在关卡输入之外动过：整棵 tree 不同（已通过的 tree 那条捷径用不上），关卡输入却没变。只这两处就是约 27 分钟。

**决定。** `affected.py unity-inputs-key` 给出被测 tree（HEAD）里所有 Unity 会读的文件（`unity` 规则选中的，即除笔记、文档和大部分 `tools/` 以外的一切）的路径和内容的哈希。检查通过时，`passed-level-inputs.txt`（和 `passed-trees.txt` 在同一个 `Logs/` 目录，保留最新 500 行）记一行 `<Unity 输入 key> <checks key> <时间> <跑了哪几项> <什么通过了>`，只记真的跑了的那几项（`bake`、`parity`）。之后的检查即便按规则要跑重烘或 parity，只要同一个 checks key 下这组 Unity 输入已经通过了这一项，就不再跑，日志和状态写明沿用的是哪一次；parity 没跑时，它覆盖的 `Strict` 和试点 parity 照常在 Edit Mode 里跑，和任何不需要 parity 的检查一样。`LOCAL_UNITY_CHECK_FORCE=1` 不沿用任何记录，跑按规则选中的那几项；它不会额外加上 PR 的文件没选中的项。

**checks key 里的 Editor。** 原来从进程命令行里截 Hub 的版本目录名（`/Editor/<版本>/Unity.app`），而 `RS_UNITY_EDITOR` 可以是任意位置的 Editor，两个不同版本的自装 Editor 会得到同一个 key（GPT 审 #442 时用假 `ps` 复现）。现在找到打开集成 worktree 的那个 Editor 进程（不算资源导入进程）的可执行文件，记下它 `Info.plist` 里的 `CFBundleVersion`、`UnityBuildNumber` 和可执行文件的哈希（约 0.4 秒）；找不到这个进程时，key 里放一个每次都不同的值，这次检查什么也不沿用（已通过的 tree 那条捷径也一样）。

**为什么安全，以及为什么不用更窄的 key。** 第一版的 key 只覆盖 `level-bake` 和 `level-parity` 规则选中的文件，理由是这两条规则决定这两项什么时候跑。GPT 审 #442 指出这不够：这两项还读回放测试程序集（它的 `.asmdef` 一改，`BakedLevelsMatchBytes` 可能根本不被发现，而沿用记录会把"必须请求到它"这一步也省掉）、借来的沙盒蓝图、`SingletonSpawner.prefab`、二进制读取器调用的地形工具、`DynamicsManager.asset`（物理设置）和 `TagManager.asset`，改了这些 key 却不变。"什么时候要跑"可以窄，"结果是否相同"必须覆盖结果依赖的全部输入，而关卡加载几乎依赖整个游戏，所以 key 取 Unity 的全部输入：逐字节相同，checks key（检查脚本、Editor、macOS、存档基线）也相同，结果就相同。代价是只有在两棵 tree 只差 Unity 不读的文件时才沿用（PR 通过后 main 只动了笔记、文档或工具，再合并），批次成员单独重跑那种情况不再沿用。`passed-trees.txt` 要求整棵 tree 相同，这里放宽到 Unity 不读的文件可以不同。

## 批量大小与批次构成

批量大小保持 3。从 60 次运行看，在真正跑了 Unity 的批次里，11 次通过、4 次失败（约 27%）。按单个 PR 失败率约 10% 估算，每个 PR 的平均成本在 3–4 个一批时最低（3 个：0.53 个单次运行；4 个：0.52；5 个：0.54）。改成先快后慢以后失败的批次便宜了，这个最优点也不变。批量的真正损失在冲突：多数"通过"的批次实际只测了一个 PR，其余成员和 main 或批内成员冲突后被剔除，回去单独跑。`.git-blame-ignore-revs` 在 12-06 18:32 已改为 union 合并，之后本机检查里没再因为它冲突；现在的热点是 `tools/namecheck/known-style-debt.txt`（每个 H2 PR 都删其中几行）。同类 PR 放在一批（都要 parity 或都不要）现在最多省约 7 分钟：parity 批多跑 21 分钟，但少跑 14 分钟已被覆盖的回放。这里不改队列的选批方式。队列脚本（仓库外的 `~/rs-logs/queue.sh`）有三处改动：通过的批次里被剔除、自己又没失败的成员回到队首时不标 solo，可以和下一批一起跑；只有在被测合并里的成员没合进 main 时，才拦住后面的成员；从批次带回来的成功状态记在 `~/rs-logs/stale-success.txt`，在那个 head 上有更晚的检查之前，`already checked on this head` 和合并都不认它。最后这一处补的是评审发现的一个漏洞：一个成员是叠在另一个没合并的成员上测的，它带着这个成功状态回来，就能在真正的 main 上一次都没跑过就被合并。

## 检查之间的时间：`tools/check.py` 并行跑工具测试（12-09）

**测量。** 最近 24 次真正跑了 Unity 的本机检查（12-08 08:06 到 12-09 07:17，`~/rs-logs/local-check-*.log` 的 `Timing:` 行，结束时间取 `queue.log` 里这一批的 `exit` 行），每次检查平均 21 分钟，各阶段平均每次（括号里是跑了这一项时的范围）：

| 阶段 | 平均每次 | 跑了时 |
|---|---|---|
| 快 Edit Mode 测试（`Uncategorized`） | 288 秒 | 215–420 秒，24 次都跑 |
| Play Mode 测试 | 197 秒 | 141–228 秒 |
| 全量重烘 | 40 秒 | 82–147 秒，9 次 |
| `PhysicsReplay` 回放 | 121 秒 | 95–176 秒 |
| parity 覆盖的回放（parity 不跑时） | 91 秒 | 146–339 秒，11 次 |
| 全量 parity | 420 秒 | 591–1468 秒，12 次 |
| 其余（合并、换新 Editor、编译、冒烟） | 91 秒 | 53–151 秒 |

等锁不在其中：合并队列以高优先级拿锁，夜里没有别的持有者。每次检查前都换了新 Editor（`editor-restarts.log`），一次带 parity 的检查只有 74 次 domain reload，共 115 秒。所以 `Uncategorized` 从 215 到 420 秒的波动和 Editor 用了多久无关，可能是同时跑的别的代理占了机器，没有查实。

**检查之外的时间更多。** 12-08 21:14 到 12-09 07:17 队列一直有活：16 次检查共 352 分钟，检查和检查之间共 200 分钟，占 36%。这段时间 Editor 空着，队列在合并：`merge-h2.sh` 每合并一个 PR，先在它和 main 的合并上跑一遍 `tools/check.py`，`catch-up.sh` 也跑。同一批里相邻两次合并相隔 5–9 分钟，这个窗口里合并了 23 个 PR。`tools/check.py` 本机单独跑一次 368 秒，其中 `tools/ci` 的工具测试 289 秒（`test_local_unity_check_editor_exit.py` 140、`test_editor_lock.py` 88、`test_editor_reset.py` 32、`test_unity_test_run.py` 26、`test_local_unity_check.py` 18 秒），名称检查 89 秒，其余目录的测试合计约 40 秒。这些测试大部分时间在等它们测的子进程和时钟（368 秒墙钟只用了 207 秒 CPU），而且一个接一个地跑。

**决定。** `tools/check.py` 把工具测试按文件拆开，每个文件一个 `unittest discover -s <目录> -p <文件>` 进程，并行跑（最多 `max(8, 核数)` 个）；名称检查和笔记校验也各在自己的线程里和它们同时跑。问题列表的顺序和以前一样：按 `CHECKS` 的顺序，工具测试按目录、目录内按文件名。逐个文件跑的是不是同一批测试，取决于目录的结构：discover 除了目录自己的 `test_*.py`（文件名要是合法模块名），还会进入带 `__init__.py` 的子目录，目录本身是包时还可能按 `load_tests` 自己加载。所以只有目录本身和它的直接子目录都没有 `__init__.py` 时才逐个文件跑；否则，以及目录不存在、里面没有测试文件时，照旧对整个目录跑一次 discover（DeepSeek 审 #455 时用一个带 `__init__.py` 的子目录复现了按文件跑会漏掉的测试）。没有测试的单个 `test_*.py` 和以前一样不算失败；整个目录一个测试都没跑到才失败（`<目录>: NO TESTS RAN`）。每个进程退出码为 0 时还必须打印出 unittest 的汇总（`Ran N tests` 且最后一行是 `OK`）：`setUpModule` 里 `sys.exit(0)`、测试里 `os._exit(0)` 都会让进程不跑完测试就以 0 退出，以前这算通过，现在报出文件名。中断（Ctrl-C，或 `timeout`、取消的 CI job 发来的 SIGTERM）时不再等所有测试跑完：子进程各在自己的进程组里，`stop_children` 杀掉整组（包括测试自己启动、还占着输出管道的进程），不再启动新的。实测 `tools/check.py` 从 368 秒降到 130–148 秒（连跑 4 次都通过）。合并队列里每合并一个 PR 少等约 4 分钟，上面那个窗口能省约 90 分钟，代理每次提交前也少等 4 分钟。

逐个文件、各自一个进程以后，测试之间少共享了一样东西：同一目录的测试文件原来在一个进程里跑，前一个文件留下的模块状态能影响后一个。现在不能了。这只可能让一个"靠别的文件留下的状态才失败"的测试不再失败，不会让一个真正失败的测试通过。同时跑的测试也不能互相干扰：`tools/ci` 的测试都用自己的临时目录，锁文件和 Editor 进程的匹配路径都由环境变量指到临时目录（`RS_EDITOR_LOCK_FILE`、`RS_EDITOR_LEGACY_LOCK`、`-projectPath <临时目录>`），读仓库的只有 `git worktree list` 这类只读命令。

**合并时的 check.py 提前跑并记账（队列脚本，仓库外）。** 合并要检查的 tree 在 Unity 检查还在跑时就已确定：批次里第 i 个 PR 合进的是"main 加上它前面的成员"，12-05 到 12-09 main 上 137 个 GitHub 合并提交的 tree 都和 `git merge-tree` 对它的两个父提交算出的一样，12-08 夜里 main 的 24 次合并全部来自队列。所以 `~/rs-logs/checkpy-prefixes.sh` 在 Unity 检查期间按队列顺序在本地搭出这条链，对每一环跑 `tools/check.py`（上一环作 `--base`）；`checkpy-cache.sh` 把通过记进 `~/rs-logs/checkpy-passed.txt`，key 是 HEAD 的 tree、`merge-base(base, HEAD)` 的 tree（check.py 对它比空白、风格棘轮读它），以及决定 check.py 跑哪些测试、怎么跑的工具：python3 和它的 numpy、Pillow，`/usr/bin/python3`，两个 dotnet 候选和它们的 SDK，node、npx 和 `npx -y tsx` 解析到的 tsx，`test_explicit_tests_eval.py` 用自己的查找函数找到的 Unity .NET SDK 和 NUnit、test runner 程序集（按内容）。工作区不是正好它的提交（`git status` 失败或有任何输出，或 `Assets/` 下有被忽略的文件）时既不复用也不跑，直接失败；跑完之后工作区变成这样，也不算通过。`merge-h2.sh` 和 `catch-up.sh` 把 main 钉住后调用它：key 相同就不再跑，任何一处不同（main 被别人动过、PR head 变了、前面的成员没合进去）都照常跑 check.py。合并前 `merge-h2.sh` 再取一次远端：`origin/main` 必须还是合并检查用的那个提交，PR 必须还在检查过的 head 上（`gh pr merge --match-head-commit`），否则不合并、重新排队；live 脚本原来没有这一步，合并检查和 `gh pr merge` 之间 main 或 head 动了也照样合并（DeepSeek 审这组脚本时指出）。剩下的只有取远端到 GitHub 建合并提交之间那一两秒：GitHub 没有"只在 base 是某个提交时合并"的选项。说明和安装步骤在 `~/rs-logs/README-checkpy-ledger.md`；12-09 实测：同一条链的第二个 PR 命中（换了提交者身份、tree 相同），main 动过之后不命中并照常跑。提前跑的 check.py 不用 `nice`：工具测试里有墙钟上限，降了优先级在忙的机器上会超时（12-09 试跑时负载 27、`nice -n 10` 下 `test_unity_test_run.py` 失败过一次），失败只是少一次复用。

**看过、没有改的。**
- **下一批的检查在合并收尾时就开始**：有了上面的记账和本节的并行，合并循环每合并一个 PR 约 1–2 分钟，加上 `snapshot-main.sh`，一个三人批次的检查间隔约 4–7 分钟，而检查本身 12–30 分钟。安全的做法要三处改动：`local-unity-check.sh` 能在指定的基底（上一批测过的合并）上测、不贴状态、只记已通过的 tree；`passed-trees.txt` 要能按整批的合并查（现在只查 main 加一个 PR）；队列在后台合并，之后对下一批正常再跑一次，main 恰好如预想时命中已通过的 tree，否则整次照跑。成员合并失败或 main 被别处动过时整次推测作废，`snapshot-main.sh` 也要排在它后面等 Editor。收益小、改动大，先不做；记账装上之后，检查间隔仍占队列忙碌时间的约 15% 以上时再看。12-10 试过它的扩展：用第二个 Editor 在前一组的计划合并上同时检查下一组。被否，见[推测合并列车](../../rejected/process/2026-12-10-speculative-merge-train.md)。
- **全量 parity 仍是最大的单项**（跑了时 10–24 分钟），但能让它少跑的，只有"这次改动不可能让烘焙和二进制两侧不同"的结构化证明。12-09 跑 parity 的检查测的都是 H2/H3 改代码的 PR，它们改的正是关卡组件的脚本，而 parity 要抓的就是改名之后关卡数据读不回来。没有这样的规则，parity 照跑；按关卡缩小也在 12-09 否决了（#449 的 `rejected/process/2026-12-09-per-level-rebake-parity.md`）。
- **少做 domain reload**（进入 Play 模式时不重载域）：一次检查只花约 2 分钟在 reload 上；不重载会把一批关卡的静态状态带进下一批，回放比较的就不再是游戏真实的加载方式。
- **Unity 的阶段并行**：一个项目目录只能开一个 Editor，见下面的备选方案。
- **IL 证明相同时跳过运行时测试**（12-10，#502）：60 次检查只有 1 次能用上，三轮审查仍有漏洞，已否决，见[按 IL 相同跳过运行时测试](../../rejected/process/2026-12-10-il-identical-test-selection.md)。

## 全量 parity 少做重复的事（12-10）

**测量。** 12-10 两次队列检查的全量 parity 是 583 秒和 621 秒（12-08 以来 573–1146 秒），`Strict` 同时期 116–147 秒，而 parity 的回放部分就是两遍 `Strict`。多出来的时间在 parity 自己的活上：每关加载后两侧各写一份场景快照（`LevelSceneSnapshot`，一关约 13 MB、30 万行，`episode_6_level_10` 有 2522 个对象、10460 个组件、7050 处资产引用、16095 处场景组件引用），每次回放的每一步写一行行物理轨迹（`PhysicsTrace.WriteBodies`），再加每批两次 Play 会话。为了以后不靠猜，`CompleteLevelSourceCheck` 在 `level-source-check.md` 末尾写一行 `Time in the batches: … s, of which … s writing the loaded scenes, … s writing the physics traces, … s comparing the two runs' files.`，`local-unity-check.sh` 把它作为 `Timing: level parity batches …` 打出来；测试总时间减去这一行的批内时间，就是进出 Play 模式的时间。

**决定。** 只改写文件的方式，写出的每个字节不变，比较的内容和严格程度不变：

- `LevelSceneSnapshot`：快照是同步写完的，期间不跑游戏代码，所以同一份快照里资产引用的文字（`AssetDatabase` 的路径和本地 ID、类型名、名字）、一个对象的组件列表、类型的全名各只读一次，存在字典里；属性路径只取一次（原来写值时又向原生层要了一遍）；一行分几段直接写进 writer，不再先拼成字符串。
- `PhysicsTrace.WriteBodies`：每一步只取 `GetComponentsInChildren<Rigidbody>(true)`，不再遍历场景的全部 Transform 再逐个 `TryGetComponent`。一个对象至多一个 `Rigidbody`，两者都是深度优先先序，根仍按名字排序，顺序相同。
- `PhysicsReplay.Attempt`：轨迹文件从第一步开到回放结束（`Close`），不再每一步打开、追加、关闭一次；比较前和批次的 `finally` 里都先 `Close`。

**结果（12-10，集成 Editor，一个 Unity 会话）。** 试点六关两侧都设 `PHYSICS_REPLAY_TRACE` 保留全部文件，旧代码（只加计时）和新代码各跑一遍：32 个文件（场景快照和轨迹）逐字节相同；批内写快照 5 → 4 秒、写轨迹 2 → 1 秒。新代码跑全量 `BakedLevelsMatchBytes`：通过，491 秒（同日改前 583、621 秒），批内 425 秒：写快照 184 秒、写轨迹 36 秒、比较文件 5 秒，其余约 200 秒是加载关卡和回放；进出 28 次 Play 模式约 66 秒。

**剩下的。** 写快照占批内时间的四成多，平均每份 0.33 秒。这一轮只给整份快照计时，属性类型、路径、值和写文本各花多久，见下节。

**`SimHostInvariance` 不改。** 80 秒里约 40 秒是 `rs_sim.py selftest --pause 2` 在 20 个断点上各等 2 秒真实时间，其余主要是每次新尝试都要的新 Play 会话（哈希取决于起始的 `Time.time`，同一会话里时钟不能倒回）。它要证明的正是"真实时间流逝不影响轨迹"，游戏里读真实时间的阈值有 0.15 秒（音效重复限制）到 1 秒（`LootCrateSlot`）乃至按整秒取整（`RewardSystem`）的，缩短或减少暂停就是放过一部分泄漏。

## 场景快照复用顶层字段的格式（12-10）

在 `ci/faster-parity-check` 的 `64b6b3e28` 上，对 13 关的二进制与烘焙场景各测一次。原写法先正常输出，再对同一场景用带分段计时的写法输出到另一个文件。后一遍 `LevelSceneSnapshot.Write` 平均 390 毫秒（含计时开销）：属性类型 85 毫秒，属性路径 69 毫秒，读取并格式化值 91 毫秒（其中解析对象引用 30 毫秒），写属性行 41 毫秒，创建 `SerializedObject` 和取得迭代器 34 毫秒，`Next` 22 毫秒，其余 48 毫秒。仅 `episode_6_level_10` 就反复写同名的顶层字段，例如每个对象和组件都有 `m_ObjectHideFlags`。

`LevelSceneSnapshot` 仍按 Unity 的迭代顺序读取每条实际路径和值。顶层字段的种类和数值类型由对象的具体类型声明，同一份快照内按具体类型、缩进和完整路径复用这两项以及“缩进、路径、等号”这段文字。若按上一个组件的字段序号直接套用，数组长度一变，后面的值就会写错行。嵌套路径即使相同，也可能属于不同的托管引用类型，因此每次向 Unity 取种类。对象引用每次仍读目标，同一目标只拼一次引用文字，空目标仍查标识符以区分 `missing` 和 `null`。代价是字典要留到这份快照写完，下一份重新建立。比较和保留两侧完整差异文件的代码保持原样。

**全量复测。** 在同一个批处理集成 Editor 里移除分段计时，先跑原分支，再只替换 `LevelSceneSnapshot.cs`。两次 `PhysicsReplayTests.BakedLevelsMatchBytes` 都通过了全部 277 关。测试时长从 489.78 秒降到 466.10 秒（少 4.8%）。`level-source-check.md` 记录的批内时间从 436 秒降到 411 秒：写场景从 187 秒降到 163 秒（少 12.8%），写物理轨迹从 38 秒降到 37 秒，比较文件两次都是 5 秒。这里的写场景时间也包括文件末尾原样保留的 PhysX 快照。

两次全量运行都在测试删除相同文件前，用硬链接保留同一批 22 关的二进制和烘焙快照：全部六个试点、`episode_6_level_10` 和第一章的 15 个 `level_NN`。两边各有 44 份非空场景文件。临时目录内 `diff -rq base-full candidate-full` 无输出，退出码为 0。

## Alternatives considered

- **parity 只跑受改动影响的关卡** — 一个只改了某个零件脚本的 PR 只需要比较用到这个零件的那几十关，parity 能从 10 分钟降到一两分钟，是剩下最大的一块。但现在烘焙器只写出全部关卡输入的并集（`level-bake-inputs.txt`），没有每关的输入；要按关挑选，得先让 `LevelBaker` 为每关写输入清单（一次全量重烘），并重新论证"其他关卡不受影响"，包括加载顺序、共享模板和关卡间的静态状态。12-09 按合并历史量过之后否决：12-04 以来选中 parity 的 58 次合并没有一次只改了个别关卡的输入，见[按关卡重烘和比对 parity](../../rejected/process/2026-12-09-per-level-rebake-parity.md)。
- **在两个 Editor 里并行跑 parity 和其余测试** — 同一个项目目录只能有一个 Editor，第二个 worktree 要自己的 `Library`（10 GB 以上，首次导入十多分钟），维护者的 Mac 也放不下两份同时跑的 Unity。12-10 实测推翻了后两条理由：第二个 worktree 连 `Library` 约 2 GB，两个 Editor 同时检查合计约 15 GB 内存。现在一次检查的测试分在两个 Editor 里跑，见[并行测试组](2026-12-10-parallel-test-groups.md)。
- **给 `WorldTextLayoutTests` 这类慢的资产扫描测试也按输入缓存** — 它读遍所有带世界文字的 prefab、字体和文字代码，输入没法像关卡输入那样由一个已有的规则准确列出，猜一个清单就是在没有依据的地方跳过测试。

- **parity 写快照和轨迹的哈希而不是全文** — 不再写 13 MB 的文件、也不再读回比较，能省下文件读写。但 12-10 测得比较文件只占 5 秒，时间在读属性而不在写文件；有差别时还得带着 `PHYSICS_REPLAY_TRACE` 重跑才知道差在哪一行。
- **烘焙一侧边写边和二进制一侧的文件比，不落盘** — 同上，省的只是那 5 秒和写盘，换来一个会比较的 `TextWriter` 和"第一处不同之后改为写文件"的分支。
- **`SimHostInvariance` 把 `--pause 2` 降到 0.5 秒，或只在部分断点暂停** — 能省约 30 秒。否掉：见上一节，暂停的长短和位置正是它要覆盖的东西。
- **进 Play 模式时不重载域，省下 parity 每批两次的 reload** — 见上面"看过、没有改的"：跨批带着静态状态，比较的就不是游戏真实的加载。

- **把慢回放标成 `[Explicit]`，由脚本按名字请求** — 不需要新的 category 约定，过滤器也够用。但 `[Explicit]` 会让 GitHub 的 Linux Unity 工作流和每个开发者的 Test Runner 默认不再跑 `Strict`，削弱的是所有地方，而不只是本机检查。category 不改变任何地方的默认行为。
- **每个程序集或每个测试单独一次请求，从而排除 `Strict`** — 不用改测试代码。但 Edit Mode 有 13 个程序集，`PhysicsReplayTests` 里还要按名字拆；子串过滤可能误选别的测试，要逐一核对；每次请求约 10 秒开销，二十多次请求每次检查要多花 2–3 分钟，没有 parity 的检查也要付。
- **测试里读一个 SessionState 标记，parity 要跑时自己 `Assert.Ignore`** — 只需一次请求、零开销。但脚本被杀后标记可能留在 Editor 里，下一个在这个 Editor 里跑测试的人会把被跳过的 `Strict` 当成通过；category 方案的跳过只存在于这一次检查的请求列表里。
- **按时间重启 Editor（`run-check.sh` 原来的 6 小时，改成 2 小时）** — 改起来最省事。但 reload 的变慢跟次数走，不跟时间走：一次带 parity 的检查一小时内就做 125 次，一次只跑快测试的检查几乎不做。按次数判断，空闲的 Editor 不会白白重启。reload 为什么越来越慢（每一百次翻倍，像是每次 reload 留下的东西在累积）没有在这里查清，它也拖慢开发者自己的 Editor，值得另开一个任务查。
- **只按 head 判断"已检查过"（队列原有的 `already checked on this head`）** — 已经有了。但合并 main 之后 head 变了，内容却没变，正是要省掉的那种情况。
- **队列在锁外自己判断捷径（复制 `affected.py` 和 passed-trees 的逻辑到 `run-check.sh`）** — 不改仓库里的检查脚本。但规则就有了两份，`affected.py` 一改两边就会分叉；由检查脚本自己的 `--shortcut-only` 判断，锁内外是同一段代码。
- **`--shortcut-only` 把已通过的批量成员也从批量里去掉** — 锁下的批量更小。但其他成员就不在它之上测了，而队列会把它们一起合进 main，那个组合没有测过。只有它是唯一需要考虑的成员时才省掉。
- **把批量加到 4–5** — 见上一节：失败率之下收益在 3–4 之间就到顶了，而且现在的瓶颈是冲突剔除，不是批量大小。

## Consequences

- **12-10 的 parity 提速**：全量 parity 从同日的 583–621 秒降到 491 秒（约 15–20%），写出的文件逐字节不变，以后每次 parity 的 `Timing:` 行都带着各部分的时间。代价：轨迹文件在回放进行中不再每步落盘，Unity 在回放中途崩溃时，最后不到一个缓冲区的轨迹会丢（异常仍走 `finally`，照常写完）；计时只用 `Stopwatch`，不碰物理、随机数和帧。

- **12-09 的相同 Unity 输入复用**：命中时检查从约 25 分钟降到约 14 分钟。key 放宽到 Unity 的全部输入以后，12-09 夜里那两次（批次成员单独重跑）不再命中，只剩"main 只动了 Unity 不读的文件"那种情况，省下的时间比最初估算的每晚 25–30 分钟少。代价是又一个记录文件，以及每次检查读一遍 Editor 可执行文件。

- **收益**：
  - reload：按 12-06 两个 Editor 的曲线，第 1 次检查的 125 次 reload 约 2.5 分钟，之后依次约 5、10、23、52 分钟；6 小时重启一次时，每次检查平均约 18 分钟花在 reload 上，每次检查前换新 Editor 后约 2.5 分钟，并消掉 104 分钟那种长尾。
  - 带 parity 的检查少跑 `Strict` 和试点 parity，约 14 分钟（836 秒）。
  - 失败时，快测试的失败约 5 分钟内报出（原来约 28 分钟），Play Mode 测试的失败约 9 分钟内。
  - 每次请求少等约 5 秒的轮询。
  - 测过的 tree 被再次提交时，状态几秒钟内贴好。按 GitHub 状态重放历史，三天里有 14 次运行测的是已经通过的 tree。这个数是按旧规则（也算前缀和 PR 自己的 tree）估的，现在只认整次跑完的 tree 加当前 main 的合并，实际命中会少一些。
  - `tools/check.py` 并行跑工具测试（12-09）：一次从约 6 分钟降到约 2.2 分钟，合并队列每合并一个 PR 少等约 4 分钟（12-08 夜里 23 次合并，约 90 分钟），每次提交前也一样。
  - 合计：带 parity 的检查从约 57 分钟（12-06 23:45 那批，Editor 已有约 375 次 reload）降到约 25–30 分钟（新 Editor：编译 2、快测试 4、Play Mode 3–4、重烘 2、回放 10、parity 约 10–21、冒烟 2）；不带 parity 的检查降到约 22–25 分钟。
- **代价与已知上限**：
  - parity 运行时，`Library/PhysicsReplay/osxeditor-arm64.strict.json`（`Strict` 写的报告）不再更新；需要它的人单独跑 `Strict`。
  - 每次检查多一次 Editor 退出和启动（不到一分钟），Editor 日志每次检查都轮转，`int-editor.prev.log` 只保留上一次检查的日志。
  - category 名在 `PhysicsReplayTests.cs` 和 `unity_test_plan.py` 里各写一遍，没有检查把两边绑在一起。改了名的后果只是失去跳过和排序：测试仍然全部会跑，`test_unity_test_plan.py` 证明了这一点。
  - 已通过 tree 的记录信任通过时的结果；不稳定的测试在那一次碰巧通过，后来同内容的 head 不会再暴露它（这和对同一个 head 不重跑是同一个约定）。
  - Edit Mode 拆成几次请求后，测试的先后顺序、以及哪些测试同在一次运行里都变了。一个只因别的测试漏下的状态而失败的测试，现在可能不再失败。这和产品行为无关。
  - `tools/check.py` 的工具测试同时跑多个进程（本机 15 个）。一个依赖墙钟的测试在机器忙时更容易超时（12-09 单线运行时 `test_editor_lock.py` 就超时过一次）；这样的失败是假失败，不是假通过，修法是放宽那个测试的等待，不是退回串行。各测试文件不再共享一个进程。
  - 需要重新审视的信号：检查里出现新的慢测试（看 `Timing:` 行，考虑给它加 category）；reload 的变慢被修好（这时可以放宽 N）；parity 不再覆盖 `Strict`，比如二进制一侧不再对基线比较、或者改成按 filter 抽样，这时 `COVERED_BY_PARITY` 必须清空。

## Verification

- `python3 -I -B -m unittest discover -s tools/ci -p 'test_*.py'`：`test_unity_test_plan.py`（分组、跳过、退回一次请求、两种列表格式，`--verify` 发现漏跑、重复和计划外的测试），`test_editor_reset.py`（达到 N 次 reload 时先请退出再换新 Editor，不到 N 或不给参数时保留），`test_local_unity_check.py`（合并 main 后同一个 tree 命中；换 checks key、main 动了之后的旧 head 和合进新 main 的 head、冲突、提交不存在时都不命中；checks key 随脚本和存档基线的有无、内容而变；记录只保留最新若干行），`test_unity_test_run.py`（快轮询不计入上限），`test_affected.py`（`unity_test_plan.py` 选中 Unity 和 parity，它的测试文件不选中）。
- `tools/ci/test_local_unity_check_editor_exit.py`（12-08，`--shortcut-only`，另一个进程持锁时运行）：只改文档的 PR 退出 0、贴 `Skipped`、没有任何 `unity` 请求、工作区没动；改 `Assets/` 的 PR 退出 10、最后一行 `needs Unity: 7`、什么都不贴；批量 `8 7 9` 里只改文档的 8 被贴 `Skipped`，最后一行 `needs Unity: 7 9`，两个只改文档的成员退出 0；一次通过的检查之后，同一 PR 单独退出 0、贴 "same files"，与一个只改文档的成员一起退出 0、最后一行 `PASSED batch: #7`，与一个需要 Unity 的成员一起退出 10、`needs Unity: 7 9`；取 main 失败时同一 PR 退出 10、`needs Unity: 7`、什么都不贴。`tools/ci/test_local_unity_check.py`：`worktree_reset` 切换之后 `origin/main` 被移动，重置仍然成功、停在它先解析的提交上，下一次重置到新的 main（对上一个提交的脚本以"not on origin/main"失败）。这四个测试对 main 上的脚本全部失败（不认识参数，在锁下等到超时）。
- `tools/test_check.py` 的 `ToolTestsTest`：每个测试文件一个进程；目录不存在、没有测试文件、本身是包或有包子目录时照旧对整个目录跑 discover（包里失败的测试会报出）；失败按目录、文件的顺序报出，带目录和文件名；没有测试的单个文件不算失败，整个目录都没有时失败；不打印汇总就以 0 退出（`sys.exit(0)`、`os._exit(0)`）和被杀的进程都报出文件名；`stop_children` 杀掉正在跑的测试和它启动的进程、之后不再启动新的。另外手工把 `check.py` 本身用 SIGINT 中断，在一个 30 秒的测试跑到一半时 0.0 秒内退出，没有留下子进程。另外手工加一个必然失败的 `tools/ci/test_zz_tmp.py`，`tools/check.py` 报出 `tools/ci: FAIL: test_x (test_zz_tmp.T.test_x)`。
- 12-10 parity 提速：`python3 -I tools/ci/editor_lock.py -- session.sh <A> <B>`（一个 Unity 会话，集成 Editor）：A（只加计时）和 B（提速）各跑 `BakedPilotLevelsMatchBytes`，`PHYSICS_REPLAY_TRACE` 保留全部文件，`diff -r` 两个目录的 32 个文件无差别；B 跑 `BakedLevelsMatchBytes` 通过（491 秒）。`python3 -I tools/ci/compile-check.py`：no errors。
- 合入后每次检查的日志里有 `Timing:` 行，`~/rs-logs/editor-restarts.log` 里有 `has reloaded its domain N times` 行；`Logs/local-unity-check/editor.json` 每行一次请求，带每个测试的时长。
