# Agent Note: tools/ci 自测里的两种竞态：bash 3.2 的 trap 和全机 pgrep

Status: implemented

## Problem

`python3 -I tools/check.py` 跑的 `tools/ci` 自测在机器忙时偶发失败，代理只好重跑 check.py。12-09 在 `origin/ci/fair-editor-lock`（#400）上复现，原因有两个，都在测试自己的搭建里，不在被测代码里。

**`test_editor_lock` 的两个信号测试**（`test_a_wrapper_that_dies_at_once…`、`test_a_terminated_holder_keeps_the_lock…`）。被测命令原来是一段 bash：`trap '…清理…; exit 143' TERM; echo "start …" >>journal; sleep 30 & wait`。editor_lock.py 把信号发给命令的整个进程组，`sleep 30` 也收到 TERM 直接退出。macOS 的 bash 3.2 这时可能让 `wait` 先因为子进程退出而正常返回，trap 晚一步才跑：脚本后面还有命令时，trap 在下一条命令之后才跑，复现时还跑了两遍（第一遍的 journal 行之后是一行没有时间戳的 `end holder`，再是第二遍）；`wait` 就是最后一条命令时，脚本直接以 143 退出，trap 一次也不跑，journal 里没有 cleanup。journal 每行的时间戳还要靠 `$(python3 -c …)` 另起进程去读。单独实验：组信号打在 `sleep 30 & wait` 上，约 1–2% 的次数 `wait` 先返回。

**`test_local_unity_check_editor_exit` 的三个信号测试和 `test_unity_test_run` 的两个**。它们用 `pgrep -f "sleep 66.5"` 这类全机查找，判断替身的慢调用开始了没有、检查退出后还在不在。几个检出（代理各自的 worktree）同时跑 check.py 时，看到的是别的检出里同一个测试的 sleep：还没轮到自己就去找 editor_lock.py 的子进程（`0 != 1 : []`），或者在自己已经清干净时报「the recompile still runs」。同一台机器上逐个跑（再加 14 个占满 CPU 的进程）0/15 失败，8 个一起跑则 24/24 失败。#402 把这些测试的时间上限放宽了（[等待不计睡眠](../bug-fix/2026-12-07-test-waits-across-sleep.md)的 12-08 复查），那是另一回事：负载下检查脚本本身变慢；这里的失败与时长无关。

## Decision

- `test_editor_lock` 里要收信号的命令改成一个 Python 小脚本（`CHECK_WITH_HANDLER`）：先装好 SIGTERM 处理函数，再往 journal 写 `start <name>`，然后 `time.sleep(30)`；收到 TERM 时写 `start cleanup`、睡清理时长、写 `end cleanup`，以 143 退出。测试等到 `start <name>` 才发信号，所以信号到时处理函数一定已经在位；脚本没有子进程，组信号不会先结束什么别的东西。外层仍是一个收到 TERM 就立即死掉的 bash（`run-check.sh` 的样子），两个测试证明的东西不变：锁要等命令的组清空才放。
- journal 不再记时间，只记 `start <name>` / `end <name>`。每行一次追加，行的先后就是事件的先后，`spans()` 返回行号，“谁先谁后”的断言改比行号。`work()` 因此不再每行起一个 python3。
- 两个替身文件里那些奇数时长的 sleep 末尾接上 `FAKE_TAG`（每个测试 9 位随机数字），比如 `exec sleep "66.5$FAKE_TAG"`；测试用 `self.sleep("66.5")` 拼出自己的那一条命令行再 `pgrep -f`，只认得出自己起的进程。

### 12-09 晚：负载下的全面盘点

#419 合并后，评审还偶尔报 `tools/ci` 失败，几乎都是 #419 修的那两个 editor_lock 信号测试（出现在还没合并 main 的分支上）。用 AST 盘点了 `tools/` 和 `.github/scripts` 下所有测试里的固定 `time.sleep`、`timeout=`、"N 秒内"断言和轮询截止时间，再在 main 上加压跑：`tools/ci`、`tools/screenshots`、`tools/physics-replay`、`physics-replay/sim`、`.github/scripts` 各自一起开 4 份、外加 8 个占满 CPU 的进程跑 3 轮（60 次目录运行，负载约 26），再开 8 份、16 个 CPU 进程、`/usr/bin/python3` 跑 2 轮（48 次，前三个目录）：全部通过。也就是说现在 main 上没有能复现的计时失败。

即便如此，几个测试仍靠固定的 `sleep` 去猜"对方已经到某一步"，负载更高时仍可能猜错，改成等实际发生的事件：`test_editor_lock` 里等等待者的票进入队列（`wait_for_tickets`）、等锁文件写上某个 PID（`wait_for_holder`），不再 `sleep(0.3/0.5/0.8)`；清理死票的测试不再断言"8 秒内"，改给等待者 60 秒的 `--wait`，被死票挡住时它会以 75 退出，而通过时是 0，结果本身就证明了票已清掉。`test_unity_test_run` 的二次信号测试等退出处理里嵌套的那次慢调用（带 `FAKE_TAG` 的 `sleep 63.25`）真的开始了才发第二个信号，原来只睡 0.2 秒去猜；另两处信号前的固定 `sleep` 去掉（信号在等待前后到达都必须立即生效）。`test_capture_lock` 的下一个用户等它的票出现在锁的队列里。轮询截止时间放宽到 30 秒，只防挂死。测试数和 ID 不变（`tools/ci` 253、`physics-replay/sim` 62、`tools/screenshots` 22）。改完再按 8 份、16 个 CPU 进程、`/usr/bin/python3` 跑 2 轮（48 次）：全部通过。

保留的计时断言都是在测"立即结束"本身（上限低于退化后要花的时间，取法见[等待不计睡眠](../bug-fix/2026-12-07-test-waits-across-sleep.md)），以及 `test_rs_sim` 里模拟"启动超过超时仍等它"的 1.5 秒；这些不是猜顺序。

## Alternatives considered

- **放宽等待、发信号前多睡一会** — 改动最小。但 bash 那边的竞态和等多久无关（信号到时 `wait` 已经在等了），`pgrep` 那边是认错了进程，多等也一样认错。
- **保留 bash，改成 `(trap '' TERM; exec sleep 30) & wait`，trap 里 `kill -9 $!`** — 让组信号杀不掉 sleep，`wait` 只会被 trap 打断。但子 shell 装上 `trap ''` 之前仍有窗口，要靠子进程自己写就绪行才堵得上，整段比 Python 脚本难读；而测试要证明的是锁的行为，被测命令用什么语言写无关紧要。
- **替身把 sleep 的 PID 写进文件，测试按 PID 查** — 最精确。但要改每个替身分支和每处查找，PID 复用还要再比一次命令行；带随机后缀的命令行已经足够唯一，改动小。
- **用 `$EPOCHREALTIME` 让 shell 自己记时间** — macOS 自带的 bash 3.2 没有这个变量。

## Consequences

- **收益**：12-09 在 14 个占满 CPU 的进程下，`test_editor_lock` 两个信号测试各跑 50 遍（每遍两个解释器的测试类都跑），改前 `/usr/bin/python3` 和 mise 的 Python 3.14 各 4/50 失败，改后都是 0/50。同样负载下 6 个一起跑 30 遍：`test_local_unity_check_editor_exit` 的三个信号测试改前两个解释器都是 30/30 失败，改后 0/30；`test_unity_test_run` 的两个信号测试改前各 5/30，改后 0/30。
- **代价与已知上限**：journal 不再有时间，以后要比较时长的测试得自己量。`tools/ci/test_process_lookups.py` 读 `tools/ci/test_*.py` 的语法树，凡是 `pgrep -f` / `pkill -f` 的模式不带本测试的标记（`self.tag`、`FAKE_TAG`，或返回它们的辅助函数、每个调用方都传标记的参数）就失败；拼成字符串交给 shell 的命令行它看不见。
- 上面 bash 3.2 的行为对正式脚本同样成立：`local-unity-check.sh` 靠 `interruptibly`（`cmd & wait $!`）让信号立即生效，`editor_lock.py` 又把信号发给整个组。`interruptibly` 现在等命令死于信号之后随即到来的那个信号，见[集成 Editor 的锁](../process/2026-12-05-integration-editor-flock.md)的“信号”一条。
