# Agent Note: 分批固定回放起点时间以消除按正则过滤与长会话漂移

Status: implemented

## Problem

在原实现中，`PhysicsReplayTests.Strict` 与 `PhysicsReplayTests.Statistical` 各在一个连续 Play 会话内依次跑完全部 277 关、607 份蓝图，`Time.time` 持续累积到下一关：

- **过滤运行与全战役运行不一致**：全战役 `Strict` 中，`episode_6/episode_6_level_30/one-star` 在 `startTicks = 187,311,332,034` 处跑；仅用 `PHYSICS_REPLAY_FILTER` 单独过滤该关时，它在 `startTicks = 180,633,536` 处跑，三份蓝图（`one-star`、`three-star`、`three-star-2`）哈希全不相同。以前因此被迫要求 `PHYSICS_REPLAY_FILTER` 使用专门录制的子集基线。全战役 `Strict` 只需把 `StartOffsetSteps` 从 `64`（`1.28 s`）移到 `1000`（`20.0 s`），从 `episode_1/level_14` 起 **134 / 607** 条哈希就会改变。
- **统计层出现严重 `float32` 步长量化停滞**：旧的全战役 `Statistical`（约 `30,350` 次 × `1,000` 步，在同一 Play 会话跑 ~3.7 小时）让 `Time.time` 走到 `> 500,000 s`（`2^19 = 524,288` 附近单精度 `ulp = 0.0625 s > 3 × dt`）。`float(t + 0.02f)` 在多数步上直接舍入回 `t` 后再一次跳 `0.0625 s`，导致中后章节大量蓝图在旧全量统计基线里严重失真（与从 `1.28 s` 起步的过滤重跑差距高达数十个百分点，如 `episode_3/test10/one-star` `11/50 → 50/50`、`episode_2/track_25/three-star` `24/50 → 49/50`、`episode_4_cave/scenario_49/three-star-2` `26/50 → 50/50`、`episode_6/episode_6_level_30/one-star` `35/50 → 13/50`）。
- **静态冷却字段跨尝试/跨关卡泄漏风险**：`BasePart.m_lastCollisionParticleTime` 是全进程静态字段，在 `OnCollisionEnter` 里以 `Time.time - m_lastCollisionParticleTime > 0.25f` 门控粒子和 `OnBreak()`。

### 原版与真实游戏审计结论

排查全仓真实游戏代码里的 `Time.time` / 静态时间戳依赖，确认**这是原版游戏本身固有的真实行为**，而非回放框架引入的伪差：

- **火箭与一次性推进器**（`Rocket.cs`：`OnTouch` 写 `m_timeBoostStarted = Time.time`，`FixedUpdate` 与 `Update` 计算 `float elapsed = Time.time - m_timeBoostStarted`）：`elapsed` 用于点燃延迟、衰减系数（`1f - (elapsed - m_boostDuration - m_ignitionTime) / m_boostEndDuration`）及结束销毁/爆炸判定。单精度 `float32` 在不同数量级区间下减法舍入差 1–2 个 ulp，足以在边界把爆炸或衰减提前/推后一帧（`20 ms`），改变整个轨迹。
- **同类绝对时间戳零件与机制**：`Bellows.cs`（`elapsed = Time.time - m_timeBoostStarted`）、`SpringBoxingGlove.cs`（`m_punchStartTime`、`m_rewindStartTime`）、`GrapplingHook.cs`（`m_shotStartTime`、`m_rewindStartTime`、`m_plungerTimer`）、`SuperMagnet.cs`（`Time.time - m_lastTimeCheckCollisions > 0.5f`，初始为 `0f`）、`Contraption.cs`（`groundTouchTime`、`ConsiderCollided` `< 0.3f`）、`BasePart.cs`（静态 `m_lastCollisionParticleTime` `> 0.25f` 与 `m_lastTimeTouchedGround`）、`Pig.cs` / `KingPig.cs`（基于 `Time.time` 的随机表情/大笑周期，消耗全局 `UnityEngine.Random`）。
- 原版在玩家真实会话里 `Time.time` 本就从启动起一路单调递增，上述依赖均来自原版代码语义；`Effector.cs` 虽读 `Time.time`，但经检索在 `Assets/` 中零引用。

## Decision

按"不改真实游戏物理语义、只在测试宿主层分批锚定起跑时间"原则处理：

- **跨 Play 会话分批重置 `Time.time` 与静态冷却**：
  - `PhysicsReplay.PrepareSession` 按关卡规范字典序分配索引 `0..276`，按 `canonicalIndex / batchSize` 分组（`StrictBatchSize = 20`，`StatisticalBatchSize = 1`），在生成任何临时档案前先由 `ValidateClockPrecision` 检查最高 `localSlot` 起点时间的单精度 `float32` 步长分辨率（若 spacing ≥ `timestep` 则直接快速失败），再把计划写入临时 `Library/PhysicsReplay/session.<guid>.json` 与独立 `profiles.<guid>/<batchIndex>` 目录；`CompleteSession` 与 `[TearDown]` 调用 `CleanupSession` 自动清理临时文件与目录，保证跨批无存档或静态状态残留。移除原有的旧单批入口 `Begin(bool)`，防止任何调用路径跳过清理和比对。
  - `PhysicsReplayTests`（直接位于 `RunReplaySession` `IEnumerator` 状态机内部，避免域重载重建协程时重复执行准备逻辑）按批次循环 `EnterPlayMode` → `BeginBatch` → `ExitPlayMode`，并通过 `SessionState` 传递会话文件路径与批次索引。
- **每次尝试前确定性重置 `AudioManager` 状态并隔离节流时钟**：
  - 在 `AudioManager` 上增加仅编辑器使用的 `ResetForReplay()`（`StopAllCoroutines()` 清空由 `Time.timeScale = 0` 挂起的 `WaitForSeconds` 销毁与淡出协程、销毁并清空 `m_activeLoopingSounds` / `m_active3dOneShotSounds` / `m_active2dOneShotSounds` / `m_combinedLoops` 中的残留音源、清空 `m_previousPlayTimes`、重置 `m_frameCounter` 与 `m_paused`），并在 `RunBatch` 每次尝试前后调用；同时在 `RunBatch` 期间启用 `AudioManager.ReplayDeterministicAudioClock`（让 `CheckRepeatLimit` 的 0.15 s 间隔读取 `Time.time` 而非 `Time.realtimeSinceStartup`），彻底消除鸟类感知碰撞音量（`Bird.GetNoiseAtPosition`）受前一关残留音源或宿主机实时耗时影响导致的跨批/跨过滤分歧。
- **按规范槽位精确对齐 `startTicks`**：
  - 在每一批内，为每次尝试分配固定槽位 `localSlot = (localLevel * MaxSolutionsPerLevel + solution) * samples + sample`（`MaxSolutionsPerLevel = 6`，全战役最多 6 份蓝图），`slotSteps = steps + SlotHeadroomSteps`（`SlotHeadroomSteps = 32`），并在每次尝试开始前通过 `AdvanceClock` 把原生缩放时钟推进并校验至精确 tick：`targetTicks = (StartOffsetSteps + localSlot * slotSteps) * interval.Count`（`StartOffsetSteps = 64`；`Strict` 单批 `Time.time` 始终落在 `1.28 s .. < 364 s` 的正常玩家单局区间；`Statistical` 每关独占一批，`1.28 s .. < 6,173 s`，完全避开 `float32` 步长舍入退化，且起始 `> 0.5 s`、尝试间隔 `>= 0.64 s > 0.25 s` 以稳定跨过 `BasePart.m_lastCollisionParticleTime` 与 `SuperMagnet` 初始阈值）。
  - 并在包加载及 `UnloadSceneAsync` 期间一律置 `Time.timeScale = 0`（含 `Statistical`）。
- **直接放开 `PHYSICS_REPLAY_FILTER` 对全量基线的严格比对**：
  - `PrepareSession` 在显式指定与基线不同的 `PHYSICS_REPLAY_FILTER` 时，允许 `Strict` 使用 `IsSupersetOf` 直接核对全战役严格基线，无需再为子集单独录制 `PHYSICS_REPLAY_BASELINE`。
- **多项回归测试防回退**：
  - `PhysicsReplayTests.CanonicalBatchSlotsMatchFullCampaign`（纯 EditMode `< 0.02 s`）：校验单关过滤与全战役共享相同的 `startLevelIndex` 和 `canonicalIndex`，并守卫 `StartOffsetSteps`、`SlotHeadroomSteps` 及默认配置的最高 `Time.time < 16,384 s`。
  - `PhysicsReplayTests.PrepareSessionRejectsCoarseFloat32ClockPrecision`：验证覆盖增大 `PHYSICS_REPLAY_STEPS`（严格）或 `PHYSICS_REPLAY_SEEDS`（统计）至使最后槽位 `float32` spacing ≥ `timestep` 时立即失败且不留下临时文件。
  - `PhysicsReplayTests.PrepareSessionRejectsStaleStatisticalClockEntries`：验证选中含 `staleClock: true` 的统计基线条目时立即失败。
  - `PhysicsReplayTests.FilteredStrictMatchesBaseline`：同时覆盖批内偏移关卡（`episode_1/level_14`）、含鸟关卡（`episode_4/scenario_56`）与跨批关卡（`episode_6/episode_6_level_30`），不覆盖主报告地直接与全战役严格基线逐比特比对；若在尚未录入基线的新 Linux CPU 上则 `Assert.Ignore`。
- **更新基线、`staleClock` 标记与文档**：
  - 重录 `osxeditor-arm64.strict.json`（相对前序基线变更 146 / 607 条可回放哈希，覆盖 74 个关卡，`0` 通关/步数差异，max `startTicks = 50,803,182,000`；叠加 `AudioManager` 确定性清理与计时后 698 条哈希与之前完全一致）。Linux 严格基线（Intel/AMD）需待 #220 通过队列后在 `linux-unity.yml` 上按 CPU 重录。
  - 在 `PhysicsReplay.Result` 上增加 `staleClock` 标记，并让 `PrepareSession` / `Compare` 拒绝把标记为 `staleClock` 的旧时钟条目当作现行统计基线比较。实测并刷新 10 个重点及含鸟关卡（`episode_1/test26`、`episode_2/track_25`、`episode_3/level_39`、`episode_3/test10`、`episode_4/scenario_56`、`episode_6/episode_6_level_{5,30,33,34,36}`，共 `26` 个 `staleClock: false` 有效条目，其中加了 `AudioManager` 清理后含鸟关卡 `episode_6_level_36` 两份蓝图从 `17/50`、`32/50` 稳定收敛至 `50/50`、`50/50`）；其余 `581` 个未重跑非缺失条目全部标为 `"staleClock": true`（外加 `91` 个 `missing: true`），防止全量统计误混用新旧时钟。
  - 更新 `tools/physics-replay/README.md` 与 [物理回放测试设计笔记](../testing/2026-11-29-physics-replay-tests.md)。

## Alternatives considered

- **把游戏里的 `Time.time` 全部改为关卡启动以来的局部计时 `m_levelTime`** — 一劳永逸消除起跑时间敏感；但原版真实关卡在单局持续游玩时同样受全局 `Time.time` 的 `float32` 舍入与静态冷却影响，改源码有偏离原版手感和触发意外分支的风险（违背项目第一原则）。
- **每一关甚至每一次蓝图尝试都重建 Play 会话（`StrictBatchSize = 1`）** — 最彻底；但 277 次甚至 607 次域重载会使 `Strict` 耗时翻倍（单次域重载/场景预备约 `1.5–2 s`），而 `StrictBatchSize = 20` 仅需 14 批（全量 `Strict` 约 `2.5` 分钟，且 `max Time.time < 364 s` 仍处在正常单局范围）。
- **只让 `Strict` 对 `startTicks` 做相对偏移（每批都从 `64` 开始并顺序累加选中的关卡）** — 过滤跑多关时仍会因选中集不同而改变第 2 关以后的 `startTicks`，无法做到任意子集过滤均匹配全量基线。

## Consequences

- **收益**：`Strict` 任何子集过滤运行在每个选中蓝图上都产生与全战役运行逐位相同的 `startTicks` 与轨迹哈希，可直接针对单关/多关调试回归；`Statistical` 单批最高 `Time.time` 从 `> 500,000 s` 降回 `< 6,173 s`，消除 `float32` 步长跳变；临时会话档案按批隔离并自动销毁。
- **代价与限制**：
  - `Strict` 每次全量运行经历 14 次轻量域重载（总耗时约 2.5 分钟，与此前相近）；`Statistical` 每关独立一批，全量重录（~4 小时）尚未在本 PR 内重新跑满，除了已用现行代码重录的 10 个关卡（`26` 个条目，`staleClock: false`）之外，其余 `581` 个未重跑非缺失条目均标为 `staleClock: true`（在 `PrepareSession` / `Compare` 中明确报错阻断，直到全量重录或逐关重录替换）。
  - 若单个关卡将来出现超过 `6` 份蓝图（当前全战役上限为 `6`）需调高 `MaxSolutionsPerLevel` 并重录基线。

## Verification

- `python3 -I tools/check.py --base fix/restore-terrain-cooking-options`
- `unity test "$PWD" --mode EditMode`（覆盖 `Strict`、`CanonicalBatchSlotsMatchFullCampaign`、`FilteredStrictMatchesBaseline`、`PrepareSessionRejectsCoarseFloat32ClockPrecision`、`PrepareSessionRejectsStaleStatisticalClockEntries`）
- `PHYSICS_REPLAY_FILTER='^(episode_1/level_14|episode_4/scenario_56|episode_6/episode_6_level_30)_loader\.prefab$'` 严格过滤回放与全量基线逐位一致
- 10 关 26 条目 `Statistical` 重录与 `PHYSICS_REPLAY_FILTER` 对比验证通过
- `unity test "$PWD" --mode PlayMode`
