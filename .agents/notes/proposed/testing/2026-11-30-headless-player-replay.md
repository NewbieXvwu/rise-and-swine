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

严格逐行相同只是细节。换引擎或后端是否通过，看统计层各蓝图的通关率、完成时间在容差内，以及肉眼无差别；Unity 7.0 的统计取样由 #264 的 `tools/unity7-evidence/` 负责，它复用这里的对照脚本。

## Alternatives considered

- **只跑物理、跳过游戏循环** — 已否，见 [被否的提案](../../rejected/testing/2026-11-30-physics-only-replay.md)。
- **继续全部在 Editor 里跑** — 现成可用；但慢、占用许可证、测的不是玩家的后端。

## Acceptance criteria

- `-nographics` 与有画面时的严格哈希一致；**若不一致，先找出原因**（离屏剔除、`isVisible`、相机视口、未缩放时间等读取渲染状态的逻辑），确认是否也影响玩家，再决定处理方式，不能直接放弃这条路。
- 严格层在本机 30 秒内跑完；按平台和后端分别存基线。
- [渲染依赖调查](../../../../docs/research/rendering-coupling.md)发现，洞穴光照在帧尾创建物理触发器，鸟的苏醒也会受镜头距离、音源状态和帧间计时影响。
  用同一开发版播放器对照两种模式，记录实际视口、焦点和帧尾协程行为。哈希若有差异，按首个不同的物理步追踪触发器或音源。

## Risks

依赖 [物理回放测试](../../implemented/testing/2026-11-29-physics-replay-tests.md) 的每次尝试独立物理场景（已实现，没有发现渲染或可见性耦合）；播放器内需要一个不经菜单直接驱动关卡的测试入口。
