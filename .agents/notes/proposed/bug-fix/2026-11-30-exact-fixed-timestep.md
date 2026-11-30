# Agent Note: 把固定步长恢复成逐位等于 0.02f

Status: proposed

## Problem

Unity 6 把固定步长存成有理数。重新保存项目设置后，`TimeManager.asset` 里是 2822399/141120000 秒，`Time.fixedDeltaTime` 读出 0.0199999921，而原版（Unity 2017.4，PhysX 3.3.3）是 0.02f。1000 步累计相差约 7.45 微秒。项目所有者实测过升级到 Unity 6 / PhysX 4.1 手感无差别，但这个值是确定可以对齐原版的一处差异。

## Proposal

把 `Fixed Timestep` 的 `m_Count` 改成 2822400（即精确的 1/50），使 `Time.fixedDeltaTime` 逐位等于 0.02f。

## Alternatives considered

- **保持现状** — 零风险；所有者的实测也没感觉到差别。但这是已知、可量化、可完全对齐原版的一处偏差。

## Acceptance criteria

- `Time.fixedDeltaTime` 的比特与 `0.02f` 相同（`BitConverter.SingleToInt32Bits` 为 1017370378）。
- 统计层（`PhysicsReplayTests.Statistical`）每份参考蓝图的通关率与改前相比无显著变化。
- 严格层基线按预期整体变化后重新录制，并在 PR 里说明。

## Risks

这是物理行为改动，严格层哈希会全部变化。必须等统计层能完整跑完全部关卡之后再做。那次 "Expected physics step 508, got 507" 中断是因为捕获间隔比固定步长少一个 tick，[物理回放测试](../../implemented/testing/2026-11-29-physics-replay-tests.md) 现在按固定步长的 tick 数设置间隔，改成 2822400 后也成立。
