# Agent Note: 主线是否现在迁到 Unity 7.0

Status: proposed

## Problem

维护者考虑把主线从 Unity 6.7（`6000.7.0b11`）直接迁到 Unity 7.0（2026-12-05 最新 `7000.0.0a23`，Alpha），让 C# 代码模组从一开始就以 7.0 的 CoreCLR 为目标。fork 只有一位用户，稳定性不是顾虑；顾虑是三件事：

1. 手感。维护者定的标准：逐位哈希只是同引擎、同后端重构的绊线；换引擎或换后端的门槛是"肉眼看不出差别、通关不变差"，即统计层逐蓝图通关率和通关时间在容差内、指南仍然通过。
2. 7.0 的 CoreCLR 播放器能不能正常启动、进关。
3. Harmony 能不能在 7.0 CoreCLR 上打补丁（6.7 CoreCLR 在 Harmony 构造函数里就失败，见 [#201](https://github.com/NewbieXvwu/rise-and-swine/pull/201)）。

失败条件：迁移后无模组的游戏在玩家手里的后端上通关结果或轨迹变化超出容差，或代码模组在 7.0 播放器上装不上补丁，或主线在 7.0 下编译、构建、测试工具不能用。

## Proposal

**现在不迁主线。** 引擎本身已经证明不是障碍，可以把 7.0 迁移从"手感风险"降级为"工具链工作量"；但在下面三件事完成前不切：

1. 统计层改在播放器里比较：以玩家手里的 6.7 IL2CPP 播放器为基准，比 7.0 的 IL2CPP 和 CoreCLR 播放器（[无头播放器回放](../testing/2026-11-30-headless-player-replay.md) 的播放器入口现在只跑严格层）。
2. Harmony 在 7.0 CoreCLR 播放器上跑通 #201 的四个用例。
3. 7.0 进入 Beta（a23 日志里已出现 `7000.0.0b1` 的修复标记）。

这三件齐了，再开一篇 Note 记录切换（含下文"迁移必做清单"）。在那之前主线留在 6.7，7.0 只在一次性副本里由 CI 验证（本篇的 `spike/unity7-evidence`，[#264](https://github.com/NewbieXvwu/rise-and-swine/pull/264)）。

## 实测证据

全部在 GitHub 的 macOS arm64 runner（`macos-26`）上测；7.0 只打开 `git archive` 的一次性副本，7.0 写出的任何文件都不提交。

### 物理引擎

两边的 `[Physics::Module]` 日志相同：`Name: PhysX`、`SDK Version: 4.1.2`、`Integration Version: 1.0.0`、后端 id `0xf2b8ea05`。7.0 没有换物理引擎，也没升级 PhysX。

### 严格回放（120 步，全量 277 关、607 个有蓝图的行）

6.7 侧来自 #246 的 run [47464292065](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47464292065)，7.0 侧来自 run [47464713013](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47464713013)。两边都用 #246 的同一套播放器回放（含帧率修复 7195164a）、同一份规范起始时钟。

| 对照 | 完全相同 | 只差哈希 | 步数变化 | 通关翻转 |
| --- | --- | --- | --- | --- |
| **6.7 IL2CPP 播放器 → 7.0 IL2CPP 播放器** | **607** | 0 | 0 | 0 |
| **6.7 CoreCLR 播放器 → 7.0 CoreCLR 播放器** | **607** | 0 | 0 | 0 |
| IL2CPP → CoreCLR 播放器（6.7 与 7.0 结果相同） | 589 | 18 | 0 | 0 |
| 6.7 Editor（Mono）→ 7.0 Editor（CoreCLR） | 56 | 551 | 0 | 0 |
| 6.7 Editor → 6.7 IL2CPP 播放器 | 6 | 588 | 2 | 11 |
| 7.0 Editor → 7.0 CoreCLR 播放器 | 72 | 522 | 2 | 11 |

结论：同一后端下，引擎从 6.7 换成 7.0，整个战役的轨迹逐位不变。所有差异都来自脚本运行时：Editor 的 Mono（中间值用双精度，见 #201 浮点探针）与播放器的单精度运行时之间，以及 Editor 与播放器之间（两种 Editor 对各自播放器翻转的是同一组 11 个蓝图）。6.7 Editor 与 7.0 Editor 之间有 293 行在第 1 步就分开。仓库里的 `osxeditor-arm64` 严格基线是在 6.7 Mono Editor 里录的，玩家手里的 IL2CPP 发行版与它本来就只有 6/607 行相同。

### 统计层（手感门槛）

37 关、118 个蓝图、每次 1,000 步。6.7 Editor 每蓝图 50 个种子（run [47378294883](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47378294883)，CI 上 3.2 小时）；7.0 Editor 分 5 片、每蓝图 25 个种子（run [47535155612](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47535155612)），起始时钟按 50 个种子的间距排（`PHYSICS_REPLAY_SAMPLE_SLOTS=50`），所以这 25 次正是 6.7 那 50 次里前 25 次的同一时钟。

- 总通过率：6.7 为 2547/5900（43.2%），7.0 为 1251/2950（42.4%）。
- 超出回放容差（5 个百分点 + 1.96 合并标准误）的蓝图：**6/118**：

  | 蓝图 | 6.7 | 7.0 |
  | --- | --- | --- |
  | `episode_1/level_32/three-star-2` | 50/50 | 0/25 |
  | `episode_3/test10/one-star` | 50/50 | 1/25 |
  | `episode_4_cave/scenario_49/three-star` | 50/50 | 20/25 |
  | `episode_2/course_04/one-star` | 1/50 | 14/25 |
  | `episode_3/test10/three-star` | 28/50 | 21/25 |
  | `episode_4/level_54/one-star` | 26/50 | 21/25 |

- 一边从不通关、另一边能通关的：4 个（`episode_1/level_32/three-star-2`、`episode_3/level_37/three-star`、`episode_3_cave/test16/three-star-3`、`episode_6/episode_6_level_35/three-star-2`）。
- 通关时间：两边都通关的 59 个蓝图，中位数变化 0 步；只有 1 个蓝图变化超过 10%（`episode_3/test10/three-star` 中位数 422 → 489 步）。

**按维护者的标准，7.0 Editor 没有过门槛**：6 个蓝图超容差，其中 3 个是确定性蓝图从必过变成几乎必败。但这 6 个蓝图在 6.7 IL2CPP、7.0 IL2CPP、7.0 CoreCLR 三个播放器上前 120 步的哈希逐位相同，而两个 Editor 之间在 120 步内就已经不同。所以这次超容差衡量的是 Editor 从 Mono 换成 CoreCLR，不是引擎，也不是玩家拿到的游戏。统计层目前只能在 Editor 里跑，它的基准（Mono Editor）是哪个发行版都不用的运行时；要按维护者的标准判 7.0，统计层必须挪到播放器里，以 6.7 IL2CPP 为基准。

7.0 Editor 跑统计层慢得多：每进一次 Play 模式要做约 75 秒的资源刷新加域重载，统计层每关一个 Play 会话，CI 上每关约 15 分钟，是 6.7 的 3 倍；严格层每 20 关一个会话，只慢 1.3 倍（398 s → 512 s）。

### CoreCLR 播放器

- 7.0 的 macOS 播放器只剩 IL2CPP 和 CoreCLR；CoreCLR 支持内置在 Mac Editor 里（Unity 发布 API 里 7.0 没有单独的 `mac-coreclr` 模块，也去掉了 "Experimental" 标记），不再有 Intel Mac。
- 7.0 CoreCLR 回放播放器构建 4.4 分钟（IL2CPP 21 分钟），以 batchmode 跑完全量 14 批、698 行，关卡从资源包加载，没有崩溃或卡死。
- 走正常启动流程的截图播放器：前两轮零张图，原因是 7.0 移除了 `DEVELOPMENT_BUILD` 宏（构建警告 UAC0009），`ScreenshotCapture` 整个被编出播放器，游戏其实在正常跑帧（batchmode 采样里 `PlayerLoop` 在执行托管 `Update`）。用 `RS_CAPTURE` 宏补回后，6.7 Mono 与 7.0 CoreCLR 截图播放器表现相同：第一个场景加载后停在应用运行循环里，等焦点（`SingletonSpawner` 在桌面上关闭 `runInBackground`，CI 启动的窗口拿不到焦点）。这与后端无关。带 #287 焦点开关的重试在 run [47570250919](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47570250919)，截图对比结果待补。

### Harmony（Harmony 2.4.3 与 3.0.0-rc.10，`netstandard2.1` 外置模组）

6.7 与 7.0 的 CoreCLR 播放器表现完全一样（都是 .NET 10.0.10-dev），两层故障：

1. **裁剪。** Minimal 裁剪把 `OperatingSystem.get_Platform` 从 `System.Private.CoreLib` 删掉；Harmony 构造函数里引用了 `Environment.OSVersion.Platform`（在 `if (DEBUG)` 里，但 JIT 编译整个方法），于是构造函数编译失败，抛 `MissingMethodException`。#201 的 `link.xml` 只保留了外围程序集。`link.xml` 加 `<assembly fullname="System.Private.CoreLib" preserve="all" />` 或关闭裁剪就越过这一层。
2. **缺 `mscorlib` 门面。** 越过后 `HarmonySharedState` 静态构造失败：Harmony 用 Cecil 生成一个程序集、`Assembly.Load(byte[])` 加载，它引用 `mscorlib, Version=4.0.0.0`（Cecil 新模块默认的核心库引用）。标准 .NET 的共享框架里有 `mscorlib.dll` 门面，Unity 的 CoreCLR 播放器没有，`LoaderExceptions` 里是 `FileNotFoundException: mscorlib`，类型加载失败，`version` 字段取到 null。

不是 W^X / MAP_JIT 问题：`DynamicMethod` 在所有签名下都能执行，Unity 原签名、`allow-jit`、加 `allow-unsigned-executable-memory`、加关闭库验证四种签名结果相同。也不是 Harmony 版本问题：3.0.0-rc.10 同样失败。run 47570250919 在探针里用 `AppDomain.AssemblyResolve` 从 .NET 10 运行时包补上 `mscorlib.dll`，看补丁能不能装上，以及之后的 MonoMod 绕行是否需要 `allow-jit`，结果待补。若成立，修法是随模组加载器带上（或由加载器解析）`mscorlib` 门面，无需改 Harmony。

### 7.0 迁移必做清单（已在 spike 里暴露）

- `UserBuildSettings.architecture` 在 7.0 是编译错误（只剩 Apple 芯片）：`MacReleaseBuild`、`CaptureBuild`、`MacReplayBuild` 都要去掉或加 `#if !UNITY_7000_0_OR_NEWER`。Linux canary 编译不到这些 macOS 专用代码，发现不了。
- `DEVELOPMENT_BUILD` 宏被移除：`ScreenshotCapture.cs`、`GameTime.cs` 的守卫要换成构建脚本传入的宏。
- Editor 从 Mono 换成 CoreCLR：`osxeditor-arm64` 严格基线 551/607 行要重录；`AppConfigTests.SeededSlotRewardsMatchCapturedRandomState` 的一个废料奖励因单精度舍入从 80 变成 79，`SpineBakeParityTests` 差 1 ULP（Linux canary run 47179056581），这两个夹具要按新运行时重录或放宽。
- 统计层在 7.0 Editor 慢 3 倍，要么挪到播放器，要么分片（本 spike 的 `ci.sh statistical` 已经分片并逐组落盘）。

## 与原版的关系

原版 2.3.6 的 Android 是 Unity 2017 的 Mono（armeabi-v7a），iOS 是 IL2CPP，物理是 PhysX 3.4（见 [原版物理调研](../../../docs/research/physics-vs-original.md)）。本篇不改变与原版的关系：7.0 和 6.7 用同一个 PhysX 4.1.2，玩家后端不变时轨迹逐位相同。

## Alternatives considered

- **现在就迁** — 最强理由：引擎已证明逐位中性，代码模组可以从第一天对准 CoreCLR，迁移工作量（上面的清单）不大，维护者不在乎 Alpha 稳定性。否掉：手感门槛按维护者的定义还没有测成（统计层只有 Editor 数据，而 Editor 的差异恰恰来自 Mono→CoreCLR），而且迁移的收益是代码模组，可 Harmony 在 7.0 CoreCLR 上还装不上补丁；现在迁，换来的是一个更慢的 Editor、要重录的基线和夹具，却拿不到代码模组。
- **迁到 7.0 但发行版继续用 IL2CPP** — 最强理由：严格层 607/607 逐位相同，手感零风险，主线也满足"能在 7.0 编译"。否掉作为"现在"的方案：这样做没有代码模组，等于只付迁移成本；但它是切换时的第一步，切换时应先这样发、再切 CoreCLR。
- **留在 6.7、用 6.7 实验性 CoreCLR 做模组** — 否掉：Unity 称其为不适合生产的技术预览；Harmony 在它上面的两层故障与 7.0 完全相同，换它得不到任何东西（见 #262 的草案 Note）。

## Acceptance criteria

切主线前必须拿到：

1. 播放器统计层：6.7 IL2CPP 播放器为基准，7.0 CoreCLR 播放器（及 7.0 IL2CPP）逐蓝图通关率在容差内、通关时间不变差；6 个在 Editor 里超容差的蓝图要逐个确认。
2. 截图对比：6.7 IL2CPP 与 7.0 CoreCLR 的主菜单和第一章前几关，`tools/screenshots/compare.py` 不超阈值。
3. 指南（[回放操作指南](../testing/2026-12-01-replay-operation-guides.md)）在 7.0 上仍达到 `MIN_PASS`。
4. Harmony 四个用例在 7.0 CoreCLR 播放器上通过，并记录需要的最小签名权限。
5. 上面的迁移清单全部完成，`tools/check.py` 和本地 Unity 检查在 7.0 下通过。

## Risks

- **统计层的 25/50 种子不对称。** 7.0 只跑了前 25 个种子；容差公式按各自样本量算，但对稀有通关（如 1/50）功效有限。
- **播放器统计层还不存在。** #246 的播放器入口只支持严格层（`PHYSICS_REPLAY_EXPORT_PLAN` 要求严格录制），要扩展到统计层。
- **7.0 时间表。** Alpha 期间 API 还会变（例如这次的 `architecture`、`DEVELOPMENT_BUILD`），越早迁，跟着 Alpha 改的次数越多。重新评估条件：7.0 Beta 发布，或上面第 4 条 Harmony 跑通。
- **截图卡在等焦点**是 CI 启动方式的问题，6.7 Mono 也一样；在它修好之前，"肉眼无差别"这一半门槛在 CI 上测不了。
