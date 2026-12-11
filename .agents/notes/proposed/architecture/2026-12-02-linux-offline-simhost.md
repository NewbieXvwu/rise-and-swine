# Agent Note: Linux 离线沙箱的 SimHost 播放器包

Status: proposed

## Problem

指南作者需要在没有网络、没有 GPU 的 Debian 沙箱里跑物理模拟。沙箱是 4 核 / 4 GiB、无 swap、无 `/dev/dri`，有一个 Pro 主 agent 和最多 3 个子 agent；所有 agent 合计最多同时跑 4 个模拟进程。Editor 不能作为沙箱运行时（没有许可证、启动慢、需要工程），而 `rs_sim.py` 需要连接一个真正的游戏进程。

## Proposal

- **复用现有 Linux IL2CPP 播放器**：`Assets/Scripts/Assembly-CSharp/Replay/SimHostBootstrap.cs` 在 `-rs-sim-port` 存在时，于首个场景 `AfterSceneLoad`（`SplashPlayer.Start` 之前）禁用 `SplashPlayer`，取它的 SingletonSpawner 预制体，卸掉 splash 场景，再建一个同样叫 `SplashScreen` 的空 staging 场景（`Bundle` 只在这个名字的活动场景里开始加载启动 bundle，Editor 回放的 staging 也叫这个名字），设置夹具存档目录，再由 `SimHost.Run` 调用和 Editor 同一个 `SimHost.StartGameSession` 启动游戏会话（单例、关 GUI、关 HatchManager 登录）。蓝图走游戏自己的 `WPFPrefs.LoadContraptionDataset` + `GameMode.BuildContraption`，与物理回放一致。播放器和 Editor 一样用 `SimHost.Flatten` 就地推进嵌套迭代器（原来是 `PhysicsReplay.Host.Drive` 里的循环），只有 `load`/`step` 真正消耗帧。普通 Linux 播放器不受影响；不新增第二个播放器构建。
- **普通玩家的图形接口不变**：`LinuxPlayerBuild` 保留项目的 Linux 图形接口列表和顺序，只在缺 OpenGLCore 时把它追加到末尾；SimHost 用 `-force-glcore` 选它。离线包不再带关卡加载器 prefab，`guide_header.py` 和 `coverage` 读生成的 `level_index.json`。
- **CI 打包**：`.github/scripts/unity-linux.sh package linux-simhost` 把 `Builds/Linux`（不含 IL2CPP 的 `*_BackUpThisFolder_ButDontShipItWithYourGame` 等 do-not-ship 目录，包里出现就失败）、`tools/physics-replay/sim`、`guides`、`sandbox`、自带的 Xvfb 和说明打成一个 `tar.zst`，检查不超过 512 MB；`linux-unity.yml` 上传 `linux-simhost` artifact。
- **自带 Xvfb + 系统 Mesa**：沙箱有 Mesa 和 X 客户端库，但没有 Xvfb，也没有 root。`.github/scripts/simhost-xvfb.sh` 在 `debian:13` 容器里装 `xvfb`、`x11-xkb-utils`、`xkb-data`，把 `Xvfb`、`xkbcomp`、`ldd` 列出的库（除 glibc 和 libGL，后者用沙箱自己的 Mesa）、`/usr/share/X11/xkb`、每个包的 copyright、copyright 引用的完整许可证正文（`/usr/share/common-licenses/*`，如 Nettle 的 GPL/LGPL）、版本清单和 `SOURCES.txt`（每个包的 Debian 源码包名、版本和 snapshot.debian.org 地址）放进包的 `xvfb/`（约 14 MB 未压缩）。Debian 的 Xvfb 把 `/usr/bin/xkbcomp` 编进了二进制，没有选项能改；脚本把唯一一个独立的 `/usr/bin` 字符串（`XKB_BIN_DIRECTORY`，检查必须恰好一个）换成等长的 `./bin`，`player.py` 在 `xvfb/` 里启动它，并给 `LD_LIBRARY_PATH` 和 `-xkbdir`。脚本卸掉系统的 `xvfb` 和 `xkbcomp` 后再启动一次副本作为自检；冒烟镜像也不装 Xvfb。播放器用 `-force-glcore` 和 `LIBGL_ALWAYS_SOFTWARE=1`；不打包 Mesa，不使用 lavapipe/OSMesa。
- **每个播放器一个显示，主机不因失焦暂停**：`player.py` 总是自己起 Xvfb，用 `-displayfd` 选空闲显示号并等它报告（非 root 时 Xvfb 建不了 `/tmp/.X11-unix`，只听抽象 socket，原来轮询 socket 文件的做法会误判），忽略继承来的 `DISPLAY`。共用一个显示时，播放器启动会互相抢焦点，`LevelManager.OnApplicationFocus(false)` 发 `UIEvent.Pause`、`MusicManager` 暂停静音音频时钟，尝试就停了。`SimHost.Run` 期间设 `ReplayFixture.IgnoreFocusLoss`，这两个回调直接返回；正常游戏里它是 false，行为不变。
- **完全不联网**：真实沙箱会审查出站连接，原先的播放器启动时 `NetworkManager` 收到 `OnApplicationFocus(true)` 就对 `27DC.playfabapi.com` 发 HEAD 探测（unity.log 里 `Curl error 6: Could not resolve`），GPT Pro 的会话因此被终止。游戏的联网面只有两处：`NetworkManager` 的可达性检查（启动时的焦点回调、`continousCheck`、`CheckAccess` 的各个调用方）和 `PlayFabRest.Send`（登录、title data、排行榜、统计、用户数据、cloud script）；本 fork 没有广告、IAP、统计、新闻或云存档代码，`Bundle` 只读本地文件，`URLManager.OpenURL` 只在菜单按钮上。新增 `ReplayFixture.Offline`：播放器在 `PrepareHost`（BeforeSceneLoad）就设上，整个进程都离线；`SimHost.Run` 在启动会话前也设上并在结束时还原，Editor 里的 SimHost 同样离线。设上时 `NetworkManager` 走 Editor 测试已有的 `SkipNetworkChecksForTests` 路径（检查直接回答“离线”，焦点回调和 `Update` 不发请求），`PlayFabRest.Send` 不建请求、按失败回调。`HatchManager` 仍由 `StartGameSession` 关掉。`Run` 打一行 `SimHost offline: kept off ...` 列出关掉的子系统；冒烟测试在每个播放器重启前和停止后读它的 `unity.log`，出现 `playfabapi.com`、`Curl error` 或 UnityWebRequest 的连接错误，或者日志缺失、为空、没有那一行和 `SimHost listening on`，就失败（`test_smoke.py` 覆盖这些情况，`tools/check.py` 现在也跑 `sim/` 和 `sandbox/` 的单元测试）。CI 运行 48600240554 在全部功能检查通过后因 `guides-1` 的日志缺 `SimHost listening on` 失败，上传的日志里却有这一行：最后一个指南尝试让主机请求重启，冒烟测试恰好此时 `stop()`；supervisor 的监视线程已越过 `stopping` 检查，在 `stop()` 之后又起了一个播放器（日志已轮转），冒烟读到的是它启动到一半的日志，该进程随后在线程退出时被 `PR_SET_PDEATHSIG` 的 SIGTERM 结束。现在 supervisor 用一把锁串起“检查 `stopping`、起播放器、发布状态”和 `stop()` 置位：`stop()` 置位 `stopping`（拿到锁）之后不再起任何播放器；已持锁、正在起播放器的那一步会先做完，`stop()` 拿到锁后接着结束它起的进程，所以 `stop()` 返回时没有它之后才起的播放器；`CheckedPlayer.stop()` 先 `end_restarts()`（不再重启，并等已在启动的播放器监听，上限是监视线程的 180 秒），再最多等 15 秒让仍在运行的播放器打出两行启动日志，然后才结束它并读日志。保证没有放宽：每个跑过的播放器仍要有两行、且无联网迹象；只是不再在它启动中途把它杀掉。放弃的做法：只在结尾扫描当前和 `.previous` 两代日志（一个槽可能重启上百次，只留两代，且掩盖不了 `stop()` 后起进程的泄漏）；对缺行的日志放宽（会放过真正没走到离线那一步的播放器）。`test_player.py` 和 `test_smoke.py` 的 `StopDuringRestartTest` 确定性地复现这个窗口，旧代码下两者都失败；`test_player.py` 还在监视线程读完 `stopping` 之后、起播放器之前插入 `stop()`，要求起播放器发生在 `stop()` 返回之前，把检查放到锁外（先 `if self.stopping: return` 再持锁起进程）时它失败，钉住“检查和起进程是一步”。`daemonize` 在 `start()` 之前装 SIGTERM 处理器，`start()` 不持锁：处理器在主线程上、打断 `start()` 时运行，锁是可重入的，挡不住它，所以不改；`start()` 的每条出路都以 `stop()` 收尾（`run_forever` 看到 `stopping`，或失败被捕获），播放器和 Xvfb 也随 supervisor 退出（`die_with_parent`），信号之后起的进程不会遗留，这一点写在代码注释里。普通游戏里 `Offline` 是 false，严格和统计回放不经过 `SimHost.Run`，行为都不变。
- **存档只进夹具目录**：`WPFPrefs.PersistentDataPath` 在 Editor 里依次取 `TestProfilePath`、`PhysicsReplay.ProfilePath`、`ReplayFixture.ProfilePath`，macOS 播放器也先取 `ReplayFixture.ProfilePath`；原来 Editor 的 SimHost 只设后者，会加载并保存日常 `Progress.dat`。`WithSimHost` 测试前后比较 Editor 日常存档目录的文件、大小、写入时间和 SHA-256，必须完全相同。
- **只有玩家界面能做的动作**：没有可见且启用的 run-bar 按钮时，gadget 动作被拒绝（`rejected`），不再按零件类型直接广播 `GadgetControlEvent`。
- **每个运行中零件一个 id**：Balloons2/3、Sandbag2/3 在发射时于同一格子加出额外的气球/沙袋，它们原来同 id，`touch` 选不中单个。同格同类型的零件编为 `part:<x>,<y>:<type>:<k>`（按运行装置零件顺序，首次出现时固定），只有唯一时才用原 id；共享原 id 的 touch 被拒绝并列出编号。run-bar 的气球/沙袋按钮一次放掉离猪所在连通块中心最远的那个（`Contraption.ActivateOnePartOfType`），这是游戏行为，不改。
- **就绪文件不存在时报清楚**：`--host` 的值像路径（含 `/` 或以 `.json` 结尾）却不存在时，`rs_sim.py` 报 “ready file … not found; is the player running?”，不再落到 `host:port` 解析报 `invalid literal for int()`。
- **共享槽位**：`sandbox/slots.py` 在 `/mnt/data/rs-sim-slots/slot-0..N-1` 上用 `flock` 占一个槽，播放器 supervisor 持有到进程结束。内核在进程死亡时释放锁，所有 agent 共用这些槽。N 按 CPU 和内存推导（4 核 4 GiB 的沙箱是 4），作业队列、遥测和图形档位见 [沙箱吞吐](../../implemented/process/2026-12-05-sandbox-throughput.md)。
- **重启协议**：播放器退出时把 `restart` 或 `shutdown` 写入 state 文件；supervisor 对 `restart` 在原端口启动新进程；`shutdown` 释放槽。supervisor 把播放器状态（`starting`/`ready`/`stopped`）写进 `endpoint.json`（原子替换），`rs_sim.py` 连接时读它：`starting` 就一直等（上限由 supervisor 定），`stopped` 或 supervisor 进程已死就立刻报 `HostLost`，不再靠固定的 120 秒连接超时猜。重启后 180 秒不监听的播放器被结束并记为崩溃，超过 3 次 supervisor 停止；监听前就退出的播放器不再白等 180 秒：`wait_port` 每次连不上都看一眼进程，已退出就立刻返回，supervisor 在日志里记下退出码（遥测 `outcome` 为 `exited`，带 `exit`），下一轮按 state 文件计为重启或崩溃。原来失败的冒烟里这样一个播放器要等满 180 秒，冒烟再依次停 4 个槽，最长约 13 分钟；健康播放器的等待不变。主机丢失（没有 `restart` 回复就断开、或等不回来）是基础设施故障，不是指南失败：`guides` 用同一种子把这次尝试重跑一次，再丢就以退出码 3 停止，不计入通过率。CI 冒烟 47374103567 里槽 2 重启后的新播放器停在卸载 splash 场景之前，从未监听，控制器 120 秒后报 “No SimHost”，整个 `guides` 中断；该进程不是崩溃（最后收到的是冒烟结束时的 SIGTERM）。项目设置 `runInBackground` 为 false，bootstrap 原来在卸载 splash 之后才把它设为 true；重启的新窗口在 supervisor 的显示上可能没有焦点，播放循环随即停住。现在 `PrepareHost`（BeforeSceneLoad）一开始就设 `runInBackground`。发布版把日志过滤到 Warning（`DesktopGraphicsPipeline.ConfigureLogging`），SimHost 的 `Debug.Log`（`SimHost listening on`、离线那一行）原来全被丢掉，无从判断卡在哪；SimHost 播放器现在恢复 Log 级别。
- **槽位隔离**：每个槽位有自己的端口、存档根、state 和日志；显式端口若已被占用会直接失败，不会连到别人的播放器。supervisor 用独立进程组和 `PR_SET_PDEATHSIG`，被杀时播放器和 Xvfb 一起退出；`--daemon --ready-file` 让启动在 45 秒工具限制内返回。
- **增量报告与截图**：`guides` 每跑完一局就原子地重写报告，`coverage` 生成完成清单（每个蓝图用非 fresh 加载启动一次，读 `load` 回复的 `structure`：固定原型和启动后运行中装置的零件类型、每个挑战的类和零件类型；两条结构规则把不可能完成的挑战直接标成 `infeasible` 并附证据：`fixed_prototype_contains_forbidden_type`、`transport_type_absent_from_initial_running_parts`；探查失败的蓝图列进 `errors`、命令以 1 退出，不再当成只有通关目标）；截图通过两个共享 render slot 限流，避免四个 1600x900 渲染同时超过 4 GiB。Linux 播放器在 `-rs-sim-port` 下打开 `AudioOutput.SilentMode`；`link.xml` 保留 describe 反射用到的引擎模块。
- **Pro 任务提示**：`sandbox/PRO_TASK.md` 要求不停工作、每个完成的指南和验收结果立即上传 Google Drive、超过连接器上限的文件拆成 `part-NN-of-MM` 并附 `parts.sha256`、启动时先读 Drive 进度清单并从中恢复；`coverage` 命令给出关卡/蓝图/目标的完整清单，禁止读真实时间、偷看验收种子或改头部来伪造通过。

## Alternatives considered

- **用 `dpkg-deb -x` 展开 Xvfb 的全部依赖包（GPT Pro 在沙箱里手工做过，73 个包）** — 能跑，但把 libGL/Mesa 等沙箱已有的库也带进来，包大、和系统库冲突的风险高；按 `ldd` 只带实际加载的库更小，也能说清每个文件来自哪个包。
- **让 Xvfb 用系统的 xkbcomp，或用 `LD_PRELOAD`/`proot` 把 `/usr/bin/xkbcomp` 重定向** — 沙箱不一定有 xkbcomp；`LD_PRELOAD` 要另编一个 .so，`proot` 依赖 ptrace，沙箱可能禁止。改二进制里的一个路径字符串最简单，脚本会检查它恰好出现一次，Debian 更新后若不再成立就构建失败。
- **在 Python 里按蓝图文件推断结构规则** — `BuildContraption` 会跳过关卡不提供的零件，关卡还可能预放静态零件，只看蓝图文件会误判；读主机里真实的原型和运行中装置才可靠。
- **共用一个显示，只在游戏里设 `runInBackground`** — `runInBackground` 已经是 true，暂停来自游戏自己的 `OnApplicationFocus` 处理；每个播放器一个显示消除焦点竞争，`IgnoreFocusLoss` 兜住剩下的情况。

- **用网络命名空间或防火墙挡住出站连接（GPT Pro 在沙箱里的临时办法）** — 连接仍会被尝试，审查看到的是尝试本身；而且要求每个使用者自己搭命名空间。在入口处不发请求才是根治。
- **只关 `HatchManager` 登录** — 原来就关了，但 `NetworkManager` 的焦点回调自己就会探测 title 端点；入口必须是 `NetworkManager` 和 `PlayFabRest` 这两个真正发请求的地方。

- **让 splash 照常生成单例、再卸载菜单场景** — 曾这样做：splash 的 `RunStartUpChecks` 仍会用常驻的 `Loader` 加载 MainMenu，菜单的相机和猪留在 attempt 旁边。菜单里的猪看到关卡处于 Running，就按关卡相机边界发 `PigOutOfBounds`，每次发射都被打回 Building（CI 冒烟 47244667488 的 probe：第 0 帧 `PigOutOfBounds`，`ext:MenuCameraSystem/BackgroundCamera`）。随后为这个症状加的补丁（绕过 ConstructionUI 直接放零件、第二套蓝图 XML 解析、前 3 帧重新发射、每帧冻结时钟、在协程阶段补物理步）都偏离了游戏路径，已全部撤掉。现在 describe 的 level 记录列出已加载场景，冒烟测试要求只有 staging 场景（`SplashScreen`）和 attempt 场景。
- **播放器里直接 `yield return SimHost.Run(...)`，交给 Unity 处理嵌套协程** — Unity 在嵌套迭代器结束后下一帧才恢复父协程，于是每条命令都多跑一帧、游戏时钟前进一个固定步。带断点和观察的运行因此比无暂停的运行晚发射风箱，selftest 的“暂停不改变轨迹”和 rewind 全部失败（CI 47256257987）。无命令差异时各次 fresh load 完全一致，说明问题只在帧数。
- **截图时保留桌面 RCAS 锐化** — 在沙箱的 Mesa llvmpipe 上，带 RCAS 的相机渲染（包括纯色清屏的探测相机）全是黑的；关掉 RCAS 后画面正常（CI 47268636933 的诊断 vs 47272130913）。SimHost 截图只为看关卡，跳过锐化即可，不改普通游戏。旧的冒烟检查把 overlay 线框的字节数当成“非黑像素”，一直没发现；现在要求不带 overlay 的截图大部分非黑且颜色数足够多。
- **再构建一个专用播放器** — 构建时间和 artifact 翻倍，而现有播放器已经包含 Assembly-CSharp；一个命令行开关就够了。
- **在沙箱里跑 Editor** — 需要 Unity 安装和许可证，还超出 4 GiB 内存；沙箱设计明确用播放器。
- **每个 agent 自己的槽位** — 会把总并发推到 16，超过 VM 的 4 核配额；必须共享一个槽目录。
- **打包 Mesa 或使用 lavapipe/OSMesa** — 沙箱已有 Mesa 25 llvmpipe/OpenGL 4.5；再打包驱动只会增大包并可能和系统库冲突。
- **用 zip 而不是 tar.zst** — 播放器有可执行位和大量数据文件；tar.zst 保留权限、压缩率更高，沙箱也能解。
- **让 rs_sim.py 自己启动播放器** — 会把进程生命周期和控制器混在一起；独立的 supervisor 更容易在会话被杀后恢复，也便于统一槽位。

## Acceptance criteria

- Linux CI 产出 `rise-and-swine-linux-simhost.tar.zst`，小于 512 MB，包含播放器、`rs_sim.py`、指南、槽位脚本、README 和 `PRO_TASK.md`。
- 在沙箱的 Xvfb + Mesa 下，`player.py` 启动后 `rs_sim.py` 能连上；`hello`、`load`、`step`、`screenshot`、`shutdown` 正常。
- CI 的 `simhost-smoke` 在 `debian:13` + `--network none`、无系统 Xvfb 的镜像里跑 `selftest`、`describe`、`coverage`、非黑截图、回退、四个播放器各自的显示、两个并发会话，最后跑所有打包指南的扰动验收（[指南验收](../../implemented/testing/2026-12-04-guide-acceptance-perturbation.md)）；不需要 Unity 许可证。
- 4 个 supervisor 能占满 4 个槽，第 5 个等待；杀掉一个后槽位立即可用。
- `restart` 会换一个新播放器进程且端口不变；`shutdown` 停止 supervisor。
- 普通 Linux 播放器不带 `-rs-sim-port` 时行为不变。
- 冒烟测试读到的每个 `unity.log` 都没有 `playfabapi.com`、`Curl error` 等联网迹象，并且每个开始监听的播放器都打了 `SimHost offline:` 那一行。

## Risks

- PhysX 结果随 CPU 型号变化，和回放基线按 CPU 分开的原因相同：同一包在 Intel Xeon 6975P-C 和 AMD EPYC 9V74 上，鸟关 1000 帧的哈希不同（CI 47265264106 vs 47268636933），关卡 5 的指南两边一致。同一台机器上不同播放器进程完全一致。验收在沙箱自己的 CPU 上跑，指南必须对种子稳健，不能依赖某一帧的精确哈希。

- IL2CPP 的裁剪/反射可能影响事件订阅和 `describe`；`link.xml` 已保留整个 Assembly-CSharp，仍要在 CI 播放器里跑一次真实请求。
- Linux 播放器必须包含 OpenGLCore；如果构建只带 Vulkan，`-force-glcore` 会失败。
- 播放器包的大小接近 512 MB 时 CI 会失败；构建后要检查。
- 离线时跳过的在线值都不进物理和关卡加载：`HasNetworkAccess` 保持 false（只影响 `VisibilityConditionManager` 的一个 UI 条件），每日挑战本来就因夹具存档关闭，蛋糕赛的 King's Favorite 种子来自 PlayFab title data，离线时 `CurrentFavorite` 保持 null，只在蛋糕赛模式里起作用（零件表和计分），SimHost 加载关卡用普通模式，不进蛋糕赛模式。
- 槽位目录在网络文件系统上时 `flock` 语义可能不同；沙箱是本地 `/mnt/data`。
- supervisor 的重启次数上限是 3；连续崩溃会停掉，控制器看到连接关闭而不是无限循环。
