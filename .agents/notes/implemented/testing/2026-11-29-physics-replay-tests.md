# Agent Note: 物理回放测试的两层设计与已知不确定性

Status: implemented

## Problem

项目第一原则是原版物理手感不能变。重命名、API 替换、URP、后端切换都可能悄悄改变物理，必须有能证明"行为没变"的测试网。

## Decision

- **严格层**（`PhysicsReplayTests.Strict`，每个 PR 都跑）：固定种子 20261129，`Physics.simulationMode = Script`，用 `Time.captureDeltaTime` 按固定步长推进完整游戏循环（Update/FixedUpdate/协程都照常跑），加载每关自带的 `m_oneStarContraption` / `m_threeStarContraption` 蓝图跑 120 步，对每步全部刚体的位置、旋转、速度做逐位哈希（同名刚体排序后再合并）。基线 `tools/physics-replay/baselines/osxeditor-arm64.strict.json` 覆盖第 1–3 章 142 关、314 份蓝图，按平台和 Unity 版本分开存。
- **统计层**（`PhysicsReplayTests.Statistical`，标 `[Explicit]`，只在有意改行为或切换后端时跑）：每份蓝图 50 个种子、1000 步，比较通关率（5 个百分点加 1.96 个合并标准误）。
- **随机数隔离**（E3）：影响物理的随机数（气球绳长和偏移、弹簧拳套方向、场景布置）改用 `GameplayRandom` 独立序列，每次关卡尝试从全局序列取一个种子；装饰性随机（眨眼、表情）继续用全局 `UnityEngine.Random`。
- 测试框架运行期间把 `JobsUtility.JobWorkerCount` 设为 0 并在结束后恢复；集成 Editor 另外以 `-job-worker-count 0` 启动。
- 回放关闭每日挑战（它按真实时间生成木箱，会改变刚体集合）。

## Alternatives considered

- **只调 `Physics.Simulate`、跳过游戏循环** — 快得多；但发动机、磁铁、拳套、气球等逻辑写在 `Update` 里，跳过就不是这个游戏了。详见 [被否的提案](../../rejected/testing/2026-11-30-physics-only-replay.md)。
- **只做统计层** — 能容忍浮点噪声；但无法证明纯重构"一个比特都没变"，严格层才是重构的门槛。

## Consequences

- **收益**：每个 PR 约 1 分钟就能验证第 1–3 章的物理逐位不变；已经拦下多次意外改动。
- **代价与已知上限**（2026-11-30 仍在调查）：
  - 用默认作业线程启动的 Editor 会稳定地得出另一组哈希；在某些长时间运行的 Editor 会话里，即使测试框架设了 0 个工作线程也会复现同一组。
  - PR #41（删内购界面 prefab 和场景条目，没碰物理代码）也让 20 多条哈希改变，说明结果可能受加载物体数量或创建顺序影响。
  - 第 4–6 章仍有未定位的数值分歧，所以严格基线只覆盖 1–3 章。
  - 统计层全量录制曾在 `episode_1/test25` 报 "Expected physics step 508, got 507" 中断。
  - 根因和统计层修复由 Claude 调查中；若发现游戏逻辑读取渲染或可见性状态（离屏剔除、`isVisible`、相机视口），要单独报告，因为那意味着玩家的物理也受显示状态影响。

## Verification

`tools/ci/local-unity-check.sh <pr>` 的 PlayMode 部分；手动：`unity command test run --mode playmode --filter PhysicsReplayTests.Strict --async-tests true --project-path <worktree>`，再轮询 `unity command test status`。
