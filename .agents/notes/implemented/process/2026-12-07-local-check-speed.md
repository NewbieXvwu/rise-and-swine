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

**测试先快后慢，parity 运行时不再跑它已覆盖的回放。** 新增 `tools/ci/test_plan.py`：读 `unity command test list --mode editor` 的输出，把 Edit Mode 测试按 category 拆成几次请求。流水线的过滤器只接受一个值（名字或程序集的子串，或者一个精确匹配的 category），没有排除；Unity 把没写 `[Category]` 的测试放进 `Uncategorized`，所以一次 `Category Uncategorized` 请求就是全部快测试。`PhysicsReplayTests.cs` 给慢回放标两个 category：`PhysicsReplay`（`FilteredStrictMatchesBaseline`、两个暗关测试、`SimHostInvariance`）和 `PhysicsReplayCoveredByParity`（`Strict`、`BakedPilotLevelsMatchBytes`）。检查的顺序：

1. 快的 Edit Mode 测试（`Uncategorized`，约 4 分钟）；没人认识的 category 紧跟其后；
2. Play Mode 测试，每个程序集一次请求，和以前一样；
3. 全量重烘（选中时）；
4. `PhysicsReplay` 回放；
5. `PhysicsReplayCoveredByParity`：parity 不跑时才跑；
6. 全量 parity（选中时）；
7. 冒烟（启动画面 → 主菜单 → 1-1），和以前一样放在最后。

跳过的条件写死在 `test_plan.py` 的 `COVERED_BY_PARITY` 里，只有这两个全名。别的测试被标上这个 category 也照样跑。每个非 `[Explicit]` 测试必须正好被一次请求选中（或者被跳过）；有测试同时属于两个已知 category 时，计划退回到不带过滤器的一次请求，跑全部，和改动前一样。列表读不出来、或者 tree 里还没有这些 category（本 PR 之前的分支）时，结果都是一次请求跑全部，而且不跳过任何测试。

为什么 parity 能替代这两个测试：`BakedLevelsMatchBytes` 把 277 关的每个蓝图先从二进制数据回放一遍，每批一个 Play 会话，用同样的规范 `startTicks`，和同一份 `osxeditor-arm64.strict.json` 基线比 missing、哈希、步数和通过数，并要求基线里每一项都跑到。这正是 `Strict` 的 `Compare` 做的全部比较（`CompleteLevelSourceCheck` 与 `Compare`，`PhysicsReplay.cs`）。准备阶段的检查也相同：Unity 版本、步长、关卡集合与基线一致。它还从烘焙 prefab 再加载每一关（试点的六关也在内），要求场景快照、哈希和完整物理轨迹逐字节相同，这就是 `BakedPilotLevelsMatchBytes` 对试点关卡的全部断言。两者唯一的差别是 parity 在二进制那一侧多写了轨迹和场景快照。如果写快照改变了物理，parity 的二进制一侧会和基线对不上，检查失败，不会让本该失败的检查通过。另外，被过滤的会话能否复现全量结果，由每次都跑的 `FilteredStrictMatchesBaseline` 负责。

`unity-test-run.sh` 的前 10 次状态轮询间隔 1 秒（`UNITY_TEST_FAST_POLLS`、`UNITY_TEST_FAST_POLL_SECONDS`），不计入原来的上限。原来每次几秒钟的 Edit Mode 请求至少要等一个 10 秒轮询，实测每次请求有约 10 秒开销。状态改用 `--detail full` 读取，`$results/<mode>.json` 里有每个测试的时长，日志里每次请求多一行 `Timing:`，写明这次请求的耗时和最慢的三个测试。

**已经通过的 tree 不再测第二遍。** `local-unity-check-worktree.sh` 的 `record_passed_tree`、`passed_tree`、`head_passed`、`clean_merge_tree`，以及集成 worktree 的 `Logs/local-unity-check/passed-trees.txt`（worktree 重置时 `Logs/` 不清，文件只保留最新 500 行）。检查通过时，为每个成员合并后的 tree 记一行 `<tree> <checks key> <时间> <什么通过了>`。批量运行中，第 i 个成员记的是合并到它为止的 tree，描述写明是哪一批，和它在批量里拿到的 `passed in batch with ...` 是同一份证据。下一次检查一个 PR 时，在动 Editor 之前（和"PR 不改 Unity 读的文件"同一处），只要它和 `origin/main` 合并后的 tree、或者它自己的 tree，在同一个 checks key 下通过过，就直接贴 `Same files as a check that passed: ...`，不进批量，也不跑 Unity。checks key 是检查脚本（`local-unity-check.sh`、它 source 的两个脚本、`test_plan.py`、`staged_bundles.py`、`affected.py`、`editor_reset.py`、`unity_audio.py`）内容的哈希，换了检查脚本，之前通过的 tree 都不算。tree 哈希相同就是全部文件相同，`ProjectVersion.txt` 也包含在内，所以 Unity 看到的东西完全一样。命中"自己的 tree"只有一种情况：main 在那次检查之后又动了，这和旧 head 上的成功状态一直有效是同一个约定，合并队列对旧 head 也这样处理（`already checked on this head`）。`LOCAL_UNITY_CHECK_FORCE=1` 时照常运行。

`affected.py` 把 `tools/ci/test_plan.py` 加进 Unity 和 level-parity 都要跑的文件：它决定 parity 运行时少跑哪些测试。改它的 PR 和改其他检查脚本的 PR 一样，要用自己的脚本跑一次（队列里的 `<pr> own`）。

## 批量大小与批次构成

批量大小保持 3。从 60 次运行看，在真正跑了 Unity 的批次里，11 次通过、4 次失败（约 27%）。按单个 PR 失败率约 10% 估算，每个 PR 的平均成本在 3–4 个一批时最低（3 个：0.53 个单次运行；4 个：0.52；5 个：0.54）。改成先快后慢以后失败的批次便宜了，这个最优点也不变。批量的真正损失在冲突：多数"通过"的批次实际只测了一个 PR，其余成员和 main 或批内成员冲突后被剔除，回去单独跑。`.git-blame-ignore-revs` 在 12-06 18:32 已改为 union 合并，之后本机检查里没再因为它冲突；现在的热点是 `tools/namecheck/known-style-debt.txt`（每个 H2 PR 都删其中几行）。同类 PR 放在一批（都要 parity 或都不要）现在最多省约 7 分钟：parity 批多跑 21 分钟，但少跑 14 分钟已被覆盖的回放。这里不改队列的选批方式。

## Alternatives considered

- **把慢回放标成 `[Explicit]`，由脚本按名字请求** — 不需要新的 category 约定，过滤器也够用。但 `[Explicit]` 会让 GitHub 的 Linux Unity 工作流和每个开发者的 Test Runner 默认不再跑 `Strict`，削弱的是所有地方，而不只是本机检查。category 不改变任何地方的默认行为。
- **每个程序集或每个测试单独一次请求，从而排除 `Strict`** — 不用改测试代码。但 Edit Mode 有 13 个程序集，`PhysicsReplayTests` 里还要按名字拆；子串过滤可能误选别的测试，要逐一核对；每次请求约 10 秒开销，二十多次请求每次检查要多花 2–3 分钟，没有 parity 的检查也要付。
- **测试里读一个 SessionState 标记，parity 要跑时自己 `Assert.Ignore`** — 只需一次请求、零开销。但脚本被杀后标记可能留在 Editor 里，下一个在这个 Editor 里跑测试的人会把被跳过的 `Strict` 当成通过；category 方案的跳过只存在于这一次检查的请求列表里。
- **按时间重启 Editor（`run-check.sh` 原来的 6 小时，改成 2 小时）** — 改起来最省事。但 reload 的变慢跟次数走，不跟时间走：一次带 parity 的检查一小时内就做 125 次，一次只跑快测试的检查几乎不做。按次数判断，空闲的 Editor 不会白白重启。reload 为什么越来越慢（每一百次翻倍，像是每次 reload 留下的东西在累积）没有在这里查清，它也拖慢开发者自己的 Editor，值得另开一个任务查。
- **只按 head 判断"已检查过"（队列原有的 `already checked on this head`）** — 已经有了。但合并 main 之后 head 变了，内容却没变，正是要省掉的那种情况。
- **把批量加到 4–5** — 见上一节：失败率之下收益在 3–4 之间就到顶了，而且现在的瓶颈是冲突剔除，不是批量大小。

## Consequences

- **收益**：
  - reload：按 12-06 两个 Editor 的曲线，第 1 次检查的 125 次 reload 约 2.5 分钟，之后依次约 5、10、23、52 分钟；6 小时重启一次时，每次检查平均约 18 分钟花在 reload 上，每次检查前换新 Editor 后约 2.5 分钟，并消掉 104 分钟那种长尾。
  - 带 parity 的检查少跑 `Strict` 和试点 parity，约 14 分钟（836 秒）。
  - 失败时，快测试的失败约 5 分钟内报出（原来约 28 分钟），Play Mode 测试的失败约 9 分钟内。
  - 每次请求少等约 5 秒的轮询。
  - 测过的 tree 被再次提交时，状态几秒钟内贴好（历史重放：三天 14 次）。
  - 合计：带 parity 的检查从约 57 分钟（12-06 23:45 那批，Editor 已有约 375 次 reload）降到约 25–30 分钟（新 Editor：编译 2、快测试 4、Play Mode 3–4、重烘 2、回放 10、parity 约 10–21、冒烟 2）；不带 parity 的检查降到约 22–25 分钟。
- **代价与已知上限**：
  - parity 运行时，`Library/PhysicsReplay/osxeditor-arm64.strict.json`（`Strict` 写的报告）不再更新；需要它的人单独跑 `Strict`。
  - 每次检查多一次 Editor 退出和启动（不到一分钟），Editor 日志每次检查都轮转，`int-editor.prev.log` 只保留上一次检查的日志。
  - category 名在 `PhysicsReplayTests.cs` 和 `test_plan.py` 里各写一遍，没有检查把两边绑在一起。改了名的后果只是失去跳过和排序：测试仍然全部会跑，`test_test_plan.py` 证明了这一点。
  - 已通过 tree 的记录信任通过时的结果；不稳定的测试在那一次碰巧通过，后来同内容的 head 不会再暴露它（这和对同一个 head 不重跑是同一个约定）。
  - 需要重新审视的信号：检查里出现新的慢测试（看 `Timing:` 行，考虑给它加 category）；reload 的变慢被修好（这时可以放宽 N）；parity 不再覆盖 `Strict`，比如二进制一侧不再对基线比较、或者改成按 filter 抽样，这时 `COVERED_BY_PARITY` 必须清空。

## Verification

- `python3 -I -B -m unittest discover -s tools/ci -p 'test_*.py'`：`test_test_plan.py`（分组、跳过、退回一次请求、两种列表格式），`test_editor_reset.py`（达到 N 次 reload 时先请退出再换新 Editor，不到 N 或不给参数时保留），`test_local_unity_check.py`（合并 main 后同一个 tree 命中，换 checks key、main 动了之后合进新 main、冲突、提交不存在时不命中，记录只保留最新若干行），`test_unity_test_run.py`（快轮询不计入上限），`test_affected.py`（`test_plan.py` 选中 Unity 和 parity，它的测试文件不选中）。
- 合入后每次检查的日志里有 `Timing:` 行，`~/rs-logs/editor-restarts.log` 里有 `has reloaded its domain N times` 行；`Logs/local-unity-check/editor.json` 每行一次请求，带每个测试的时长。
