# Agent Note: 动画切换第四批：GoalArea 旗子与地图

Status: implemented

## Problem

`GoalVanishing`（10 个 flag）和 `MapVanishing`（13 个 map/icon）只用于 10 个 `GoalArea_*` 预制体。它们没有物理或 gameplay 数值，但 `GoalBox.OnGoalEnter` 在关卡完成时同时播放旗子和地图；#152 已把 `GoalBox` 改成 typed `AnimationPlayback`，这一批才能安全删除旧 `Animation`。

## Decision

- 10 个 GoalArea 预制体一起转换，共 23 个组件：10 个 `GoalVanishing`、13 个 `MapVanishing`。两个剪辑的其他 owner 为 0，因此原剪辑直接翻成非 legacy。
- 保留每个预制体里的 `RotatingGlow` 组件不变；它们属于后面的 B5。
- `GoalVanishing` 的根 `Material._Color.a` 曲线由 #152 的 `m_MaterialCurves` 路径复制，旗子淡出继续和位移同步。
- 转换器新增 `GoalAssets`/`GoalClips` 和 `Convert Goal Areas` 菜单。YAML 引用守卫在转换前确认没有字段再指向这些组件；`GoalBox` 已不在消费者名单。
- 新 PlayMode `GoalAreaPlaybackTests` 走真实关卡：从 SplashScreen 进主菜单、加载 1-1、构建并启动随关卡提供的一星 contraption，用真实 pig `BasePart` 触发 `GoalBox.OnGoalEnter`，检查 `Collected`、`Disabled`、`LevelManager.HasCompleted`、两个 `AnimationPlayback` 正在播放、旗子材质 alpha 下降。
- 新 EditMode `GoalAreaCutoverTests` 固定 10/13 owner 数、两个剪辑非 legacy、曲线数，以及每个 flag playback 的 `_Color.a` 条目。

## Alternatives considered

- **把 RotatingGlow 一起转换**：它和 B5 的 25 个 owner 共享剪辑，混入会让本批 ownership 复杂；留给 B5。
- **只调用 `OnGoalEnter` 的孤立测试**：不能证明真实 `LevelManager` 的 goal 通知和 `DisableGoal` 路径；测试改用真实关卡。
- **用物理触发器让猪撞 goal**：需要复现连接/碰撞，容易变成物理测试；用真实 pig part 进入 goal 回调已覆盖转换后的代码路径。

## Consequences

- 旧组件 279 → 256，旧剪辑 51 → 49。
- 关卡完成时的旗子/地图动画和旗子 alpha 仍由 `AnimationPlayback` 驱动；`GoalBox` 不再有旧组件 fallback 路径被触发。
- B4 之后剩余旧组件主要是 B5 的 RotatingGlow/ToonsEyes/LoadingIndicator、B6 的 ButtonPulse，以及 LevelComplete/part/tutorial 家族。

## Testing

- EditMode `GoalAreaCutoverTests`：3/3。
- PlayMode `GoalAreaPlaybackTests`：1/1。
- 完整 PlayMode：50/50 通过（81.99 秒）。
- 完整 EditMode：107 个测试，104 通过、3 inconclusive、0 失败（311.59 秒）。
- 严格物理回放 `PhysicsReplayTests.Strict`：新进程 1/1 通过（137.76 秒）。
- `python3 -I tools/check.py`：`All checks passed.`
