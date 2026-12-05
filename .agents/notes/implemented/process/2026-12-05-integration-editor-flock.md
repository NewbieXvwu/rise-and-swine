# Agent Note: 集成 Editor 的内核锁与提前结束时的收尾

Status: implemented

## Problem

集成 Editor（`../rise-and-swine-int`）同时被合并队列（`~/rs-logs/run-check.sh` 调 [`tools/ci/local-unity-check.sh`](../../../../tools/ci/local-unity-check.sh)）和按 AGENTS.md 干活的 agent 使用。原来的锁是目录加 PID：`mkdir /tmp/rs-local-check.lock` 后写 `pid`，等待者读 PID 判断主人死没死，死了就删掉重建。

这套办法有几处会出错：两个等待者读到同一个死 PID，都删锁、都 `mkdir` 成功；进程在 `mkdir` 与写 PID 之间停住时，别人读到空 PID 把锁当成过期的；PID 被复用后等待者一直等一个无关的进程。锁不住的后果在测试结果上：流水线的 `test status` 不带运行 ID（只在自己的请求文件里记），两个检查共用一个 Editor 时会读到对方的结果，一次 PR 的状态就可能贴到另一次提交上（[关卡烘焙试点](../architecture/2026-12-04-level-baker-pilot.md)的"以后何时跑"一节说明了按名字认结果的部分）。

另一处是提前结束：`run-check.sh` 用 `perl alarm` 给检查设超时，检查的退出处理会把工作区切回 `origin/main`，而这时 Unity 测试可能还在读工作区；`capture.py --editor` 超时或被终止时，Play 模式可能还在截图，锁却已经放了。

## Decision

### 锁：`tools/ci/editor_lock.py`

- `python3 -I tools/ci/editor_lock.py [--wait 秒] -- <命令>` 对 `/tmp/rs-local-check.flock`（普通文件，没有就建）取 `fcntl.flock(LOCK_EX)`，把命令作为子进程运行，命令结束后放锁并以它的退出码退出；`--wait` 到时不运行命令、退出 75。锁由内核随持锁进程释放，没有要读的 PID、要接管的过期锁或被复用的 PID。锁文件的描述符不传给子进程，所以检查里启动的 Editor 不会一直占着锁。
- 命令及其子孙看到 `RS_EDITOR_LOCK_HELD=<锁文件>:<持锁进程>`，持锁进程拿到锁后把自己的 PID 写进锁文件。`--check` 只在变量里的 PID 等于锁文件里记的、该进程是调用者的祖先、并且锁确实被持有时成功；抄来或编出来的变量不算。嵌套调用（已经在锁下的脚本再调一次）直接运行命令，不等自己。
- SIGTERM、SIGINT、SIGHUP 和 SIGALRM（`perl alarm` 的超时）转给命令（SIGALRM 转成 SIGTERM），命令退出前锁一直在。命令跑在自己的进程组里；第一个信号之后 `RS_EDITOR_LOCK_GRACE` 秒（默认 900）还没退出，就杀掉整个进程组，等它没了才放锁。持锁进程自己被 SIGKILL 时锁会在命令还在跑时释放：要停就停命令，不停持锁进程。
- 过渡：`run-check.sh` 在本 PR 合并时改用这个锁（PR 描述里写了它怎么调用）。在那之前，持锁进程还按旧规矩建 `/tmp/rs-local-check.lock/pid`（写自己的 PID，命令结束时删掉）：活着的旧式主人（不是自己的祖先）就等它，死掉的（包括没人收尸的僵尸进程）只由持 `flock` 的那一个进程删掉；旧式主人是自己的祖先（还没改的 `run-check.sh`）就不碰它。`run-check.sh` 改完后这段可以删掉。

### 谁在锁下

- `local-unity-check.sh` 和 `capture.py --editor` 不在锁下时就在锁下重新运行自己（`exec`，PID 不变），于是它们是持锁进程的子进程，"命令退出前不放锁"对它们成立。按 PR 描述改过的 `run-check.sh` 持锁并把检查作为子进程启动，检查用 `--check` 认出祖先的锁，不再取一次。
- `unity-test-run.sh` 不在锁下就不发测试请求（记为"未开始"）。
- AGENTS.md 的 Unity 一节要求 agent 把对集成 Editor 的任何会话包在 `editor_lock.py` 里，不再手工使用旧目录。

### 提前结束：先停 Editor 的活，再碰工作区

- `local-unity-check.sh` 把 ALRM、TERM、INT、HUP 都转成退出，走退出处理。退出处理先调 `stop_editor_work`：Editor 只有明确说空闲才算空闲——两个状态请求都返回 JSON，测试状态是结束了的运行（`completed` 或 `error`）或从没有运行，Editor 是 `ready` 且 Play 模式 `stopped`。没有回答、空回答、`running`、以及 `cancelled`（取消请求一发出状态文件就写成 `cancelled`，那时运行未必退完）都不算。不空闲就取消测试、停 Play 模式，有限次轮询仍不空闲就结束集成 Editor 进程（按 `-projectPath <工作区>` 找，先 TERM 后 KILL；`run-check.sh` 在下一次检查前会启动新的）。之后才把工作区放回 `origin/main`；连进程都停不掉就不碰工作区，留给人。
- `capture.py --editor` 在超时和收到信号时都先停 Play 模式（也就停了截图），等 Editor 说 Play 模式已停（没有回答不算）；有限次等不到就结束有这个项目的 Editor 进程，然后才退出、放锁。
- bash 只在它正等的命令返回后才执行 trap：信号落在一次 `unity` 调用或 `$(...)` 里时，退出会晚这一次调用，不会丢，外层超时照样结束运行。

## Alternatives considered

- **按运行 ID 认领测试结果。** 最直接；但 `com.unity.pipeline` 的状态文件不带运行 ID，只能靠同一时间只有一个检查驱动 Editor。
- **继续修目录锁加 PID。** 不用新工具，shell 里就能写；前几轮已经补过"两个等待者同时接管""`mkdir` 与写 PID 之间被覆盖""PID 复用后一直等"，每一处都要再加一层判断，而内核锁根本没有这些状态。
- **把锁的描述符传给命令，让锁活到命令和它所有子孙都结束。** 持锁进程被杀时锁也不丢；但检查里启动的 Editor 会继承描述符，锁就永远不放。改为持锁进程独占描述符、命令跑在自己的进程组里、宽限期后杀组。
- **把 `cancelled` 当空闲。** 取消后通常很快就空闲，不必结束 Editor；但状态在取消请求发出时就写成 `cancelled`，那一刻运行可能还在退出、还在读工作区。宁可结束 Editor，让下一次检查启动新的。
- **截图的锁由 `capture.py` 自己用 `fcntl` 取。** 少一个进程；但锁和信号处理就有了两份，超时和信号走的放锁路径与检查不同。改为截图在 `editor_lock.py` 下重新运行自己，共用一条路径。

## Consequences

- **收益**：两个检查不会再同时驱动集成 Editor，测试结果不会贴错提交；锁不需要任何"过期判断"；提前结束的检查和截图不会在测试或 Play 模式还在跑时改工作区或放锁。
- **代价**：提前结束时只要 Editor 不能明确说空闲（包括刚取消的测试），就结束集成 Editor，下一次检查要多等一次 Editor 启动。持锁进程被 SIGKILL 仍会提前放锁（威胁模型之外，文档里写明）。`run-check.sh` 改用新锁之前，新旧两种锁并存，由持 `flock` 的进程维护旧目录。

## Verification

- `tools/ci/test_editor_lock.py`（真进程）：两个持锁者不重叠；`--wait` 到时退出 75 且什么都不跑；持锁进程被 SIGKILL 后两个等待者依次拿到锁；死掉的旧式主人与两个等待者；活着的旧式主人被等待；祖先的旧式锁不被碰；嵌套调用不死锁；被 SIGTERM/SIGALRM 的持锁者在命令清理完之前不放锁；忽略 SIGTERM 的命令在宽限期后被杀、此后才放锁；变量里的 PID 不是锁文件记的就不算；按 PR 描述改过的 `run-check.sh` 经 `perl alarm` 启动的嵌套检查直接沿用它的锁。
- `tools/ci/test_unity_test_run.py`（替身 `unity` 命令）：不在锁下（包括抄了别人的变量）不发请求、也不碰对方的状态文件；在锁下的第二个检查等第一个结束；取消后的 `cancelled`、取消不生效、Editor 不回答、空回答都结束 Editor 进程；完成、出错和从未运行的状态下空闲的 Editor 不被结束。
- `tools/screenshots/test_capture_lock.py`：对截图的持锁进程发 SIGTERM、或截图超时，Play 模式都先停，等着的下一个用户才拿到锁；Play 模式停不下来时 Editor 进程先被结束。
