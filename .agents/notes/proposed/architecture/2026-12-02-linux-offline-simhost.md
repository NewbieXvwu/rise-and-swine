# Agent Note: Linux 离线沙箱的 SimHost 播放器包

Status: proposed

## Problem

指南作者需要在没有网络、没有 GPU 的 Debian 沙箱里跑物理模拟。沙箱是 4 核 / 4 GiB、无 swap、无 `/dev/dri`，有一个 Pro 主 agent 和最多 3 个子 agent；所有 agent 合计最多同时跑 4 个模拟进程。Editor 不能作为沙箱运行时（没有许可证、启动慢、需要工程），而 `rs_sim.py` 需要连接一个真正的游戏进程。

## Proposal

- **复用现有 Linux IL2CPP 播放器**：`Assets/Scripts/Assembly-CSharp/Replay/SimHostBootstrap.cs` 在 `-rs-sim-port` 存在时，于首个场景 `AfterSceneLoad`（`SplashPlayer.Start` 之前）禁用 `SplashPlayer`，取它的 SingletonSpawner 预制体，卸掉 splash 场景，再建一个同样叫 `SplashScreen` 的空 staging 场景（`Bundle` 只在这个名字的活动场景里开始加载启动 bundle，Editor 回放的 staging 也叫这个名字），设置夹具存档目录，再由 `SimHost.Run` 调用和 Editor 同一个 `SimHost.StartGameSession` 启动游戏会话（单例、关 GUI、关 HatchManager 登录）。蓝图走游戏自己的 `WPFPrefs.LoadContraptionDataset` + `GameMode.BuildContraption`，与物理回放一致。播放器和 Editor 一样用 `SimHost.Flatten` 就地推进嵌套迭代器（原来是 `PhysicsReplay.Host.Drive` 里的循环），只有 `load`/`step` 真正消耗帧。普通 Linux 播放器不受影响；不新增第二个播放器构建。
- **CI 打包**：`.github/scripts/unity-linux.sh package linux-simhost` 把 `Builds/Linux`、`tools/physics-replay/sim`、`guides`、`sandbox` 和说明打成一个 `tar.zst`，检查不超过 512 MB；`linux-unity.yml` 上传 `linux-simhost` artifact。
- **Xvfb + 系统 Mesa**：播放器用 `-force-glcore` 和 `LIBGL_ALWAYS_SOFTWARE=1`，由 `sandbox/player.py` 在 `xvfb-run` 下启动；不打包 Mesa，不使用 lavapipe/OSMesa。
- **共享槽位**：`sandbox/slots.py` 在 `/mnt/data/rs-sim-slots/slot-0..3` 上用 `flock` 占一个槽，播放器 supervisor 持有到进程结束。内核在进程死亡时释放锁，所有 agent 共用这 4 个槽。
- **重启协议**：播放器退出时把 `restart` 或 `shutdown` 写入 state 文件；supervisor 对 `restart` 在原端口启动新进程，`rs_sim.py` 的 `Connection.reconnect` 不需要改动；`shutdown` 释放槽。
- **槽位隔离**：每个槽位有自己的端口、存档根、state 和日志；显式端口若已被占用会直接失败，不会连到别人的播放器。supervisor 用独立进程组和 `PR_SET_PDEATHSIG`，被杀时播放器和 Xvfb 一起退出；`--daemon --ready-file` 让启动在 45 秒工具限制内返回。
- **增量报告与截图**：`guides` 每跑完一局就原子地重写报告，`coverage` 生成完成清单；截图通过两个共享 render slot 限流，避免四个 1600x900 渲染同时超过 4 GiB。Linux 播放器在 `-rs-sim-port` 下打开 `AudioOutput.SilentMode`；`link.xml` 保留 describe 反射用到的引擎模块。
- **Pro 任务提示**：`sandbox/PRO_TASK.md` 要求不停工作、每个完成的指南和验收结果立即上传 Google Drive、超过连接器上限的文件拆成 `part-NN-of-MM` 并附 `parts.sha256`、启动时先读 Drive 进度清单并从中恢复；`coverage` 命令给出关卡/蓝图/目标的完整清单，禁止读真实时间、偷看验收种子或改头部来伪造通过。

## Alternatives considered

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
- CI 的 `simhost-smoke` 在 `debian:13` + `--network none` 里跑 `selftest`、`describe`、非黑截图、回退和两个并发会话；不需要 Unity 许可证。
- 4 个 supervisor 能占满 4 个槽，第 5 个等待；杀掉一个后槽位立即可用。
- `restart` 会换一个新播放器进程且端口不变；`shutdown` 停止 supervisor。
- 普通 Linux 播放器不带 `-rs-sim-port` 时行为不变。

## Risks

- PhysX 结果随 CPU 型号变化，和回放基线按 CPU 分开的原因相同：同一包在 Intel Xeon 6975P-C 和 AMD EPYC 9V74 上，鸟关 1000 帧的哈希不同（CI 47265264106 vs 47268636933），关卡 5 的指南两边一致。同一台机器上不同播放器进程完全一致。验收在沙箱自己的 CPU 上跑，指南必须对种子稳健，不能依赖某一帧的精确哈希。

- IL2CPP 的裁剪/反射可能影响事件订阅和 `describe`；`link.xml` 已保留整个 Assembly-CSharp，仍要在 CI 播放器里跑一次真实请求。
- Linux 播放器必须包含 OpenGLCore；如果构建只带 Vulkan，`-force-glcore` 会失败。
- 播放器包的大小接近 512 MB 时 CI 会失败；构建后要检查。
- 槽位目录在网络文件系统上时 `flock` 语义可能不同；沙箱是本地 `/mnt/data`。
- supervisor 的重启次数上限是 3；连续崩溃会停掉，控制器看到连接关闭而不是无限循环。
