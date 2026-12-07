# Agent Note: 集成 Editor 的内核锁与提前结束时的收尾

Status: implemented

## Problem

集成 Editor（`../rise-and-swine-int`）同时被合并队列（`~/rs-logs/run-check.sh` 调 [`tools/ci/local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh)）和按 AGENTS.md 干活的 agent 使用。原来的锁是目录加 PID：`mkdir /tmp/rs-local-check.lock` 后写 `pid`，等待者读 PID 判断主人死没死，死了就删掉重建。

这套办法有几处会出错：两个等待者读到同一个死 PID，都删锁、都 `mkdir` 成功；进程在 `mkdir` 与写 PID 之间停住时，别人读到空 PID 把锁当成过期的；PID 被复用后等待者一直等一个无关的进程。锁不住的后果在测试结果上：流水线的 `test status` 不带运行 ID（只在自己的请求文件里记），两个检查共用一个 Editor 时会读到对方的结果，一次 PR 的状态就可能贴到另一次提交上（[关卡烘焙试点](../architecture/2026-12-04-level-baker-pilot.md)的"以后何时跑"一节说明了按名字认结果的部分）。

另一处是提前结束：`run-check.sh` 用 `perl alarm` 给检查设超时，检查的退出处理会把工作区切回 `origin/main`，而这时 Unity 测试可能还在读工作区；`capture.py --editor` 超时或被终止时，Play 模式可能还在截图，锁却已经放了。几轮评审都在想办法让"放锁时 Editor 一定空闲"成立，每一轮都还有漏洞（外层脚本先死、Editor 不在命令的进程组里、CLI 调用超时），因为 Editor 是一个独立的、长期运行的进程，放锁的一方保证不了它。

## Decision

### 锁：`tools/ci/editor_lock.py`

- `python3 -I tools/ci/editor_lock.py [--wait 秒] -- <命令>` 对 `/tmp/rs-local-check.flock`（普通文件，没有就建）取 `fcntl.flock(LOCK_EX)`，把命令作为子进程运行，命令结束后放锁并以它的退出码退出；`--wait` 到时不运行命令、退出 75。锁由内核随持锁进程释放，没有要读的 PID、要接管的过期锁或被复用的 PID。锁文件的描述符不传给子进程，所以检查里启动的 Editor 不会一直占着锁。
- 命令及其子孙看到 `RS_EDITOR_LOCK_HELD=<锁文件>:<持锁进程>`，持锁进程拿到锁后把自己的 PID 写进锁文件。`--check` 只在变量里的 PID 等于锁文件里记的、该进程是调用者的祖先、并且锁确实被持有时成功；抄来或编出来的变量不算。嵌套调用（已经在锁下的脚本再调一次）直接运行命令，不等自己。
- 命令跑在自己的进程组里。SIGTERM、SIGINT、SIGHUP 和 SIGALRM（`perl alarm` 的超时）转给整个进程组（SIGALRM 转成 SIGTERM），所以收到信号就立刻死掉的外层脚本（`run-check.sh`）和它启动的检查都收到。锁一直持有到命令退出；收到过信号时，还等进程组里其余进程退出，最多 `RS_EDITOR_LOCK_DRAIN` 秒（默认 120），让检查的退出处理（把工作区放回去）独自跑完。持锁进程自己被 SIGKILL 时锁会在命令还在跑时释放：要停就停命令，不停持锁进程。
- 过渡：`run-check.sh` 在本 PR 合并时改用这个锁（PR 描述里写了它怎么调用）。在那之前，持锁进程还按旧规矩建 `/tmp/rs-local-check.lock/pid`（写自己的 PID，命令结束时删掉）：活着的旧式主人（不是自己的祖先）就等它，死掉的（包括没人收尸的僵尸进程）只由持 `flock` 的那一个进程删掉；旧式主人是自己的祖先（还没改的 `run-check.sh`）就不碰它。`run-check.sh` 改完后这段可以删掉。

### 谁在锁下

- `local-unity-check.sh` 和 `capture.py --editor` 不在锁下时就在锁下重新运行自己（`exec`，PID 不变），于是它们是持锁进程的子进程，"命令退出前不放锁"对它们成立。按 PR 描述改过的 `run-check.sh` 持锁并把检查作为子进程启动，检查用 `--check` 认出祖先的锁，不再取一次。
- `unity-test-run.sh` 不在锁下就不发测试请求（记为"未开始"）。
- AGENTS.md 的 Unity 一节要求 agent 把对集成 Editor 的任何会话包在 `editor_lock.py` 里，不再手工使用旧目录。

### 拿锁时保证 Editor 空闲，放锁时尽力而为

- 保证放在拿锁的一方：`tools/ci/editor_reset.py <工作区>` 在拿到锁之后、碰 Editor 和工作区之前运行（`local-unity-check.sh` 和 `capture.py --editor` 自己调用；它不在锁下就拒绝运行）。Editor 只有明确回答空闲才算空闲：有进程打开这个工作区；测试状态是结束了的运行（`completed`、`error`）、`no_tests` 或从没有运行，不管 CLI 的退出码；Editor 是 `ready` 且 Play 模式 `stopped`。`cancelled` 不算：取消请求一发出状态就写成 `cancelled`，测试框架之后还要用几帧拆掉运行、恢复场景（`TestRunnerApi`、`RestoreSceneSetupTask`），而这个状态之后不会再变成"结束"，所以取消过的运行总是以换掉 Editor 收场。不空闲就取消正在跑的测试、停 Play 模式，有限次轮询仍不空闲、或者 Editor 不回答、或者没有 Editor，就结束打开这个工作区的 Editor（按 `-projectPath` 找，先 TERM 后 KILL），删掉旧 Editor 留在 `Temp/` 里的锁文件和测试请求、状态文件（否则新 Editor 会报告一个在跑或已取消的运行），按 `run-check.sh` 的方式启动一个新的批处理模式 Editor（自己的会话，日志在 `~/rs-logs/int-editor.log`，记一行到 `~/rs-logs/editor-restarts.log`），等它就绪并空闲。上一个持锁者不管是怎么结束的，它留下的东西都不会和这一个的工作重叠。
- 工作区一律按真实路径比较。2026-12-06 00:28 合并队列从 `/private/tmp` 下的临时 worktree 运行本 PR 的脚本，传进来的是 `/private/tmp/rise-and-swine-int`（指向集成 worktree 的符号链接）；`editor_reset.py` 用 `pgrep -f "-projectPath <传入路径>"` 找不到以 `/Users/newbiexvwu/rise-and-swine-int` 打开的 Editor（PID 9012），当成"没有 Editor"，又启动了第二个批处理 Editor，两个 Editor 共用一个 Library，第二个随后让 eval 报了 NRE。现在 `editor_reset.py` 先把传入的路径 `realpath`，再用 `ps -A -ww -o pid=,command=` 列出所有进程，按文件身份（`os.path.samefile`）判断每个进程的 `-projectPath`（不区分大小写，Hub 写的是 `-projectpath`）是不是这个工作区：符号链接、大小写不敏感卷上的另一种拼法都算同一个；导入子进程（AssetImportWorker）也带 `-projectPath`，一并算在内。`ps` 用空格拼接参数，路径里的 `" -"`（例如叫 `int -backup` 的检出）和下一个选项分不开，所以参数之后每个 `" -"` 和行尾都是可能的结尾；只有是已存在目录的候选才算。一个进程的候选里既有这个工作区、又有别的目录（`int` 和 `int -backup` 都存在时 `int -backup` 的 Editor）时说不清它开的是哪个：不发信号、不启动，记一行并失败；候选里没有这个工作区的进程永远不会收到信号。启动新 Editor 时，删旧 Editor 的 `Temp/UnityLockfile` 之前和启动之前各再查一次，只要有进程打开这个工作区就不删、不启动、记一行并失败。最后一次查看与启动之间仍有窗口：Hub 或手工在这时打开工作区，就会有两个 Editor；关掉它需要 Editor 配合（Unity 自己的锁文件刚被我们删掉），而集成 worktree 上只有持锁的脚本会启动 Editor，所以接受这个窗口，不再加机制。`local-unity-check.sh` 用 `pwd -P`、`capture.py --editor` 用 `realpath`，让所有 `unity` CLI 调用都用 Editor 打开的那个路径。
- `local-unity-check.sh` 先判断"这些 PR 都不改 Unity 读的文件"（直接报成功），之后才重置 Editor、碰工作区：只改文档的检查不会因为 Editor 的问题失败。判断之前写日志目录和 `git fetch` 都不碰工作区里的文件，无害；`run-check.sh` 在只改文档的检查之前也会重置 Editor，这也可以接受：坏掉的 Editor 反正会让下一个改 Unity 文件的 PR 失败。
- 已知的限制：旧检查只有在它的外层包装被信号杀掉、而它自己还在跑时，才会活过它的锁（锁跟着包装进程走，新的持锁者会开始工作）。在我们的用法里没有人给持锁进程发信号，合并队列的超时用 `perl alarm` 执行检查本身，信号落在检查上，不落在包装上。不再为它加机制，只做两件事：AGENTS.md 写明"要停就停命令，不要单独杀 `editor_lock.py`"；`local-unity-check.sh` 的每一次贴状态（跳过、进行中、失败、成功）和每一次写工作区（重置 Editor 之前的静音、`worktree_reset` 与合并、退出处理在等完 Editor 之后的 `worktree_reset` 和 `worktree_silence`）之前都先用 `editor_lock.py --check` 确认自己还持着锁（`still_locked`），不持有就不贴、不写。
- 放锁的一方只尽力：`local-unity-check.sh` 把 ALRM、TERM、INT、HUP 都转成退出，退出处理取消正在跑的测试、停 Play 模式、短暂等一下，然后把工作区放回 `origin/main` 并关掉音频（#283 的 `worktree_reset`、`worktree_silence`）；重置 Editor 之前也先关一次音频，因为它可能在被 SIGKILL 的上一次检查留下的、还没静音的工作区上启动新 Editor；`capture.py --editor` 在超时和收到信号时停 Play 模式、短暂等一下再退出。`unity` CLI 调用超时按"没有回答"处理，不再让截图跳过收尾。
- bash 只在它正等的前台命令返回后才执行 trap。12-07 之前这里写的是"退出最多晚一次调用"，并不成立：测试轮询整个跑在 `state="$(run_tests …)"` 的子 shell 里，只发给检查进程本身的信号要等子 shell 轮询完（最长 2 小时）才处理。现在见下一节。

### Editor 中途退出与每个等待的上限（2026-12-07）

事故：12-07 一次由 agent 直接运行的 `local-unity-check.sh 346` 持锁约 1 小时 50 分钟，集成 Editor 早已不在。`~/rs-logs/int-editor.log` 停在 14:00:15，统一日志里同一秒有 `UnityMacCrashHandler` 启动，但 `~/Library/Logs/DiagnosticReports/` 里没有这次的 `.ips`（当天唯一的 `Unity-2026-12-07-004405.ips` 是 00:44 另一个 Editor 的 Analytics 栈溢出）。Editor 死后，CLI 的 `test status` 仍从上次运行留下的 `Temp/pipeline_test_status.json` 回答 `running`（没有 Editor 时则以退出码 12 回答 `EDITOR_NOT_RUNNING`），`wait_for_tests` 就一直轮询到 720 次上限；SIGTERM 之后退出处理的 `stop_editor_work` 又对死 Editor 轮询；合并队列和另外两个 agent 一直等到人工 `kill -9`。

- **判断 Editor 死了**：看进程，不看 CLI。`editor_reset.py --alive <工作区>` 用重置时同一套按文件身份的匹配（`editor_processes`），但只算 Editor 本身：导入子进程（命令行带 `-name AssetImportWorker…` 和 `-parentPid`）可能比 Editor 活得久，算上它们，崩溃的检查又会等到时间上限、按 PR 失败处理（GPT 审 #352）。有 Editor 打开这个工作区退出 0，没有退出 1；说不清时退出 2：`ps` 失败或没有输出，或者进程可能开着也可能没开（`int` 与 `int -backup` 的情形）。不需要锁。`unity-test-run.sh` 的 `editor_gone` 只在它退出 1 时算"死了"，说不清按活着处理，只有确定的回答才提前结束等待。重置本身也不再把 `ps` 失败当成"没有 Editor"（那样会在一个还开着的工作区上再启动一个），而是不发信号、不启动并失败。CLI 拒绝连接不单独算死：每次域重载时 Pipeline 服务器都会短暂不接受连接，CLI 自己会在进程还在时重试（`unity-cli` 技能 integration-advanced.md），进程还在而一直不回答的 Editor 交给下面的时间上限。
- **每个等待**：`wait_for_tests` 每次没拿到最终状态的轮询之后问一次 `editor_gone`，死了就以 `{"status":"editor exited"}` 结束。时间上限只兜"Editor 活着却不回答"，按测试自己允许的时长定，免得慢而健康的运行被误判：分组请求是 `UNITY_TEST_TIMEOUT`（默认 3900 秒，请求本身带 `--timeout 3600`，加五分钟），按名字跑的测试是 `UNITY_NAMED_TEST_TIMEOUT`（默认 7500 秒，平行检查的 `[Timeout]` 是 2 小时，全量重烘焙 30 分钟）。12-07 的日志里平行检查 759 秒、最慢的分组 276 秒。到时按原来的办法以最后一次状态失败。每次调用最多用到剩余时间（`seconds_before`），不会在上限之后再挂一整个调用。冒烟测试的两段轮询同样每次问 `editor_gone`，各自另有 `SMOKE_WAIT_SECONDS`（默认 300 秒），每次 eval 也只给剩余时间。`editor_ready` 等 Editor 就绪：CLI 的 `status --until-ready` 在 Editor 退出后也会等满它的 `--timeout`（等 Editor 出现），所以每次只问 `READY_SLICE_SECONDS`（默认 30 秒），其间看 Editor 还在不在，总共 `EDITOR_READY_SECONDS`（默认 600，CLI 默认 300 秒至今够用），活着却一直不就绪走 `fail`。每一次 `unity` 调用都套 `unity_within`（`perl alarm`，与 `run-check.sh` 同法），CLI 自己挂住也不会挂住检查。
- **列不出测试就失败**：Edit Mode 和 Play Mode 的测试列表请求失败、输出不是"每行一个带 `FullName` 的对象"或者一个都没有，检查都失败（Editor 已退出则按下一条以 4 结束），Play Mode 里没有非 `[Explicit]` 的测试也失败。原来列表失败与"这个分支还没有测试程序集"走同一个分支，整类测试被跳过、检查照样贴 `success`；重复的旧测试循环（见本节最后一条）把它掩盖了，GPT 审 #352 用替身复现了这条路径。能被检查的树都已经有两类测试。
- **不算 PR 的失败**：`fail()` 一开始先问 `editor_gone`，Editor 已退出就不贴状态，以退出码 4 结束，最后一行是 `Unity Editor exited during <步骤> (see <Editor 日志>)`，步骤由 `step` 变量记录（重编译、某组测试、冒烟测试等）。`set -e` 让某条命令在 `fail` 之外失败时，退出处理 `on_exit` 看退出码不是已知的几种（0–4、信号）且 Editor 已退出，同样改报退出码 4。和其它基础设施失败的现有约定一致：批量失败不贴状态，Editor 没了时 PR 的结果未知；单个 PR 开头贴的 `pending` 留着，由重跑覆盖。合并队列（`~/rs-logs/queue.sh`，不在仓库里）对退出码 4 把这一轮的 PR 按原样放回队首一次，同一个 head 第二次遇到就记入 `attention.md`，不再重跑：真是 PR 让 Editor 崩溃时，第二次会照样崩。队列在运行检查之前记下被测的 head，不在之后查：检查期间推上来的新 head 不该替旧 head 用掉重试。
- **信号**：bash 只在前台命令返回后才执行 trap，`wait` 内建命令则一收到被捕获的信号就返回。所以每个可能耗时的命令（每次 `unity` 调用、重置 Editor、轮询之间的睡眠）都放到后台再 `wait`（`interruptibly`、`unity_within`、`nap`）；要拿输出的调用不用 `$(...)`（检查会在前台等那个子 shell），而是 `unity_read` 把输出写进检查自己的临时目录再读回 `unity_output`；测试轮询改在检查自己的 shell 里跑（`run_tests`、`run_named_test` 把结果放进 `test_state`）。这样只发给检查 PID 的信号也立即处理（GPT 用 5 秒的重编译替身复现过原来的延迟，重编译的上限是 1800 秒）。`editor_lock.py` 一直把信号转给整个进程组，经由它的信号本来就能到达子进程，这次补的是直接发给检查的那种。
- **检查结束时什么都不留**：`editor_lock.py` 在检查退出后就把锁交给下一个持锁者（只有它自己转发过信号时才等进程组排空），所以检查起的东西不能比检查活得久。`on_exit` 一开始用 TERM 结束信号打断的那个调用或睡眠，收尾之后、退出之前再用 KILL 结束仍在跑的一切；"一切"按父子关系从检查的 shell 往下找（`end_descendants`，`pgrep -P` 逐层），子 shell 里嵌套的 CLI 调用也算。只杀直接子进程不够：GPT 复现过第二个信号之后，收尾里嵌套的 `unity` 进程在新持锁者拿到锁后还在跑。Editor 不在其中：`editor_reset.py` 以新会话启动它，并在返回前退出，Editor 就归 launchd 了。重置 Editor 本身也在后台跑（它可能启动 Editor 并等上 15 分钟），在装上 `on_exit` 之前先装一个只结束子孙的 EXIT trap：信号不必等它，它也不会在检查退出、锁交出之后接着跑。
- **退出处理有界，第二个信号立即退出**：`on_exit` 先用 `second_signal_exits` 重设 TERM/INT/HUP/ALRM，之后再来一个信号就用 KILL 结束检查起的一切（同上），并立即以该信号的退出码退出，不再放回工作区（下一个持锁者反正先重置 Editor 和工作区）。收尾里对 Editor 的两步（`stop_editor_work`、清 `RS_SAVE_DIR`）用 `run_interruptibly` 在后台跑、前台 `wait`；`stop_editor_work` 遇到已退出的 Editor 立即返回，否则所有调用都在 `UNITY_STOP_TIMEOUT`（默认 60 秒）之内结束，每次最多 `UNITY_STOP_CALL_SECONDS`（默认 20 秒）且不超过剩余时间；清 `RS_SAVE_DIR` 的 eval 在收尾时只给 20 秒，Editor 已退出就不发。
- `capture.py --editor` 的轮询（默认上限 4 小时）同样每次问 `editor_reset.py --alive`，Editor 退出时立即以 `Unity Editor exited during the capture (see …)` 失败，`capture.json` 已经写好、还在等 Play 模式停下时也一样；它的 `stop_editor_capture` 对已退出的 Editor 不再发请求。
- 顺带修掉一处合并错误：d999a3011（把 origin/main 合进保存基线的分支）把旧的 `for mode in editor playmode` 测试循环带了回来，之后每次检查把 Edit Mode 和 Play Mode 测试各跑两遍（队列日志里 #321 的总结同时有"317 editor tests passed"和"314 editor tests passed"），也让总耗时翻倍。现在只跑按计划分组的那一遍；`RS_SAVE_DIR` 在第一组测试之前设好，在平行检查之后清掉，让 `PartSampleTests` 落在这一遍里。

## Alternatives considered

- **按运行 ID 认领测试结果。** 最直接；但 `com.unity.pipeline` 的状态文件不带运行 ID，只能靠同一时间只有一个检查驱动 Editor。
- **继续修目录锁加 PID。** 不用新工具，shell 里就能写；前几轮已经补过"两个等待者同时接管""`mkdir` 与写 PID 之间被覆盖""PID 复用后一直等"，每一处都要再加一层判断，而内核锁根本没有这些状态。
- **把锁的描述符传给命令，让锁活到命令和它所有子孙都结束。** 持锁进程被杀时锁也不丢；但检查里启动的 Editor 会继承描述符，锁就永远不放。改为持锁进程独占描述符、命令跑在自己的进程组里。
- **用 CLI 的退出码 12（`EDITOR_UNREACHABLE`）判断 Editor 死了。** 不用多起一个进程；但域重载时 Editor 也会短暂拒绝连接，而崩溃后 CLI 对 `test status` 仍可能读文件回答 `running`，两边都会认错。改为看有没有进程打开工作区。
- **Editor 退出时贴 `error` 状态。** GitHub 的 `error` 正是"基础设施出错"的意思，PR 上也不会留一个没人跑的 `pending`；但现有约定里基础设施失败（批量失败、`set -e` 退出）都不贴，队列也只认 `success`。保持不贴，由队列重跑。
- **退出码用 75（`EX_TEMPFAIL`）。** 语义上合适；但 `editor_lock.py --wait` 到时已经用 75 表示"没拿到锁、什么都没跑"，两者要区别对待。改用 4，接在 2、3 之后。
- **放锁时保证 Editor 空闲（先前几轮的做法）。** 下一个持锁者不必检查；但 Editor 是独立的长期进程：外层脚本可能先死、Editor 不在命令的进程组里、CLI 调用可能挂住，放锁一方总有一条路径漏掉。宽限期后杀进程组的机制也因此去掉。改为拿锁一方检查并在必要时换掉 Editor。
- **按 `realpath` 后的字符串比较进程的 `-projectPath`。** 上一轮的做法；但 `realpath` 保留目录项的大小写，大小写不敏感卷上 `-projectpath …/INTEGRATION` 的 Editor 看不见，还会删掉它的锁文件、再启动一个；把参数截到第一个 `" -"` 也会把 `int -backup` 的 Editor 当成 `int` 的而发信号。改为按文件身份比较每个可能的结尾。
- **在 macOS 上读进程真正的参数向量（`sysctl KERN_PROCARGS2`）。** 能精确知道参数在哪里结束；但要用 ctypes 解析内核结构，macOS 和 Linux 各写一份，而候选结尾加文件身份已经不会认错，说不清时停下。
- **传入的工作区是符号链接或不是规范路径就拒绝运行。** 规则更简单；但合并队列现在就是经符号链接传路径的，拒绝会让每次检查都失败，而且挡不住"Editor 是经符号链接打开的"那一侧。改为两侧都解析成真实路径再比较。
- **拿锁时只取消、不换 Editor。** 不必重启 Editor；但挂住或不回答的 Editor 取消不了，只能换。
- **截图的锁由 `capture.py` 自己用 `fcntl` 取。** 少一个进程；但锁和信号处理就有了两份，超时和信号走的放锁路径与检查不同。改为截图在 `editor_lock.py` 下重新运行自己，共用一条路径。

## Consequences

- **收益**：两个检查不会再同时驱动集成 Editor，测试结果不会贴错提交；锁不需要任何"过期判断"；不管上一个持锁者怎么结束，下一个开始干活时 Editor 都是空闲的。
- **代价**：每次轮询多起一次 `python3 -I editor_reset.py --alive`（列一次进程，几十毫秒）；每次要输出的 CLI 调用多写读一个临时文件。Editor 一直活着却不回答时，测试请求要等满 `UNITY_TEST_TIMEOUT` 或 `UNITY_NAMED_TEST_TIMEOUT` 才失败，并按 PR 失败处理，和以前一样。Editor 退出后单个 PR 上的 `pending` 留到重跑为止。上一个持锁者留下停不掉的活时，下一个检查要多等一次 Editor 启动。放锁时只是尽力：提前结束的检查在极端情况下可能在测试还没完全停下时就把工作区放回 `origin/main`，那次检查本身已经失败，下一个持锁者会先重置 Editor。持锁进程被 SIGKILL 仍会提前放锁（威胁模型之外，文档里写明）。`run-check.sh` 改用新锁之前，新旧两种锁并存，由持 `flock` 的进程维护旧目录。

## Verification

- `tools/ci/test_editor_lock.py`（真进程）：两个持锁者不重叠；`--wait` 到时退出 75 且什么都不跑；持锁进程被 SIGKILL 后两个等待者依次拿到锁；死掉的旧式主人与两个等待者；活着的旧式主人被等待；祖先的旧式锁不被碰；嵌套调用不死锁；被 SIGTERM/SIGALRM 的持锁者在命令清理完之前不放锁；收到 SIGTERM 立刻死掉的外层脚本不会让锁在它的检查清理完之前放掉；变量里的 PID 不是锁文件记的就不算；按 PR 描述改过的 `run-check.sh` 经 `perl alarm` 启动的嵌套检查直接沿用它的锁。
- `tools/ci/test_editor_reset.py`（替身 `unity` 命令和替身 Editor）：空闲的 Editor（结束的运行、`error`、没有运行时 CLI 报 `no_tests` 并退出 1）不被动；只留下 Play 模式时停掉它、留着原 Editor；上一个持锁者被杀在测试中途时，取消之后的 `cancelled` 不算空闲，Editor 被换掉，旧 Editor 的 `Temp/` 测试文件一并删掉；上一个持锁者留下的 `cancelled` 状态同样不算空闲；停不下来、不回答、或者没有 Editor 时换一个新的；经符号链接传入工作区时，以真实路径打开它的空闲 Editor 不被动、CLI 调用用的是真实路径；经符号链接（且用 Hub 的小写 `-projectpath`）打开的 Editor 先被结束，新 Editor 以真实路径启动；按真实路径找到的进程不包括前缀相同的另一个工作区；有进程打开工作区时 `start` 不启动 Editor；删锁文件之后才出现的 Editor 也挡在启动之前；路径里带 `" -backup"` 的工作区按它指的目录找到；`int` 与 `int -backup` 都存在时 `int -backup` 的 Editor 不收到信号、重置失败；大小写不同的拼法是同一个工作区（大小写敏感卷上跳过）；不在锁下拒绝运行；下一个持锁者先重置 Editor，再发自己的请求。替身 `unity` 的 `status --until-ready` 等替身 Editor 记完日志、重置完状态才返回（真的 CLI 也等 Editor 能回答）：替身 Editor 与重置并行运行，之前重置可能在它半启动时轮询完，或者在它写日志之前就返回，2026-12-05 GitHub 上 `test_a_cancelled_run_is_not_idle_and_the_editor_is_replaced` 的一次失败就是这样（同一份测试在前一个提交上通过，本地和 Linux 容器里反复跑都通过；让旧的替身 Editor 启动时先睡 0.3 秒，六个换 Editor 的测试全部失败，新的替身照样通过）。
- `tools/ci/test_unity_test_run.py`：不在锁下（包括抄了别人的变量）不发请求、也不碰对方的状态文件；在锁下的第二个检查等第一个结束；提前结束的检查会请求取消测试。12-07 起（替身 Editor 是一个打开工作区的进程，测试杀掉它表示崩溃）：Editor 退出后，状态文件一直写着 `running` 的等待在第一次轮询就以 `editor exited` 结束；活着但一直不结束的运行在 `UNITY_TEST_TIMEOUT` 到时结束；只发给检查 PID（不经进程组）的 SIGTERM 在 10 秒内结束等待；`stop_editor_work` 对已退出的 Editor 不发任何请求，对停不下来的 Editor 在 `UNITY_STOP_TIMEOUT` 到时放弃；退出处理里第二个 SIGTERM 立即以 143 结束，后台的收尾命令被杀掉；消息格式与退出码 4。第二轮（GPT 审 #352 之后）：只发给检查 PID 的 SIGTERM 打断一个慢的前台 `unity` 调用，5 秒内以 143 退出，那个调用不再运行；第二个信号连收尾里嵌在 `$(...)` 中的 CLI 调用一起杀掉，退出后没有残留进程和临时目录（把 `descendants` 改成只找直接子进程时这条测试失败）；CLI 调用一直不返回时 `stop_editor_work` 在 `UNITY_STOP_TIMEOUT` 内结束。
- `tools/ci/test_local_unity_check_editor_exit.py`（端到端：裸仓库当 origin、集成工作区是它的克隆，替身 `gh` 记录贴出的状态，替身 `unity` 在替身 Editor 进程死后以 12 拒绝）：重编译时 Editor 崩溃，检查以 4 退出、最后一行是 `Unity Editor exited during the recompile (see …)`、只贴过 `pending`、工作区回到 `origin/main`；`status --until-ready` 谎报就绪、下一条命令在 `fail` 之外失败时同样如此；Editor 活着时的编译错误仍贴 `failure`、以 1 退出。同一份测试对 origin/main 的脚本运行：两个崩溃场景都以 12 退出、没有消息，每个还在收尾里对死 Editor 轮询约一分钟。第二轮：替身 CLI 像真的一样，在 Editor 不在时把 `status --until-ready` 的 `--timeout` 等满，重编译时崩溃的检查仍在一分钟内以 4 结束（就绪等待按切片问）；测试列表请求以 102 失败、或者列表为空，检查贴 `failure`、以 1 退出，没有发出任何 `test run`；列表时 Editor 崩溃以 4 结束；重编译要一分钟时，只发给检查 PID 的 SIGTERM 在 15 秒内让检查以 143 退出，重编译进程不再运行，只贴过 `pending`，工作区回到 `origin/main`。
- `tools/ci/test_editor_reset.py`：`--alive` 对有进程打开（经符号链接也算）、没有进程、说不清三种情况分别退出 0、1、2，不发任何 CLI 请求。`tools/screenshots/test_capture_lock.py`：截图中 Editor 退出时 10 秒内以 `Unity Editor exited during the capture` 失败。只剩导入子进程（`-name AssetImportWorker0 … -parentPid`）时 `--alive` 退出 1，重置的 `editor_processes` 仍然算上它；`ps` 失败时退出 2。`capture.json` 写好之后 Editor 退出，截图同样 10 秒内失败。
- `tools/screenshots/test_capture_lock.py`：对截图的持锁进程发 SIGTERM、或截图超时，Play 模式先停，等着的下一个用户才拿到锁；上一个持锁者留下的 Play 模式在截图开始前被停掉。
