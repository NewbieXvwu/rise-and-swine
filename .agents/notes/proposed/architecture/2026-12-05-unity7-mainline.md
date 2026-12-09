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

1. ~~统计层改在播放器里比较~~（2026-12-06 已完成，见下文"统计层"）：以 6.7 IL2CPP 播放器为基准，7.0 IL2CPP 播放器全量逐位相同；7.0 CoreCLR 播放器有 3 个蓝图超容差，与 6.7 CoreCLR 播放器逐位相同，所以这是换后端（IL2CPP → CoreCLR）的差异，与引擎版本无关。7.0 本身已不再卡手感；发 CoreCLR 版之前，要先定位这 3 个蓝图（归 [桌面脚本后端](2026-12-05-desktop-scripting-backend.md) 那篇管）。2026-12-07 已定位（见下文"CoreCLR 分歧的原因"）：IL2CPP 把 `Mathf` 的超越函数编成 C 的单精度函数，CoreCLR 算双精度再舍入；按诊断分支的改法，CoreCLR 与 IL2CPP 在这些蓝图上 1000 步逐位相同，IL2CPP 自身不变。修复另开任务。
2. 模组加载器进游戏本体，在 7.0 CoreCLR 发行版播放器上跑通 #201 的四个用例。Harmony 本身已经不是障碍：探针播放器保留 CoreLib、解析 `mscorlib` 门面后，6.7 与 7.0 的 CoreCLR 播放器四个用例全过（run [47570250919](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47570250919)，见下文 Harmony 一节），剩下的是把这套做法写进加载器。
3. 7.0 进入 Beta（a23 日志里已出现 `7000.0.0b1` 的修复标记）。

这三件齐了，再开一篇 Note 记录切换（含下文"迁移必做清单"）。在那之前主线留在 6.7，7.0 只在一次性副本里由 CI 验证。取证用的工作流、脚本和探针（`.github/workflows/unity7-evidence.yml`、`tools/unity7-evidence/`、`tools/i6-harmony/`）没有进主线，留在已关闭的 [#264](https://github.com/NewbieXvwu/rise-and-swine/pull/264) 的最后一个提交 [`9d902ad19`](https://github.com/NewbieXvwu/rise-and-swine/tree/9d902ad194eadde4d08cc414d560d2aef5360b26)；重新取证时从那里取。

模组加载器不必等切换：Harmony 在 6.7 CoreCLR 播放器上的故障和修法与 7.0 逐项相同，加载器可以先在 6.7 主线上对着 CoreCLR 测试构建开发，切换时只换发行版的后端。

## 实测证据

全部在 GitHub 的 macOS arm64 runner（`macos-26`）上测；7.0 只打开 `git archive` 的一次性副本，7.0 写出的任何文件都不提交。

### 物理引擎

两边的 `[Physics::Module]` 日志相同：`Name: PhysX`、`SDK Version: 4.1.2`、`Integration Version: 1.0.0`、后端 id `0xf2b8ea05`。7.0 没有换物理引擎，也没升级 PhysX。

### 严格回放（120 步，全量 277 关、607 个有蓝图的行）

**更正（2026-12-06）。** 本节原来的数字来自 #246 的 run [47464292065](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47464292065)（6.7）和 run [47464713013](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47464713013)（7.0），当时的回放播放器只带一个空场景构建，没有 `e2dTerrainFillMesh` 用 `Shader.Find` 找的地形着色器，每个播放器的每一行都在 `LevelLoader.ReadTerrain` 处停止加载，回放的是残缺关卡（#304 发现并修好，见 [无头播放器回放](../testing/2026-11-30-headless-player-replay.md)）。所以原表里凡是涉及播放器的行都作废："6.7 IL2CPP → 7.0 IL2CPP 607/607 相同"、"IL2CPP → CoreCLR 589/18"、"6.7 Editor → 6.7 IL2CPP 6/588/2/11"、"7.0 Editor → 7.0 CoreCLR 72/522/2/11"。两个 Editor 之间的"56/551"不涉及播放器，重跑结果相同。

重跑：6.7 是 run [47645451124](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47645451124)（Editor 与 IL2CPP、Mono2x、CoreCLR 三个播放器），7.0 是 run [47646136626](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47646136626)（本 spike 合并 #304 后，Editor 与 IL2CPP、CoreCLR 播放器）。两次用同一份规范起始时钟，播放器批次里都没有记录异常（#304 起记录到异常就判整批失败）。七份报告按脚本运行时正好分成三组，组内 607 行的哈希、步数和结果逐行相同：

| 组 | 成员 |
| --- | --- |
| Mono | 6.7 Editor、6.7 Mono2x 播放器、仓库里的 `osxeditor-arm64` 严格基线 |
| IL2CPP | 6.7 IL2CPP 播放器、7.0 IL2CPP 播放器 |
| CoreCLR | 6.7 CoreCLR 播放器、7.0 CoreCLR 播放器、7.0 Editor |

| 对照 | 完全相同 | 只差哈希 | 步数变化 | 通关翻转 |
| --- | --- | --- | --- | --- |
| **6.7 IL2CPP 播放器 → 7.0 IL2CPP 播放器** | **607** | 0 | 0 | 0 |
| **6.7 CoreCLR 播放器 → 7.0 CoreCLR 播放器** | **607** | 0 | 0 | 0 |
| IL2CPP → CoreCLR 播放器（6.7 与 7.0 结果相同） | 586 | 21 | 0 | 0 |
| 6.7 Editor（Mono）→ 7.0 Editor（CoreCLR） | 56 | 551 | 0 | 0 |
| 6.7 Editor → 6.7 IL2CPP 播放器 | 55 | 552 | 0 | 0 |
| 6.7 Editor → 6.7 Mono2x 播放器 | 607 | 0 | 0 | 0 |
| 7.0 Editor → 7.0 CoreCLR 播放器 | 607 | 0 | 0 | 0 |

结论：同一后端下，引擎从 6.7 换成 7.0，整个战役的轨迹逐位不变（这条原来就这么写，现在才有有效证据）。Editor 和播放器之间没有自己的差异：Editor 只是用了某个运行时，6.7 Editor 等于 Mono 播放器，7.0 Editor 等于 CoreCLR 播放器。原来说的"Editor 与播放器翻转同一组 11 个蓝图"是残缺关卡造成的，120 步内任何两组之间都没有通关翻转，也没有步数变化。IL2CPP 与 CoreCLR 之间的 21 行，首个是 `episode_3/test10/three-star` 第 63 步，原来的 18 行同样作废。仓库里的 `osxeditor-arm64` 严格基线是在 6.7 Mono Editor 里录的，玩家手里的 IL2CPP 发行版与它只有 55/607 行相同（原来写的 6/607 作废）。

### 统计层（手感门槛）

**播放器统计层（2026-12-06，有效证据）。** 按 #304 的流程，277 关全量、607 个蓝图、每个 50 个种子、每次 1,000 步，分 4 片在无许可证的 runner 上回放。基准是 6.7 IL2CPP 播放器 run [47645408103](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47645408103)（30,350 次尝试，7,810 次通关，25.7%）。7.0 播放器在本 spike 的一次性副本里用 `macos-release.yml` 的 `unity7` 输入构建，分片与对照作业和 6.7 的相同。

| 候选 | 运行 | 超容差 | 与基准逐行比较 |
| --- | --- | --- | --- |
| **7.0 IL2CPP 播放器** | [47646218309](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47646218309) | **0** | 607 个蓝图的通关数和每个通关种子的步数全部相同 |
| 7.0 CoreCLR 播放器 | [47646200879](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47646200879) | 3 | 12 个蓝图不同，其中 6 个通关数不同 |
| 6.7 CoreCLR 播放器（对照） | [47663934984](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47663934984) | 3 | 与 7.0 CoreCLR 播放器逐行相同（通关数和每个种子的步数） |

CoreCLR 的 3 个超容差蓝图：`episode_1_cave/level_33/three-star` 50/50 → 0/50，`episode_5_cave/scenario_97/one-star` 50/50 → 0/50，`episode_3/test10/three-star` 49/50 → 38/50；另有 `episode_3_cave/test16/three-star-3` 0/50 → 5/50 在容差内，但从不通关变成能通关。后两个蓝图和 `scenario_97` 在严格层 IL2CPP 与 CoreCLR 不同的 21 行里；`level_33/three-star` 在 120 步内相同，分歧更晚。两边都至少 3 次通关的 162 个蓝图，通关步数中位数最多变 14 步，没有超过 10% 的。

**按维护者的标准，7.0 IL2CPP 过门槛（完全相同），7.0 CoreCLR 不过；但 6.7 CoreCLR 也一样不过，所以挡住的是换后端，不是 7.0。** 下面原来那 6 个在 Editor 里超容差的蓝图，在播放器里是：6.7 IL2CPP 与 7.0 CoreCLR 播放器上 `episode_1/level_32/three-star-2` 都是 0/50、`episode_3/test10/one-star` 都是 1/50、`episode_4_cave/scenario_49/three-star` 都是 42/50、`episode_2/course_04/one-star` 都是 25/50、`episode_4/level_54/one-star` 32/50 与 33/50，只有 `episode_3/test10/three-star` 49/50 与 38/50 超容差。所以那 6 个里有 5 个是 6.7 Mono Editor 偏离所有发行运行时，不是 7.0 的问题。

以下是原来的 Editor 统计层记录，保留作历史；结论那段关于播放器的说法已更正。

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

**按维护者的标准，7.0 Editor 没有过门槛**：6 个蓝图超容差，其中 3 个是确定性蓝图从必过变成几乎必败。原来接着写"这 6 个蓝图在三个播放器上前 120 步逐位相同"，那是残缺关卡的播放器，作废；有效的结论见上面的播放器统计层：这次超容差衡量的是 Editor 从 Mono 换成 CoreCLR，不是引擎，也不是玩家拿到的游戏。

7.0 Editor 跑统计层慢得多：每进一次 Play 模式要做约 75 秒的资源刷新加域重载，统计层每关一个 Play 会话，CI 上每关约 15 分钟，是 6.7 的 3 倍；严格层每 20 关一个会话，只慢 1.3 倍（398 s → 512 s）。

### CoreCLR 分歧的原因（2026-12-07，[#335](https://github.com/NewbieXvwu/rise-and-swine/pull/335)）

**原因。** 6000.7.0b11 的 `Unity.IL2CPP.dll` 里有一张内建函数表，把 `UnityEngine.Mathf::Sin/Cos/Tan/Asin/Acos/Atan/Atan2/Pow/Exp/Log/Log10`（以及 Sqrt/Abs/Ceil/Floor/Round）在调用处直接编成 C 的单精度函数 `sinf`…`powf`、`expf`；Mono 和 CoreCLR 执行 `Mathf` 的托管实现 `(float)Math.X((double)x)`，即双精度函数再舍入成 float，个别输入差最后一位（Sqrt 等五个两种算法结果相同）。#201 的浮点探针只测了加减乘，所以没看到。CoreCLR 上的 `MathF.X` 调用的就是 IL2CPP 用的同一批 C 单精度函数；CoreCLR 播放器定义了 `ENABLE_CORECLR`。

第二层：IL2CPP 生成的 C++ 由 clang 编译，参数是常量时 clang 会在调用处化简或折叠，`Pow(x, 0.5f)` 变成 `sqrtf`（Darwin 默认不设 errno），`Pow(x, 2f)` 变成 `x * x`，`Pow(x, 1f)` 变成 `x`，`Pow(2f, x)` 变成 `exp2f`，`Sin(常量)` 按双精度在编译期算好。不能内联的包装函数会把常量藏起来：诊断分支 v1 让所有调用都过包装，IL2CPP 自己在 `level_33/three-star` 第 127 步变了（`MotorWheel` 的力衰减：`powf` 得 `3f33c6a6`，发行版用的开方是 `3f33c6a7`）。

**每个蓝图的首个分歧步与对应调用**（分歧步来自 Gemini 的诊断 run [47681957816](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47681957816)，13 个蓝图 × 1000 步；调用来自 IL2CPP 播放器的数学日志，正好在分歧那一步单双精度结果不同的调用）：

| 蓝图 | 首个分歧步 | 先不同的量 | 那一步的调用 |
| --- | --- | --- | --- |
| `episode_1_cave/level_33/three-star` | 141 | 只有轮子的旋转（速度、角速度相同） | `MotorWheel.cs:110` `Sin`（假轮的摆动） |
| `episode_3/test10/three-star` | 63 | 只有轮子的旋转 | `CartWheel.cs:99` `Sin`（假轮的摆动） |
| `episode_5_cave/scenario_97/one-star` | 41 | 绳段速度差 2–3 ulp | `Rope.cs:397` `Pow(linkDistance, 0.75f)` |
| `level_33/one-star`、`three-star-2`，`test10/three-star-3`，`scenario_97/three-star` | 647、172、56、285 | 轮子旋转或整车速度 | `CartWheel.cs:99` / `MotorWheel.cs:110` `Sin` |
| `episode_6_level_8/one-star` | 1 | 绳段速度 | `Rope.cs:397` `Pow` |
| `episode_6_level_iii` 两个蓝图 | 第 1 步之前 | 桥板初始旋转差 2 ulp | `Bridge.cs:121` `Atan2`（`OnDataLoaded`） |

假轮摆动本来是视觉效果，只改轮子刚体的子节点 `m_fakeWheelPivot.localRotation`，但会让刚体旋转差几个 ulp，所以发行版的手感里包含它，修复必须逐位复现它，不能把它删掉。

**证明**（`macos-release.yml` 严格回放，IL2CPP 与 CoreCLR 播放器，6000.7.0b11）：

| run | 分支状态 | CoreCLR 与 IL2CPP（13 行 × 1000 步） | IL2CPP 与改前比 |
| --- | --- | --- | --- |
| [47681957816](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47681957816) | 改前 | 3 行相同，10 行不同 | — |
| [47694065632](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47694065632) | v1：所有调用过包装 | 13 行全同 | 12/13 相同，`level_33/three-star` 变了（开方化简丢了） |
| [47697251237](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47697251237) | v2：常量参数的调用按 IL2CPP 编出的样子改写，其余过包装 | **13 行全同** | **13/13 相同**，每步哈希文件逐字节相同；Mono Editor 的也逐字节相同 |

全量结果（2026-12-07，同一 commit）：

- 严格回放 run [47697262135](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47697262135)（试点加全量 698 行，每行 120 步）：**CoreCLR 与 IL2CPP 播放器 698/698 行逐位相同**；Editor（6.7 Mono）与仓库里的基线 698/698 相同，说明 `FloatMath` 在 Mono 上不改变结果；IL2CPP、CoreCLR 与 Editor 都是 146 行相同、552 行不同（这是 Mono 与发行运行时之间原有的差异）。
- CoreCLR 统计层 run [47697291985](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47697291985)（4 关 14 个蓝图、700 次尝试，对比 6.7 IL2CPP 基准 47645408103）：两边都是 350/700 通关，0 个蓝图超容差，没有一边能通关而另一边从不通关的蓝图，通关步数中位数变化 0。**CoreCLR 过手感门槛。**
- 还没有证明"IL2CPP 与 main 逐位相同"覆盖全量：main 的定时构建不出严格回放产物。曾拿 13 行诊断 run 47681957816 的前 120 步对比，有 2 行不同（`test10/one-star` 第 50 步、`episode_6_level_iii/three-star` 第 21 步），但那是比较方法的问题：诊断模式按 1000 步、50 个槽位排起始时钟，13 行的起始时钟与全量回放全都不同（例如 `test10/one-star` 180633536 对 18198828752），受 `Time.time` 影响的行（如 `GoalBox` 的 `Sin(Time.time * 3f)`）自然不同，不能当证据。真正的对照是在 main（b6e26510a，不带 `FloatMath`）上跑同样的全量严格回放：run [47716841745](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47716841745)，逐行比较两次的 IL2CPP 每步哈希。

**建议的修法**（另开任务，归[桌面脚本后端](2026-12-05-desktop-scripting-backend.md)那篇）：

1. `RiseAndSwine.Core.FloatMath` 提供 Sin、Cos、Tan、Asin、Acos、Atan、Atan2、Pow、Exp、Log（单参数）、Log10：`ENABLE_IL2CPP` 或 `ENABLE_MONO` 时调用 `Mathf.X`（IL2CPP 编出的 C++ 同样是 `powf(a, b)`），其余（CoreCLR 播放器和 7.0 的 Editor）调用 `MathF.X`。
2. 常量参数的调用写成 IL2CPP 编出的形式：`Pow(x, 0.5f)` 改成 `Mathf.Sqrt(x)`（MotorWheel、StickyWheel、Bird），`Pow(x, 2f)` 改成 `x * x`（Rope），`Pow(x, 1f)` 改成 `x`（两个滚动列表）；`Mathf.Sin/Cos(常量)` 和 `Mathf.Pow(2f, x)` 保持原样（与 CoreCLR 结果相同，或只影响渲染和 Editor 里生成地形）。其余约 105 处调用改成 `FloatMath`。
3. `tools/namecheck` 加检查：第一方代码里除 `FloatMath` 外不许直接调用这些 `Mathf` 函数，参数全是常量的调用和 `Pow(2f, x)` 例外；指数是 0.5、1、2 常量的 `Pow` 必须改写成开方、`x` 或 `x * x`。
4. 验收：全量严格回放里 IL2CPP 与 main 逐位相同，CoreCLR 与 IL2CPP 逐位相同。

### CoreCLR 播放器

- 7.0 的 macOS 播放器只剩 IL2CPP 和 CoreCLR；CoreCLR 支持内置在 Mac Editor 里（Unity 发布 API 里 7.0 没有单独的 `mac-coreclr` 模块，也去掉了 "Experimental" 标记），不再有 Intel Mac。
- 7.0 CoreCLR 回放播放器构建 4.4 分钟（IL2CPP 21 分钟），以 batchmode 跑完全量 14 批、698 行，关卡从资源包加载，没有崩溃或卡死。那一次的关卡是残缺的（见上文严格回放的更正）；带上发版场景后（run 47646136626）同样跑完 698 行，没有异常，统计层全量 50 种子也跑完（run 47646200879）。
- 走正常启动流程的截图播放器：前两轮零张图，原因是 7.0 移除了 `DEVELOPMENT_BUILD` 宏（构建警告 UAC0009），`ScreenshotCapture` 整个被编出播放器，游戏其实在正常跑帧（batchmode 采样里 `PlayerLoop` 在执行托管 `Update`）。用 `RS_CAPTURE` 宏补回后，6.7 Mono 与 7.0 CoreCLR 截图播放器表现相同：第一个场景加载后停在应用运行循环里。[#287](https://github.com/NewbieXvwu/rise-and-swine/pull/287) 怀疑是等焦点（`SingletonSpawner` 在桌面上关闭 `runInBackground`，CI 启动的窗口拿不到焦点）。run [47570250919](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47570250919) 带上 #287 的 `-rs-capture-trace-focus` 和 `-rs-capture-keep-background` 重试，**否定了焦点这个解释**，两边仍是 0 张图：
  - 6.7 侧是 Mono 播放器（`ci.sh capture "$PWD" Mono2x`），不是 IL2CPP，1800 秒超时；7.0 CoreCLR 600 秒超时。`compare.py` 报告 0 张图、0 张可比。
  - 两个播放器的日志同序：`SplashScreen` 加载时 `focused True, runInBackground True, set back to True`，焦点回调 `True at frame 0`，`Metal RecreateSurface ... surface size 1920x645`，`ScreenshotCapture.Start` 打出 `capture to … at 1920x1080`，之后再无输出。`Update` 每 500 帧打一行、`WaitForWindow` 600 帧后打窗口尺寸警告，都没出现：有焦点、`runInBackground` 为真，10 到 30 分钟里连 500 帧都没跑到。
  - 挂起采样（7.0 启动后 9 分钟，6.7 启动后 29 分钟）：主线程全部样本都在 `NSApplication run` 的事件等待里，没有一个样本含 `PlayerLoop`；`PlayerAppDelegate TimerTick` 每次在 `UnityShouldUseMetalDisplayLink` 处返回，即帧改由 Metal display link 驱动；`CVDisplayLink` 线程在跑、`MetalSurfaceCallback` 有回调，却没有带出一帧。
  - 请求的是 1920x1080 窗口，runner 的虚拟显示器（`Apple Paravirtual device`）只给出 1920x645 的绘制面。

  所以这是 runner 显示环境下 Unity Metal 帧驱动的问题，与后端和引擎版本无关，具体原因还没定位。下一步候选：先记录 runner 的显示器分辨率，用放得下的尺寸（例如 1280x720）截图；或换一台有真实显示器的 Mac runner。

### Harmony（Harmony 2.4.3 与 3.0.0-rc.10，`netstandard2.1` 外置模组）

6.7 与 7.0 的 CoreCLR 播放器表现完全一样（都是 .NET 10.0.10-dev），两层故障：

1. **裁剪。** Minimal 裁剪把 `OperatingSystem.get_Platform` 从 `System.Private.CoreLib` 删掉；Harmony 构造函数里引用了 `Environment.OSVersion.Platform`（在 `if (DEBUG)` 里，但 JIT 编译整个方法），于是构造函数编译失败，抛 `MissingMethodException`。#201 的 `link.xml` 只保留了外围程序集。`link.xml` 加 `<assembly fullname="System.Private.CoreLib" preserve="all" />` 或关闭裁剪就越过这一层。
2. **缺 `mscorlib` 门面。** 越过后 `HarmonySharedState` 静态构造失败：Harmony 用 Cecil 生成一个程序集、`Assembly.Load(byte[])` 加载，它引用 `mscorlib, Version=4.0.0.0`（Cecil 新模块默认的核心库引用）。标准 .NET 的共享框架里有 `mscorlib.dll` 门面，Unity 的 CoreCLR 播放器没有，`LoaderExceptions` 里是 `FileNotFoundException: mscorlib`，类型加载失败，`version` 字段取到 null。

不是 W^X / MAP_JIT 问题：`DynamicMethod` 在所有签名下都能执行，Unity 原签名、`allow-jit`、加 `allow-unsigned-executable-memory`、加关闭库验证四种签名结果相同。也不是 Harmony 版本问题：3.0.0-rc.10 同样失败。

run [47570250919](https://github.com/NewbieXvwu/rise-and-swine/actions/runs/47570250919) 在探针里用 `AppDomain.AssemblyResolve` 把 `mscorlib` 解析到 runner 上 .NET 10.0.7 共享框架的 `mscorlib.dll`（`-i6Facade`）。**补丁装上了，上面两层就是全部故障**：

- 6.7（`6000.7.0b11`）与 7.0（`7000.0.0a23`）各跑两种裁剪（Minimal 加保留 CoreLib、关闭裁剪）× 两种签名（Unity 原签名、hardened runtime 加 `allow-jit`）× Harmony 2.4.3 与 3.0.0-rc.10。带门面的 16 次全部退出码 0，四个用例全过：`Early` 和 `Late`（预热 20 万次后再打补丁）返回 17、prefix 与 postfix 各 200002 次；`HotTarget`（热循环里调用的目标）各 400000 次；`Generic` 各 4 次；transpiler 都执行了。不带门面的 16 次仍在 `HarmonySharedState..cctor` 失败。
- 门面是 10.0.7，播放器运行时是 10.0.10-dev，照样能用：门面只做类型转发。`HarmonySharedState` 的类型能加载，`state`、`originals`、`originalsMono`、`version` 四个字段都在。
- **MonoMod 绕行不需要 `allow-jit`。** Unity 原签名是 ad-hoc、无 hardened runtime、无 entitlements（`codesign` 显示 `flags=0x2(adhoc)`），补丁照样装上并持续生效；开 hardened runtime 时只加 `allow-jit` 就够（`flags=0x10002(adhoc,runtime)`）。没测"开 hardened runtime 但不加 `allow-jit`"。
- 这一轮没有构建 IL2CPP 参考播放器，报告里 `IL2CPP vs CoreCLR-strip-*: 0 differing float values` 是空比较，不算证据。

所以修法不用改 Harmony，模组加载器要带三样：

1. 裁剪：`link.xml` 保留 `System.Private.CoreLib`（连同 #201 `coreclr-link.xml` 里的外围程序集），或关闭托管裁剪。两种都测过。
2. 门面：随加载器发一份 .NET 10 `Microsoft.NETCore.App` 运行时包里的 `mscorlib.dll`（MIT 许可），在加载任何模组前注册 `AssemblyResolve`，只对 `mscorlib` 返回它。把它放进 `Data/Managed` 让运行时自己找到的做法没测。
3. 签名：现在发的 ad-hoc、不开 hardened runtime 的 macOS 版不需要任何 entitlement；以后若开 hardened runtime（例如公证），加 `com.apple.security.cs.allow-jit` 即可，`allow-unsigned-executable-memory` 和 `disable-library-validation` 不需要（模组是托管 DLL，不是原生库）。

以上是一个 `-batchmode -nographics` 的小探针播放器，不是游戏本体；加载器做进游戏后要在发行版播放器上重跑这四个用例。

### 7.0 迁移必做清单（已在 spike 里暴露）

- `UserBuildSettings.architecture` 在 7.0 是编译错误（只剩 Apple 芯片）：`MacReleaseBuild`、`CaptureBuild`、`MacReplayBuild` 都要去掉或加 `#if !UNITY_7000_0_OR_NEWER`。Linux canary 编译不到这些 macOS 专用代码，发现不了。守卫在 #422 里。
- `DEVELOPMENT_BUILD` 宏被移除：`ScreenshotCapture.cs`、`GameTime.cs` 的守卫要换成构建脚本传入的宏。#422 让截图构建加上 `RS_CAPTURE`，两处守卫也认它。
- Editor 从 Mono 换成 CoreCLR：`osxeditor-arm64` 严格基线 551/607 行要重录；`AppConfigTests.SeededSlotRewardsMatchCapturedRandomState` 的一个废料奖励因单精度舍入从 80 变成 79，`SpineBakeParityTests` 差 1 ULP（Linux canary run 47179056581），这两个夹具要按新运行时重录或放宽。木箱奖励已按运行时分两份夹具（#358）：79 是 IL2CPP 发行版给的值，Mono 的 80 来自双精度中间值。
- 7000.0.0a23 金丝雀（定时运行 47716278739）的其余失败及处理：SaveCompat 蓝图测试是连锁失败（副本没打包资源包 → `WheelTeardownTests` 失败 → `WPFPrefs.TestProfilePath` 没还原），不是 `XmlSerializer` 差异，#357 让金丝雀打包资源包、SaveCompat 自己设 `TestProfilePath`；`RuntimeUi` 的 TextCore 字体资源在 7.0 代码重载后仍被引用、卸不掉，#356 回到 Edit 模式时显式销毁；`LevelBakeTests` 的 3 关是平台浮点差异，由 `fix/linux-editmode-level-bake` 处理。#356、#357 合在一起的金丝雀 run 47793300926 里只剩木箱奖励和 `LevelBakeTests` 两个失败（318 个测试，312 个通过）。
- 进 Play 模式重载代码：a23 仍按工程设置（`m_EnterPlayModeOptions: 0`）在每次进 Play 模式时重载（日志里每次都有 `Reloading assemblies for play mode`），但 Unity 的 CoreCLR 升级指南说 6.8 起"快速进入 Play 模式"是唯一选项、静态字段不再自动重置。游戏靠重载清静态状态（[Unity 6.7 下进入 Play 模式必须重载脚本域](../../implemented/bug-fix/2026-11-29-unity67-domain-reload.md)），到那时要逐个处理（`[AutoStaticsCleanup]` 或 `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`），否则第二次进 Play 模式会卡在开屏。
- 统计层在 7.0 Editor 慢 3 倍，要么挪到播放器，要么分片（本 spike 的 `ci.sh statistical` 已经分片并逐组落盘）。

## 与原版的关系

原版 2.3.6 的 Android 是 Unity 2017 的 Mono（armeabi-v7a），iOS 是 IL2CPP，物理是 PhysX 3.3.3（Android 零售包实测；PhysX 3.4 是后来社区的 Unity 2018 移植版，见 [原版物理调研](../../../../docs/research/physics-vs-original.md)）。本篇不改变与原版的关系：7.0 和 6.7 用同一个 PhysX 4.1.2，玩家后端不变时轨迹逐位相同。

## Alternatives considered

- **现在就迁** — 最强理由：引擎已证明逐位中性，代码模组可以从第一天对准 CoreCLR，迁移工作量（上面的清单）不大，维护者不在乎 Alpha 稳定性。否掉：手感门槛现在测成了（2026-12-06 的播放器统计层），但结果是 CoreCLR 后端有 3 个蓝图超容差，6.7 和 7.0 一样，要发带代码模组的 CoreCLR 版还得先定位它们；Harmony 的障碍已经在探针里解决（保留 CoreLib 加 `mscorlib` 门面），但同样的修法在 6.7 CoreCLR 上也成立，模组加载器也还没写，所以代码模组不要求现在迁；现在迁，换来的是一个更慢的 Editor、要重录的基线和夹具，而手感门槛没测。
- **迁到 7.0 但发行版继续用 IL2CPP** — 最强理由：严格层 607/607、统计层全量 607 个蓝图都逐位相同（2026-12-06 用修好的播放器重测），手感零风险，主线也满足"能在 7.0 编译"。否掉作为"现在"的方案：这样做没有代码模组，等于只付迁移成本；但它是切换时的第一步，切换时应先这样发、再切 CoreCLR。
- **留在 6.7、用 6.7 实验性 CoreCLR 发带模组的版本** — 否掉作为发行后端：Unity 称其为不适合生产的技术预览（见 #262 的草案 Note）。Harmony 在它上面的两层故障和修法与 7.0 逐项相同（run 47570250919），所以它适合当模组加载器的开发靶子，但发给玩家的 CoreCLR 版应等 7.0。

## Acceptance criteria

切主线前必须拿到：

1. 播放器统计层：6.7 IL2CPP 播放器为基准，7.0 CoreCLR 播放器（及 7.0 IL2CPP）逐蓝图通关率在容差内、通关时间不变差；6 个在 Editor 里超容差的蓝图要逐个确认。2026-12-06：7.0 IL2CPP 已达成（逐位相同）；7.0 CoreCLR 未达成，3 个蓝图超容差，与 6.7 CoreCLR 相同；Editor 里那 6 个蓝图已确认，5 个在播放器之间相同或在容差内。
2. 截图对比：6.7 IL2CPP 与 7.0 CoreCLR 的主菜单和第一章前几关，`tools/screenshots/compare.py` 不超阈值。前提是先让截图播放器在 runner 上出帧（见上文 CoreCLR 播放器一节）。
3. 指南（[回放操作指南](../testing/2026-12-01-replay-operation-guides.md)）在 7.0 上仍达到 `MIN_PASS`。
4. 游戏本体的模组加载器（保留 CoreLib、解析 `mscorlib` 门面）在 7.0 CoreCLR 发行版播放器上跑通 #201 的四个用例。探针播放器已过，最小签名权限已记录：ad-hoc 不开 hardened runtime 时不需要 entitlement，开了则只要 `allow-jit`。
5. 上面的迁移清单全部完成，`tools/check.py` 和本地 Unity 检查在 7.0 下通过。

## Risks

- **统计层的 25/50 种子不对称。** 只针对上面的 Editor 统计：7.0 只跑了前 25 个种子，对稀有通关（如 1/50）功效有限。播放器统计层两边都是 50 个种子。
- ~~**播放器统计层还不存在。**~~ #304 做出来了，2026-12-06 的结果见上文。
- **7.0 时间表。** Alpha 期间 API 还会变（例如这次的 `architecture`、`DEVELOPMENT_BUILD`），越早迁，跟着 Alpha 改的次数越多。重新评估条件：7.0 Beta 发布，或播放器统计层做出来（2026-12-06 已做出来，7.0 IL2CPP 与 6.7 逐位相同，所以剩下的条件是 Beta 和 CoreCLR 那 3 个蓝图）。
- **截图播放器在 runner 上不出帧**，6.7 Mono 与 7.0 CoreCLR 一样，焦点已经排除（run 47570250919：有焦点、`runInBackground` 为真，主线程空等 Metal display link）。在它修好之前，"肉眼无差别"这一半门槛在 CI 上测不了；本地 Mac 不能开播放器窗口，也不能拿来代测。
- **`mscorlib` 门面依赖 Harmony 的实现细节。** 它补的是 Harmony 用 Cecil 生成的共享状态程序集对 `mscorlib 4.0.0.0` 的引用；Harmony 或 Unity 的 CoreCLR 播放器改了这一点，加载器的解析器就变成多余或不够。每次升级 Harmony 或 Unity 都重跑 `tools/i6-harmony` 探针（在 #264 的 [`9d902ad19`](https://github.com/NewbieXvwu/rise-and-swine/tree/9d902ad194eadde4d08cc414d560d2aef5360b26/tools/i6-harmony) 里；加载器做进游戏、有了自己的播放器测试之后，以那个测试为准）。
