# Agent Note: 一次检查的测试分到两个集成 Editor 上并行跑

Status: implemented

## Problem

本机合并队列一次只用一个集成 Editor 检查一批（最多 5 个 PR）。12-10 上午每小时约合并 3 个 PR，队列里排着约 40 个；M5 Pro（15 核、48 GB）检查期间 CPU 约 78% 空闲。

先试过的[推测合并列车](../../rejected/process/2026-12-10-speculative-merge-train.md)让第二个 Editor 在前一组的计划合并上检查下一组。它改变了合并语义，每轮审查都找出新的状态组合漏洞，已被否。

目标不变：提高吞吐，同时合并语义和今天完全相同。

## Decision

### 同一批次，两个 Editor 各跑一半测试

队列仍是一次检查一批、在 `origin/main` 上检查，合并方式和今天一样（`merge-h2.sh` 不改）。变化只在 `tools/ci/local-unity-check.sh` 内部：

- `run-check.sh` 在 `~/rise-and-swine-int2` 存在时设 `LOCAL_UNITY_CHECK_PARTNER`。没有这个变量时，一切照旧。
- 检查照常在 int 上合并这一批。之后它启动第二个 Editor 的那一半，并在合并提交上等它：`editor_lock.py --worktree <int2> --wait 120 -- local-unity-check.sh --part <合并提交> <int2>`，单独一个进程组。两个 worktree 共用一个对象库，合并提交在 int2 里也能直接检出。
- **int**：重编译、首批 Edit Mode 测试（计划的 "first" 阶段）、Play Mode 测试、选中时的全量重烘焙、冒烟测试。
- **int2**：重编译、慢的物理回放（计划的 "last" 阶段）、选中时的 parity 检查。
- 按 Timing 行分配：
  - 首批 Edit Mode 约 125 秒，Play Mode 约 170 秒，重烘焙约 80 秒，冒烟约 1 分钟；
  - 物理回放约 280 秒（PhysicsReplay 加 PhysicsReplayCoveredByParity），parity 约 500 秒（选了 parity 时，CoveredByParity 那组不跑）。
  - 重烘焙放 int，是因为 parity 已经让 int2 成为较长的一边。
- int2 那一半把结果写进文件 `passed <tree> <通过数> <构建目标>`，不贴任何状态。
- int 等它结束后检查三件事：
  - 两边测的是同一个 tree、同一个构建目标；
  - 合并两边的 Edit Mode 结果，再用 `unity_test_plan.py --verify` 核对整个计划；
  - 两边都通过才贴状态，而且只贴一次，与今天完全相同。
- int2 那一半有测试失败（Edit Mode 测试或 parity）时，整次检查失败，失败状态写明 "(in the second worktree)"。只有真正跑了的测试失败才算：int2 拒绝启动测试请求、构建目标不对（它在跑测试之前，先拿自己 Editor 的构建目标和 int 传来的比）、编译不新鲜，都按"没有结果"处理，由 int 补跑。int2 的 Edit Mode 结果和 int 的合在一起，走同一道"计划里每个测试都跑了且 Passed"的核对（#506）。所以 int2 里只有 Skipped 的回放组，同样让检查失败。
- **编译必须是这一次检出的**（GPT-6.2-sol 审 #509）。两个 Editor 都要满足：
  - `unity recompile` 的退出码为 0；
  - `recompile_status` 是 `completed` 或 `up_to_date`；
  - `tools/ci/compiled-scripts.eval` 核对通过：每个 Editor 程序集都比它的每个源文件新，没有已删除的源文件；`Assets/` 下参与编译的脚本列表的哈希，等于被测 tree 用 `git ls-tree` 列出的 `.cs` 列表的哈希。

  12-10 在 int2 的真 Editor 上试过：只改一行注释、重编译后，`Assembly-CSharp.dll` 也会重写（比源文件新）；不变时状态是 `up_to_date`；899 个脚本和 git 列表完全一致；touch 一个源文件后报 stale。之前不看退出码，一个拒绝重编译、却回答上次编译成功的 Editor 也能贴成功。
- int2 在持锁期间就把自己的 Edit Mode 结果复制到 int 的结果目录，int 不读 int2 worktree 里那个固定路径的文件（锁交出后，它可能已属于下一个持锁者）。
- 构建目标未知时，哪怕两边都是未知，也算不一致；而且不写通过记录，免得两个"未知"互相命中。
- 两边的 Unity Editor 也必须相同：int2 在结果里报自己的 `editor_identity`（版本和可执行文件的哈希），和 int 的不同就由 int 补跑（DeepSeek 审 #509）。失败时也一样：int2 报来的失败只有在同一个 tree、同一个已知的构建目标、同一个 Editor 上，而且测试真的跑完了才算 PR 的失败。parity 请求被拒（BUSY、没开始），或者 `completed` 却一个测试也没跑，都不算测试失败，由 int 补跑；只有 parity 测试本身跑了且 Failed 才算（GPT-6.2-sol 审 #509）。
- int2 的结果文件每次检查一个（`partner-<pid>.result`），开始时删掉旧的：被杀的旧一半不会写进这一次的结果。第二个信号（立即退出）连 int2 那一半也一并结束，不再让它带着 int2 的锁继续跑。
- **int2 那一半自己看门**（GPT-6.2-sol 第三轮）：int 被 SIGKILL 时，它的退出处理不会运行，也就不会给 int2 那一半发信号；那一半在自己的进程组里，会带着 int2 的锁一直跑完。现在 int 启动它时传 `LOCAL_UNITY_CHECK_PARENT=<pid>|<启动时间>`，那一半每 5 秒看一次：父进程没了（按 PID 加启动时间认，PID 被复用也不会认错），或者 2400 秒内还没走到测试（`LOCAL_UNITY_CHECK_PART_SETUP_SECONDS`，重编译自己最多 1800 秒），就给自己发 SIGTERM，走正常的退出处理：放回 int2 的 worktree，交出锁。setup 超时的情况下 int 拿不到结果，自己补跑那一半。
- 收尾时 worktree 放不回 `origin/main`（比如有 `index.lock`），会打到日志和 `editor-restarts.log` 里，不再静默；下一次检查开头的重置会再失败，int2 的那一半于是由 int 补跑。
- 以下情况 int 自己补跑那一半，等同今天的行为：
  - int2 不存在；
  - int2 的锁 120 秒内拿不到；
  - int2 的 Editor 无法置空或中途退出；
  - 测试之前的步骤失败；
  - 报来的 tree 或构建目标不同。
- **停止**：int 这一边收到信号时，给 int2 那一半的 `editor_lock.py` 发一次 SIGTERM，等它把 int2 的 worktree 放回去、交出锁（最多 150 秒），再结束剩下的一切。不能发第二个信号，因为第二个信号会让对方的退出处理立即结束、来不及收尾；`end_descendants` 因此跳过那棵进程树（`spared_descendant`）。

### 两个 Editor 互不干扰

- **锁**：每个集成 worktree 一把锁（见[内核锁](2026-12-05-integration-editor-flock.md)）。
- **用户目录**：`editor_reset.py` 启动 `rise-and-swine-int<N>` 的 Editor 时设 `CFFIXED_USER_HOME=<worktree>/Logs/home`。否则两个 Editor 共用 `~/Library/Application Support/NewbieXvwu/Rise and Swine`（存档、设置、每次测试运行的 `TestResults.xml`）。12-10 在 int2 上试跑时，`PhysicsReplayTests.SimHostInvariance` 就是因为 int 同时写的 `TestResults.xml` 而失败。
- **端口**：同时设 `RS_SIM_PORT=47610+N`。两个 SimHost 都监听 47610 时，int2 的试跑失败了，还让 int 上正在检查的 #503 假失败了一次。
- 已在跑却没带这两个变量的 Editor 会被换掉。进程环境在 macOS 上用 `ps -E` 读，在 Linux 上读 `/proc/<pid>/environ`。
- **PlayerPrefs** 由 cfprefsd 按真实用户管理，隔离不了。断言"原版 InstallId 不变"的三处测试保持严格，不放宽（GPT-6.2-sol 指出，放宽会漏掉"原来没有 ID 时的第一次写入"）。三处是 `ModLoaderSessionPlayTests` 的两个测试和 `PlayModeSmokeTestSupport.VanillaInstallIdUnchanged`。保持严格是安全的，因为 int2 的那一半根本不碰原版 InstallId：它只跑 `PhysicsReplayTests` 里的回放和 parity，这些测试进 Play 模式之前都先 `BeginAutomationSessionState()`，自动化会话只用临时 ID（`InstallId.GetOrCreate` 的 Automation 分支），从不写 PlayerPrefs。会写原版 ID 的检查末尾冒烟、以及上面三个测试，都在 int 里按顺序跑。剩下的干扰只可能来自代理自己的 Editor，这是原有情况。

### 顺带修的几处

- **改动文件**：现在按 "main 对与 main 的合并结果"（`--no-renames`）算，不再看 PR 自己的三点 diff。main 把 `docs/x` 挪进 `Assets/`、PR 改 `docs/x` 时，原来会判成"不改 Unity 文件"而跳过（GPT-6.2-Astra 审 #504 复现）。
- **checks key** 包含 Editor 的构建目标：
  - 持锁时问活的 Editor（重置后再问一次，记录用这个）；
  - 锁前捷径不能给别人正在用的 Editor 发请求，于是用上一次持锁检查问到的值。
- **记录文件**：passed-trees 和 passed-level-inputs 在 flock 下原地追加和裁剪，`~/rs-logs/checkpy-cache.sh` 的账本也一样。
- **检查 main 本身**：`local-unity-check.sh main` 检查 `origin/main`，测的和贴状态的都是开头读到的那个提交（中途 main 动了也不换）。一批只合并了部分被测成员时（后面的成员被拒、停放或中止），main 停在一个没人测过的 tree 上。这是原有的漏洞，是推测列车的审查暴露出来的。`main` 检查从不走"同样的文件已经通过"的捷径（DeepSeek 审 #509）：它的改动列表为空，所以选中全部阶段；而同一个 tree 的记录，可能来自一个选得更少的单 PR 检查（PR 单独通过、批次里后面的成员没合并、main 正好等于那个 PR 的 tree）。

  **"main 要先查"是一个文件，不是队列里的一行**（GPT-6.2-sol 对 #509 的最终检查）。原来队列在 `queue.txt` 队首放一行 `main`：这一行被取走之后、检查结束之前，`merging.txt` 已删、`main-broken` 还没建，队列这时被杀，重启后就直接合并下一个 PR，main 根本没查；写回这一行的 `mv` 失败时也照样往下合并。现在：
  - 需要查 main 时，原子地（先写临时文件再 `mv`）创建 `~/rs-logs/main-unchecked`：批次只合并了部分被测成员；启动时发现 `merging.txt`（合并到一半被杀，attention 写明那一批，没合并的成员由人重排，不做要联网的恢复）；main 检查通过但不算数。写不了这个文件，队列写 attention 后退出，不往下合并。
  - 每一轮开头，只要 `main-unchecked` 或 `main-broken` 在，这一轮就只查 main，不合并别的。只有 `main-broken`（没有 `main-unchecked`）时，main 没动就不查，停止合并等人；main 动了（有人手工合并修复）才再查。
  - 只有有效的通过（检查前后两次 fetch 都成功，`origin/main` 仍是被测提交）才删掉 `main-unchecked` 和 `main-broken`；main 动了或 fetch 失败，两个文件都保留，再查一次。检查失败把 `main-unchecked` 换成 `main-broken`（被测提交）并写 attention，在 main 通过之前队列不再合并任何东西；也可以手工删掉 `main-broken`。Editor 退出（exit 4）只重试一次，同一个 main 第二次就当失败处理。
  - 结果只看开头的 `PR main exit <n>:`，后面的说明里出现 "exit 0" 也不会被当成通过。
  - 一批的崩溃安全按这个顺序：第一次合并前写 `merging.txt`；合并完先建 `main-unchecked`（部分合并时），再把没合并的成员写回 `queue.txt`，最后删 `merging.txt`。任何一步写失败，队列写 attention 后退出，`merging.txt` 留着，下次启动能看到。
  - `queue.txt` 里遗留的 `main` 行直接丢掉。
- **批次里的"不改 Unity 文件"捷径**：只要有一个成员需要 Unity，所有成员都合进被测 tree；只有全部成员都不改 Unity 读的文件时（纯文档批次），才整批跳过（GPT-6.2-sol 审 #509）。一个成员单看不改 Unity 文件，放到批次里却可能改：一个改 `docs/x`，另一个把 `docs/x` 挪进 `Assets/`，批次里就有了改过的 `Assets/x`；反过来也一样。只有整批合并才看得出来。上一版逐成员按"批次链"分类，只覆盖了其中一个方向，现在不再需要。代价是：已经通过的 PR 和一个纯文档 PR 同批时，也要重跑一次 Unity。
- **`front()` 丢 PR**：队列只剩这一行时，`front()` 会把 PR 丢掉（grep 找不到行，后面的 `&& mv` 就不执行），已修。

## Alternatives considered

- **推测合并列车**：两个 Editor 各查一批，后一批叠在前一批的计划合并上。被否，两轮审查找到的漏洞都列在[那篇笔记](../../rejected/process/2026-12-10-speculative-merge-train.md)里。
- **两个 Editor 各自独立查两批，都基于当前 main**：被否，因为后合并的一批测过的 tree 不是合并出来的 tree。
- **int2 的一半由 run-check.sh 在外面协调**：被否。状态贴出、批次失败语义、冲突处理都在 `local-unity-check.sh` 里，放在外面就得把这些重写一遍。
- **按测试程序集或按类别细分、动态均衡**：被否。目前只有两类慢测试（物理回放、parity），按计划阶段切开已经接近均衡；细分要改 `unity_test_plan.py` 的计划格式。

### 当前队列的已知漏洞（不在 #509 里修）

下面三处在已安装的队列里本来就有，#509 既不加重也不修，留给后续 PR（GPT-6.2-sol 审 #509 第三轮）：

- **`merge-h2.sh` 信的是 PR head 上的状态，不是被测的 tree。** 它只看 head 上的 `local-unity-tests`，再确认 head 没动。检查之后 main 动了（手工合并或别的 PR），它在新 main 上只跑一次 `check.py` 就合并：落到 main 上的 tree 没有经过 Unity 检查。
- **"同样的文件已经通过"的捷径在选测试之前就走了。** `local-unity-check.sh` 先用 `head_passed` 跳过 tree 已通过的 PR，之后才决定 `bake` 和 `parity`。如果之前那次通过选的阶段更少（没重烘焙、没 parity），而当前基底的改动本该选上，这些阶段就被跳过。
- **`queue.txt` 和 `parked.txt` 会丢行。** 去重（`awk ... > queue.txt.dedup && mv`）和其他改写 `queue.txt` 的地方，会丢掉在读和 `mv` 之间别人追加的行；停放循环在 `gh pr view` 失败时，把仍是 OPEN 的 PR 当成已关闭丢掉。

## Consequences

- **收益**：
  - 按 12-10 的 Timing 行估计，普通批次约 10.5 分钟降到 7–8 分钟（回放的约 5 分钟移出关键路径）；
  - 带 parity 的批次约 18 分钟降到 12–13 分钟；
  - 合并语义完全不变；
  - int2 缺失或出故障时自动退回今天的单 Editor 行为。
- **代价与已知上限**：
  - 两个 Editor 同时检查合计约 15 GB 内存（12-10 实测：int 8.1 GB，int2 7.0 GB）；
  - int2 有自己的 Library 和用户目录，共 2.1 GB；
  - int2 会多做一次重编译和 bundle 暂存，与 int 的那份同时进行，不占关键路径；
  - 带 parity 时 int2 那一边更长，int 会空等几分钟；
  - int 的 Editor 仍和代理自己的 Editor 共用真实存档目录、SimHost 默认端口和 PlayerPrefs，这是原有情况；
  - 估计值还没有用真实的双 Editor 检查端到端测过：只在 int2 上单独试跑过（10.5 分钟），没动队列的 int。
- **出现以下信号时重访**：
  - 某一半经常补跑（int2 不稳定）；
  - 两边耗时差距超过约 3 分钟（重新分配）；
  - 内存压力让检查变慢。

## Verification

- `tools/ci/test_local_unity_check_editor_exit.py` 用两个替身 Editor 验证以下情况：
  - 两半都通过：回放只在 int2 跑，状态贴一次；
  - int2 的回放失败：检查失败，不在 int 重跑；
  - int2 不存在；
  - int2 报了另一个 tree；
  - int2 报了另一个构建目标；
  - int2 的锁被占：这三种情况都由 int 补跑；
  - int2 的 parity 请求 `completed` 却没跑测试：不算测试失败；
  - int 被 SIGKILL：int2 那一半自己停下、放回 worktree、交出锁；
  - int2 的 setup 超时：由 int 补跑；
  - 检查中途被停：两个 worktree 都放回 main，int2 的锁交出；
  - `main` 检查；
  - 改名进 `Assets/` 不再被跳过。
- `test_editor_lock.py`、`test_editor_reset.py`、`test_local_unity_check.py` 覆盖每个 worktree 一把锁、用户目录与端口、构建目标进 checks key、并发追加不丢行。
- 同一文件里还覆盖：编译被拒、程序集陈旧（int 自己失败，int2 则交给 int 补跑）；构建目标未知；int2 只有 Skipped 的回放；int2 拒绝测试请求；批次链分类；main 中途移动时状态贴在被测提交上。
- 队列脚本：`~/rs-logs/queue-tests/scenarios.sh`（基本；部分合并后先查 main；main 失败后停止合并、手工修复后重查并继续；只剩一行时的 `front()`；合并到一半被杀，先查 main；写回队列时被杀，标记仍在；main 检查期间 main 动了，没有 `main-broken` 也先重查；通过后 fetch 失败，`main-broken` 保留；查 main 时被杀，重启后先再查 main；状态文件写不了时队列停下），说明见 `~/rs-logs/README-parallel-test-groups.md`。
