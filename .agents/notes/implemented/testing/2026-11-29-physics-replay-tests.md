# Agent Note: 物理回放测试的两层设计与已知不确定性

Status: implemented

## Problem

项目第一原则是原版物理手感不能变。重命名、API 替换、URP、后端切换都可能悄悄改变物理，必须有能证明"行为没变"的测试网。

## Decision

- **严格层**（`PhysicsReplayTests.Strict`，每个 PR 都跑）：固定种子 20261129，`Physics.simulationMode = Script`，用 `Time.captureDeltaTime` 按固定步长推进完整游戏循环（Update/FixedUpdate/协程都照常跑），加载每关自带的 `m_oneStarContraption` / `m_threeStarContraption` 蓝图跑 120 步，对每步全部刚体的位置、旋转、速度做逐位哈希（同名刚体排序后再合并）。基线 `tools/physics-replay/baselines/osxeditor-arm64.strict.json` 覆盖全部 277 关、607 份蓝图（约 2.5 分钟），按平台和 Unity 版本分开存，Linux 上另按 CPU 分开（`.agents/notes/implemented/testing/2026-12-01-linux-replay-cpu-baselines.md`）。
- **统计层**（`PhysicsReplayTests.Statistical`，标 `[Explicit]`，只在有意改行为或切换后端时跑）：每份蓝图 50 个种子、1000 步，比较通关率（5 个百分点加 1.96 个合并标准误）。基线覆盖全部 277 关、607 份蓝图共 30,350 次尝试，录制约 3.7 小时。种子只影响 `GameplayRandom` 的抽取，没有这类零件的蓝图 50 次都是同一条轨迹，所以只有 39 份蓝图的通关率介于 0 和 100% 之间。
- **随机数隔离**（E3）：影响物理的随机数（气球绳长和偏移、弹簧拳套方向、场景布置）改用 `GameplayRandom` 独立序列，每次关卡尝试从全局序列取一个种子；装饰性随机（眨眼、表情）继续用全局 `UnityEngine.Random`。
- **每次尝试一个全新的 PhysX 场景**：关卡场景用 `LocalPhysicsMode.Physics3D` 创建，只模拟这个场景，卸载时一起销毁。PhysX 的结果取决于场景以前容纳过的所有 actor，不只是当前的 actor；默认物理场景贯穿整个 Play 会话，所以以前创建又删除过的任何碰撞体都会改变后面的结果。
- 游戏代码的射线、球形投射、重叠查询一律走 `GamePhysics`：游戏里它就是同一重载的 `Physics` 调用；回放尝试期间改查该尝试的场景，默认参数与 `Physics` 重载相同，`OverlapSphere` / `CheckSphere` 调用 `Physics` 内部同一个原生函数。`tools/namecheck` 拒绝游戏代码直接调用 `Physics` 查询。每步之前，若有刚体不在尝试场景里、或默认物理场景里有碰撞体，测试即失败——那样的物体碰不到关卡，与游戏不符。
- 捕获帧间隔精确设为固定步长的 tick 数（`2822399`）。用浮点 `fixedDeltaTime` 换算会少一个 tick，每 2,822,399 帧就有一帧没有物理步。
- 不再改作业线程数：线程数对哈希没有影响。
- 回放关闭每日挑战（它按真实时间生成木箱，会改变刚体集合）。
- **两层都是自己进入 Play 模式的 Edit Mode 测试**：测试先开一个空场景，`yield return new EnterPlayMode()`，再用 `PhysicsReplay.Begin` 在宿主物体上以协程跑回放（每个 `yield return null` 仍是一帧），结束后退出 Play 模式；跨域重载的结果放在 `SessionState`。严格层从 Play 会话开始对齐原生时钟，若和别的 Play Mode 测试共用一个会话，时钟已经走过，会报 "The native clock passed this replay's start time"。

## Alternatives considered

- **只调 `Physics.Simulate`、跳过游戏循环** — 快得多；但发动机、磁铁、拳套、气球等逻辑写在 `Update` 里，跳过就不是这个游戏了。详见 [被否的提案](../../rejected/testing/2026-11-30-physics-only-replay.md)。
- **只做统计层** — 能容忍浮点噪声；但无法证明纯重构"一个比特都没变"，严格层才是重构的门槛。
- **严格层继续当 Play Mode 测试，只在 CI 脚本里单独跑一次** — 改动最小；但任何人一次跑全部 Play Mode 测试都会再次撞上时钟问题。
- **按相对时间对齐时钟** — 不用新会话；但游戏代码读的是绝对 `Time.time`，起点不同浮点舍入就不同，哈希无法与基线比较。
- **把作业线程设为 0** — 曾经这样做，以为线程竞争造成分歧；实测线程数对哈希没有影响，已撤销。
- **在运行时打开增强确定性（enhanced determinism）或重建默认场景** — 在 Play 模式里改 `DynamicsManager.asset` 的增强确定性、宽相位或摩擦类型再改回，默认场景都不会重建；而且打开增强确定性会让回放与游戏（关闭）的求解不同。
- **每次尝试之间对默认场景多模拟一步"冲掉"残留** — 只能抵消"多一步"这一种扰动，创建再删除物体留下的影响仍在。

## Consequences

- **收益**：每个 PR 约 2.5 分钟就能验证全战役的物理逐位不变，且结果与 Editor 启动参数和会话历史无关；已经拦下多次意外改动。
- **根因（2026-11-30 查明）**：旧框架所有尝试都在默认物理场景里跑。第一次尝试之前只要创建并删除 1 个刚体，第 1–3 章 362 条哈希里就变 60 条；37 个刚体复现了长时间运行的集成 Editor 得出的 `episode_1/level_17/three-star-3 → d11f831a078716f5`；多一次空的 `Physics.Simulate` 复现了 PR #41 的 `episode_1/level_14/three-star-3 → f62fad2997f79072`（SingletonSpawner 的商店、弹窗 prefab 在启动时向默认场景加入又停用碰撞体）。作业线程不是原因：0 与 14 个线程、`-job-worker-count` 默认 / 0 / 2 的哈希都相同。Edit 模式和上一次 Play 会话里做的事不会带进新的 Play 会话。改用每次尝试一个新场景后，这些扰动都不再改变全战役 120 步的任何哈希；PR #41 的提交在新基线上通过。
- **代价**：游戏代码多了一层 `GamePhysics`；新增场景查询必须走它（namecheck 会拦）。基线整体重录，与旧哈希不可比。
- **没有渲染或可见性耦合**：每帧多睡 3–4 毫秒、每帧都渲染、尝试中多一次全局随机数调用，严格哈希都不变；没有脚本读 `Renderer.isVisible` 或改剔除模式，354 个 `Animation` 和 5 个 `Animator` 都是总是动画。`AudioManager.CheckRepeatLimit` 让一次全局随机抽取取决于真实时间，但装置物理用 `GameplayRandom`，不影响哈希。
- **模板顺序**：`FindObjectsByType` 不带排序时，返回顺序取决于进程此前创建过多少物体；`LevelManager` 曾按这个顺序克隆关卡的 `DynamicObject`，1000 步时 607 次尝试里有 5 次受影响，120 步时没有（创建 1000、5000 个无关物体后也没有）。现在按原版的加载器记录逆序排序，回放每次尝试都检查这个顺序，见 [恢复关卡动态对象的原版重建顺序](../bug-fix/2026-11-30-deterministic-dynamic-object-order.md)。
- **对玩家的含义**：玩家整个会话都在一个默认物理场景里，关卡物理取决于此前创建过的一切（菜单、前面的关卡、界面 prefab），原版也一样。用旧模式在 1000 步下对比有无"先创建并删除 37 个刚体"：607 份蓝图里 43 份通关结果翻转（两个方向都有），96 份通关时间变化（中位 5.5 步），总通关数 144 对 153，无系统性偏移。所以手感要看统计层的分布，逐位一致只对固定回放序列有意义。详见 `tools/physics-replay/README.md` 的 "Determinism" 一节。

## Verification

`tools/ci/local-unity-check.sh <pr>` 的 Edit Mode 部分；手动：`unity command test run --mode editor --filter PhysicsReplayTests.Strict --async-tests true --project-path <worktree>`，再轮询 `unity command test status`。
