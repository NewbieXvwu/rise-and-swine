# Agent Note: 在无头开发版播放器里分片并行跑物理回放

Status: proposed

## Problem

物理回放现在跑在 batch 模式的 Editor 里：编辑器启动和导入要几分钟，进入 Play 模式要重载域，CI 上还要激活 Unity 许可证；统计层全量（约 3000 万个物理步）要几个小时。项目所有者希望尽量快地无头跑完、测出大多数问题，只在需要时才完整启动游戏。

## Proposal

分四层：

| 层 | 内容 | 何时跑 |
|---|---|---|
| 0 | 静态检查（名字引用、YAML、关卡数据） | 每个 PR，Linux CI（已有） |
| 1 | 严格回放，在无头开发版播放器里跑（`-batchmode -nographics`），按关卡分片多进程并行（macOS 用 APFS `cp -c` 近零成本复制工程） | 每个 PR |
| 2 | 统计层：每个 PR 轮换抽样（如 20 关 × 5 种子），全量 50 种子只在有意改行为、切换后端或发版前 | 按需 |
| 3 | 完整启动游戏的冒烟（开屏→主菜单→关卡）和 E6 截图比对 | 冒烟每个 PR；截图在改渲染和发版前 |

播放器构建一次后，在任何机器上运行都不需要 Editor 和许可证，测的也是玩家实际拿到的后端。编辑器内回放保留给本地调试。

## macOS 后端对照

`macOS Release` 的手动输入 `strict_replay=true` 在一个 arm64 作业内共用许可证和一份暂存资源，对照 Editor 与 IL2CPP、Mono、CoreCLR（6.7 实验版）三个播放器。播放器沿用发版设置，不开开发版，只多一个 `RS_PLAYER_REPLAY` 宏把回放编进去。Editor 导出实际执行的严格回放计划，每个播放器按相同的规范批次和时钟每批起一个新进程，复用现有场景驱动和哈希逻辑。Editor 和播放器都走已暂存的资源包，便于区分运行时差异和资源加载差异。 [命令与产物](../../../../tools/physics-replay/README.md#macos-player-comparison)

试跑的六关覆盖动力轮、黏轮、风扇及普通对照，试跑后同一作业跑全量。每个进程记录每一步之后的轨迹哈希，表格给出各后端与 Editor 相同和不同的行数、按战役顺序的首个不同行及其首个不同物理步。某个后端构建失败或中途退出只记入表格，其他后端照常跑；死掉的播放器附上 macOS 崩溃报告。原版 Android HD 2.3.6 的 E5 APK 用 Mono，现代 macOS Mono 与它共享脚本后端类型，PhysX 版本、系统和处理器仍有差异。 [零售包证据](../../../../docs/research/retail-save.md#where-the-files-came-from)

播放器启动几秒后就以 SIGTRAP 退出，换成发版配置也一样，三个后端都如此（CoreCLR 是先挂住，到超时才退）。崩溃报告写的是 CoreFoundation 的 "A CFRunLoopTimer with an interval of 0 is set to repeat"：回放把 `targetFrameRate` 设成 `int.MaxValue`，macOS 播放器主循环用的重复计时器间隔跟着帧率走，1/int.MaxValue 秒按 24 MHz 计时折算后是 0 个刻度，于是被中止。Editor 的主循环不靠这个计时器，所以只有播放器死。改成 `PhysicsReplay.UncappedFrameRate`（一百万，即 1 微秒、24 个刻度）；回放帧时长由 `captureDeltaTime` 决定，帧率上限只影响墙钟节奏，不动哈希。SimHost 也用 `int.MaxValue`，在 macOS 播放器里会同样崩溃，但它目前只在 Linux 播放器和 Editor 里跑，留到 #270 的整体重排合并后再改，免得冲突。 [崩溃报告所在的运行](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47376575009)

同一次运行的步骤日志在约 9 MB 处断了，看着像 IL2CPP 之后的构建挂住，其实三个播放器都已构建并跑完试跑，产物齐全。现在每个后端用一个 Editor 进程单独构建，日志写进产物，由看门狗每分钟打一行心跳；15 分钟无输出就记下进程树、磁盘、内存和各进程的栈采样，再停掉构建。往进程组发 TERM 后要等整组退出，仍在跑的再发 KILL，不能只等组长。两次构建之间删掉 IL2CPP 中间产物。超时的播放器批次停掉前先做栈采样，`sample` 有自己的超时，播放器无论如何都会终止并回收；对照脚本有 80 分钟预算，到点不再开新任务，保证总结能在步骤超时前写出来。播放器报告的行集合与 Editor 计划双向核对，缺行或多出的行都记为该后端不完整，并在总结的 Not run 和 Extra 列计数；`build-failed.txt` 无论是否留下可运行的 app 都算构建失败。三个后端的构建步骤限时 140 分钟，覆盖三个 40 分钟看门狗和收尾。 [命令与产物](../../../../tools/physics-replay/README.md#macos-player-comparison)

严格逐行相同只是细节。换引擎或后端是否通过，看统计层各蓝图的通关率、完成时间在容差内，以及肉眼无差别。

## 播放器统计层

统计层原来只能在 Editor 里跑，而 Editor 的 Mono 运行时没有哪个发行版在用。Unity 7.0 取证（#264）里 6.7 与 7.0 两个 Editor 之间有 6 个蓝图超容差，这 6 个蓝图在三个播放器上前 120 步的哈希却逐位相同，量到的是 Editor 换运行时，不是引擎，也不是玩家拿到的游戏。所以换引擎或后端时，统计层改为播放器对播放器，以 6.7 IL2CPP 播放器为基准。 [7.0 取证 PR](https://github.com/NewbieXvwu/rise-and-swine/pull/264)

`macOS Release` 的手动输入 `statistical_replay=true` 分三类作业：

- **构建作业**（唯一需要 Unity 和许可证的作业）：用严格对照的 `MacReplayBuild` 只构建所选后端的一个播放器，再让 Editor 执行 `MacReplayBuild.ExportStatisticalPlan`，只写计划、不回放：按规范顺序列出所选关卡，每关一批。
- **分片作业**（`statistical_shards` 个，无 Unity、无许可证）：`player_statistical.py run` 取每第 N 批，再按 CPU 数分给几个并行工作进程；每批一个新的 `-batchmode` 播放器进程，因为原生时钟从进程启动算起，一批不能和别的批共用进程。会话文件逐批累积结果，工作进程的最后一批写报告。
- **对照作业**：`compare_statistical.py` 合并各分片报告，再与基准比较。基准是早先一次运行的 `statistical-results`（填运行号）或仓库里的报告路径；不填时与仓库里的 Editor 报告比，只作参考，不判失败。

统计层的起始时钟，Editor 和播放器一律默认按 50 个种子的间距排（`PHYSICS_REPLAY_SAMPLE_SLOTS` 可改，种子更多时按种子数排）。种子数少的运行，第 k 次尝试与任何 50 种子运行的第 k 次用同一种子、同一规范起始时钟，小样本就是全量的前缀。50 种子的 Editor 基线时钟不变。统计报告新增 `CompletionSteps`，记录每个通关种子到达目标的步数。判定规则：

- 通关率差不超过 5 个百分点加 1.96 个合并标准误，与 Editor 的比较相同；
- 两边都至少有 3 个种子通关时，通关步数中位数的变化不超过基准中位数的 10%，快慢都算；
- 只在一边存在或可回放的蓝图判失败，基准里标为旧时钟（`staleClock`）的行也判失败。

候选的关卡必须都在基准里，基准可以多。

第一次播放器统计取样（run [47609353507](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47609353507)）全部 200 次尝试都没通关，Editor 里必过的 `episode_3/test10` 也是 0/40。原因：回放播放器只带一个空场景构建，`e2dTerrainFillMesh` 用 `Shader.Find("_Custom/Unlit_Color_Geometry")` 找的着色器只被 `MainMenu` 场景的材质引用，播放器里没有；`e2dTerrain.OnEnable` 抛异常，`LevelLoader.ReadTerrain` 随之抛空引用，关卡加载停在地形处。#246 的严格对照也是这样：run 47464292065 全量 698 行，每个播放器每一行都有这两个异常，Editor 没有。所以那次"Editor 与 IL2CPP 播放器只有 6/607 行相同、11 个通关翻转"量的是残缺关卡，不能当作脚本运行时差异的证据；播放器之间的相等只说明大家残缺得一样。现在回放播放器在空场景后面带上发版的全部启用场景（不加载，只为带进发版有的资源和相同的裁剪），并且一批里记录过任何异常就判这批失败（任何线程，从子系统注册起监听），残缺的关卡不再算作测量。strict 与 statistical 两种回放不能在同一次运行里派发：两者加起来超出构建作业的超时，超时的作业可能来不及归还 Unity 许可证。

修好后端到端验证（5 关 × 10 种子，IL2CPP，2 个分片）：run [47611509286](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47611509286) 构建 22 分钟，200 次尝试的回放合计约 120 秒（全量 50 种子约 5 个 CPU 小时，4 片 × 3 进程约半小时），119 次通关。run [47611526638](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47611526638) 重新构建同一配置、在别的 runner 上跑，以前者为基准：20 个蓝图的通关数和每个通关种子的步数逐项相同，判定全部在容差内。与仓库里的 6.7 Mono Editor 报告对照时，`episode_3/test10/one-star` 从 50/50 变成 1/10、`three-star` 从 28/50 变成 10/10，与 7.0 取证里 7.0 Editor 的 1/25、21/25 同向；这五关的其余 16 行在 Editor 报告里标着旧时钟，没有比较。

做这件事时还发现 main 的回放播放器已经编译不过：关卡来源检查的 `LevelSourceComparison` 只在 Editor 编译，`PhysicsReplay` 在播放器里也引用它。`RS_PLAYER_REPLAY` 下的代码不进任何发行版，平时没人编它。[#306](https://github.com/NewbieXvwu/rise-and-swine/pull/306) 把关卡来源检查的数据整个放进 `#if UNITY_EDITOR`（播放器拿到这种计划就直接报错），名字检查器记下各构建脚本传的 `extraScriptingDefines`，`tools/ci/compile-check.py` 对每组宏各编译一次播放器，`player+RS_PLAYER_REPLAY` 也在其中。 [命令与判定规则](../../../../tools/physics-replay/README.md#statistical-layer-in-the-players)

## Alternatives considered

- **只跑物理、跳过游戏循环** — 已否，见 [被否的提案](../../rejected/testing/2026-11-30-physics-only-replay.md)。
- **继续全部在 Editor 里跑** — 现成可用；但慢、占用许可证、测的不是玩家的后端。
- **统计层计划由 Python 直接生成** — 关卡列表和批次只取决于加载器路径的排序，脚本能算，省掉一次 Editor 启动（约几分钟）。否掉：规范顺序、批次划分和时钟精度检查都在 `PhysicsReplay.PrepareSessionCore` 里，再写一份就会和 Editor 的计划分叉；构建作业已经开着 Editor 和许可证，多启动一次的代价很小。
- **每批写一个独立报告** — 合并更简单，一批崩溃只丢自己。否掉：统计层每批只有一关，沙盒关没有蓝图，这样的批会在 `CompleteSession` 的"没有可回放蓝图"检查上失败；按工作进程累积到一个会话文件，和 Editor 及严格层播放器的流程一致。
- **在构建作业里一并回放** — 不用上传播放器。否掉：构建作业占着唯一的许可证（`unity-license` 组排队），而播放器本身不需要许可证，分到多台 runner 并行才快得起来。

## Acceptance criteria

- `-nographics` 与有画面时的严格哈希一致；**若不一致，先找出原因**（离屏剔除、`isVisible`、相机视口、未缩放时间等读取渲染状态的逻辑），确认是否也影响玩家，再决定处理方式，不能直接放弃这条路。
- 严格层在本机 30 秒内跑完；按平台和后端分别存基线。
- [渲染依赖调查](../../../../docs/research/rendering-coupling.md)发现，洞穴光照在帧尾创建物理触发器，鸟的苏醒也会受镜头距离、音源状态和帧间计时影响。
  用同一开发版播放器对照两种模式，记录实际视口、焦点和帧尾协程行为。哈希若有差异，按首个不同的物理步追踪触发器或音源。

- 播放器统计层：同一 IL2CPP 播放器跑两遍结果相同（5 关取样已达成，见上）；跑一次 6.7 IL2CPP 全量，作为之后换引擎或后端的基准。
- 用修好的播放器重跑严格对照，重新判断 Editor 与播放器之间的差异从何而来。

## Risks

依赖 [物理回放测试](../../implemented/testing/2026-11-29-physics-replay-tests.md) 的每次尝试独立物理场景（已实现，没有发现渲染或可见性耦合）；播放器内需要一个不经菜单直接驱动关卡的测试入口。

统计层分片作业靠 GitHub 托管 runner，单个作业最长 6 小时、macOS 并发有限；全量 50 种子需要按分片数和每台 CPU 数估算，超出时用更多分片，或先跑前若干种子（时钟对齐，结果是全量的前缀）。
