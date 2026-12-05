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
- bash 只在它正等的命令返回后才执行 trap：信号落在一次 `unity` 调用或 `$(...)` 里时，退出会晚这一次调用，不会丢，外层超时照样结束运行。

## Alternatives considered

- **按运行 ID 认领测试结果。** 最直接；但 `com.unity.pipeline` 的状态文件不带运行 ID，只能靠同一时间只有一个检查驱动 Editor。
- **继续修目录锁加 PID。** 不用新工具，shell 里就能写；前几轮已经补过"两个等待者同时接管""`mkdir` 与写 PID 之间被覆盖""PID 复用后一直等"，每一处都要再加一层判断，而内核锁根本没有这些状态。
- **把锁的描述符传给命令，让锁活到命令和它所有子孙都结束。** 持锁进程被杀时锁也不丢；但检查里启动的 Editor 会继承描述符，锁就永远不放。改为持锁进程独占描述符、命令跑在自己的进程组里。
- **放锁时保证 Editor 空闲（先前几轮的做法）。** 下一个持锁者不必检查；但 Editor 是独立的长期进程：外层脚本可能先死、Editor 不在命令的进程组里、CLI 调用可能挂住，放锁一方总有一条路径漏掉。宽限期后杀进程组的机制也因此去掉。改为拿锁一方检查并在必要时换掉 Editor。
- **按 `realpath` 后的字符串比较进程的 `-projectPath`。** 上一轮的做法；但 `realpath` 保留目录项的大小写，大小写不敏感卷上 `-projectpath …/INTEGRATION` 的 Editor 看不见，还会删掉它的锁文件、再启动一个；把参数截到第一个 `" -"` 也会把 `int -backup` 的 Editor 当成 `int` 的而发信号。改为按文件身份比较每个可能的结尾。
- **在 macOS 上读进程真正的参数向量（`sysctl KERN_PROCARGS2`）。** 能精确知道参数在哪里结束；但要用 ctypes 解析内核结构，macOS 和 Linux 各写一份，而候选结尾加文件身份已经不会认错，说不清时停下。
- **传入的工作区是符号链接或不是规范路径就拒绝运行。** 规则更简单；但合并队列现在就是经符号链接传路径的，拒绝会让每次检查都失败，而且挡不住"Editor 是经符号链接打开的"那一侧。改为两侧都解析成真实路径再比较。
- **拿锁时只取消、不换 Editor。** 不必重启 Editor；但挂住或不回答的 Editor 取消不了，只能换。
- **截图的锁由 `capture.py` 自己用 `fcntl` 取。** 少一个进程；但锁和信号处理就有了两份，超时和信号走的放锁路径与检查不同。改为截图在 `editor_lock.py` 下重新运行自己，共用一条路径。

## Consequences

- **收益**：两个检查不会再同时驱动集成 Editor，测试结果不会贴错提交；锁不需要任何"过期判断"；不管上一个持锁者怎么结束，下一个开始干活时 Editor 都是空闲的。
- **代价**：上一个持锁者留下停不掉的活时，下一个检查要多等一次 Editor 启动。放锁时只是尽力：提前结束的检查在极端情况下可能在测试还没完全停下时就把工作区放回 `origin/main`，那次检查本身已经失败，下一个持锁者会先重置 Editor。持锁进程被 SIGKILL 仍会提前放锁（威胁模型之外，文档里写明）。`run-check.sh` 改用新锁之前，新旧两种锁并存，由持 `flock` 的进程维护旧目录。

## Verification

- `tools/ci/test_editor_lock.py`（真进程）：两个持锁者不重叠；`--wait` 到时退出 75 且什么都不跑；持锁进程被 SIGKILL 后两个等待者依次拿到锁；死掉的旧式主人与两个等待者；活着的旧式主人被等待；祖先的旧式锁不被碰；嵌套调用不死锁；被 SIGTERM/SIGALRM 的持锁者在命令清理完之前不放锁；收到 SIGTERM 立刻死掉的外层脚本不会让锁在它的检查清理完之前放掉；变量里的 PID 不是锁文件记的就不算；按 PR 描述改过的 `run-check.sh` 经 `perl alarm` 启动的嵌套检查直接沿用它的锁。
- `tools/ci/test_editor_reset.py`（替身 `unity` 命令和替身 Editor）：空闲的 Editor（结束的运行、`error`、没有运行时 CLI 报 `no_tests` 并退出 1）不被动；只留下 Play 模式时停掉它、留着原 Editor；上一个持锁者被杀在测试中途时，取消之后的 `cancelled` 不算空闲，Editor 被换掉，旧 Editor 的 `Temp/` 测试文件一并删掉；上一个持锁者留下的 `cancelled` 状态同样不算空闲；停不下来、不回答、或者没有 Editor 时换一个新的；经符号链接传入工作区时，以真实路径打开它的空闲 Editor 不被动、CLI 调用用的是真实路径；经符号链接（且用 Hub 的小写 `-projectpath`）打开的 Editor 先被结束，新 Editor 以真实路径启动；按真实路径找到的进程不包括前缀相同的另一个工作区；有进程打开工作区时 `start` 不启动 Editor；删锁文件之后才出现的 Editor 也挡在启动之前；路径里带 `" -backup"` 的工作区按它指的目录找到；`int` 与 `int -backup` 都存在时 `int -backup` 的 Editor 不收到信号、重置失败；大小写不同的拼法是同一个工作区（大小写敏感卷上跳过）；不在锁下拒绝运行；下一个持锁者先重置 Editor，再发自己的请求。替身 `unity` 的 `status --until-ready` 等替身 Editor 记完日志、重置完状态才返回（真的 CLI 也等 Editor 能回答）：替身 Editor 与重置并行运行，之前重置可能在它半启动时轮询完，或者在它写日志之前就返回，2026-12-05 GitHub 上 `test_a_cancelled_run_is_not_idle_and_the_editor_is_replaced` 的一次失败就是这样（同一份测试在前一个提交上通过，本地和 Linux 容器里反复跑都通过；让旧的替身 Editor 启动时先睡 0.3 秒，六个换 Editor 的测试全部失败，新的替身照样通过）。
- `tools/ci/test_unity_test_run.py`：不在锁下（包括抄了别人的变量）不发请求、也不碰对方的状态文件；在锁下的第二个检查等第一个结束；提前结束的检查会请求取消测试。
- `tools/screenshots/test_capture_lock.py`：对截图的持锁进程发 SIGTERM、或截图超时，Play 模式先停，等着的下一个用户才拿到锁；上一个持锁者留下的 Play 模式在截图开始前被停掉。
