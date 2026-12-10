# Agent Note: 合并队列的推测合并列车：多个集成 Editor 同时检查

Status: implemented

## Problem

本机合并队列一次只用一个集成 Editor（`~/rise-and-swine-int`）检查一组（最多 5 个 PR）：一次检查约 20–25 分钟，合并循环每合并一个 PR 再花 1–2 分钟，期间 Editor 空着。12-10 上午每小时约合并 3 个 PR，队列里排着约 40 个。机器是 M5 Pro（15 核、48 GB），检查期间 CPU 约 78% 空闲。

不能简单地让两个 Editor 各自独立检查两组：两组都在同一个 `origin/main` 上测，先合并的一组改变了 main，后一组合并后的 tree 就不是它测过的 tree。合并队列一直守着的不变量是"GitHub 合并出来的 tree 就是本机 Unity 检查通过的 tree"，独立并行会破坏它。

## Decision

### 列车

- **槽位。** `~/rs-logs/train-slots.txt` 列出集成 worktree（第一行是 `~/rise-and-swine-int`；缺省为它加上存在时的 `~/rise-and-swine-int2`）。每个槽位有自己的 Editor、锁和 Editor 日志，一次检查一组。
- **按顺序推测。** 列车为空时取的第一组在当时的 `origin/main` 上检查，这个提交钉住作为列车的锚点。之后每一组都在前面各组的**计划合并**上检查：`~/rs-logs/train.py plan` 用 `git merge-tree` 把每个 PR 依次合到链上（12-05 到 12-09 main 上 137 个 GitHub 合并提交的 tree 都等于 merge-tree 的结果），为每一步做一个提交；合不上的 PR 标为 `x` 不进链。`LOCAL_UNITY_CHECK_BASE=<该提交>` 让 `local-unity-check.sh` 把这一组合到它上面。
- **状态先扣下。** 列车的每次检查都带 `LOCAL_UNITY_CHECK_DEFER=<文件>`：不向 GitHub 贴任何状态，只把状态追加到文件里。组被处理时列车才贴出（每个 head 取最后一条）。没贴出的状态不会被 `already checked on this head` 或合并循环误用。
- **严格按顺序处理。** 第一组的检查结束后：`origin/main` 必须还是锚点，否则 main 被列车以外的东西动过，所有组按原样回到队首，什么都没贴。然后贴出它的状态，用原来的合并循环逐个合并。每次调 `merge-h2.sh` 都带 `MERGE_H2_TRAIN="<锚点> <pr>:<head>:<标记> ..."`（本组里排在它前面的计划成员），`merge-h2.sh` 在每次合并尝试前（和原有的 `mbase` 检查同一次 fetch 之后）跑 `train.py verify`。
- **后面的组。** 合并循环结束后对整组再跑一次 `train.py verify`：main 正是计划（允许缺 `n` 成员）时，锚点移到新的 `origin/main`，下一组保留；否则停掉后面所有组的检查（向它们的 `editor_lock.py` 发 SIGTERM，由它转给检查并等退出处理把 worktree 放回去），它们的队列行按原样排回队首、在本组退回的行之后。排在后面的组检查失败时，立刻停掉它后面的组，并且在它被处理之前不在它后面安排新组。
- **重叠。** 第一组通过时，先给空闲槽位安排下一组，再处理第一组的合并，所以下一次检查在合并期间就开始了。列车里最多 `TRAIN_DEPTH`（默认 4）组。
- **不变的部分。** `already checked on this head`（不检查、不占槽位）、`own` 行（只在列车为空时排在队首、用第一个槽位、用 PR 自己的脚本，旧脚本会直接贴状态）、停放、catch-up、Editor 退出重试、断网重试、`stale-success.txt`、attention 都照旧。`snapshot-main.sh` 改为合并后在后台跑（同时只有一个），排在第一个槽位的锁后面。
- **脚本副本。** 每次检查从 `origin/main` 的 `tools/` 副本运行（约 6 MB），所以检查进行中也能 fast-forward 主检出；`run-check.sh` 在主检出里运行（gh 靠工作目录找仓库），按路径调用副本里的脚本。
- **锁前的捷径（#412）。** `local-unity-check.sh --shortcut-only` 在拿锁之前就给不改 Unity 文件、或合并结果已通过过的 PR 定状态。在列车里它在槽位自己的 worktree 上跑，并继承 `LOCAL_UNITY_CHECK_BASE` 和 `LOCAL_UNITY_CHECK_DEFER`：排在后面的组按计划基底算改动文件、查已通过的 tree，状态同样先扣下。按 `origin/main` 算的捷径对叠在前车上的组是错的（它的合并基底不是 main），所以不按 main 算。
- **共用记录。** 所有槽位都用第一个 worktree 的 `Logs/local-unity-check/` 记已通过的 tree 和关卡输入（`LOCAL_UNITY_CHECK_LEDGER`）；checks key 包含 Editor 可执行文件的哈希，各槽位是同一个 Editor。

### 不变量：合并的 tree 就是检查通过的 tree

`train.py verify <锚点> <pr>:<head>:<标记>...` 只在下列条件全部成立时成功：`origin/main` 包含锚点；锚点之后的 first-parent 历史里每个提交都是"前一个提交"和"下一个计划成员的 head"的合并，并且它的 tree 等于 `git merge-tree` 对这两个父提交算出的 tree；计划里的 `u` 成员（改了 Unity 读的文件）不能缺，不论缺在中间还是末尾；`n` 成员（不改 Unity 读的文件）可以缺，批量检查本来就把这类成员排除在被测 tree 之外；计划外的提交（别人的合并、直接推送、顺序不同、`x` 成员）一律拒绝。

于是一个 PR 只在 main 正好等于"锚点 + 它前面的计划成员按序合并"时合并，这正是它的检查所合入的基底（`n` 成员的差别与今天批量合并的差别相同）。原来 `merge-h2.sh` 只检查 main 自它的 check.py 合并检查以来没动过；Unity 检查期间别处合并到 main 的情况以前不被发现，现在会被拒绝并重新检查。剩下的窗口和以前一样：最后一次 fetch 到 GitHub 建合并提交之间的一两秒，GitHub 没有"只在 base 是某提交时合并"的选项。

### 每个槽位的 Editor 有自己的用户目录

同一台机器上所有打开本项目的 Editor 共用 `~/Library/Application Support/NewbieXvwu/Rise and Swine`（`Application.persistentDataPath`）：测试和检查末尾的冒烟测试会写 `Progress.dat`、`Settings.xml`，每次测试请求结束还会写 `TestResults.xml`。12-10 第一次在 int2 上真实试跑时，int 正在跑队列的检查，int2 的 `PhysicsReplayTests.SimHostInvariance` 失败："A SimHost attempt changed the everyday profile"，差别正是 int 写的 `TestResults.xml`。这个测试在 89 秒内比较整个目录，两个检查同时跑时几乎必然撞上，别的读写存档的测试也可能互相看到对方的文件。

所以 `editor_reset.py` 启动 `rise-and-swine-int<N>` 的 Editor 时设 `CFFIXED_USER_HOME=<worktree>/Logs/home`（`Logs/` 被重置保留、被 git 忽略）：macOS 按它给出主目录，`persistentDataPath` 和 Unity 的按用户缓存都落到那里；`HOME`、许可证和 PlayerPrefs（由 cfprefsd 按真实用户管理）不变（12-10 在 int2 上实测：Editor 正常启动、CLI 能连上、`persistentDataPath` 指向新目录、`HOME` 与 `UserProfile` 仍是真实目录、PlayerPrefs 仍写进真实的 plist）。已经在跑、却没有这个变量的 int<N> Editor（例如在这项改动之前启动的）在重置时换掉（`ps -E` 能看到同一用户进程的环境）。第一个 worktree 的 Editor 不变，截图和代理照旧用真实目录。

### 仓库里的改动

- `tools/ci/editor_lock.py`：名为 `rise-and-swine-int<N>` 的 worktree 各有一把锁（`/tmp/rs-local-check-int<N>.flock`，自己的排队目录，没有旧式锁目录）；`rise-and-swine-int` 和任何其他目录用原来的锁，所以截图、代理的一次性会话、`snapshot-main.sh` 照旧用第一个 Editor。`--worktree` 或 `RS_EDITOR_LOCK_WORKTREE` 选锁；命令及其子孙看到该变量（第一个 worktree 时删掉），所以嵌套的 `--check` 查的是祖先持有的那把锁。由目录名决定、不是由变量单独决定，持锁者只能是该 worktree 自己的。合并队列的优先级语义不变（每把锁各自排队）。
- `tools/ci/editor_reset.py`：要求持有它所重置目录的锁；Editor 日志按目录分（`int-editor.log`、`int2-editor.log`）；`int<N>` 的 Editor 带自己的用户目录启动（上一节）。
- `tools/ci/local-unity-check.sh`：先解析参数、再按项目目录取锁；`LOCAL_UNITY_CHECK_BASE`、`LOCAL_UNITY_CHECK_DEFER`、`LOCAL_UNITY_CHECK_LEDGER`。`local-unity-check-worktree.sh` 的 `worktree_reset` 和 `head_passed` 可接一个基底提交。检查结束仍把 worktree 放回 `origin/main` 并关掉声音。
- 队列脚本在仓库外（`~/rs-logs/queue.sh`、`run-check.sh`、`merge-h2.sh`、`checkpy-prefixes.sh`、新的 `train.py`），说明、安装和回滚步骤在 `~/rs-logs/README-merge-train.md`。

### 实测（12-10）

- 第二个 worktree `~/rise-and-swine-int2`：检出 + Library + 用户目录共 2.1 GB（第一个是 3.5 GB，Library 2.0 GB，不是此前估计的 10 GB 以上）；batchmode 首次导入约 4 分钟（10:55:48 到 10:59:41，M5 Pro，此时第一个 Editor 同时在跑真实检查）。
- 只用 int2 的真实试跑（状态只写进文件）：#382 #389 叠在 #499 #500 的计划合并上。前两次分别撞上共享的存档目录和 SimHost 端口（见上一节；第二次还让队列里同时检查的 #503 假失败了一次）；第三次在隔离之后通过，用时 10.5 分钟（含一次 Editor 重启），期间 int 在检查队列里的 #412。
- 内存：一次检查中 Editor 进程树（含 import worker、DataStore、Burst）的 RSS 在 7–10 GB 之间，峰值约 10 GB；int2 首次导入时峰值 13.3 GB；两个 Editor 同时工作时合计峰值约 20.7 GB（int2 首次导入加 int 的检查），两个都在检查时约 14.9 GB（int2 7.0 GB，int 8.1 GB）。此时整机 `PhysMem` 46 GB used，压缩器约 10 GB，swap 用了 5 GB 且没有增长，`memory_pressure` 报 69% free。第三个 Editor 还要 7–13 GB，会把整机推进持续换页，所以默认 N=2；N 可以在 `train-slots.txt` 里加行配置（列车本身对 N 没有限制）。
- 吞吐（估计）：两组都通过时，一轮约等于一次检查加第一组的合并，第二组的合并和下一次检查重叠，两个槽位每 ~25 分钟合并约 10 个 PR，是原来（每 ~30 分钟 5 个）的约 1.7–2 倍。一组失败时，它后面的组作废（最多浪费一个槽位的一次检查），失败组的成员照旧拆成单独检查。

## Alternatives considered

- **两个 Editor 各自独立检查两组，都基于当前 main** — 最简单，不需要计划链和扣下状态。被否：后合并的一组合入的是已经包含前一组的 main，测过的 tree 不是合并出来的 tree，正好破坏合并队列的核心不变量；在合并时补跑一次检查又抵消了并行的收益。
- **下一组在合并收尾时才开始（只用一个 Editor，见 [本机检查提速](2026-12-07-local-check-speed.md)）** — 不需要第二个 Editor。被否：只能省下合并循环那几分钟（每组约 4–7 分钟），检查本身 20–25 分钟仍然串行，机器大部分空闲。
- **推测组跑完后在真实 main 上再跑一次正常检查，靠 `passed-trees.txt` 命中** — 不需要扣下状态，复用现有记录。被否：需要整批粒度的已通过 tree 查找（现在只查 main 加一个 PR）；`n` 成员合并后 tree 与测过的不同，永远命中不了；确认检查还要等槽位的锁，可能排在另一次 20 分钟的检查后面。直接验证 main 的历史（`train.py verify`）更快，也更严格。
- **按 tree 而不是按历史验证（main 的 tree 必须等于计划 tree）** — 更直接。被否：`n` 成员没合并时 tree 必然不同，按 tree 比就得在每个 `n` 成员失败时作废后面所有组；按历史验证能精确表达"只允许缺 `n` 成员"，并顺带确认每个合并提交都是 git 的合并结果。
- **第三个集成 Editor（N=3）** — 列车对 N 没有限制。被否作为默认值：实测两个 Editor 检查时合计约 21 GB，整机已用 46 GB、压缩 10 GB；再加 7–13 GB 会持续换页，反而拖慢所有检查。

## Consequences

- **收益**：两个 Editor 同时检查，预计合并吞吐约为原来的 1.7–2 倍；Unity 检查期间别处推到 main 的提交现在会被发现（以前会照样合并）；`front()` 在队列只剩这一行时会把 PR 丢掉的旧缺陷修掉了。
- **代价与已知上限**：PlayerPrefs 仍由所有 Editor 共用（游戏里只有 `InstallId` 和作弊菜单的 `DeleteAll` 用它，测试不碰）；第一个 worktree 的 Editor 仍和代理自己的 Editor 共用真实的存档目录，这是原有的情况，没有因列车变坏；多一个 worktree（2–3.5 GB 磁盘、空闲时约 4.5 GB 内存）；推测组在前面失败时整组作废；第一组之后的组只能在第一组处理完才贴状态，GitHub 上看到状态的时间变晚；`own` 行只能在列车为空时跑，会让列车先排空。`already checked on this head` 的成功状态和以前一样不记录它测时的基底，在列车里它可能排在更多合并之后才合并，属于原有的宽松，不比原来更弱。出现以下信号时重访：一组失败导致后面作废的比例超过约三成（应缩小推测深度或在批失败后不叠放单独检查）；内存压力导致检查变慢；GitHub 合并提交的 tree 与 merge-tree 不一致（`train.py verify` 会拒绝并在日志里写明）。

## Verification

- `python3 -I tools/check.py` 跑 `tools/ci/test_editor_lock.py`（每个 worktree 一把锁、其他目录用第一把、嵌套 `--check`）、`test_editor_reset.py`（只在自己 worktree 的锁下重置、各自的日志、int<N> 的 Editor 带自己的用户目录启动、没带的被换掉）、`test_local_unity_check.py`（重置到列车基底、按基底查已通过的 tree）、`test_local_unity_check_editor_exit.py`（第二个槽位的完整检查：合到基底上、状态写进文件、什么都不贴、记录进共用目录、用 int2 的锁）。
- 队列脚本的桩测试和一次只用 int2 的真实试跑见 `~/rs-logs/README-merge-train.md` 的 Tests 一节。
