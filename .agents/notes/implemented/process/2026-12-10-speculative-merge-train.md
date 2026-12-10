# Agent Note: 合并队列的推测合并列车：多个集成 Editor 同时检查

Status: implemented

## Problem

本机合并队列一次只用一个集成 Editor（`~/rise-and-swine-int`）检查一组（最多 5 个 PR）：一次检查约 20–25 分钟，合并循环每合并一个 PR 再花 1–2 分钟，期间 Editor 空着。12-10 上午每小时约合并 3 个 PR，队列里排着约 40 个。机器是 M5 Pro（15 核、48 GB），检查期间 CPU 约 78% 空闲。

不能简单地让两个 Editor 各自独立检查两组：两组都在同一个 `origin/main` 上测，先合并的一组改变了 main，后一组合并后的 tree 就不是它测过的 tree。合并队列一直守着的不变量是"GitHub 合并出来的 tree 就是本机 Unity 检查通过的 tree"，独立并行会破坏它。

## Decision

### 列车

- **槽位。** `~/rs-logs/train-slots.txt` 列出集成 worktree（第一行是 `~/rise-and-swine-int`；缺省为它加上存在时的 `~/rise-and-swine-int2`）。每个槽位有自己的 Editor、锁和 Editor 日志，一次检查一组。
- **计划。** 列车为空时，下一组以当时的 `origin/main` 为基底；否则以前面最后一组的计划尾为基底。`~/rs-logs/train.py plan` 用 `git merge-tree` 把组里的 PR 依次合到链上（12-05 到 12-09 main 上 137 个 GitHub 合并提交的 tree 都等于 merge-tree 的结果），给每个 PR 记下合并前、后的提交（`<pr> <head> <before> <after>`）；合不上的 PR 标为 `x`，不进链。
- **检查的就是要合并的。** 检查带 `LOCAL_UNITY_CHECK_BASE=<基底>`、`LOCAL_UNITY_CHECK_HEADS=<计划的 head>`（PR 之后再推的 head 不算）、`LOCAL_UNITY_CHECK_DEFER=<文件>`（状态不贴到 GitHub，先写进文件，通过时还写下实际测过的 tree）。脚本取自计划基底的 `tools/`，即这一组合并时 main 上会有的检查脚本：前面某组改了检查脚本，后面的组已经按新脚本检查。
- **严格按顺序处理，只看本组的记录。** 第一组检查结束后：
  1. 贴出它扣下的状态。每条只贴一次，记在 `posted` 里，重启后不重贴；有一条没贴成功就留着这一组以后再试，在此之前不合并任何东西。
  2. 检查失败时照旧处理：批量的成员拆开单独检查，单个 PR 与 main 冲突时先 catch-up。
  3. **证明。** `train.py proof <测过的 tree> <计划尾>`：两者的 `git diff --name-only --no-renames`（改名记两端）经 `affected.py unity` 判断，不能含 Unity 读的文件。批量检查会把"不改 Unity 文件"的成员排除在被测 tree 之外，这一步保证它们在链上的合并确实不碰 Unity 文件。证明不成立时，各成员单独重查。
  4. **全组就绪才合并。** 每个成员先过 `train-merge.sh ready`：PR 打开、不是草稿或 needs-review、head 仍是计划的、基底是 main（叠放的 PR 允许是前面成员的分支）、Repository checks 通过、check.py 在计划的合并上通过（`checkpy-cache.sh`，账本里多半已经有）。有一个不就绪，整组一个都不合并：它按原因停放、catch-up、排回队首或进 attention，其余成员回去重新检查。Repository checks 还在跑时整组等着，以后再试。
  5. **只合到计划的 tree 上。** `train-merge.sh merge` 先等 GitHub 的可合并性稳定，然后取远端；只有 main 的 tree 等于该成员计划的合并前 tree 时，才 `gh pr merge --match-head-commit <计划的 head>`，之后再把 GitHub 的合并提交和计划比对（父提交是刚才看到的 main 和 head，tree 等于计划的合并后 tree）。不符就是别人的合并插了进来：写 attention、建 `~/rs-logs/train/stopped`，列车停下，等人看过后删掉这个文件。
- **后面的组。** 一组没有按计划全部合并（失败、证明不成立、有成员不就绪、合并被拒）时，停掉它后面所有组的检查（向它们的 `editor_lock.py` 发 SIGTERM），它们的队列行按原样排回队首、在本组退回的行之后。排在后面的组检查失败时，立刻停掉它后面的组，并且在它被处理之前不在它后面安排新组。
- **重叠。** 第一组通过时，先给空闲槽位安排下一组，再处理第一组的合并，所以下一次检查在合并期间就开始了。列车里最多 `TRAIN_DEPTH`（默认 4）组。
- **崩溃恢复。** 组目录先写下要取的队列行，再从 `queue.txt` 删除（中间被杀只会留下重复行，去重会删掉，不会丢）。每个组记下检查进程和等待它的子 shell 的 PID 与启动时间；两者都不在却没有结果时，记为"worker lost"，按原样排回队首。处理到一半被杀时，重启后已合并的成员会被跳过。
- **`own` 行**只在列车为空时排在队首，用第一个槽位和 PR 自己的脚本。#504 之前的旧脚本不认识 DEFER，会直接贴状态，也不写测过的 tree；这时取它的计划合并（即它测的"与 origin/main 合并"）作为测过的 tree。
- 去掉了 `already checked on this head`：它不知道那次成功是在哪个基底上测的。同样的 tree 会由锁前捷径（#412）在几秒内按计划基底认出来。
- **锁前的捷径（#412）。** `local-unity-check.sh --shortcut-only` 在拿锁之前，就给不改 Unity 文件、或合并结果已通过过的 PR 定状态。在列车里它继承 BASE、HEADS、DEFER，按计划基底判断，状态同样先扣下。"改了哪些文件"现在按"基底 vs 与基底的合并"算（`--no-renames`），不再看 PR 自己的三点 diff：基底把 `docs/x` 挪进 `Assets/`、PR 改 `docs/x` 时，PR 自己的 diff 只有 `docs/`，合并后改的却是 `Assets/x`（Astra 审 #504 复现）。
- **共用记录。** 所有槽位用第一个 worktree 的 `Logs/local-unity-check/` 记已通过的 tree 和关卡输入（`LOCAL_UNITY_CHECK_LEDGER`），追加和裁剪在文件锁下原地进行，两个检查同时写不会丢行；check.py 的账本 `~/rs-logs/checkpy-passed.txt` 同样处理。checks key 包含 Editor 可执行文件的哈希，以及这个 worktree 上次完整检查时读到的构建目标（`Logs/local-unity-check/build-target`）。
- `snapshot-main.sh` 在合并之后到后台跑，同时只跑一个；跑的时候又有合并，就在它结束后再跑一次。原来队列里的 `merge-h2.sh` 不变，列车不用它。

### 不变量

一个 PR 只在 main 的 tree 等于计划中它合并前的 tree 时合并，合并后 main 的 tree 等于计划中它合并后的 tree。一组全部合并后 main 的 tree 就是计划尾，它与这一组的检查实际测过的 tree 只差在 Unity 不读的文件上。组里有成员不能合并时一个都不合并，所以 main 不会停在一组中没人测过的前缀上；只有别人的提交插进来（检查与 `gh pr merge` 之间的一两秒，GitHub 没有"只在 base 是某提交时合并"的选项）才会这样，那时写 attention。

### 每个槽位的 Editor 有自己的用户目录和端口

同一台机器上所有打开本项目的 Editor 都用同一个 `~/Library/Application Support/NewbieXvwu/Rise and Swine`（`Application.persistentDataPath`）：测试和检查末尾的冒烟测试会写 `Progress.dat`、`Settings.xml`，每次测试请求结束还会写 `TestResults.xml`。12-10 第一次在 int2 上真实试跑时 int 正在跑队列的检查，结果 `PhysicsReplayTests.SimHostInvariance` 失败，差别正是 int 写的 `TestResults.xml`。第二次试跑两个 Editor 的 SimHost 都监听 47610，int2 失败，还让 int 上同时检查的 #503 假失败了一次。

所以 `editor_reset.py` 启动 `rise-and-swine-int<N>` 的 Editor 时设两个变量：

- `CFFIXED_USER_HOME=<worktree>/Logs/home`：macOS 按它给出主目录，`persistentDataPath` 和 Unity 的按用户缓存都落到那里。
- `RS_SIM_PORT=47610+N`：给 SimHost 换一个端口。

`HOME`、许可证和 PlayerPrefs 不变（PlayerPrefs 由 cfprefsd 按真实用户管理；12-10 在 int2 上实测确认）。没带这两个变量的 int<N> Editor 会在重置时被换掉：macOS 用 `ps -E` 读进程环境，Linux 读 `/proc/<pid>/environ`。第一个 worktree 的 Editor 不变。

PlayerPrefs 仍然共用。`ModLoaderSessionPlayTests.AutomationOverridesActiveJsonAndNeverWritesVanillaInstallId` 原来要求原版 InstallId 在测试前后不变，另一个 Editor 恰好在中间创建这个键时就会误报。现在它在原来有 ID 时仍要求不变；原来没有时，只要求它不是本次 automation 会话的临时 ID。

### 仓库里的改动

- `tools/ci/editor_lock.py`：名为 `rise-and-swine-int<N>` 的 worktree 各有一把锁（`/tmp/rs-local-check-int<N>.flock`，自己的排队目录，没有旧式锁目录）。`rise-and-swine-int` 和任何其他目录用原来的锁。`--worktree` 或 `RS_EDITOR_LOCK_WORKTREE` 选锁；嵌套的 `--check` 查的是祖先持有的那把锁。
- `tools/ci/editor_reset.py`：
  - 要求持有它所重置目录的锁；
  - Editor 日志按目录分；
  - int<N> 的 Editor 带自己的用户目录和 SimHost 端口启动，缺了就换掉。
- `tools/ci/local-unity-check.sh`：
  - 按项目目录取锁（`--shortcut-only` 不取）；
  - 支持 `LOCAL_UNITY_CHECK_BASE`、`_HEADS`、`_DEFER`（含测过的 tree）、`_LEDGER`；
  - 改动文件按与基底的合并算；
  - 完整检查后记下构建目标。
- `tools/ci/local-unity-check-worktree.sh`：
  - `worktree_reset` 和 `head_passed` 可接一个基底提交；
  - checks key 含构建目标；
  - 记录在文件锁下追加和裁剪。
- `Assets/Tests/ModLoader/Editor/ModLoaderSessionPlayTests.cs`：InstallId 的断言（上一节）。
- 队列脚本在仓库外：`~/rs-logs/queue.sh`、`run-check.sh`、`checkpy-prefixes.sh`、`checkpy-cache.sh`，新的 `train.py`、`train-merge.sh`。说明、安装和回滚步骤见 `~/rs-logs/README-merge-train.md`，回归场景在 `~/rs-logs/train-tests/`。

### 实测（12-10）

- **第二个 worktree** `~/rise-and-swine-int2`：检出、Library 和用户目录共 2.1 GB（第一个是 3.5 GB，Library 2.0 GB，不是此前估计的 10 GB 以上）。batchmode 首次导入约 4 分钟，期间第一个 Editor 正在跑真实检查。
- **只用 int2 的真实试跑**（状态只写进文件）：#382 #389 叠在 #499 #500 的计划合并上。前两次失败（见上一节）；第三次在隔离之后通过，用时 10.5 分钟，期间 int 在检查 #412。
- **内存**：
  - 一次检查中，Editor 进程树的 RSS 在 7–10 GB 之间；
  - int2 首次导入时峰值 13.3 GB，两个 Editor 合计峰值约 20.7 GB；
  - 两个都在检查时合计约 14.9 GB。
  - 当时整机已用 46 GB，swap 5 GB 且没有增长。第三个 Editor 还要 7–13 GB，所以默认 N=2；N 在 `train-slots.txt` 里加行即可。
- **吞吐**（估计）：两组都通过时，两个槽位每 ~25 分钟合并约 10 个 PR，是原来（每 ~30 分钟 5 个）的约 1.7–2 倍。

## Alternatives considered

- **两个 Editor 各自独立检查两组，都基于当前 main** — 最简单。被否：后合并的一组合入的是已经包含前一组的 main，测过的 tree 不是合并出来的 tree。
- **下一组在合并收尾时才开始（只用一个 Editor，见 [本机检查提速](2026-12-07-local-check-speed.md)）** — 不需要第二个 Editor。被否：只省下合并循环那几分钟，检查本身仍然串行，机器大部分空闲。
- **推测组跑完后在真实 main 上再跑一次正常检查，靠 `passed-trees.txt` 命中** — 不需要扣下状态。被否：被排除的不改 Unity 文件的成员合并后 tree 与测过的不同，永远命中不了；确认检查还要等槽位的锁。
- **按 main 的 first-parent 历史验证（本 PR 的第一版：锚点 + `train.py verify`，按成员标 u/n）** — 能精确表达"只允许缺不改 Unity 文件的成员"。被否：Astra 审 #504 时用桩复现了几个问题，tree 比较和"全组就绪"一并消掉了它们：
  - u/n 标记按 PR 自己的三点 diff 算，改名进 `Assets/` 的情况会误标为 n；
  - 不查 first parent，靠第二父提交走到锚点的历史也能通过；
  - 验证在最长 2 分钟的可合并性等待之前做；
  - 合并时读 GitHub 上的旧状态（失败状态没贴成功时，会用同一个 head 以前的绿色状态合并）。
- **一组里有成员不能合并时，先合并能合并的** — 原来队列的做法。被否：A 引入回归、B 修复，A+B 通过；A 合并后 B 被停放，main 就停在没人测过的 A 上。
- **第三个集成 Editor（N=3）** — 列车对 N 没有限制。被否作为默认值：两个 Editor 检查时已合计约 15–21 GB，再加一个会持续换页。

## Consequences

- **收益**：
  - 两个 Editor 同时检查，预计合并吞吐约为原来的 1.7–2 倍；
  - Unity 检查期间别处推到 main 的提交现在会被发现；
  - 合并只依据本组的记录，不依据 GitHub 上的状态；
  - 一组不会只合并一部分；
  - 顺带修掉三个旧缺陷：`front()` 在队列只剩这一行时会把 PR 丢掉；锁前捷径把"挪进 `Assets/` 的文件"判成不改 Unity；共用记录裁剪时会丢掉另一个检查刚追加的行。
- **代价与已知上限**：
  - 一个成员不就绪，整组都回去重新检查；
  - "repo checks 还在跑"会让队首的组等着（检查槽位照常工作）；
  - 第一组之后的组，要等前面的组处理完才在 GitHub 上看到状态；
  - `own` 行要等列车排空；
  - 旧版 own 脚本不写测过的 tree，这时取它的计划合并；
  - PlayerPrefs 仍共用（上一节）；
  - 第一个 worktree 的 Editor 仍和代理自己的 Editor 共用真实的存档目录和 SimHost 端口，这是原有情况。
- **出现以下信号时重访**：
  - 因不就绪或证明不成立而整组重查的比例很高；
  - 内存压力导致检查变慢；
  - 出现 "MERGED, NOT AS PLANNED"。

## Verification

- `python3 -I tools/check.py` 会跑以下测试：
  - `tools/ci/test_editor_lock.py`：每个 worktree 一把锁、嵌套 `--check`；
  - `test_editor_reset.py`：锁、日志、用户目录和端口、换掉缺环境的 Editor；
  - `test_local_unity_check.py`：重置到基底、按基底查已通过的 tree、checks key 含构建目标、并发追加不丢行；
  - `test_local_unity_check_editor_exit.py`：第二个槽位的完整检查写下测过的 tree、按基底走锁前捷径、改名进 `Assets/` 不被跳过、检查计划的 head。
- 队列脚本的回归场景见 `~/rs-logs/train-tests/scenarios.sh`，每个 Astra P1 一个，另有基本通过和批失败两个。去掉"证明"或"就绪"后，对应场景都会失败。
