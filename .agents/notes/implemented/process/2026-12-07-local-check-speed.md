# Agent Note: 本机 Unity 检查提速：新 Editor、先快后慢、parity 覆盖的回放、已通过的 tree

Status: implemented

## Problem

本机合并队列是整个项目的瓶颈：12-06 晚上排着约 12 个 PR，一次本机 Unity 检查 25–104 分钟（[批量模式](2026-12-04-local-unity-check-batch.md)那时约 10 分钟）。从 `~/rs-logs/` 最近 60 次运行、集成 Editor 日志和 12-06 23:45 那一批（#317 #320，59 分钟）逐请求抓到的测试状态看，时间花在四处：

1. **domain reload 越来越慢。** 同一个 Editor 里每一百次 reload 的总耗时：1.7、3.1、6.4、13.3、25.1 分钟（12-06 20:23 起的 Editor）；前一个 Editor（7.3 小时）最后 134 次用了 71 分钟。一次检查约 125 次 reload（严格回放每 20 关进出一次 Play 模式，全量 parity 是它的两倍，再加 Play Mode 测试和冒烟），`run-check.sh` 6 小时才重启一次，所以第四、五次检查有一半时间在 reload。这也是同样内容的检查有时 24 分钟、有时 104 分钟的主要原因。
2. **parity 检查和 Edit Mode 里的回放重复。** 23:45 那一批 Edit Mode 一次请求跑了 1702 秒：`Strict` 585、`SimHostInvariance` 445、`BakedPilotLevelsMatchBytes` 251、`WorldTextLayoutTests.TextMeshMatchesTheLayoutModel` 122、`FilteredStrictMatchesBaseline` 93 秒，其余 180 多个测试合计约 4 分钟。全量 parity（`BakedLevelsMatchBytes`，1280 秒）选中的 PR 占最近运行的大多数（H2/H3 改名改的脚本都在 `level-bake-inputs.txt` 里），而它已经包含 `Strict` 和试点 parity 断言的全部内容。
3. **失败得太晚。** 一个 0.003 秒就失败的单元测试（12-06 的 `LightPoolOrderTests`、`RegistryTests`、`ModLoaderTests`）要等整个 Edit Mode 请求跑完 28 分钟才报出来。最近 60 次里失败的 8 次合计约 140 分钟。
4. **同样的 tree 测两遍。** 状态挂在 head 提交上。PR 通过后分支合进 main（`catch-up.sh`，或作者自己合），新 head 的文件和已经测过的合并结果一模一样，却要从头再测一次（#324：23:44 通过，之后合进 main 的提交 1e15e9d4 就没有状态了）。按 GitHub 上 PR #230–#325 的全部 `local-unity-tests` 状态重放历史，12-04 到 12-06 有 14 次运行（单独运行 5 次成功，共 82 分钟，外加 9 个批量成员）测的是之前已经通过的 tree，其中 12-06 00:26 那一批两个成员都命中，整批本可以不跑。

## Decision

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

跳过的条件写死在 `unity_test_plan.py` 的 `COVERED_BY_PARITY` 里，只有这两个全名。别的测试被标上这个 category 也照样跑。每个非 `[Explicit]` 测试必须正好被一次请求选中（或者被跳过）；有测试同时属于两个已知 category 时，计划退回到不带过滤器的一次请求，跑全部，和改动前一样。列表读不出来、或者 tree 里还没有这些 category（本 PR 之前的分支）时，结果都是一次请求跑全部，而且不跳过任何测试。覆盖范围不只靠过滤规则推断：最后一次 Edit Mode 请求之后，`unity_test_plan.py --verify` 把各次请求实际跑过的测试名（`--detail full` 的全部结果）和计划对一遍，要求计划里的每个测试正好跑一次、没有计划外的测试，否则检查失败。流水线包更新、列表或过滤语义变了，检查会直接失败，不会悄悄少跑。

为什么 parity 能替代这两个测试：`BakedLevelsMatchBytes` 把 277 关的每个蓝图先从二进制数据回放一遍，每批一个 Play 会话，用同样的规范 `startTicks`，和同一份 `osxeditor-arm64.strict.json` 基线比 missing、哈希、步数和通过数，并要求基线里每一项都跑到。这正是 `Strict` 的 `Compare` 做的全部比较（`CompleteLevelSourceCheck` 与 `Compare`，`PhysicsReplay.cs`）。准备阶段的检查也相同：Unity 版本、步长、关卡集合与基线一致。它还从烘焙 prefab 再加载每一关（试点的六关也在内），要求场景快照、哈希和完整物理轨迹逐字节相同，这就是 `BakedPilotLevelsMatchBytes` 对试点关卡的全部断言。两者唯一的差别是 parity 在二进制那一侧多写了轨迹和场景快照。如果写快照改变了物理，parity 的二进制一侧会和基线对不上，检查失败，不会让本该失败的检查通过。另外，被过滤的会话能否复现全量结果，由每次都跑的 `FilteredStrictMatchesBaseline` 负责。还有一处依赖：本机没有严格基线文件时，parity 只录不比，`Strict` 会失败；这种情况下仍然要求基线文件、并让检查失败的，是始终运行的 `FilteredStrictMatchesBaseline`。这两条都写在 `COVERED_BY_PARITY` 的注释里，改这三个测试中任何一个时都要重新确认。

`unity-test-run.sh` 的前 10 次状态轮询间隔 1 秒（`UNITY_TEST_FAST_POLLS`、`UNITY_TEST_FAST_POLL_SECONDS`），不计入原来的上限。原来每次几秒钟的 Edit Mode 请求至少要等一个 10 秒轮询，实测每次请求有约 10 秒开销。状态改用 `--detail full` 读取，`$results/<mode>.json` 里有每个测试的时长，日志里每次请求多一行 `Timing:`，写明这次请求的耗时和最慢的三个测试。

**已经通过的 tree 不再测第二遍。** 相关代码是 `local-unity-check-worktree.sh` 的 `checks_key`、`record_passed_tree`、`passed_tree`、`head_passed`、`clean_merge_tree`，记录在集成 worktree 的 `Logs/local-unity-check/passed-trees.txt`（worktree 重置时不清 `Logs/`，文件只保留最新 500 行）。检查通过时只记真正从头跑到尾的那一个 tree，一行 `<tree> <checks key> <时间> <什么通过了>`：单个 PR 记它和 main 的合并，批量记整批的合并。批量里每个成员各自的前缀（A+B 一批中的 main+A）没有单独跑过，不记。之后检查一个 PR 时，在动 Editor 之前（和“PR 不改 Unity 读的文件”同一处）只看它和当前 `origin/main` 的合并：这个 tree 在同一个 checks key 下通过过，就贴 `Same files as a check that passed: ...`。PR 自己的 tree 不算：main 动过之后，它会在另一个 tree 上被测。单个 PR 命中就不再跑 Unity；批量里的成员命中后仍然合进这一批，后面的成员照样在它上面测（合并队列也是按这个顺序合并的），只是它自己的状态取自记录，这一批失败时它不必回去重跑。checks key 是这些东西的哈希：检查脚本（`local-unity-check.sh`、它 source 的两个脚本、`unity_test_plan.py`、`staged_bundles.py`、`affected.py`、`editor_reset.py`、`unity_audio.py`）；正在跑的 Editor 的版本（从它的命令行读，Editor 是按启动时 worktree 里的 `ProjectVersion.txt` 起的，不是按被测的 tree）；macOS 版本（严格回放的哈希随平台变）；仓库外的维护者存档基线 `~/rs-save-baseline`（`RS_SAVE_BASELINE` 可改路径）是否存在，存在时还包括每个文件的内容。#321 会让一个测试读这份基线，它和本 PR 改的是 `local-unity-check.sh` 的同一段，哪个后合并，哪个就要把 `RS_SAVE_DIR` 的设置移进 `run_group` 的流程。tree 哈希相同就是全部文件相同，`ProjectVersion.txt` 也在其中。`LOCAL_UNITY_CHECK_FORCE=1` 时照常运行。

`affected.py` 把 `tools/ci/unity_test_plan.py` 加进 Unity 和 level-parity 都要跑的文件：它决定 parity 运行时少跑哪些测试。改它的 PR 和改其他检查脚本的 PR 一样，要用自己的脚本跑一次（队列里的 `<pr> own`）。

**不需要 Unity 的判断放在锁外（2026-12-08）。** 12-08 晚上 8 个进程同时等集成 Editor 的锁，只改文档、笔记或 `tools/` 的 PR 在合并队列里也要排到锁，因为 `run-check.sh` 把整个 `local-unity-check.sh` 包在 `editor_lock.py` 里，脚本拿到锁之后才发现不需要 Unity、立即贴成功。现在 `local-unity-check.sh --shortcut-only <pr>... [worktree]` 只做两种捷径的判断：不改 Unity 读的文件（`affected.py unity`），以及与 main 合并后的 tree 已经通过（`head_passed`）。它不取锁（不在 `editor_lock.py` 下重新运行自己，贴状态也不要求持锁），不重置 Editor，不写工作区的文件，只 `git fetch`、`git diff` 和 `git merge-tree --write-tree`。它们不碰工作区的文件，但 `git fetch` 会移动共享的 `origin/main`，持锁的检查同时也在读它（agent 在自己检出里的 `git fetch` 一直如此）。持锁一方的 `worktree_reset` 原来先切到 `origin/main`、再确认 HEAD 等于 `origin/main`，两步之间被移动就报"not on origin/main"，检查以失败告终（#412 评审）；现在它先把 `origin/main` 解析成一个提交，切到这个提交，再和同一个提交比较。取 main 失败的 PR 不问"与 main 的合并已通过"：本地的 `origin/main` 可能是旧的，与它的合并通过过不说明与真正的 main 合并会通过（#412 评审），这时按需要 Unity 处理。什么都不剩时退出 0；还有 PR 要 Unity 时退出 10（`NEEDS_UNITY`），最后一行是 `needs Unity: <pr> ...`，按原顺序列出要在锁下运行的 PR。`run-check.sh`（不在仓库里）在取锁之前先调它，只把剩下的 PR 交给锁下的完整检查；"<pr> own" 的检查跳过这一步，因为 PR 自己的旧脚本可能还不认识这个参数（会被当成工作区路径，再在锁下重新运行）。
`run-check.sh` 把批量里剩下的唯一一个需要 Unity 的 PR 单独运行：检查脚本按单个 PR 处理它，失败时在它的 head 上贴 `failure`、日志最后一行是 `FAILED: …`（批量失败什么都不贴）。`run-check.sh` 仍然以 `BATCH exit …` 报给队列（通过时是 `PASSED batch: #<pr>`），队列的处理与批量相同。
同时改了批量里"已通过的成员"的规则（锁内外相同）：批量里只有一个成员与 main 的合并已经通过、其余成员都不改 Unity 读的文件时，不再为它跑 Unity，最后一行是 `PASSED batch: #<pr>`（队列按这一行认出它在通过的 tree 里）。原来这种批量会把它单独再跑一遍。两个或更多这样的成员仍然一起跑：它们各自与 main 的合并通过过，合在一起没有测过；有成员需要 Unity 时，已通过的成员照旧并进批量，让其他成员在它之上测。

## 批量大小与批次构成

批量大小保持 3。从 60 次运行看，在真正跑了 Unity 的批次里，11 次通过、4 次失败（约 27%）。按单个 PR 失败率约 10% 估算，每个 PR 的平均成本在 3–4 个一批时最低（3 个：0.53 个单次运行；4 个：0.52；5 个：0.54）。改成先快后慢以后失败的批次便宜了，这个最优点也不变。批量的真正损失在冲突：多数"通过"的批次实际只测了一个 PR，其余成员和 main 或批内成员冲突后被剔除，回去单独跑。`.git-blame-ignore-revs` 在 12-06 18:32 已改为 union 合并，之后本机检查里没再因为它冲突；现在的热点是 `tools/namecheck/known-style-debt.txt`（每个 H2 PR 都删其中几行）。同类 PR 放在一批（都要 parity 或都不要）现在最多省约 7 分钟：parity 批多跑 21 分钟，但少跑 14 分钟已被覆盖的回放。这里不改队列的选批方式。队列脚本（仓库外的 `~/rs-logs/queue.sh`）有三处改动：通过的批次里被剔除、自己又没失败的成员回到队首时不标 solo，可以和下一批一起跑；只有在被测合并里的成员没合进 main 时，才拦住后面的成员；从批次带回来的成功状态记在 `~/rs-logs/stale-success.txt`，在那个 head 上有更晚的检查之前，`already checked on this head` 和合并都不认它。最后这一处补的是评审发现的一个漏洞：一个成员是叠在另一个没合并的成员上测的，它带着这个成功状态回来，就能在真正的 main 上一次都没跑过就被合并。

## Alternatives considered

- **把慢回放标成 `[Explicit]`，由脚本按名字请求** — 不需要新的 category 约定，过滤器也够用。但 `[Explicit]` 会让 GitHub 的 Linux Unity 工作流和每个开发者的 Test Runner 默认不再跑 `Strict`，削弱的是所有地方，而不只是本机检查。category 不改变任何地方的默认行为。
- **每个程序集或每个测试单独一次请求，从而排除 `Strict`** — 不用改测试代码。但 Edit Mode 有 13 个程序集，`PhysicsReplayTests` 里还要按名字拆；子串过滤可能误选别的测试，要逐一核对；每次请求约 10 秒开销，二十多次请求每次检查要多花 2–3 分钟，没有 parity 的检查也要付。
- **测试里读一个 SessionState 标记，parity 要跑时自己 `Assert.Ignore`** — 只需一次请求、零开销。但脚本被杀后标记可能留在 Editor 里，下一个在这个 Editor 里跑测试的人会把被跳过的 `Strict` 当成通过；category 方案的跳过只存在于这一次检查的请求列表里。
- **按时间重启 Editor（`run-check.sh` 原来的 6 小时，改成 2 小时）** — 改起来最省事。但 reload 的变慢跟次数走，不跟时间走：一次带 parity 的检查一小时内就做 125 次，一次只跑快测试的检查几乎不做。按次数判断，空闲的 Editor 不会白白重启。reload 为什么越来越慢（每一百次翻倍，像是每次 reload 留下的东西在累积）没有在这里查清，它也拖慢开发者自己的 Editor，值得另开一个任务查。
- **只按 head 判断"已检查过"（队列原有的 `already checked on this head`）** — 已经有了。但合并 main 之后 head 变了，内容却没变，正是要省掉的那种情况。
- **队列在锁外自己判断捷径（复制 `affected.py` 和 passed-trees 的逻辑到 `run-check.sh`）** — 不改仓库里的检查脚本。但规则就有了两份，`affected.py` 一改两边就会分叉；由检查脚本自己的 `--shortcut-only` 判断，锁内外是同一段代码。
- **`--shortcut-only` 把已通过的批量成员也从批量里去掉** — 锁下的批量更小。但其他成员就不在它之上测了，而队列会把它们一起合进 main，那个组合没有测过。只有它是唯一需要考虑的成员时才省掉。
- **把批量加到 4–5** — 见上一节：失败率之下收益在 3–4 之间就到顶了，而且现在的瓶颈是冲突剔除，不是批量大小。

## Consequences

- **收益**：
  - reload：按 12-06 两个 Editor 的曲线，第 1 次检查的 125 次 reload 约 2.5 分钟，之后依次约 5、10、23、52 分钟；6 小时重启一次时，每次检查平均约 18 分钟花在 reload 上，每次检查前换新 Editor 后约 2.5 分钟，并消掉 104 分钟那种长尾。
  - 带 parity 的检查少跑 `Strict` 和试点 parity，约 14 分钟（836 秒）。
  - 失败时，快测试的失败约 5 分钟内报出（原来约 28 分钟），Play Mode 测试的失败约 9 分钟内。
  - 每次请求少等约 5 秒的轮询。
  - 测过的 tree 被再次提交时，状态几秒钟内贴好。按 GitHub 状态重放历史，三天里有 14 次运行测的是已经通过的 tree。这个数是按旧规则（也算前缀和 PR 自己的 tree）估的，现在只认整次跑完的 tree 加当前 main 的合并，实际命中会少一些。
  - 合计：带 parity 的检查从约 57 分钟（12-06 23:45 那批，Editor 已有约 375 次 reload）降到约 25–30 分钟（新 Editor：编译 2、快测试 4、Play Mode 3–4、重烘 2、回放 10、parity 约 10–21、冒烟 2）；不带 parity 的检查降到约 22–25 分钟。
- **代价与已知上限**：
  - parity 运行时，`Library/PhysicsReplay/osxeditor-arm64.strict.json`（`Strict` 写的报告）不再更新；需要它的人单独跑 `Strict`。
  - 每次检查多一次 Editor 退出和启动（不到一分钟），Editor 日志每次检查都轮转，`int-editor.prev.log` 只保留上一次检查的日志。
  - category 名在 `PhysicsReplayTests.cs` 和 `unity_test_plan.py` 里各写一遍，没有检查把两边绑在一起。改了名的后果只是失去跳过和排序：测试仍然全部会跑，`test_unity_test_plan.py` 证明了这一点。
  - 已通过 tree 的记录信任通过时的结果；不稳定的测试在那一次碰巧通过，后来同内容的 head 不会再暴露它（这和对同一个 head 不重跑是同一个约定）。
  - Edit Mode 拆成几次请求后，测试的先后顺序、以及哪些测试同在一次运行里都变了。一个只因别的测试漏下的状态而失败的测试，现在可能不再失败。这和产品行为无关。
  - 需要重新审视的信号：检查里出现新的慢测试（看 `Timing:` 行，考虑给它加 category）；reload 的变慢被修好（这时可以放宽 N）；parity 不再覆盖 `Strict`，比如二进制一侧不再对基线比较、或者改成按 filter 抽样，这时 `COVERED_BY_PARITY` 必须清空。

## Verification

- `python3 -I -B -m unittest discover -s tools/ci -p 'test_*.py'`：`test_unity_test_plan.py`（分组、跳过、退回一次请求、两种列表格式，`--verify` 发现漏跑、重复和计划外的测试），`test_editor_reset.py`（达到 N 次 reload 时先请退出再换新 Editor，不到 N 或不给参数时保留），`test_local_unity_check.py`（合并 main 后同一个 tree 命中；换 checks key、main 动了之后的旧 head 和合进新 main 的 head、冲突、提交不存在时都不命中；checks key 随脚本和存档基线的有无、内容而变；记录只保留最新若干行），`test_unity_test_run.py`（快轮询不计入上限），`test_affected.py`（`unity_test_plan.py` 选中 Unity 和 parity，它的测试文件不选中）。
- `tools/ci/test_local_unity_check_editor_exit.py`（12-08，`--shortcut-only`，另一个进程持锁时运行）：只改文档的 PR 退出 0、贴 `Skipped`、没有任何 `unity` 请求、工作区没动；改 `Assets/` 的 PR 退出 10、最后一行 `needs Unity: 7`、什么都不贴；批量 `8 7 9` 里只改文档的 8 被贴 `Skipped`，最后一行 `needs Unity: 7 9`，两个只改文档的成员退出 0；一次通过的检查之后，同一 PR 单独退出 0、贴 "same files"，与一个只改文档的成员一起退出 0、最后一行 `PASSED batch: #7`，与一个需要 Unity 的成员一起退出 10、`needs Unity: 7 9`；取 main 失败时同一 PR 退出 10、`needs Unity: 7`、什么都不贴。`tools/ci/test_local_unity_check.py`：`worktree_reset` 切换之后 `origin/main` 被移动，重置仍然成功、停在它先解析的提交上，下一次重置到新的 main（对上一个提交的脚本以"not on origin/main"失败）。这四个测试对 main 上的脚本全部失败（不认识参数，在锁下等到超时）。
- 合入后每次检查的日志里有 `Timing:` 行，`~/rs-logs/editor-restarts.log` 里有 `has reloaded its domain N times` 行；`Logs/local-unity-check/editor.json` 每行一次请求，带每个测试的时长。
