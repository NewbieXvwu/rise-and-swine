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
- **编译必须是这一次检出的**（GPT-6.2-sol 审 #509）。两个 Editor 都要满足，判据都来自 Unity 自己的回答（12-10 重新上线时改，见下面"上线事故"）：
  - 重编译前先删掉 Pipeline 的状态文件 `Temp/pipeline_recompile_status.json`，上一次编译的"成功"不能冒充这一次；
  - `unity recompile` 之后，`recompile_status` 没有编译错误；
  - 再发一次 `script recompile` 请求，Unity 回答 `up_to_date`：它刷新了检出、没有要编译的东西、也没有遗留的编译错误（这个回答不看导入，排除导入靠的是每次请求前的就绪等待）。回答 `compiling`（又找到要编的）或没回答，就等 Editor 就绪后再问，最多三轮；
  - `tools/ci/compiled-scripts.eval` 核对通过：每个 Editor 程序集都已生成，没有已删除的源文件；`Assets/` 下参与编译的脚本列表的哈希，等于被测 tree 用 `git ls-tree` 列出的 `.cs` 列表的哈希。
  - `unity recompile` 的退出码只记进日志，不作判据；文件时间也不比。

  拒绝重编译的 Editor 回答不了 `up_to_date`（请求被拒），状态文件也已删掉，所以仍会失败；int2 那一半因此由 int 补跑。

### 上线事故（12-10 18:50 合并，20:4x 回滚 #512，本 PR 重新上线）

#509 合并、`run-check.sh` 导出 `LOCAL_UNITY_CHECK_PARTNER` 后，每次 Unity 检查都失败，队列把 PR 全部打回。两种失败，原因都在上面的"编译新鲜"判据，与 int2、`editor_reset.py`、`CFFIXED_USER_HOME`/`RS_SIM_PORT` 无关：

- **"The recompile did not run (exit 12): 未找到项目 …-int 的 Pipeline 实例"**。`unity recompile` 先触发编译，再轮询状态；编译成功后的域重载会先删掉 Editor 的描述文件 `Library/Pipeline/.unity-pipeline-port`（Pipeline 文档：重载前删除，重载后重写），CLI 恰好在这时轮询，就报"找不到实例"、退出 12。编译其实跑完了。证据：
  - int 的 Editor（PID 83993，19:18:45 启动）整段时间都在，描述文件也在；回滚后旧代码 20:36 那次通过的检查，`Logs/local-unity-check/compile.txt` 里同样是这条退出 12 的错误，int2 的 `compile.txt` 也是。旧代码一直用 `|| true` 忽略这个退出码，#509 才把它变成失败。
  - Pipeline 的 `eval-usage.jsonl` 里，每次退出 12 的检查都在 Resolve 之后约 16 秒就走到了收尾，没有走到 `compiled-scripts.eval`。
- **"The Editor's assemblies are not built from this checkout's scripts (stale: … is newer than …)"**。`compiled-scripts.eval` 要求每个程序集比它的每个源文件新。但源文件的内容回到 Unity 已经编译过的内容时（同一个 PR 先在批次里、再单独检查；一次合并冲突后被重置；检出后又放回 main），Unity 不会重写那个程序集（输出逐字节相同），源文件却因为 git 重写而更新。证据：
  - 回滚后 int 上 `MessageReceivers.cs`（16:34:33）仍比 `RiseAndSwine.Messages.dll`（16:18:09）新，而旧代码在这个状态下通过了 450 个 Edit Mode 测试；
  - 在 int2 的真 Editor 上复现（持 int2 的锁，一次短会话）：把 `MessageReceivers.cs` 原样重写一遍，`script recompile` 回答 `compiling`、状态 `completed`，`RiseAndSwine.Messages.dll` 却没被重写（还是 19:25:40），eval 报 "stale: Assets/Scripts/Messages/MessageReceivers.cs is newer than RiseAndSwine.Messages"。
  - 上面写过的 12-10 试验"touch 一个源文件后报 stale"，正是这个误报，当时被当成了想要的行为。

修复后在 int2 的真 Editor 上又跑了一遍新判据：原样重写后，`unity recompile` 退出 0，确认请求一轮就回答 `up_to_date`，eval 的脚本列表哈希和 tree 的一致。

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
- **记录文件**：passed-trees 和 passed-level-inputs 在 flock 下原地追加和裁剪。
- **检查 main 本身**：`local-unity-check.sh main` 检查 `origin/main`，测的和贴状态的都是开头读到的那个提交（中途 main 动了也不换）。`main` 检查从不走"同样的文件已经通过"的捷径（DeepSeek 审 #509）：它的改动列表为空，所以选中全部阶段；而同一个 tree 的记录，可能来自一个选得更少的单 PR 检查。已安装的队列不会用到这个模式。
- **队列本身不在这个 PR 里改**（2026-12-10 拆分）：审查过程中一起写的队列状态改动——批次只合并一部分后先查 main（`main-unchecked`）、main 失败后停止合并（`main-broken`）、合并到一半被杀的标记（`merging.txt`）、账本加锁——每一轮审查都又找出新的状态路径（合并后状态查询失败、队列被 SIGKILL 后旧的合并进程还在合并、标记写失败、出队早于记录等），而且大多已安装的队列本来就有。为了让并行测试组先上线，这些全部移到单独的后续任务：草稿和全部未决问题在 `~/rs-logs/queue-hardening/`。#509 只要求 `run-check.sh` 多导出一个 `LOCAL_UNITY_CHECK_PARTNER`，已安装的 `queue.sh` 不变，合并语义与今天完全相同；`run-check.sh` 打印给队列的行和退出码不变。
- **批次里的"不改 Unity 文件"捷径**：只要有一个成员需要 Unity，所有成员都合进被测 tree；只有全部成员都不改 Unity 读的文件时（纯文档批次），才整批跳过（GPT-6.2-sol 审 #509）。一个成员单看不改 Unity 文件，放到批次里却可能改：一个改 `docs/x`，另一个把 `docs/x` 挪进 `Assets/`，批次里就有了改过的 `Assets/x`；反过来也一样。只有整批合并才看得出来。上一版逐成员按"批次链"分类，只覆盖了其中一个方向，现在不再需要。代价是：已经通过的 PR 和一个纯文档 PR 同批时，也要重跑一次 Unity。

## Alternatives considered

- **推测合并列车**：两个 Editor 各查一批，后一批叠在前一批的计划合并上。被否，两轮审查找到的漏洞都列在[那篇笔记](../../rejected/process/2026-12-10-speculative-merge-train.md)里。
- **两个 Editor 各自独立查两批，都基于当前 main**：被否，因为后合并的一批测过的 tree 不是合并出来的 tree。
- **int2 的一半由 run-check.sh 在外面协调**：被否。状态贴出、批次失败语义、冲突处理都在 `local-unity-check.sh` 里，放在外面就得把这些重写一遍。
- **按测试程序集或按类别细分、动态均衡**：被否。目前只有两类慢测试（物理回放、parity），按计划阶段切开已经接近均衡；细分要改 `unity_test_plan.py` 的计划格式。

### 当前队列的已知漏洞

已移到 `~/rs-logs/queue-hardening/README.md`，和队列状态草稿放在一起（`merge-h2.sh` 只信 head 上的状态、同样文件捷径在选测试之前、`queue.txt`/`parked.txt` 丢行，以及 GPT-6.2-sol 最后一次检查找到的几处）。其中"同样文件捷径在选测试之前"在 `local-unity-check.sh` 里，修的时候改仓库。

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
- 同一文件里还覆盖：编译被拒、编译一直不收敛、编译的脚本列表不是这个 tree 的（int 自己失败，int2 则交给 int 补跑）；CLI 在域重载时丢了 Editor（退出 12）或一开始就找不到它，两个 worktree 里都照常通过；同一个 PR 第二次检查时脚本比没被重写的程序集新，照常通过（替身 Editor 只在脚本内容变了时才写程序集；这两个测试在 #509 原来的代码上复现了两种事故失败）；构建目标未知；int2 只有 Skipped 的回放；int2 拒绝测试请求；批次链分类；main 中途移动时状态贴在被测提交上。
- 已安装的队列：`~/rs-logs/queue-tests/installed.sh` 用替身把已安装的 `queue.sh`（只改了固定路径）跑了三个场景：一批通过后全部合并；中间成员停放时第一个合并、最后一个重查后合并；批次失败后各自单独检查，好的那个合并。说明见 `~/rs-logs/README-parallel-test-groups.md`。
